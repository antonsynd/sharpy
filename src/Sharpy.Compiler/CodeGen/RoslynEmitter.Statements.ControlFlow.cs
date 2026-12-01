using System.Collections.Immutable;
using System.IO;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Lowering;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;
using static Sharpy.Compiler.CodeGen.EmittedTreePrecedence;

namespace Sharpy.Compiler.CodeGen;

/// <summary>
/// RoslynEmitter partial class: Control flow statements (if, while, for, try, with, assert, raise)
/// </summary>
internal partial class RoslynEmitter
{
    // #1816: the loop-else completion flag for each loop currently being generated, keyed by the
    // loop's AST node. Populated by GenerateFor/GenerateWhile/GenerateWhileWithElse for the duration
    // of body generation; GenerateBreak reads it via the break's recorded target loop so a break
    // nested in ANY statement kind (try/with/match/if) clears the correct loop's flag — replacing the
    // old AST rewrite (TransformStatementForLoopElse) that only descended into `if`.
    private readonly Dictionary<Node, string> _loopElseFlags = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Generate a user <c>break</c> (#1816). The target loop is the one
    /// <c>LoopTransferBindingValidator</c> recorded; when that loop has an <c>else</c> clause its
    /// completion flag is registered in <see cref="_loopElseFlags"/>, so the break clears it before
    /// jumping (<c>{ flag = false; break; }</c>). Otherwise a bare <c>break;</c>. The recorded target
    /// is looked up by node identity, so the flag is cleared no matter how deeply the break is nested
    /// (try/with/match), and a match hosting the break has already been lowered to the is-chain so a
    /// plain C# <c>break</c> reaches the loop rather than a manufactured <c>switch</c>.
    /// </summary>
    private StatementSyntax GenerateBreak(BreakStatement breakStmt)
    {
        var target = _context.SemanticInfo?.GetLoopTransferTarget(breakStmt);
        if (target == null)
        {
            throw new InvalidOperationException(
                "No loop-transfer target recorded for a break statement — "
                + "LoopTransferBindingValidator (Order 401) records one for every break inside a "
                + "loop (#1816); a break with no enclosing loop is refused earlier by "
                + "ControlFlowValidator, so reaching codegen without a fact is a bug.");
        }

        if (_loopElseFlags.TryGetValue(target.TargetLoop, out var flagName))
        {
            return Block(
                ExpressionStatement(
                    AssignmentExpression(
                        SyntaxKind.SimpleAssignmentExpression,
                        IdentifierName(flagName),
                        LiteralExpression(SyntaxKind.FalseLiteralExpression))),
                SyntaxFactory.BreakStatement());
        }

        return SyntaxFactory.BreakStatement();
    }

    private StatementSyntax GenerateAssert(AssertStatement assert)
    {
        // The Xunit rewrites are the TEST-HOST lowering, not the `@test` lowering (#1495). Outside a
        // test host there is no Xunit reference, so emitting them made any program containing a
        // `@test` function uncompilable under `sharpyc run` — CS0246 behind SPY0908. A `@test`
        // program is an ordinary runnable program, and its asserts fall through to the
        // framework-free arm below: the same runtime check every other assert gets, raising
        // `Sharpy.AssertionError`. That arm already handles the shapes the rewrites special-case —
        // `approx` through `TryGetApproxParts`, and everything else (isinstance, ==, in, is,
        // startswith, endswith, not) through ordinary truthiness on the expression the user wrote —
        // so nothing is lost but xUnit's failure formatting.
        // Python evaluates the assert message ONLY when the assertion fails. Generate it once, up
        // front, under an evaluation sink so the guarded arm below can place its hoists inside the
        // failure branch. When the message hoists, the Xunit rewrite is skipped: every Xunit
        // overload takes the message as an EAGER argument, so a comprehension/spread/`?` in the
        // message would run on every passing assertion. The framework-free arm is the mirrored
        // twin and defers correctly, so the @test host takes it instead (Design Decision 6).
        ExpressionSyntax? msgExpr = null;
        var msgEvals = new List<StatementSyntax>();
        if (assert.Message != null)
        {
            msgEvals = WithEvaluationSink(() => msgExpr = GenerateExpression(assert.Message));
        }

        if (_isInTestFunction && _context.TargetsTestHost && msgEvals.Count == 0)
        {
            return GenerateTestAssert(assert, msgExpr);
        }

        // Outside @test, `assert` is a real runtime check (#1070): it lowers to
        //   if (!cond) throw new global::Sharpy.AssertionError(msg?)
        // The former Debug.Assert lowering never executed — AssemblyCompiler parses with no
        // preprocessor symbols in any configuration, so [Conditional("DEBUG")] stripped every
        // assert. A future -O-analogue strip flag is spec'd but unbuilt (see the assert section
        // of docs/language_specification/statements.md).
        //
        // approx(...) comparisons generalize to a tolerance form here too (#1074), so
        // `assert x == approx(y)` works in plain functions and helpers, not only @test bodies.
        //
        var successCondition = TryGetApproxParts(assert.Test) is { } parts
            ? BuildApproxSuccessCondition(parts)
            : WrapTruthinessIfNeeded(GenerateExpression(assert.Test), assert.Test);

        StatementSyntax guard;
        if (assert.Message != null)
        {
            var ctorArgs = ArgumentList(SingletonSeparatedList(Argument(msgExpr!)));
            var throwStmt = ThrowStatement(
                ObjectCreationExpression(MakeGlobalQualifiedName("Sharpy", "AssertionError"))
                    .WithArgumentList(ctorArgs));

            var failBody = new List<StatementSyntax>();
            failBody.AddRange(msgEvals);
            failBody.Add(throwStmt);

            guard = IfStatement(
                PrefixUnaryExpression(SyntaxKind.LogicalNotExpression,
                    ParenthesizedExpression(successCondition)),
                Block(failBody));
        }
        else
        {
            var throwStmt = ThrowStatement(
                ObjectCreationExpression(MakeGlobalQualifiedName("Sharpy", "AssertionError"))
                    .WithArgumentList(ArgumentList()));
            guard = IfStatement(
                PrefixUnaryExpression(SyntaxKind.LogicalNotExpression,
                    ParenthesizedExpression(successCondition)),
                Block(throwStmt));
        }

        // Narrowing an assert contributes to following statements (e.g. `assert x is not None`
        // narrows x for the rest of the scope) is materialized per-read-node by the TypeChecker
        // (#1081); the reads apply their own accessors, so no emitter-side flow update is needed.
        return guard;
    }

    /// <summary>
    /// Decompose an assert statement inside a @test-decorated function into the most
    /// appropriate xUnit assertion. Uses fully qualified Xunit.Assert to avoid ambiguity
    /// with System.Diagnostics.Debug.Assert.
    /// </summary>
    /// <param name="msgExpr">
    /// The already-generated message expression, or null when the assert has no message. Generated
    /// once by <see cref="GenerateAssert"/> so the message is not emitted twice; this arm is only
    /// reached when the message hoisted nothing, since Xunit takes the message eagerly.
    /// </param>
    private StatementSyntax GenerateTestAssert(AssertStatement assert, ExpressionSyntax? msgExpr)
    {
        _emittedTestHostAssert = true;
        var xunitAssert = ParseQualifiedName("Xunit.Assert");
        var test = assert.Test;

        // The @test assert rewrites below select a Xunit assertion from the shape of `test`, and
        // several of them key on a CALL's callee. Those read this canonical (paren-stripped) callee so
        // `assert (isinstance)(x, int)` lowers exactly like the unparenthesized form (#1170).
        // Only the pattern match is normalized; the call node itself stays intact, so the argument
        // expressions keep their SemanticInfo identity.
        var testCallee = test switch
        {
            FunctionCall directCall => Shared.AstHelper.UnwrapParenthesized(directCall.Function),
            UnaryOp { Operator: UnaryOperator.Not, Operand: FunctionCall negatedCall }
                => Shared.AstHelper.UnwrapParenthesized(negatedCall.Function),
            _ => null
        };

        // The BUILTINS-QUALIFIED spelling reaches the same three rewrites (#1381). `builtins.isinstance`
        // denotes what bare `isinstance` denotes (#1322), so a @test body spelling it qualified must
        // lower identically — otherwise the phase establishes agreement everywhere EXCEPT here, and a
        // documented exception is the residue that becomes folklore.
        //
        // Reads the routing the TypeChecker RECORDED rather than deciding what the receiver is: a
        // builtins-qualified call carries CalleeRouting.Builtin, so Critical Rule 2 holds. Computed
        // once and consumed by all three arms, so a fourth arm inherits it instead of carrying its
        // own copy of the pattern.
        var isinstanceCall = test switch
        {
            UnaryOp { Operator: UnaryOperator.Not, Operand: FunctionCall negatedIsinstance } => negatedIsinstance,
            FunctionCall directIsinstance => directIsinstance,
            _ => null
        };
        var isIsinstanceCallee = testCallee is Identifier { Name: "isinstance" }
            || (testCallee is MemberAccess { IsMemberBacktickEscaped: false, Member: "isinstance" }
                && isinstanceCall != null
                && _context.SemanticInfo?.GetCalleeRouting(isinstanceCall) == CalleeRouting.Builtin);

        // assert x == approx(y[, places=n | abs=d]) → tolerance/precision-based Xunit.Assert.Equal.
        // Checked ahead of the generic `==` pattern. abs (a double) selects
        // Assert.Equal(double, double, double tolerance); places (an int) selects
        // Assert.Equal(double, double, int precision). Only the `==` form is rewritten;
        // `assert x != approx(y)` falls through to NotEqual.
        if (TryGetApproxParts(test) is { } approxParts)
        {
            return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert, IdentifierName("Equal")))
                .AddArgumentListArguments(
                    Argument(approxParts.Expected),
                    Argument(approxParts.Actual),
                    Argument(approxParts.Tolerance)));
        }

        // assert a == None / a != None on a reference-semantics operand → Xunit.Assert.Null / NotNull.
        // Honors the semantic-recorded NoneCheck lowering (#901): reference-type ==/!= None is a null
        // check, not an operator== call (see RoslynEmitter.Expressions.Operators.cs's NoneCheck branch).
        // Checked ahead of the generic ==/!= patterns so the comparison maps to a dedicated null
        // assertion. Operand order is irrelevant — detect the non-None side from the AST. NullableType/
        // OptionalType operands never reach here: they are never classified NoneCheck. The literal-shape
        // guard below is an invariant assertion (mirrored in
        // RoslynEmitter.Expressions.Operators.cs's NoneCheck branch): NoneCheck classifies by VoidType,
        // but the #911 semantic gate (SPY0329) now rejects any non-literal VoidType comparison operand
        // before lowering, so a NoneCheck always has exactly one NoneLiteral. Requiring that here is
        // defense-in-depth — a future regression would fall through to the generic ==/!= patterns
        // rather than mis-selecting an operand.
        if (test is BinaryOp { Operator: BinaryOperator.Equal or BinaryOperator.NotEqual } noneEq
            && (noneEq.Left is NoneLiteral) != (noneEq.Right is NoneLiteral)
            && GetIrBinaryOpLowering(noneEq) == BinaryOpLowering.NoneCheck)
        {
            var nonNoneOperand = noneEq.Left is NoneLiteral ? noneEq.Right : noneEq.Left;
            var nullAssert = noneEq.Operator == BinaryOperator.Equal ? "Null" : "NotNull";
            return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert, IdentifierName(nullAssert)))
                .AddArgumentListArguments(Argument(GenerateExpression(nonNoneOperand))));
        }

        // assert a == None / a != None whose recorded lowering is NOT the null pattern — a CLR
        // reference's native `== (T?)null` (#2238, ruling R-ES) or a user __eq__ that admits None (#1719) —
        // runs the type's operator, so the test host asserts exactly what `sharpyc run` computes:
        // Xunit.Assert.True(<the shared equality lowering>). The generic Assert.Equal(null, a) below
        // would ask xUnit's comparer, whose null check is a reference check that skips the operator
        // (a destroyed "fake null" CLR object, an always-True __eq__).
        if (test is BinaryOp { Operator: BinaryOperator.Equal or BinaryOperator.NotEqual } operatorNoneEq
            && (operatorNoneEq.Left is NoneLiteral) != (operatorNoneEq.Right is NoneLiteral))
        {
            var operatorNoneArgs = new List<ArgumentSyntax> { Argument(GenerateExpression(operatorNoneEq)) };
            if (assert.Message != null)
            {
                operatorNoneArgs.Add(Argument(msgExpr!));
            }
            return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert, IdentifierName("True")))
                .WithArgumentList(ArgumentList(SeparatedList(operatorNoneArgs))));
        }

        // assert a == b → Xunit.Assert.Equal(b, a)  (expected, actual order). The operands are
        // siblings of one comparison, generated left-to-right so an effectful `a` is captured before
        // a hoist producer in `b` — the (expected, actual) arg positions are then filled from the
        // ordered results (#1853).
        if (test is BinaryOp { Operator: BinaryOperator.Equal } eq)
        {
            var ordered = GenerateExpressionsInOrder(new Expression[] { eq.Left, eq.Right });
            return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert, IdentifierName("Equal")))
                .AddArgumentListArguments(
                    Argument(ordered[1]),
                    Argument(ordered[0])));
        }

        // assert a != b → Xunit.Assert.NotEqual(b, a)
        if (test is BinaryOp { Operator: BinaryOperator.NotEqual } neq)
        {
            var ordered = GenerateExpressionsInOrder(new Expression[] { neq.Left, neq.Right });
            return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert, IdentifierName("NotEqual")))
                .AddArgumentListArguments(
                    Argument(ordered[1]),
                    Argument(ordered[0])));
        }

        // assert a is None / a is not None — the None literal on EITHER side (#2171). Which assertion
        // observes absence is the operand's RECORDED lowering, never its shape (Critical Rule 2):
        //   - OptionalNoneTest (an Optional<T> subject — a STRUCT) → Xunit.Assert.True(<the shared
        //     is-None lowering>), i.e. Assert.True(a.IsNone) / Assert.True(a.IsSome). Assert.Null on a
        //     boxed struct can never pass and Assert.NotNull can never fail, so routing an Optional to
        //     the null assertions made the test vacuous. The operand lowering is the one
        //     RoslynEmitter.Expressions.Operators.cs's Is/IsNot arms produce, so the test host and
        //     `sharpyc run` cannot disagree about what `is None` means.
        //   - ReferenceNoneTest / BoxedNoneTest (a reference, a CLR Nullable<T> from `T | None`, a
        //     value type) → Xunit.Assert.Null / NotNull on the non-None operand. Both observe a
        //     reference null check through an `object` formal, never a user operator == (#2224). For
        //     Nullable<T> C# overload resolution binds xUnit's Null<T>(T?)/NotNull<T>(T?) (where
        //     T : struct), which observes HasValue.
        if (test is BinaryOp { Operator: BinaryOperator.Is or BinaryOperator.IsNot } noneTest
            && (noneTest.Right is NoneLiteral || noneTest.Left is NoneLiteral))
        {
            if (OperatorLoweringOf(noneTest).Kind == OperatorLoweringKind.OptionalNoneTest)
            {
                var optionalArgs = new List<ArgumentSyntax> { Argument(GenerateExpression(noneTest)) };
                if (assert.Message != null)
                {
                    optionalArgs.Add(Argument(msgExpr!));
                }
                return ExpressionStatement(InvocationExpression(
                    MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert, IdentifierName("True")))
                    .WithArgumentList(ArgumentList(SeparatedList(optionalArgs))));
            }

            var noneTestSubject = noneTest.Right is NoneLiteral ? noneTest.Left : noneTest.Right;
            var nullAssertion = noneTest.Operator == BinaryOperator.Is ? "Null" : "NotNull";
            return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert, IdentifierName(nullAssertion)))
                .AddArgumentListArguments(Argument(GenerateExpression(noneTestSubject))));
        }

        // assert a is b → Xunit.Assert.Same(b, a)
        //
        // Not when the checker recorded an enum identity lowering (#2669): `is` on an int-backed enum
        // is value equality, and Assert.Same / Assert.NotSame box both operands — Same could never
        // pass, NotSame could never fail. Such a test reaches the fallback below,
        // Xunit.Assert.True(<the ordinary `is` lowering>), so the test host asserts exactly what
        // `sharpyc run` computes.
        if (test is BinaryOp { Operator: BinaryOperator.Is } isSame
            && !IsEnumIdentityLowering(OperatorLoweringOf(isSame).Kind))
        {
            var ordered = GenerateExpressionsInOrder(new Expression[] { isSame.Left, isSame.Right });
            return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert, IdentifierName("Same")))
                .AddArgumentListArguments(
                    Argument(ordered[1]),
                    Argument(ordered[0])));
        }

        // assert a is not b → Xunit.Assert.NotSame(b, a)
        if (test is BinaryOp { Operator: BinaryOperator.IsNot } isNotSame
            && !IsEnumIdentityLowering(OperatorLoweringOf(isNotSame).Kind))
        {
            var ordered = GenerateExpressionsInOrder(new Expression[] { isNotSame.Left, isNotSame.Right });
            return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert, IdentifierName("NotSame")))
                .AddArgumentListArguments(
                    Argument(ordered[1]),
                    Argument(ordered[0])));
        }

        // assert a in b / a not in b have NO arm of their own (#2174, ruling R-EE): they reach the
        // fallback below, Xunit.Assert.True(<the ordinary membership lowering>), so the test host
        // asserts exactly what `sharpyc run` computes — the recorded #1771 iterable projection, then
        // the container's own Contains (a user __contains__, str's substring test, a dict's keys).
        // One lowering of `in`. The former Xunit.Assert.Contains(a, b) / DoesNotContain(a, b) arm
        // re-spelled the condition from the AST: a tuple skipped the projection (CS1503), a dict bound
        // neither of xUnit's two dictionary overloads (CS0121), and a user class whose __contains__
        // and __iter__ disagree was searched by ENUMERATION instead of its __contains__ (a silent
        // wrong verdict). xUnit's analyzers flag the resulting Assert.True(c.Contains(x)) as
        // xUnit2017/xUnit2009; the compilation unit suppresses both (see GenerateCompilationUnit).

        // assert isinstance(a, T) → Xunit.Assert.IsAssignableFrom<T>(a)
        //
        // WHAT THE OPERAND DENOTES IS NOT DECIDED HERE (Critical Rule 2). The classifier records
        // the type test (including tuple types: (A, B) denotes tuple[A, B] since #1532), and
        // MapTestAssertTypeOperand reads it.
        if (isIsinstanceCallee && test is FunctionCall isinstCall
            && isinstCall.Arguments.Length == 2)
        {
            var typeSyntax = MapTestAssertTypeOperand(isinstCall.Arguments[1]);
            return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert,
                    GenericName(Identifier("IsAssignableFrom"))
                        .WithTypeArgumentList(TypeArgumentList(SingletonSeparatedList(typeSyntax)))))
                .AddArgumentListArguments(Argument(GenerateExpression(isinstCall.Arguments[0]))));
        }

        // assert not isinstance(a, T) → Xunit.Assert.False(a is T)
        if (isIsinstanceCallee
            && test is UnaryOp { Operator: UnaryOperator.Not, Operand: FunctionCall negIsinstCall }
            && negIsinstCall.Arguments.Length == 2)
        {
            var subject = GenerateExpression(negIsinstCall.Arguments[0]);
            var isCheck = Binary(
                SyntaxKind.IsExpression, subject, MapTestAssertTypeOperand(negIsinstCall.Arguments[1]));
            return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert, IdentifierName("False")))
                .AddArgumentListArguments(Argument(isCheck)));
        }

        // assert s.startswith(p) → Xunit.Assert.StartsWith(p, s)
        // assert s.endswith(p)   → Xunit.Assert.EndsWith(p, s)
        // Type-gated: only when the receiver is typed `str` and there is exactly one
        // positional argument (no start/end slice args, no keyword args). User-defined
        // types with a startswith/endswith method fall through to the Assert.True fallback.
        if (testCallee is MemberAccess { Member: "startswith" or "endswith" } affixReceiver
            && test is FunctionCall affixCall
            && affixCall.Arguments.Length == 1
            && affixCall.KeywordArguments.Length == 0)
        {
            var receiverType = _context.SemanticInfo?.GetEffectiveType(affixReceiver.Object);
            if (receiverType == SemanticType.Str)
            {
                var affixMethod = affixReceiver.Member == "startswith" ? "StartsWith" : "EndsWith";
                return ExpressionStatement(InvocationExpression(
                    MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert, IdentifierName(affixMethod)))
                    .AddArgumentListArguments(
                        Argument(GenerateExpression(affixCall.Arguments[0])),
                        Argument(GenerateExpression(affixReceiver.Object))));
            }
        }

        // assert not expr → Xunit.Assert.False(expr)
        if (test is UnaryOp { Operator: UnaryOperator.Not } notOp)
        {
            var innerExpr = WrapTruthinessIfNeeded(GenerateExpression(notOp.Operand), notOp.Operand);
            var falseArgs = new List<ArgumentSyntax> { Argument(innerExpr) };
            if (assert.Message != null)
            {
                falseArgs.Add(Argument(msgExpr!));
            }
            return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert, IdentifierName("False")))
                .WithArgumentList(ArgumentList(SeparatedList(falseArgs))));
        }

        // assert a > b, a < b, a >= b, a <= b → Xunit.Assert.True(expr, message?)
        if (test is BinaryOp
            {
                Operator: BinaryOperator.GreaterThan or BinaryOperator.LessThan
                    or BinaryOperator.GreaterThanOrEqual or BinaryOperator.LessThanOrEqual
            } cmpOp)
        {
            var cmpExpr = GenerateExpression(cmpOp);
            var cmpArgs = new List<ArgumentSyntax> { Argument(cmpExpr) };
            if (assert.Message != null)
            {
                cmpArgs.Add(Argument(msgExpr!));
            }
            return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert, IdentifierName("True")))
                .WithArgumentList(ArgumentList(SeparatedList(cmpArgs))));
        }

        // Fallback: assert expr → Xunit.Assert.True(expr, message?)
        var truthyExpr = WrapTruthinessIfNeeded(GenerateExpression(test), test);
        var trueArgs = new List<ArgumentSyntax> { Argument(truthyExpr) };
        if (assert.Message != null)
        {
            trueArgs.Add(Argument(msgExpr!));
        }
        return ExpressionStatement(InvocationExpression(
            MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, xunitAssert, IdentifierName("True")))
            .WithArgumentList(ArgumentList(SeparatedList(trueArgs))));
    }

    private StatementSyntax GenerateRaise(RaiseStatement raise)
    {
        if (raise.Exception != null)
        {
            var exception = GenerateExpression(raise.Exception);
            return ThrowStatement(exception);
        }

        // Re-throw the current exception
        return ThrowStatement();
    }

    private StatementSyntax GenerateIf(IfStatement ifStmt)
    {
        var condition = WrapTruthinessIfNeeded(GenerateExpression(ifStmt.Test), ifStmt.Test);
        var thenBlock = GenerateSuiteBlock(ifStmt.ThenBody);

        ElseClauseSyntax? elseClause = null;

        if (ifStmt.ElifClauses.Length > 0 || ifStmt.ElseBody.Length > 0)
        {
            StatementSyntax? currentElse = null;

            if (ifStmt.ElseBody.Length > 0)
            {
                currentElse = GenerateSuiteBlock(ifStmt.ElseBody);
            }

            for (int i = ifStmt.ElifClauses.Length - 1; i >= 0; i--)
            {
                var elif = ifStmt.ElifClauses[i];
                ExpressionSyntax elifCondition = null!;
                var elifEvals = WithEvaluationSink(() =>
                {
                    elifCondition = WrapTruthinessIfNeeded(
                        GenerateExpression(elif.Test), elif.Test);
                });
                var elifBody = GenerateSuiteBlock(elif.Body);

                var elifElseClause = currentElse != null ? ElseClause(currentElse) : null;

                if (elifEvals.Count == 0)
                {
                    currentElse = IfStatement(elifCondition!, elifBody, elifElseClause);
                }
                else
                {
                    // Manufactured sink: else { evals; if (test) ... }
                    var wrapper = new List<StatementSyntax>();
                    wrapper.AddRange(elifEvals);
                    wrapper.Add(IfStatement(elifCondition!, elifBody, elifElseClause));
                    currentElse = Block(wrapper);
                }
            }

            if (currentElse != null)
            {
                elseClause = ElseClause(currentElse);
            }
        }

        return IfStatement(condition, thenBlock, elseClause);
    }

    private StatementSyntax GenerateWhile(WhileStatement whileStmt)
    {
        ExpressionSyntax condition = null!;
        var testEvals = WithEvaluationSink(() =>
        {
            condition = WrapTruthinessIfNeeded(GenerateExpression(whileStmt.Test), whileStmt.Test);
        });

        var hasHoists = testEvals.Count > 0;

        if (!hasHoists)
        {
            if (whileStmt.ElseBody.IsEmpty)
            {
                return WhileStatement(condition!, GenerateSuiteBlock(whileStmt.Body));
            }

            return GenerateWhileWithElse(condition!, whileStmt);
        }

        // Manufactured sink: while (true) { evals; if (!(test)) break; body }
        // Hoists run on every iteration but only ONCE per iteration, inside the loop. A
        // declaring walrus's pre-declaration is NOT here: it is scope-lifetime and routes to the
        // enclosing scope sink, so a read in the `while … else` still sees it (#1724, g23).
        var loopBodyStatements = new List<StatementSyntax>();
        loopBodyStatements.AddRange(testEvals);
        loopBodyStatements.Add(IfStatement(
            PrefixUnaryExpression(SyntaxKind.LogicalNotExpression,
                ParenthesizedExpression(condition!)),
            BreakStatement()));

        if (whileStmt.ElseBody.IsEmpty)
        {
            var bodyBlock = GenerateSuiteBlock(whileStmt.Body);
            loopBodyStatements.AddRange(bodyBlock is BlockSyntax block
                ? block.Statements
                : new[] { bodyBlock });
            return WhileStatement(
                LiteralExpression(SyntaxKind.TrueLiteralExpression),
                Block(loopBodyStatements));
        }

        // while-else with hoists: use flag pattern inside the while(true) loop
        var flagName = GenerateTempVarName("loopCompleted");
        var outerStatements = new List<StatementSyntax>();

        outerStatements.Add(LocalDeclarationStatement(
            VariableDeclaration(PredefinedType(Token(SyntaxKind.BoolKeyword)))
                .WithVariables(SingletonSeparatedList(
                    VariableDeclarator(EscapedIdentifier(flagName))
                        .WithInitializer(EqualsValueClause(
                            LiteralExpression(SyntaxKind.TrueLiteralExpression)))))));

        // A break inside the body clears flagName via _loopElseFlags[whileStmt] (#1816), at any depth.
        _loopElseFlags[whileStmt] = flagName;
        StatementSyntax transformedBodyBlock;
        try
        {
            transformedBodyBlock = GenerateSuiteBlock(whileStmt.Body);
        }
        finally
        {
            _loopElseFlags.Remove(whileStmt);
        }

        loopBodyStatements.AddRange(transformedBodyBlock is BlockSyntax tBlock
            ? tBlock.Statements
            : new[] { transformedBodyBlock });

        outerStatements.Add(WhileStatement(
            LiteralExpression(SyntaxKind.TrueLiteralExpression),
            Block(loopBodyStatements)));

        var elseBodyBlock = GenerateSuiteBlock(whileStmt.ElseBody);
        outerStatements.Add(IfStatement(IdentifierName(flagName), elseBodyBlock));

        return Block(outerStatements);
    }

    private StatementSyntax GenerateWhileWithElse(ExpressionSyntax condition, WhileStatement whileStmt)
    {
        var flagName = GenerateTempVarName("loopCompleted");
        var statements = new List<StatementSyntax>();

        statements.Add(LocalDeclarationStatement(
            VariableDeclaration(PredefinedType(Token(SyntaxKind.BoolKeyword)))
                .WithVariables(SingletonSeparatedList(
                    VariableDeclarator(EscapedIdentifier(flagName))
                        .WithInitializer(EqualsValueClause(
                            LiteralExpression(SyntaxKind.TrueLiteralExpression)))))));

        // A break inside the body clears flagName via _loopElseFlags[whileStmt] (#1816), at any depth.
        _loopElseFlags[whileStmt] = flagName;
        StatementSyntax bodyBlock;
        try
        {
            bodyBlock = GenerateSuiteBlock(whileStmt.Body);
        }
        finally
        {
            _loopElseFlags.Remove(whileStmt);
        }

        statements.Add(WhileStatement(condition, bodyBlock));

        var elseBodyBlock = GenerateSuiteBlock(whileStmt.ElseBody);
        statements.Add(IfStatement(IdentifierName(flagName), elseBodyBlock));

        return Block(statements);
    }

    private StatementSyntax GenerateFor(ForStatement forStmt)
    {
        // For-in loop: for item in items: → foreach (var item in items)
        var iteratorType = GetExpressionSemanticType(forStmt.Iterator);
        var iterator = GenerateExpression(forStmt.Iterator);

        // Apply the iterable projection (tuple→array, dict→keys, str→list) BEFORE the
        // IterationLowering switch — the two facts are orthogonal (#1783).
        iterator = ApplyIterableProjection(forStmt.Iterator, iterator);

        var iterLowering = _context.SemanticInfo?.GetIterationLowering(forStmt.Iterator);
        if (iterLowering?.Kind == IterationLoweringKind.StringChars)
        {
            iterator = InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                    MakeGlobalQualifiedName("Sharpy", "StringHelpers"),
                    IdentifierName("Iterate")))
                .AddArgumentListArguments(Argument(iterator));
        }
        else if (iterLowering?.Kind is IterationLoweringKind.EnumValues or IterationLoweringKind.StringEnumValues)
        {
            // Enum iteration routes by the recorded kind alone (#1623); the recorded expression
            // type only spells the enum's name.
            iterator = GenerateEnumValuesIterator(
                iteratorType ?? throw new InvalidOperationException(
                    "No expression type recorded for an enum iteration source — the TypeChecker "
                    + "records the enum type alongside the IterationLowering (#1623)"),
                iterLowering.Kind);
        }

        // If there's no else clause, generate simple foreach loop
        if (forStmt.ElseBody.IsEmpty)
        {
            return GenerateForEachCore(forStmt.Target, iterator, forStmt.Body, iteratorType, forStmt.IsAsync);
        }

        // Loop with else clause: use boolean flag pattern
        var flagName = GenerateTempVarName("loopCompleted");
        var statements = new List<StatementSyntax>();

        // bool _loopCompleted = true;
        statements.Add(LocalDeclarationStatement(
            VariableDeclaration(PredefinedType(Token(SyntaxKind.BoolKeyword)))
                .WithVariables(SingletonSeparatedList(
                    VariableDeclarator(EscapedIdentifier(flagName))
                        .WithInitializer(EqualsValueClause(LiteralExpression(SyntaxKind.TrueLiteralExpression)))))));

        // foreach (...) { body } — a break inside clears flagName via _loopElseFlags[forStmt] (#1816),
        // at any depth (try/with/match), replacing the old if-only AST rewrite.
        _loopElseFlags[forStmt] = flagName;
        StatementSyntax forEachStmt;
        try
        {
            forEachStmt = GenerateForEachCore(forStmt.Target, iterator, forStmt.Body, iteratorType, forStmt.IsAsync);
        }
        finally
        {
            _loopElseFlags.Remove(forStmt);
        }
        statements.Add(forEachStmt);

        // if (_loopCompleted) { elseBody }
        var elseBodyBlock = GenerateSuiteBlock(forStmt.ElseBody);
        statements.Add(IfStatement(IdentifierName(flagName), elseBodyBlock));

        return Block(statements);
    }

    /// <summary>
    /// Generates a foreach statement from AST body statements.
    /// This overload registers loop variables before generating the body so that
    /// assignments to the loop variable inside are treated as updates.
    ///
    /// In C#, foreach iteration variables are read-only. To allow Python-like
    /// modification of the loop variable, we always use a pattern like:
    ///   foreach (var __loopVar in items) { var i = __loopVar; ... }
    /// This allows the user to modify 'i' inside the loop body.
    /// </summary>
    private StatementSyntax GenerateForEachCore(Expression target, ExpressionSyntax iterator, IReadOnlyList<Statement> bodyStatements, SemanticType? iteratorType = null, bool isAsync = false)
    {
        // Since #1560 all local names are pre-computed — no scope save/restore needed.
        return GenerateForEachCoreInner(target, iterator, bodyStatements, iteratorType, isAsync);
    }

    private StatementSyntax GenerateForEachCoreInner(Expression target, ExpressionSyntax iterator, IReadOnlyList<Statement> bodyStatements, SemanticType? iteratorType = null, bool isAsync = false)
    {
        if (target is Identifier varName)
        {
            var loopVarSymbol = _context.SemanticInfo?.GetIdentifierSymbol(varName);
            var loopVar = loopVarSymbol != null
                ? GetCSharpNameForSymbol(loopVarSymbol)
                : LocalBaseName(varName.Name, varName.IsNameBacktickEscaped);
            var tempLoopVar = GenerateTempVarName("loopVar");

            // Use TargetBinding to decide whether this is a new declaration or a rebinding
            var binding = _context.SemanticInfo?.GetTargetBinding(varName);
            bool varExistsInOuterScope = binding?.Kind == TargetBindingKind.Rebinds;

            // Generate the body - assignments to loopVar will be updates, not declarations
            var body = GenerateSuiteBlock(bodyStatements);

            ExpressionSyntax loopVarValue = IdentifierName(tempLoopVar);

            // Create the assignment or declaration at the start of the body
            StatementSyntax loopVarInit;
            if (varExistsInOuterScope)
            {
                // Variable exists in outer scope - just assign to it
                // A Guarded value's store is N__set (plan-775c50 D4).
                loopVarInit = ExpressionStatement(PlainStore(varName, IdentifierName(loopVar), loopVarValue));
            }
            else
            {
                // Variable is new - declare and initialize it inside the loop body
                // This makes it a new variable scoped to the loop body, not the foreach iteration variable
                loopVarInit = LocalDeclarationStatement(
                    VariableDeclaration(IdentifierName("var"))
                        .WithVariables(SingletonSeparatedList(
                            VariableDeclarator(EscapedIdentifier(loopVar))
                                .WithInitializer(EqualsValueClause(loopVarValue)))));
            }

            var newBodyStatements = new List<StatementSyntax> { loopVarInit };
            newBodyStatements.AddRange(body.Statements);
            var newBody = Block(newBodyStatements);

            var foreachStmt = ForEachStatement(
                IdentifierName("var"),
                Identifier(tempLoopVar),
                iterator,
                newBody);
            return isAsync
                ? foreachStmt.WithAwaitKeyword(Token(SyntaxKind.AwaitKeyword))
                : foreachStmt;
        }

        // Handle tuple unpacking in for loops: for x, y in items
        if (target is TupleLiteral starTuple && starTuple.Elements.Any(e => e is StarExpression))
        {
            // Starred targets: for a, *rest in items
            var tempLoopVar = GenerateTempVarName("loopVar");
            var unpackStatements = new List<StatementSyntax>();
            var valueType = GetExpressionSemanticType(target);
            GenerateUnpackingStores(starTuple.Elements, tempLoopVar, valueType, unpackStatements);

            var loopBody = GenerateSuiteBlock(bodyStatements);
            var combinedStatements = new List<StatementSyntax>(unpackStatements);
            combinedStatements.AddRange(loopBody.Statements);

            var starForeachStmt = ForEachStatement(
                IdentifierName("var"),
                Identifier(tempLoopVar),
                iterator,
                Block(combinedStatements));
            return isAsync
                ? starForeachStmt.WithAwaitKeyword(Token(SyntaxKind.AwaitKeyword))
                : starForeachStmt;
        }

        if (target is TupleLiteral tuple)
        {
            // Only when C# has a deconstruction spelling for this target: all-identifier and
            // arity >= 2. A sole-element group `for (a,) in xs` has none, and lowers below
            // through the one unpacking rule over a temp loop variable.
            bool allIdentifiers = CanDeconstructInPlace(tuple.Elements);

            if (allIdentifiers)
            {
                var identifiers = tuple.Elements.Cast<Identifier>().ToList();

                // Generate the body
                var body = GenerateSuiteBlock(bodyStatements);

                // Generate: foreach (var (x, y) in items)
                var variables = identifiers
                    .Select(id =>
                    {
                        var sym = _context.SemanticInfo?.GetIdentifierSymbol(id);
                        var name = sym != null
                            ? GetCSharpNameForSymbol(sym)
                            : LocalBaseName(id.Name, id.IsNameBacktickEscaped);
                        return SingleVariableDesignation(EscapedIdentifier(name));
                    })
                    .ToList();

                var tuplePattern = ParenthesizedVariableDesignation(
                    SeparatedList<VariableDesignationSyntax>(variables));

                var declExpr = DeclarationExpression(
                    IdentifierName("var"),
                    tuplePattern);

                var foreachVarStmt = ForEachVariableStatement(
                    declExpr,
                    iterator,
                    body);
                return isAsync
                    ? foreachVarStmt.WithAwaitKeyword(Token(SyntaxKind.AwaitKeyword))
                    : foreachVarStmt;
            }

            // Complex tuple unpacking in for loop: for (a, b), c in items:
            // Generate: foreach (var __loopVar in items) { var __t0 = __loopVar.Item1; ... body }
            var tempLoopVar = GenerateTempVarName("loopVar");
            var unpackStatements = new List<StatementSyntax>();
            // Generate unpacking first — this declares variables (x, y, name)
            GenerateUnpackingStores(tuple.Elements, tempLoopVar, GetExpressionSemanticType(target), unpackStatements);

            // Now generate the body — variables are already declared so references resolve correctly
            var loopBody = GenerateSuiteBlock(bodyStatements);

            // Prepend unpacking to body
            var combinedStatements = new List<StatementSyntax>(unpackStatements);
            combinedStatements.AddRange(loopBody.Statements);

            var complexForeachStmt = ForEachStatement(
                IdentifierName("var"),
                Identifier(tempLoopVar),
                iterator,
                Block(combinedStatements));
            return isAsync
                ? complexForeachStmt.WithAwaitKeyword(Token(SyntaxKind.AwaitKeyword))
                : complexForeachStmt;
        }

        // MemberAccess, IndexAccess, or other target: temp + store + body
        {
            var tempLoopVar = GenerateTempVarName("loopVar");
            var body = GenerateSuiteBlock(bodyStatements);
            var storeStmt = GenerateStore(target, IdentifierName(tempLoopVar));
            var newBodyStatements = new List<StatementSyntax> { storeStmt };
            newBodyStatements.AddRange(body.Statements);

            var foreachStmt = ForEachStatement(
                IdentifierName("var"),
                Identifier(tempLoopVar),
                iterator,
                Block(newBodyStatements));
            return isAsync
                ? foreachStmt.WithAwaitKeyword(Token(SyntaxKind.AwaitKeyword))
                : foreachStmt;
        }
    }

    /// <summary>
    /// Reads a with-item's lowering IR (E2 #1056). Returns <c>null</c> when no
    /// <see cref="IrWithItem"/> was recorded (an error case).
    /// </summary>
    // WithItem justified (#1710): a MAP reader keyed BY the item — the IR lookup for the
    // lowering facts. The `as` target is read by the per-shape generators below.
    private IrWithItem? GetIrWithItem(WithItem item)
    {
        return _context.Ir.WithItems.TryGetValue(item, out var withItem) ? withItem : null;
    }

    // WithItem justified (#1710): a DISPATCHER. It generates each item's context expression
    // under that item's own evaluation sink and hands the item to the per-shape generator —
    // GenerateWithDisposable / GenerateWithDunderProtocol / TryGenerateAssertRaises — each of
    // which binds the `as` target itself.
    private StatementSyntax GenerateWith(WithStatement withStmt)
    {
        //   with assert_raises(ExceptionType): body
        // is a marker with no runtime implementation — codegen rewrites it into a flag, a try/catch
        // and a `Sharpy.AssertionError` (#1413). Every form of it is intercepted in
        // GenerateBodyStatements, which can emit the several FLAT statements that lowering needs;
        // GenerateWith returns a single StatementSyntax, and a block to hold them would hide an
        // `as` capture from the statements that follow the `with`. So there is deliberately no
        // assert_raises arm here.

        // Generate the body block
        var bodyStatements = GenerateSuite(withStmt.Body).ToList();

        // Python evaluates `with a() as x, b(x) as y:` strictly left to right: item 0's context
        // expression, item 0's __enter__, THEN item 1's context expression. The using/try nest is
        // built inside-out, so item k's context expression must be generated under its own
        // evaluation sink and its hoists replanted at item k's nesting level — otherwise every
        // item's hoists flush flat above the whole statement and item k's side effects run before
        // item 0's __enter__ (plan-0667c5 Design Decision 6).
        var itemCount = withStmt.Items.Length;
        var itemExprs = new ExpressionSyntax[itemCount];
        var itemEvals = new List<StatementSyntax>[itemCount];
        for (int i = 0; i < itemCount; i++)
        {
            int captured = i;
            itemEvals[i] = WithEvaluationSink(
                () => itemExprs[captured] = GenerateExpression(withStmt.Items[captured].ContextExpression));
        }

        // Build using/try-finally statements from inside out (last item wraps the body,
        // first item wraps everything)
        StatementSyntax innermost = Block(bodyStatements);

        for (int i = withStmt.Items.Length - 1; i >= 0; i--)
        {
            var item = withStmt.Items[i];
            var irItem = GetIrWithItem(item);
            var cmKind = irItem?.Kind;

            if (cmKind is ContextManagerKind.DunderProtocol or ContextManagerKind.AsyncDunderProtocol)
            {
                innermost = GenerateWithDunderProtocol(item, innermost, irItem!, itemExprs[i]);
            }
            else
            {
                innermost = GenerateWithDisposable(item, innermost, withStmt.IsAsync, itemExprs[i]);
            }

            if (itemEvals[i].Count > 0)
            {
                var wrapped = new List<StatementSyntax>(itemEvals[i].Count + 1);
                wrapped.AddRange(itemEvals[i]);
                wrapped.Add(innermost);
                innermost = Block(wrapped);
            }
        }

        return innermost;
    }

    /// <summary>
    /// If the expression is a call to unittest.approx (bare <c>approx(...)</c> or qualified
    /// <c>m.approx(...)</c>), returns the call; otherwise null. Used by the approx equality
    /// assert rewrite.
    /// </summary>
    private static FunctionCall? AsApproxCall(Expression expr)
    {
        if (expr is FunctionCall call
            && call.Function is Identifier { Name: "approx" } or MemberAccess { Member: "approx" })
        {
            return call;
        }
        return null;
    }

    /// <summary>
    /// The materialized operands of an <c>assert x == approx(y[, places | abs])</c> comparison:
    /// the approx expected value, the actual value, and the tolerance. <see cref="IsPlaces"/>
    /// distinguishes an integer <c>places</c> precision from a floating-point <c>abs</c> tolerance.
    /// </summary>
    private readonly record struct ApproxParts(
        ExpressionSyntax Expected, ExpressionSyntax Actual, ExpressionSyntax Tolerance, bool IsPlaces);

    /// <summary>
    /// Recognizes <c>x == approx(y[, places=n | abs=d])</c> and materializes its operands. The
    /// approx(...) call's first argument is the expected value; the other operand of <c>==</c> is
    /// the actual value. abs (keyword or 3rd positional) wins over places (keyword or 2nd
    /// positional); the default is <c>places=7</c>. Returns null for any other test expression.
    /// Shared by the @test (xUnit) and non-@test (AssertionError) assert lowerings (#1074).
    /// </summary>
    private ApproxParts? TryGetApproxParts(Expression test)
    {
        if (test is not BinaryOp { Operator: BinaryOperator.Equal } approxEq
            || (AsApproxCall(approxEq.Left) ?? AsApproxCall(approxEq.Right)) is not FunctionCall approxCall
            || approxCall.Arguments.Length < 1)
        {
            return null;
        }

        var approxIsLeft = AsApproxCall(approxEq.Left) != null;
        var actualExpr = approxIsLeft ? approxEq.Right : approxEq.Left;
        var expectedExpr = approxCall.Arguments[0];

        var absKw = approxCall.KeywordArguments.FirstOrDefault(k => k.Name == "abs");
        var placesKw = approxCall.KeywordArguments.FirstOrDefault(k => k.Name == "places");

        Expression? toleranceExpr;
        bool isPlaces;
        if (absKw != null)
        { toleranceExpr = absKw.Value; isPlaces = false; }
        else if (approxCall.Arguments.Length >= 3)
        { toleranceExpr = approxCall.Arguments[2]; isPlaces = false; }
        else if (placesKw != null)
        { toleranceExpr = placesKw.Value; isPlaces = true; }
        else if (approxCall.Arguments.Length >= 2)
        { toleranceExpr = approxCall.Arguments[1]; isPlaces = true; }
        else
        { toleranceExpr = null; isPlaces = true; }

        // The expected value, the actual value and the tolerance are sibling operands of one
        // comparison. Order them left-to-right by which side approx sits on: approx(expected[, tol])
        // evaluates its own arguments together, and the other `==` operand is the actual value — so an
        // effectful operand is captured before a hoist producer in a later one (#1853).
        var ordered = approxIsLeft
            ? GenerateOptionalExpressionsInOrder(expectedExpr, toleranceExpr, actualExpr)
            : GenerateOptionalExpressionsInOrder(actualExpr, expectedExpr, toleranceExpr);

        ExpressionSyntax expected, actual;
        ExpressionSyntax? toleranceArg;
        if (approxIsLeft)
        { expected = ordered[0]!; toleranceArg = ordered[1]; actual = ordered[2]!; }
        else
        { actual = ordered[0]!; expected = ordered[1]!; toleranceArg = ordered[2]; }

        toleranceArg ??= LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(7));

        return new ApproxParts(expected, actual, toleranceArg, isPlaces);
    }

    /// <summary>
    /// Builds the boolean success condition for an approx assertion outside a @test function,
    /// matching Python's <c>assertAlmostEqual</c>/<c>approx</c> tolerance semantics:
    /// <c>abs</c> → <c>Math.Abs(actual - expected) &lt;= tolerance</c>; <c>places</c> →
    /// <c>Math.Round(Math.Abs(actual - expected), places) == 0</c>. The caller negates this to
    /// decide whether to throw <c>AssertionError</c>.
    /// </summary>
    private ExpressionSyntax BuildApproxSuccessCondition(ApproxParts parts)
    {
        var doubleType = PredefinedType(Token(SyntaxKind.DoubleKeyword));
        var diff = InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                    MakeGlobalQualifiedName("System", "Math"), IdentifierName("Abs")))
            .AddArgumentListArguments(Argument(
                BinaryExpression(SyntaxKind.SubtractExpression,
                    CastExpression(doubleType, ParenthesizedExpression(parts.Actual)),
                    CastExpression(doubleType, ParenthesizedExpression(parts.Expected)))));

        if (parts.IsPlaces)
        {
            var rounded = InvocationExpression(
                    MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                        MakeGlobalQualifiedName("System", "Math"), IdentifierName("Round")))
                .AddArgumentListArguments(
                    Argument(diff),
                    Argument(CastExpression(PredefinedType(Token(SyntaxKind.IntKeyword)), ParenthesizedExpression(parts.Tolerance))));
            return BinaryExpression(SyntaxKind.EqualsExpression, rounded,
                LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(0.0)));
        }

        return BinaryExpression(SyntaxKind.LessThanOrEqualExpression, diff,
            CastExpression(doubleType, ParenthesizedExpression(parts.Tolerance)));
    }

    /// <summary>
    /// Returns true if the given call targets unittest.assert_raises (bare or qualified).
    /// </summary>
    private static bool IsAssertRaisesCall(FunctionCall call)
        => AssertRaisesForm.IsCall(call);

    /// <summary>
    /// If the statement is <c>with assert_raises(E[, match=...]) [as exc]:</c>, emits the flat
    /// statements it lowers to and returns true. Both forms come here: the lowering is several
    /// statements either way, and emitting them flat is what keeps an `as` capture visible to the
    /// statements after the <c>with</c>.
    /// </summary>
    private bool TryGenerateAssertRaises(WithStatement withStmt, out List<StatementSyntax> statements)
    {
        statements = null!;
        if (withStmt.Items.Length != 1)
            return false;
        if (withStmt.Items[0].ContextExpression is not FunctionCall call || !IsAssertRaisesCall(call))
            return false;
        if (call.Arguments.Length == 0)
            return false;

        var captureItem = withStmt.Items[0];
        string? resolvedCaptureName = null;
        if (captureItem.Target is Identifier capId)
        {
            var capSymbol = _context.SemanticInfo?.GetWithItemSymbol(captureItem);
            resolvedCaptureName = capSymbol != null
                ? GetCSharpNameForSymbol(capSymbol, isNewDeclaration: true)
                : GetMangledVariableName(capId.Name, isNewDeclaration: true, isBacktickEscaped: capId.IsNameBacktickEscaped);
        }
        statements = GenerateAssertThrowsStatements(
            call.Arguments[0],
            withStmt.Body,
            resolvedCaptureName,
            GetAssertRaisesMatchArgument(call));
        return true;
    }

    /// <summary>
    /// Returns the match pattern expression for an assert_raises call, or null if none.
    /// Accepts either a <c>match=</c> keyword argument or a second positional argument
    /// (mirroring pytest's <c>raises(E, match=...)</c> / <c>raises(E, "pattern")</c>).
    /// </summary>
    private static Expression? GetAssertRaisesMatchArgument(FunctionCall call)
    {
        foreach (var kw in call.KeywordArguments)
        {
            if (kw.Name == "match")
                return kw.Value;
        }
        if (call.Arguments.Length >= 2)
            return call.Arguments[1];
        return null;
    }

    /// <summary>
    /// Generates the statement(s) for an assert_raises block, supporting an optional
    /// regex <paramref name="matchExpr"/> (re.search semantics, like pytest's
    /// <c>raises(E, match=...)</c>). Returns a flat list (never a wrapping block) so that an
    /// <c>as</c> capture remains visible to statements following the <c>with</c>:
    /// <code>
    /// bool raised_1 = false;
    /// try { body } catch (E caught_1) { raised_1 = true; exc = caught_1; }
    /// if (!raised_1) throw new Sharpy.AssertionError("Expected E to be raised, ...");
    /// if (!Regex.IsMatch(exc.Message, matchExpr)) throw new Sharpy.AssertionError(...);
    /// </code>
    /// When there is no capture but a match is present, a temporary local is introduced. Nothing
    /// here names a test framework, which is what lets the form appear outside a @test (#1413).
    /// </summary>
    /// <summary>
    /// The catch-clause / Throws-generic exception TYPE for a bare exception identifier. A SAME-FILE
    /// exception type (SingleError) is qualified through the module shape (global::&lt;ModuleClass&gt;.
    /// SingleError) so `catch (SingleError)` resolves from the sibling test-class context once the
    /// `using static` self-import is deleted (#1683) — the catch-clause twin of the annotation and
    /// construction sites. A builtin/runtime exception (ValueError) is not in OwnTypeNames, so it
    /// keeps its existing mangled spelling (reachable via `using global::Sharpy`).
    /// </summary>
    private TypeSyntax QualifyExceptionTypeName(Identifier typeId)
    {
        var csharpName = NameCasing.ResolveType(typeId.Name, typeId.IsNameBacktickEscaped);
        var ts = _context.LookupSymbol(typeId.Name) as Semantic.TypeSymbol;
        if (ts != null && _typeMapper.QualifySameFileTypeName(ts, csharpName) is { } qualified)
        {
            return ParseQualifiedTypeName(qualified);
        }
        // Spelled by the symbol the name resolves to, not by the written name: `IOError` resolves
        // to the `OSError` symbol (python 3's `IOError is OSError`) and no C# type is named
        // IOError (#2124).
        return IdentifierName(NameMangler.Transform(ts?.Name ?? typeId.Name, NameContext.Type));
    }

    private List<StatementSyntax> GenerateAssertThrowsStatements(
        Expression exceptionTypeExpr,
        IReadOnlyList<Statement> body,
        string? captureName,
        Expression? matchExpr)
    {
        TypeSyntax exceptionType = exceptionTypeExpr switch
        {
            Identifier typeId => QualifyExceptionTypeName(typeId),
            // Module-qualified exception type (e.g. zoneinfo.ZoneInfoNotFoundError):
            // resolve the module-exported TypeSymbol to its fully-qualified C# name so we emit
            // Throws<global::...Error> instead of MapTypeFromExpression's object fallback.
            MemberAccess exceptionMemberAccess when TryResolveModuleExportedType(exceptionMemberAccess) is { } moduleExceptionType =>
                BuildTypeNameFromFqn(GetFullyQualifiedTypeName(moduleExceptionType.Symbol, moduleExceptionType.OriginalName)),
            _ => _typeMapper.MapTypeFromExpression(exceptionTypeExpr)
        };

        // The user's own spelling of the exception, for the failure message. `exceptionType` is the
        // MANGLED C# name (and may be fully qualified), which is not what the user wrote.
        var exceptionDisplayName = exceptionTypeExpr switch
        {
            Identifier typeId => typeId.Name,
            MemberAccess memberAccess => memberAccess.Member,
            _ => exceptionType.ToString()
        };

        var bodyStatements = GenerateSuite(body).ToList();
        var result = new List<StatementSyntax>();

        // A local is needed when the caller captures the exception (`as exc`) or when a match
        // assertion must reference the raised exception's Message. It is declared ABOVE the try —
        // not inside it — so an `as` capture stays visible to statements FOLLOWING the with, which
        // is the scope the TypeChecker's capture arm defines it in.
        string? localName = null;
        if (captureName != null)
        {
            localName = captureName;
        }
        else if (matchExpr != null)
        {
            localName = GenerateTempVarName("ex");
        }

        if (localName != null)
        {
            result.Add(LocalDeclarationStatement(
                VariableDeclaration(exceptionType)
                    .WithVariables(SingletonSeparatedList(
                        VariableDeclarator(EscapedIdentifier(localName))
                            .WithInitializer(EqualsValueClause(
                                PostfixUnaryExpression(
                                    SyntaxKind.SuppressNullableWarningExpression,
                                    LiteralExpression(SyntaxKind.NullLiteralExpression))))))));
        }

        // A FLAG, not a bare `try { body; throw ... } catch (E) { }`. The naive shape self-swallows:
        // when E is AssertionError — or any base of it, such as Exception — the synthetic
        // AssertionError thrown at the end of the try is caught by the same catch, and a body that
        // raised nothing passes silently. The flag is read after the try, where no catch can reach it.
        var raisedFlag = GenerateTempVarName("raised");
        result.Add(LocalDeclarationStatement(
            VariableDeclaration(PredefinedType(Token(SyntaxKind.BoolKeyword)))
                .WithVariables(SingletonSeparatedList(
                    VariableDeclarator(Identifier(raisedFlag))
                        .WithInitializer(EqualsValueClause(
                            LiteralExpression(SyntaxKind.FalseLiteralExpression)))))));

        var catchBody = new List<StatementSyntax>
        {
            ExpressionStatement(AssignmentExpression(
                SyntaxKind.SimpleAssignmentExpression,
                IdentifierName(raisedFlag),
                LiteralExpression(SyntaxKind.TrueLiteralExpression)))
        };

        // The caught exception is named only when something reads it — an `as` capture, or the
        // temporary a match= introduces. Naming it unconditionally would leave an unused identifier
        // in every plain `with assert_raises(E):`.
        var catchDeclaration = CatchDeclaration(exceptionType);
        if (localName != null)
        {
            var caughtName = GenerateTempVarName("caught");
            catchDeclaration = catchDeclaration.WithIdentifier(Identifier(caughtName));
            catchBody.Add(ExpressionStatement(AssignmentExpression(
                SyntaxKind.SimpleAssignmentExpression,
                EscapedIdentifierName(localName),
                IdentifierName(caughtName))));
        }

        result.Add(TryStatement(
            Block(bodyStatements),
            SingletonList(CatchClause()
                .WithDeclaration(catchDeclaration)
                .WithBlock(Block(catchBody))),
            @finally: null));

        // An exception of the WRONG type is deliberately not caught — it propagates with its own
        // message and stack, which says more than a wrapper would.
        result.Add(IfStatement(
            PrefixUnaryExpression(SyntaxKind.LogicalNotExpression, IdentifierName(raisedFlag)),
            ThrowStatement(
                ObjectCreationExpression(MakeGlobalQualifiedName("Sharpy", "AssertionError"))
                    .WithArgumentList(ArgumentList(SingletonSeparatedList(
                        Argument(LiteralExpression(
                            SyntaxKind.StringLiteralExpression,
                            Literal($"Expected {exceptionDisplayName} to be raised, but no exception was raised")))))))));

        if (matchExpr != null)
        {
            // re.search semantics — the pattern matches anywhere in .Message, unanchored, which is
            // what pytest's raises(match=...) does and what Xunit.Assert.Matches did here before.
            // NOTE the argument order flips: Assert.Matches(pattern, actual) vs
            // Regex.IsMatch(input, pattern).
            var messageAccess = MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                EscapedIdentifierName(localName!),
                IdentifierName("Message"));

            var isMatchCall = InvocationExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        MakeGlobalQualifiedName("System", "Text", "RegularExpressions", "Regex"),
                        IdentifierName("IsMatch")))
                .AddArgumentListArguments(
                    Argument(messageAccess),
                    Argument(GenerateExpression(matchExpr)));

            // "Expected the raised {E}'s message to match <pattern>, but it was: <message>"
            var failureMessage = BinaryExpression(
                SyntaxKind.AddExpression,
                BinaryExpression(
                    SyntaxKind.AddExpression,
                    BinaryExpression(
                        SyntaxKind.AddExpression,
                        LiteralExpression(
                            SyntaxKind.StringLiteralExpression,
                            Literal($"Expected the raised {exceptionDisplayName}'s message to match ")),
                        GenerateExpression(matchExpr)),
                    LiteralExpression(SyntaxKind.StringLiteralExpression, Literal(", but it was: "))),
                messageAccess);

            result.Add(IfStatement(
                PrefixUnaryExpression(SyntaxKind.LogicalNotExpression, ParenthesizedExpression(isMatchCall)),
                ThrowStatement(
                    ObjectCreationExpression(MakeGlobalQualifiedName("Sharpy", "AssertionError"))
                        .WithArgumentList(ArgumentList(SingletonSeparatedList(Argument(failureMessage)))))));
        }

        return result;
    }

    /// <summary>
    /// Generates a C# using statement for IDisposable/IAsyncDisposable context managers.
    /// </summary>
    /// <summary>
    /// Stores the context value into a non-identifier <c>as</c> target, keeping EVERY statement the
    /// store produces inside the <c>with</c>'s own scope.
    ///
    /// <para><see cref="GenerateStore"/>'s tuple arm emits a temp plus one declaration per element
    /// and hoists all but the last into the evaluation channel — a channel the ordinary
    /// statement dispatcher flushes as flat siblings of the ENCLOSING statement. For a comprehension
    /// or a for-loop that lands in the same block; for a <c>with</c> it lands outside the
    /// <c>using</c>/try, above the temp the store reads, so <c>with CM() as (a, b)</c> emitted
    /// <c>var __t2 = __withTarget_1;</c> before <c>__withTarget_1</c> existed (CS0103 behind
    /// SPY0908). Draining the channel here puts those statements where their temp is in scope
    /// (#1672 E2).</para>
    /// </summary>
    private List<StatementSyntax> GenerateWithTargetStore(Expression target, ExpressionSyntax value)
    {
        StatementSyntax? store = null;
        var evals = WithEvaluationSink(() => store = GenerateStore(target, value));

        var statements = new List<StatementSyntax>();
        statements.AddRange(evals);
        statements.Add(store!);
        return statements;
    }

    /// <param name="contextExpr">
    /// The already-generated context expression. <see cref="GenerateWith"/> generates it under an
    /// evaluation sink so the hoists land at this item's nesting level, not above the statement.
    /// </param>
    private StatementSyntax GenerateWithDisposable(
        WithItem item, StatementSyntax innermost, bool isAsync, ExpressionSyntax contextExpr)
    {

        if (item.Target is Identifier withId)
        {
            // with expr as name: -> using (var name = expr) { ... }
            // async with expr as name: -> await using (var name = expr) { ... }
            var withSymbol = _context.SemanticInfo?.GetWithItemSymbol(item);
            var varName = withSymbol != null
                ? GetCSharpNameForSymbol(withSymbol, isNewDeclaration: true)
                : GetMangledVariableName(withId.Name, isNewDeclaration: true, isBacktickEscaped: withId.IsNameBacktickEscaped);

            var declaration = VariableDeclaration(IdentifierName("var"))
                .WithVariables(SingletonSeparatedList(
                    VariableDeclarator(EscapedIdentifier(varName))
                        .WithInitializer(EqualsValueClause(contextExpr))));

            var usingStmt = UsingStatement(declaration, null, innermost is BlockSyntax block ? block : Block(innermost));
            return isAsync
                ? usingStmt.WithAwaitKeyword(Token(SyntaxKind.AwaitKeyword))
                : usingStmt;
        }
        else if (item.Target != null)
        {
            // with expr as obj.attr: -> using (var __w = expr) { obj.attr = __w; ... }
            var tempVar = GenerateTempVarName("withTarget");
            var declaration = VariableDeclaration(IdentifierName("var"))
                .WithVariables(SingletonSeparatedList(
                    VariableDeclarator(Identifier(tempVar))
                        .WithInitializer(EqualsValueClause(contextExpr))));
            var storeStmts = GenerateWithTargetStore(item.Target, IdentifierName(tempVar));
            var bodyBlock = innermost is BlockSyntax blk ? blk : Block(innermost);
            var newBody = Block(storeStmts.Concat(bodyBlock.Statements));
            var usingStmt = UsingStatement(declaration, null, newBody);
            return isAsync
                ? usingStmt.WithAwaitKeyword(Token(SyntaxKind.AwaitKeyword))
                : usingStmt;
        }
        else
        {
            // with expr: -> using (expr) { ... }
            // async with expr: -> await using (expr) { ... }
            var usingStmt = UsingStatement(null, contextExpr, innermost is BlockSyntax block ? block : Block(innermost));
            return isAsync
                ? usingStmt.WithAwaitKeyword(Token(SyntaxKind.AwaitKeyword))
                : usingStmt;
        }
    }

    /// <summary>
    /// Generates try/finally (or try/catch/finally) with explicit Enter()/Exit() calls for
    /// dunder-protocol context managers.
    ///
    /// 1-arg __exit__ (sync):
    ///   var __ctx_N = expr; var asVar = __ctx_N.Enter(); try { body } finally { __ctx_N.Exit(); }
    /// 1-arg __aexit__ (async):
    ///   var __ctx_N = expr; var asVar = await __ctx_N.AenterAsync(); try { body } finally { await __ctx_N.AexitAsync(); }
    /// 4-arg __exit__ (sync) — with exception suppression support:
    ///   var __ctx_N = expr;
    ///   var asVar = __ctx_N.Enter();
    ///   Exception? __exc_N = null;
    ///   try { body }
    ///   catch (Exception __e_N) {
    ///       __exc_N = __e_N;
    ///       var __suppress_N = __ctx_N.Exit(Optional&lt;T1&gt;.Some(__e_N.GetType()), Optional&lt;T2&gt;.Some(__e_N), Optional&lt;T3&gt;.None);
    ///       if (!__suppress_N) throw;
    ///   }
    ///   finally { if (__exc_N == null) __ctx_N.Exit(Optional&lt;T1&gt;.None, Optional&lt;T2&gt;.None, Optional&lt;T3&gt;.None); }
    /// 4-arg __aexit__ (async): analogous, with await on Enter/Exit calls.
    /// </summary>
    /// <param name="contextExpr">
    /// The already-generated context expression; see <see cref="GenerateWithDisposable"/>.
    /// </param>
    private StatementSyntax GenerateWithDunderProtocol(
        WithItem item, StatementSyntax innermost, IrWithItem irItem, ExpressionSyntax contextExpr)
    {
        bool isAsync = irItem.Kind == ContextManagerKind.AsyncDunderProtocol;
        var enterMethod = isAsync ? ProtocolConstants.AenterAsync : ProtocolConstants.Enter;
        var exitMethod = isAsync ? ProtocolConstants.AexitAsync : ProtocolConstants.Exit;

        bool isSuppressionCapable = irItem.ExitShape == ContextManagerExitShape.SuppressionCapable;
        var exitMethodSymbol = irItem.ExitMethod;

        var ctxVarName = GenerateTempVarName("ctx");
        var statements = new List<StatementSyntax>();

        // var __ctx_N = expr;
        statements.Add(LocalDeclarationStatement(
            VariableDeclaration(IdentifierName("var"))
                .WithVariables(SingletonSeparatedList(
                    VariableDeclarator(EscapedIdentifier(ctxVarName))
                        .WithInitializer(EqualsValueClause(contextExpr))))));

        // Build the Enter() / AenterAsync() call
        ExpressionSyntax enterCall = InvocationExpression(
            MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                IdentifierName(ctxVarName),
                IdentifierName(enterMethod)));
        if (isAsync)
            enterCall = AwaitExpression(enterCall);

        if (item.Target is Identifier dunId)
        {
            // var asVar = __ctx_N.Enter();  (or await __ctx_N.AenterAsync())
            var withDunderSymbol = _context.SemanticInfo?.GetWithItemSymbol(item);
            var varName = withDunderSymbol != null
                ? GetCSharpNameForSymbol(withDunderSymbol, isNewDeclaration: true)
                : GetMangledVariableName(dunId.Name, isNewDeclaration: true, isBacktickEscaped: dunId.IsNameBacktickEscaped);
            statements.Add(LocalDeclarationStatement(
                VariableDeclaration(IdentifierName("var"))
                    .WithVariables(SingletonSeparatedList(
                        VariableDeclarator(EscapedIdentifier(varName))
                            .WithInitializer(EqualsValueClause(enterCall))))));
        }
        else if (item.Target != null)
        {
            // Non-identifier target: var __w = __ctx_N.Enter(); <GenerateStore(target, __w)>;
            var tempVar = GenerateTempVarName("withTarget");
            statements.Add(LocalDeclarationStatement(
                VariableDeclaration(IdentifierName("var"))
                    .WithVariables(SingletonSeparatedList(
                        VariableDeclarator(Identifier(tempVar))
                            .WithInitializer(EqualsValueClause(enterCall))))));
            statements.AddRange(GenerateWithTargetStore(item.Target, IdentifierName(tempVar)));
        }
        else
        {
            // Still call Enter() for side effects
            statements.Add(ExpressionStatement(enterCall));
        }

        var bodyBlock = innermost is BlockSyntax blk ? blk : Block(innermost);

        if (isSuppressionCapable)
        {
            statements.Add(GenerateSuppressionCapableExitTry(ctxVarName, exitMethod, bodyBlock, isAsync, exitMethodSymbol!));
        }
        else
        {
            // 1-arg form: simple try { body } finally { __ctx_N.Exit(); }
            ExpressionSyntax exitCall = InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    IdentifierName(ctxVarName),
                    IdentifierName(exitMethod)));
            if (isAsync)
                exitCall = AwaitExpression(exitCall);

            var tryStmt = TryStatement(
                bodyBlock,
                List<CatchClauseSyntax>(),
                FinallyClause(Block(ExpressionStatement(exitCall))));
            statements.Add(tryStmt);
        }

        return Block(statements);
    }

    /// <summary>
    /// Generates the try/catch/finally block for a suppression-capable __exit__ (4 parameters).
    /// See <see cref="GenerateWithDunderProtocol"/> for the emitted shape.
    /// </summary>
    private StatementSyntax GenerateSuppressionCapableExitTry(string ctxVarName, string exitMethod, BlockSyntax bodyBlock, bool isAsync, FunctionSymbol exitMethodSymbol)
    {
        var excVarName = GenerateTempVarName("exc");
        var ePrime = GenerateTempVarName("e");
        var suppressVarName = GenerateTempVarName("suppress");

        // Build TypeSyntax wrappers for each of the three exception parameters of __exit__.
        // Parameters: [self, exc_type, exc_val, exc_tb]. Indices 1..3 are the exception args.
        // Each parameter is expected to be OptionalType<T>; if not, we fall back to passing
        // the raw value (best-effort, the validator will already have flagged this).
        var excTypeOptInner = GetOptionalInnerSyntax(exitMethodSymbol.Parameters[1].Type);
        var excValOptInner = GetOptionalInnerSyntax(exitMethodSymbol.Parameters[2].Type);
        var excTbOptInner = GetOptionalInnerSyntax(exitMethodSymbol.Parameters[3].Type);

        // Exception? __exc_N = null;
        var excTypeSyntax = NullableType(
            QualifiedName(
                AliasQualifiedName(IdentifierName(Token(SyntaxKind.GlobalKeyword)), IdentifierName("System")),
                IdentifierName("Exception")));
        var excDecl = LocalDeclarationStatement(
            VariableDeclaration(excTypeSyntax)
                .WithVariables(SingletonSeparatedList(
                    VariableDeclarator(EscapedIdentifier(excVarName))
                        .WithInitializer(EqualsValueClause(LiteralExpression(SyntaxKind.NullLiteralExpression))))));

        // __e_N.GetType()
        var getTypeCall = InvocationExpression(
            MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                IdentifierName(ePrime),
                IdentifierName("GetType")));

        // __ctx_N.Exit(Optional<T1>.Some(__e_N.GetType()), Optional<T2>.Some(__e_N), Optional<T3>.None)
        var exitCallInCatch = InvocationExpression(
            MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                IdentifierName(ctxVarName),
                IdentifierName(exitMethod)))
            .WithArgumentList(ArgumentList(SeparatedList(new[]
            {
                Argument(MakeOptionalArg(excTypeOptInner, getTypeCall, isSome: true)),
                Argument(MakeOptionalArg(excValOptInner, IdentifierName(ePrime), isSome: true)),
                Argument(MakeOptionalArg(excTbOptInner, null, isSome: false))
            })));
        ExpressionSyntax exitCallInCatchExpr = isAsync ? AwaitExpression(exitCallInCatch) : exitCallInCatch;

        // var __suppress_N = __ctx_N.Exit(...)
        var suppressDecl = LocalDeclarationStatement(
            VariableDeclaration(IdentifierName("var"))
                .WithVariables(SingletonSeparatedList(
                    VariableDeclarator(EscapedIdentifier(suppressVarName))
                        .WithInitializer(EqualsValueClause(exitCallInCatchExpr)))));

        // __exc_N = __e_N;
        var excAssign = ExpressionStatement(
            AssignmentExpression(
                SyntaxKind.SimpleAssignmentExpression,
                IdentifierName(excVarName),
                IdentifierName(ePrime)));

        // if (!__suppress_N) throw;
        var ifThrow = IfStatement(
            PrefixUnaryExpression(SyntaxKind.LogicalNotExpression, IdentifierName(suppressVarName)),
            ThrowStatement());

        var catchBlock = Block(excAssign, suppressDecl, ifThrow);

        // catch (Exception __e_N) { ... }
        var catchClause = CatchClause()
            .WithDeclaration(CatchDeclaration(
                QualifiedName(
                    AliasQualifiedName(IdentifierName(Token(SyntaxKind.GlobalKeyword)), IdentifierName("System")),
                    IdentifierName("Exception")))
                .WithIdentifier(Identifier(ePrime)))
            .WithBlock(catchBlock);

        // __ctx_N.Exit(Optional<T1>.None, Optional<T2>.None, Optional<T3>.None)
        var exitCallInFinally = InvocationExpression(
            MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                IdentifierName(ctxVarName),
                IdentifierName(exitMethod)))
            .WithArgumentList(ArgumentList(SeparatedList(new[]
            {
                Argument(MakeOptionalArg(excTypeOptInner, null, isSome: false)),
                Argument(MakeOptionalArg(excValOptInner, null, isSome: false)),
                Argument(MakeOptionalArg(excTbOptInner, null, isSome: false))
            })));
        ExpressionSyntax exitCallInFinallyExpr = isAsync ? AwaitExpression(exitCallInFinally) : exitCallInFinally;

        // if (__exc_N == null) __ctx_N.Exit(...)
        var finallyIf = IfStatement(
            BinaryExpression(
                SyntaxKind.EqualsExpression,
                IdentifierName(excVarName),
                LiteralExpression(SyntaxKind.NullLiteralExpression)),
            ExpressionStatement(exitCallInFinallyExpr));

        var finallyBlock = Block(finallyIf);

        var tryStmt = TryStatement(
            bodyBlock,
            SingletonList(catchClause),
            FinallyClause(finallyBlock));

        return Block(excDecl, tryStmt);
    }

    /// <summary>
    /// Returns the inner TypeSyntax (T) for an OptionalType&lt;T&gt; parameter, or null if the
    /// parameter is not declared as Optional. When null, the caller falls back to passing the
    /// raw value/null literal.
    /// </summary>
    private TypeSyntax? GetOptionalInnerSyntax(SemanticType paramType)
    {
        if (paramType is OptionalType opt)
            return _typeMapper.MapSemanticType(opt.UnderlyingType);
        return null;
    }

    /// <summary>
    /// Builds an argument expression for an Optional&lt;T&gt; parameter.
    /// - isSome=true:  Optional&lt;T&gt;.Some(value)
    /// - isSome=false: Optional&lt;T&gt;.None
    /// When innerType is null (parameter not declared Optional), falls back to passing the value
    /// directly or 'null'.
    /// </summary>
    private ExpressionSyntax MakeOptionalArg(TypeSyntax? innerType, ExpressionSyntax? value, bool isSome)
    {
        if (innerType == null)
        {
            // Fallback: pass value or null literal directly
            return isSome && value != null
                ? value
                : LiteralExpression(SyntaxKind.NullLiteralExpression);
        }

        // global::Sharpy.Optional<T>
        var optionalT = QualifiedName(
            AliasQualifiedName(IdentifierName(Token(SyntaxKind.GlobalKeyword)), IdentifierName("Sharpy")),
            GenericName(Identifier("Optional"))
                .WithTypeArgumentList(TypeArgumentList(SingletonSeparatedList(innerType))));

        if (isSome && value != null)
        {
            // Optional<T>.Some(value)
            return InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    optionalT,
                    IdentifierName("Some")))
                .WithArgumentList(ArgumentList(SingletonSeparatedList(Argument(value))));
        }

        // Optional<T>.None
        return MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression,
            optionalT,
            IdentifierName("None"));
    }

    private StatementSyntax GenerateTry(TryStatement tryStmt)
    {
        // C# has no try block without a catch or finally. Both unlowerable shapes --
        // a try with neither handlers nor finally, and an else clause with no handlers
        // (whose lowering nests an inner try that would carry neither) -- are refused by
        // the parser as SPY0145. Fail loudly here rather than emitting C# that Roslyn
        // rejects as "Expected catch or finally" (SPY0599).
        if (tryStmt.Handlers.Length == 0
            && (tryStmt.ElseBody.Length > 0 || tryStmt.FinallyBody.Length == 0))
        {
            throw new InvalidOperationException(
                "try/else without handlers must be refused by the parser (SPY0145)");
        }

        // If there's an else clause, we need to use a flag pattern:
        // bool __trySucceeded = false;
        // try { ... __trySucceeded = true; }
        // catch { ... }
        // finally { ... }
        // if (__trySucceeded) { else_body }
        if (tryStmt.ElseBody.Length > 0)
        {
            return GenerateTryWithElse(tryStmt);
        }

        var tryBlock = GenerateSuiteBlock(tryStmt.Body);
        var catchClauses = GenerateCatchClauses(tryStmt);
        var finallyClause = GenerateFinallyClause(tryStmt.FinallyBody);

        return TryStatement(tryBlock, List(catchClauses), finallyClause);
    }

    private StatementSyntax GenerateTryWithElse(TryStatement tryStmt)
    {
        // Generate: bool __trySucceeded = false;
        var flagName = GenerateTempVarName("trySucceeded");
        var flagDecl = LocalDeclarationStatement(
            VariableDeclaration(PredefinedType(Token(SyntaxKind.BoolKeyword)))
                .WithVariables(SingletonSeparatedList(
                    VariableDeclarator(EscapedIdentifier(flagName))
                        .WithInitializer(EqualsValueClause(LiteralExpression(SyntaxKind.FalseLiteralExpression))))));

        // Generate try body with flag set to true at the end.
        var tryBodyStatements = new List<StatementSyntax>();
        tryBodyStatements.AddRange(GenerateSuite(tryStmt.Body));
        tryBodyStatements.Add(ExpressionStatement(
            AssignmentExpression(
                SyntaxKind.SimpleAssignmentExpression,
                IdentifierName(flagName),
                LiteralExpression(SyntaxKind.TrueLiteralExpression))));
        var tryBlock = Block(tryBodyStatements);
        var catchClauses = GenerateCatchClauses(tryStmt);
        var finallyClause = GenerateFinallyClause(tryStmt.FinallyBody);

        var elseBlock = GenerateSuiteBlock(tryStmt.ElseBody);
        var elseIf = IfStatement(IdentifierName(flagName), elseBlock);

        var allStatements = new List<StatementSyntax>();
        allStatements.Add(flagDecl);

        if (finallyClause != null)
        {
            // Python runs else BEFORE finally, and a return/exception in else is
            // finally-guarded. Nest: try { try{body;ok=true}catch{…}; if(ok){else} } finally{fin}
            var innerTry = TryStatement(tryBlock, List(catchClauses), null);
            var outerBody = Block(innerTry, elseIf);
            allStatements.Add(TryStatement(outerBody, default, finallyClause));
        }
        else
        {
            allStatements.Add(TryStatement(tryBlock, List(catchClauses), null));
            allStatements.Add(elseIf);
        }

        // If the else body returns a value, add a dead-code throw to satisfy C#'s
        // reachability analysis. __trySucceeded is always true after a successful try,
        // so the if-body always executes and its return will be reached. C# can't prove
        // this statically, so the throw prevents CS0161 (not all code paths return).
        // Only added when the else body returns — void functions don't need this.
        if (StatementWalker.Any(tryStmt.ElseBody, s => s is ReturnStatement))
        {
            allStatements.Add(ThrowStatement(
                ObjectCreationExpression(
                    MakeGlobalQualifiedName("System", "InvalidOperationException"))
                    .WithArgumentList(ArgumentList(SingletonSeparatedList(
                        Argument(LiteralExpression(
                            SyntaxKind.StringLiteralExpression,
                            Literal("unreachable"))))))));
        }

        return Block(allStatements);
    }

    private List<CatchClauseSyntax> GenerateCatchClauses(TryStatement tryStmt)
    {
        var handlers = tryStmt.Handlers;

        // Check if any handlers are except* (PEP 654)
        if (handlers.Length > 0 && handlers[0].IsExceptStar)
        {
            return GenerateExceptStarCatchClauses(handlers);
        }

        // The catches an earlier handler already covers are left out (#2363): python never runs
        // them, and C# refuses a catch after one for its base (CS0160). The lowering decided which,
        // and which handlers are alternations (plan-92249e D5).
        var planned = IrNodeFor<IrPlannedTry>(tryStmt);

        var result = new List<CatchClauseSyntax>();

        for (var handlerIndex = 0; handlerIndex < handlers.Length; handlerIndex++)
        {
            var handler = handlers[handlerIndex];
            var plan = planned?.Handlers[handlerIndex];
            if (plan is { Emitted: false })
                continue;
            bool TypeEmitted(int typeIndex) => plan == null || plan.EmittedTypes[typeIndex];

            var filterClause = GenerateCatchFilterClause(handler);

            if (handler.ExceptionType != null)
            {
                // Tuple exception type: except (T1, T2): or except T1, T2:
                // Expand into one catch clause per type (no 'as' binding allowed without parens per PEP 758).
                if (handler.ExceptionType.Name == BuiltinNames.Tuple
                    && handler.ExceptionType.TypeArguments.Length > 0
                    && handler.Name == null)
                {
                    for (var typeIndex = 0; typeIndex < handler.ExceptionType.TypeArguments.Length; typeIndex++)
                    {
                        if (!TypeEmitted(typeIndex))
                            continue;
                        var typeArg = handler.ExceptionType.TypeArguments[typeIndex];
                        var catchBlock = GenerateSuiteBlock(handler.Body);
                        var declaration = CatchDeclaration(MapClassifiedTypeOperand(typeArg));
                        result.Add(CatchClause(declaration, filterClause, catchBlock));
                    }
                    continue;
                }

                // `except (A, B) as e:` — C# has no multi-type catch, and mapping the tuple annotation
                // emitted `catch (ValueTuple<A, B> e)` (CS0155). The semantic phase decided the base to
                // bind at and the alternatives to discriminate on, and the lowering carried them on the
                // plan (#2443, plan-92249e D5), so this catches at that base and filters:
                // catch (Base e) when (e is A || e is B). Handler order is unchanged, which is what
                // keeps CPython's "first matching handler wins" (verified with python3).
                if (plan?.Alternation is { } alternation)
                {
                    result.Add(GenerateAlternationCatchClause(handler, alternation, filterClause));
                    continue;
                }

                var exceptionType = MapClassifiedTypeOperand(handler.ExceptionType);

                if (handler.Name != null)
                {
                    var handlerSymbol = _context.SemanticInfo?.GetExceptHandlerSymbol(handler);
                    var exceptionVar = handlerSymbol != null
                        ? GetCSharpNameForSymbol(handlerSymbol)
                        : GetMangledVariableName(handler.Name, isNewDeclaration: false, isBacktickEscaped: handler.IsNameBacktickEscaped);

                    var catchBlock = GenerateSuiteBlock(handler.Body);
                    var declaration = CatchDeclaration(exceptionType, Identifier(exceptionVar));

                    result.Add(CatchClause(declaration, filterClause, catchBlock));
                }
                else
                {
                    var catchBlock = GenerateSuiteBlock(handler.Body);
                    var declaration = CatchDeclaration(exceptionType);
                    result.Add(CatchClause(declaration, filterClause, catchBlock));
                }
            }
            else
            {
                // Bare except — with filter we still need a declaration to attach the filter to
                var catchBlock = GenerateSuiteBlock(handler.Body);
                if (filterClause != null)
                {
                    var declaration = CatchDeclaration(IdentifierName("Exception"));
                    result.Add(CatchClause(declaration, filterClause, catchBlock));
                }
                else
                {
                    result.Add(CatchClause().WithBlock(catchBlock));
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Renders one type operand of an <c>isinstance</c> inside a <c>@test</c> assert, applying the
    /// classification the TypeChecker recorded for it (#1235, #1254). Under type-position semantics
    /// (#1532), every operand — including <c>(A, B)</c> which denotes <c>tuple[A, B]</c> — has a
    /// recorded decision; the fallback to <see cref="Shared.TypeMapper.MapTypeFromExpression"/> is
    /// kept only for robustness.
    /// </summary>
    private TypeSyntax MapTestAssertTypeOperand(Expression typeOperand)
        => TypeTestTypeSyntax(typeOperand) ?? _typeMapper.MapTypeFromExpression(typeOperand);

    /// <summary>
    /// Emits <c>except (A, B) as e:</c> as <c>catch (Base e) when (e is A || e is B)</c>, applying the
    /// base and the alternatives the semantic phase decided (#1235), carried on the lowering's plan
    /// with the covered alternatives already left out (plan-92249e D5). Any user <c>when</c> filter
    /// is composed with <c>&amp;&amp;</c> so both conditions still have to hold.
    /// </summary>
    private CatchClauseSyntax GenerateAlternationCatchClause(
        ExceptHandler handler,
        IrAlternationCatch alternation,
        CatchFilterClauseSyntax? userFilter)
    {
        var handlerSymbol = _context.SemanticInfo?.GetExceptHandlerSymbol(handler);
        var exceptionVar = handlerSymbol != null
            ? GetCSharpNameForSymbol(handlerSymbol)
            : GetMangledVariableName(handler.Name!, isNewDeclaration: false, isBacktickEscaped: handler.IsNameBacktickEscaped);

        var catchBlock = GenerateSuiteBlock(handler.Body);

        var alternationTest = alternation.Alternatives
            .Zip(alternation.AlternativeSpellingsShadowed)
            .Select(alternative => (ExpressionSyntax)BinaryExpression(
                SyntaxKind.IsExpression, IdentifierName(exceptionVar),
                MapTypeTestTypeName(alternative.First, alternative.Second)))
            .Aggregate((left, right) => BinaryExpression(SyntaxKind.LogicalOrExpression, left, right));

        var filter = userFilter == null
            ? CatchFilterClause(alternationTest)
            : CatchFilterClause(BinaryExpression(
                SyntaxKind.LogicalAndExpression,
                ParenthesizedExpression(alternationTest),
                ParenthesizedExpression(userFilter.FilterExpression)));

        return CatchClause(
            CatchDeclaration(
                MapTypeTestTypeName(alternation.BindAt, alternation.BindAtSpellingShadowed), Identifier(exceptionVar)),
            filter,
            catchBlock);
    }

    private CatchFilterClauseSyntax? GenerateCatchFilterClause(ExceptHandler handler)
    {
        if (handler.Filter == null)
            return null;

        var filterExpr = GenerateExpression(handler.Filter);
        return CatchFilterClause(filterExpr);
    }

    /// <summary>
    /// Builds the parser-shaped type <c>System.Collections.Generic.List&lt;System.Exception&gt;</c> used
    /// by except* lowering. <c>GenericName(Identifier("System.Collections.Generic.List"))</c> packs the
    /// dotted name into a single identifier token that prints correctly but fails to bind (CS1070)
    /// when the emitter tree is handed straight to <c>CSharpSyntaxTree.Create</c> (#1095). Building the
    /// qualified spine via <see cref="TypeSyntaxMapper.QualifiedGenericName(string, TypeSyntax[])"/>
    /// keeps the printed text identical, so snapshots stay byte-identical.
    /// </summary>
    private static NameSyntax SystemExceptionListType() =>
        TypeSyntaxMapper.QualifiedGenericName(
            "System.Collections.Generic.List", MakeGlobalQualifiedName("System", "Exception"));

    /// <summary>
    /// Generate catch clauses for except* handlers (PEP 654).
    /// All except* handlers are combined into a single catch(AggregateException) block
    /// that filters inner exceptions by type, dispatches to matching handler bodies,
    /// and re-throws unmatched exceptions.
    /// </summary>
    private List<CatchClauseSyntax> GenerateExceptStarCatchClauses(ImmutableArray<ExceptHandler> handlers)
    {
        var result = new List<CatchClauseSyntax>();

        var egVar = GenerateTempVarName("eg");
        var allMatchedVar = GenerateTempVarName("allMatched");

        var catchBodyStatements = new List<StatementSyntax>();

        // var __allMatched_N = new System.Collections.Generic.List<System.Exception>();
        catchBodyStatements.Add(LocalDeclarationStatement(
            VariableDeclaration(SystemExceptionListType())
            .WithVariables(SingletonSeparatedList(
                VariableDeclarator(EscapedIdentifier(allMatchedVar))
                    .WithInitializer(EqualsValueClause(
                        ObjectCreationExpression(SystemExceptionListType())
                        .WithArgumentList(ArgumentList())))))));

        foreach (var handler in handlers)
        {
            if (handler.ExceptionType == null)
                continue;

            var exceptionType = _typeMapper.MapType(handler.ExceptionType);
            var matchedVar = GenerateTempVarName("matched");

            // var __matched_N = __eg_N.InnerExceptions.OfType<ExType>().ToList();
            var ofTypeCall = InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        IdentifierName(egVar),
                        IdentifierName("InnerExceptions")),
                    GenericName(Identifier("OfType"))
                        .WithTypeArgumentList(TypeArgumentList(SingletonSeparatedList(exceptionType)))));

            var toListCall = InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    ofTypeCall,
                    IdentifierName("ToList")));

            catchBodyStatements.Add(LocalDeclarationStatement(
                VariableDeclaration(IdentifierName("var"))
                    .WithVariables(SingletonSeparatedList(
                        VariableDeclarator(EscapedIdentifier(matchedVar))
                            .WithInitializer(EqualsValueClause(toListCall))))));

            // if (__matched_N.Count > 0) { ... handler body ... }
            var ifCondition = BinaryExpression(
                SyntaxKind.GreaterThanExpression,
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    IdentifierName(matchedVar),
                    IdentifierName("Count")),
                LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(0)));

            var handlerBodyStatements = new List<StatementSyntax>();

            // __allMatched_N.AddRange(__matched_N);
            handlerBodyStatements.Add(ExpressionStatement(
                InvocationExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        IdentifierName(allMatchedVar),
                        IdentifierName("AddRange")))
                .WithArgumentList(ArgumentList(SingletonSeparatedList(
                    Argument(IdentifierName(matchedVar)))))));

            // If there's an 'as' variable, create the ExceptionGroup wrapper
            if (handler.Name != null)
            {
                var asHandlerSymbol = _context.SemanticInfo?.GetExceptHandlerSymbol(handler);
                var asVar = asHandlerSymbol != null
                    ? GetCSharpNameForSymbol(asHandlerSymbol)
                    : GetMangledVariableName(handler.Name, isNewDeclaration: false, isBacktickEscaped: handler.IsNameBacktickEscaped);

                // var eg = new Sharpy.ExceptionGroup("", __matched_N.Cast<System.Exception>().ToList());
                var castCall = InvocationExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        InvocationExpression(
                            MemberAccessExpression(
                                SyntaxKind.SimpleMemberAccessExpression,
                                IdentifierName(matchedVar),
                                GenericName(Identifier("Cast"))
                                    .WithTypeArgumentList(TypeArgumentList(SingletonSeparatedList<TypeSyntax>(
                                        MakeGlobalQualifiedName("System", "Exception")))))),
                        IdentifierName("ToList")));

                var egCreation = ObjectCreationExpression(MakeGlobalQualifiedName("Sharpy", "ExceptionGroup"))
                    .WithArgumentList(ArgumentList(SeparatedList(new[]
                    {
                        Argument(LiteralExpression(SyntaxKind.StringLiteralExpression, Literal(""))),
                        Argument(castCall)
                    })));

                handlerBodyStatements.Add(LocalDeclarationStatement(
                    VariableDeclaration(IdentifierName("var"))
                        .WithVariables(SingletonSeparatedList(
                            VariableDeclarator(EscapedIdentifier(asVar))
                                .WithInitializer(EqualsValueClause(egCreation))))));

                // Generate handler body statements
                handlerBodyStatements.AddRange(GenerateSuite(handler.Body));
            }
            else
            {
                // No 'as' variable — just emit the handler body
                handlerBodyStatements.AddRange(GenerateSuite(handler.Body));
            }

            catchBodyStatements.Add(IfStatement(ifCondition, Block(handlerBodyStatements)));
        }

        // Re-throw unmatched exceptions:
        // var __unmatched = __eg_N.InnerExceptions
        //     .Where(e => !__allMatched_N.Contains(e)).ToList();
        var unmatchedVar = GenerateTempVarName("unmatched");
        var whereParam = GenerateTempVarName("ex");

        var whereCall = InvocationExpression(
            MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                InvocationExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        MemberAccessExpression(
                            SyntaxKind.SimpleMemberAccessExpression,
                            IdentifierName(egVar),
                            IdentifierName("InnerExceptions")),
                        IdentifierName("Where")))
                .WithArgumentList(ArgumentList(SingletonSeparatedList(
                    Argument(
                        SimpleLambdaExpression(
                            Parameter(EscapedIdentifier(whereParam)),
                            PrefixUnaryExpression(
                                SyntaxKind.LogicalNotExpression,
                                InvocationExpression(
                                    MemberAccessExpression(
                                        SyntaxKind.SimpleMemberAccessExpression,
                                        IdentifierName(allMatchedVar),
                                        IdentifierName("Contains")))
                                .WithArgumentList(ArgumentList(SingletonSeparatedList(
                                    Argument(IdentifierName(whereParam))))))))))),
                IdentifierName("ToList")));

        catchBodyStatements.Add(LocalDeclarationStatement(
            VariableDeclaration(IdentifierName("var"))
                .WithVariables(SingletonSeparatedList(
                    VariableDeclarator(EscapedIdentifier(unmatchedVar))
                        .WithInitializer(EqualsValueClause(whereCall))))));

        // if (__unmatched.Count > 0) throw new System.AggregateException(__unmatched);
        var unmatchedCondition = BinaryExpression(
            SyntaxKind.GreaterThanExpression,
            MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                IdentifierName(unmatchedVar),
                IdentifierName("Count")),
            LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(0)));

        var rethrowStmt = ThrowStatement(
            ObjectCreationExpression(MakeGlobalQualifiedName("System", "AggregateException"))
                .WithArgumentList(ArgumentList(SingletonSeparatedList(
                    Argument(IdentifierName(unmatchedVar))))));

        catchBodyStatements.Add(IfStatement(unmatchedCondition, rethrowStmt));

        // Build the single catch clause: catch (System.AggregateException __eg_N) { ... }
        var catchDeclaration = CatchDeclaration(
            MakeGlobalQualifiedName("System", "AggregateException"),
            Identifier(egVar));

        result.Add(CatchClause(catchDeclaration, null, Block(catchBodyStatements)));

        return result;
    }

    private FinallyClauseSyntax? GenerateFinallyClause(ImmutableArray<Statement> finallyBody)
    {
        if (finallyBody.Length > 0)
        {
            var finallyBlock = GenerateSuiteBlock(finallyBody);
            return FinallyClause(finallyBlock);
        }
        return null;
    }
}
