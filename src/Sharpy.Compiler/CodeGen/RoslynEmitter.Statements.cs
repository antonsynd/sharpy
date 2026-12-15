using System.Collections.Immutable;
using System.IO;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;
using static Sharpy.Compiler.CodeGen.EmittedTreePrecedence;

namespace Sharpy.Compiler.CodeGen;

/// <summary>
/// RoslynEmitter partial class: Statement generation (core dispatch, return/yield, expression statements, shared helpers)
/// </summary>
internal partial class RoslynEmitter
{
    /// <summary>
    /// Generates the C# statements for a suite (an ordered list of Sharpy statements that
    /// share a lexical block). This is the block-emission entry point used everywhere a
    /// Sharpy block is lowered, and it is responsible for lowering <see cref="DeferStatement"/>:
    /// a defer wraps the <em>remainder</em> of its suite in a <c>try/finally</c> so the deferred
    /// body runs on every exit path (fall-through, <c>return</c>, exception). Multiple defers in
    /// the same suite nest (later defers become inner try/finally blocks), which makes their
    /// finally blocks run in reverse declaration order (LIFO).
    /// </summary>
    /// <param name="generator">
    /// Per-statement emitter for the non-defer statements of this suite. Defaults to
    /// <see cref="GenerateBodyStatements"/>. Call sites with block-specific special-casing
    /// (e.g. constructor <c>self.field = value</c> mapping, test-fixture setup) pass their own
    /// generator so that defer split/nesting comes for free while keeping their special-casing
    /// (#1065). The generator applies only to the enclosing suite; a defer's own body is always
    /// emitted with the default generator.
    /// </param>
    private List<StatementSyntax> GenerateSuite(IEnumerable<Statement> body, Func<Statement, List<StatementSyntax>>? generator = null)
    {
        var statements = body as IReadOnlyList<Statement> ?? body.ToList();
        return GenerateSuiteFrom(statements, 0, generator);
    }

    /// <summary>
    /// Emits the statements of <paramref name="statements"/> starting at <paramref name="start"/>,
    /// splitting at the first <see cref="DeferStatement"/> into a <c>try/finally</c> whose try
    /// block is the recursively-generated remainder and whose finally block is the deferred body.
    /// A <c>defer</c> lowers to an <c>IrScopeGuard</c> (E2 #1056); this emits that guard's
    /// <c>try/finally</c> envelope. The suite-scoped split stays here because statement emission is
    /// stateful and must work on the null-IR codegen paths (REPL, source generators) too.
    /// The <paramref name="generator"/> callback threads through the recursion so nested defers
    /// keep LIFO order while preserving each call site's per-statement special-casing (#1065).
    /// </summary>
    private List<StatementSyntax> GenerateSuiteFrom(IReadOnlyList<Statement> statements, int start, Func<Statement, List<StatementSyntax>>? generator = null)
    {
        // Presize to one output statement per input statement — the common case (walrus
        // hoisting or a defer split can push it either way, but this eliminates the growth
        // reallocations for the typical body). Capacity only; contents are unchanged.
        var result = new List<StatementSyntax>(statements.Count - start);
        FillSuite(result, statements, start, generator);
        return result;
    }

    /// <summary>
    /// Fill logic shared by <see cref="GenerateSuiteFrom"/> (allocating) and
    /// <see cref="GenerateSuiteBlockFrom"/> (pooled): appends the emitted statements of
    /// <paramref name="statements"/> from <paramref name="start"/> into <paramref name="into"/>,
    /// splitting at the first <see cref="DeferStatement"/> into the scope-guard try/finally.
    /// </summary>
    private void FillSuite(List<StatementSyntax> into, IReadOnlyList<Statement> statements, int start, Func<Statement, List<StatementSyntax>>? generator = null)
    {
        var emit = generator ?? GenerateBodyStatements;
        for (int i = start; i < statements.Count; i++)
        {
            if (statements[i] is DeferStatement defer)
            {
                into.Add(GenerateScopeGuard(defer, statements, i, generator));
                // The remainder of the suite was consumed into the try block above.
                return;
            }

            into.AddRange(emit(statements[i]));
        }
    }

    /// <summary>
    /// Pooled equivalent of <c>Block(GenerateSuite(body))</c>: builds the suite's statements in
    /// a scratch buffer rented from <see cref="_statementListPool"/>, materializes the
    /// <c>BlockSyntax</c> (which copies the statements), and returns the buffer. This is the hot
    /// block-emission entry point — every function/method body and nested block routes through
    /// it — so it avoids one throwaway list per block. Reentrant: nested blocks rent distinct
    /// buffers under stack discipline (see <see cref="ScratchListPool{T}"/>).
    /// </summary>
    private BlockSyntax GenerateSuiteBlock(IEnumerable<Statement> body, Func<Statement, List<StatementSyntax>>? generator = null)
    {
        var statements = body as IReadOnlyList<Statement> ?? body.ToList();
        return GenerateSuiteBlockFrom(statements, 0, generator);
    }

    /// <summary>
    /// Pooled equivalent of <c>Block(GenerateSuiteFrom(statements, start, generator))</c>.
    /// The rented buffer is copied into the block before its scope is disposed, so it is safe
    /// to return to the pool immediately.
    /// </summary>
    private BlockSyntax GenerateSuiteBlockFrom(IReadOnlyList<Statement> statements, int start, Func<Statement, List<StatementSyntax>>? generator = null)
    {
        using var scope = _statementListPool.Rent(out var result);
        FillSuite(result, statements, start, generator);
        return Block(result);
    }

    /// <summary>
    /// Emits the <c>IrScopeGuard</c> a <see cref="DeferStatement"/> at index
    /// <paramref name="deferIndex"/> lowered to: <c>try { remainder } finally { deferred-body }</c>.
    /// The remainder (statements after the defer) is generated recursively so that any further
    /// defers nest inside, preserving LIFO cleanup order. The remainder inherits the enclosing
    /// suite's <paramref name="generator"/>; the deferred body is a fresh suite emitted with the
    /// default generator.
    /// </summary>
    private StatementSyntax GenerateScopeGuard(DeferStatement defer, IReadOnlyList<Statement> statements, int deferIndex, Func<Statement, List<StatementSyntax>>? generator = null)
    {
        var tryBlock = GenerateSuiteBlockFrom(statements, deferIndex + 1, generator);
        var finallyBlock = GenerateSuiteBlock(defer.Body);
        var tryStmt = TryStatement(
            tryBlock,
            List<CatchClauseSyntax>(),
            FinallyClause(finallyBlock));
        return AttachLineDirective(tryStmt, defer);
    }

    private StatementSyntax? GenerateBodyStatement(Statement stmt)
    {
        var statements = GenerateBodyStatements(stmt);
        // Flatten multiple statements (walrus hoisted declarations + main statement)
        // into a single statement. If there's exactly one, return it directly;
        // otherwise return null.
        return statements.Count switch
        {
            0 => null,
            1 => statements[0],
            // Multiple statements from walrus hoisting: emit them flat.
            // We return them wrapped in a block to maintain single-statement return type.
            // The caller sites that use SelectMany-style flattening will handle this correctly.
            _ => Block(statements)
        };
    }

    /// <summary>
    /// Generates zero or more C# statements for a single Sharpy statement.
    /// Returns multiple statements when walrus operator (:=) declarations
    /// need to be hoisted before the containing statement.
    /// </summary>
    private List<StatementSyntax> GenerateBodyStatements(Statement stmt)
    {
        _cancellationToken.ThrowIfCancellationRequested();

        // The re-entry tripwire's scope boundary (#1334) sits exactly where the hoist accumulator's
        // does, and for the same reason: this is where one Sharpy statement's expression generation
        // begins and ends. Nested statements nest their scopes.
        //
        // Why a comprehension does not defeat this, which is the trap a naive statement-boundary
        // RESET would fall into. A comprehension generates its sub-expressions inside
        // `CaptureHoisted` (Expressions.Comprehensions.cs), which saves, clears and restores
        // its own scope sink so a hoist lands at the comprehension's own loop rather than at the
        // flat statement boundary (#1000). If this boundary CLEARED the recorder instead of nesting,
        // that inner generation would be attributed to a fresh scope and a node generated once
        // outside and once inside the comprehension would look like two separate single visits.
        // Scoping is nested rather than reset — a comprehension's sub-generation runs inside the
        // enclosing statement's scope, so re-entry across that seam is still one scope's business.
        //
        // Empirical backstop: the sweep covers all 1,777 executing single-file fixtures, which
        // include comprehension fixtures (nested, conditional and dict/set forms), so a boundary
        // that lost track across this seam would have to do so on every one of them silently.
        using var generationScope = _generationRecorder?.BeginStatementScope();

        // @suppress wrapper (#1024): decorators are compile-time-only and emit nothing — unwrap and
        // emit the inner statement (which keeps, e.g., the import/type-alias no-emit allowlist below).
        if (stmt is DecoratedStatement decorated)
            stmt = decorated.Statement;

        // Push a statement-boundary sink. All hoisted declarations and evaluations
        // produced while generating this statement are captured here and flushed as
        // flat siblings before the statement itself.
        var sink = new HoistSink(HoistSinkKind.Scope);
        _sinks.Push(sink);

        // assert_raises lowers to several flat statements — a raised flag, a try/catch, and the
        // checks that read the flag — so that an `as` capture remains visible to statements after
        // the with. Handled here rather than in GenerateWith because GenerateWith returns a single
        // StatementSyntax (which would force a scope-introducing block).
        if (stmt is WithStatement matchWith
            && TryGenerateAssertRaises(matchWith, out var matchStatements))
        {
            var matchOutput = new List<StatementSyntax>();
            matchOutput.AddRange(sink.Drain());
            if (matchStatements.Count > 0)
                matchStatements[0] = AttachLineDirective(matchStatements[0], stmt);
            matchOutput.AddRange(matchStatements);
            _sinks.Pop();
            return matchOutput;
        }

        var result = stmt switch
        {
            ReturnStatement ret => GenerateReturn(ret),
            YieldStatement yieldStmt => GenerateYield(yieldStmt),
            Assignment assign => GenerateAssignment(assign),
            VariableDeclaration varDecl => GenerateVariableDeclaration(varDecl),
            ExpressionStatement exprStmt => GenerateExpressionStatement(exprStmt),
            PassStatement => EmptyStatement(),
            // N6 declarations (#2424) decide which binding a store writes; they emit nothing.
            Sharpy.Compiler.Parser.Ast.GlobalStatement or NonlocalStatement => null,
            Sharpy.Compiler.Parser.Ast.BreakStatement brk => GenerateBreak(brk),
            Sharpy.Compiler.Parser.Ast.ContinueStatement => SyntaxFactory.ContinueStatement(),
            AssertStatement assert => GenerateAssert(assert),
            RaiseStatement raise => GenerateRaise(raise),
            IfStatement ifStmt => GenerateIf(ifStmt),
            WhileStatement whileStmt => GenerateWhile(whileStmt),
            ForStatement forStmt => GenerateFor(forStmt),
            TryStatement tryStmt => GenerateTry(tryStmt),
            WithStatement withStmt => GenerateWith(withStmt),
            DeferStatement deferStmt => GenerateScopeGuard(deferStmt, new[] { (Statement)deferStmt }, 0),
            MatchStatement matchStmt => GenerateMatch(matchStmt),
            FunctionDef funcDef => GenerateLocalFunction(funcDef),
            _ => null
        };

        _sinks.Pop();

        if (result == null && stmt is not ImportStatement and not FromImportStatement and not TypeAlias and not PropertyDef
            and not Sharpy.Compiler.Parser.Ast.GlobalStatement and not NonlocalStatement)
        {
            _context.AddError(
                $"Internal: unrecognized statement type '{stmt.GetType().Name}' was not emitted. This is a compiler bug — please report it.",
                DiagnosticCodes.CodeGen.UnrecognizedStatementType,
                stmt.LineStart,
                stmt.ColumnStart);
        }

        var output = new List<StatementSyntax>();

        if (result == null)
            return output;

        result = AttachLineDirective(result, stmt);

        // Flush any hoisted declarations and evaluations before the statement.
        var drained = sink.Drain();
        if (drained.Count > 0)
            output.AddRange(drained);

        output.Add(result);

        return output;
    }

    /// <summary>
    /// Generates a C# local function statement from a nested FunctionDef.
    /// Since #1560, all local names are pre-computed in CodeGenInfo — no scope
    /// save/restore needed.
    /// </summary>
    private LocalFunctionStatementSyntax GenerateLocalFunction(FunctionDef func)
    {
        // Set generator and async scope (disposable — auto-restores)
        using var _ = SetGeneratorScope(_context.Ir.IsGenerator(func));
        using var _async = SetAsyncScope(func.IsAsync);

        // Mangle name: snake_case → PascalCase, unless the name was backtick-escaped.
        var mangledName = NameCasing.ResolveMethod(func.Name, func.IsNameBacktickEscaped);

        // Determine return type
        TypeSyntax returnType = func.ReturnType != null
            ? _typeMapper.MapType(func.ReturnType)
            : PredefinedType(Token(SyntaxKind.VoidKeyword));

        // Wrap return type for generators and async functions
        bool isAsync = func.IsAsync;
        if (_isCurrentMethodGenerator)
        {
            returnType = isAsync ? WrapInIAsyncEnumerable(returnType) : WrapInIEnumerable(returnType);
        }
        else if (isAsync)
        {
            if (func.ReturnType != null && !IsVoidType(returnType))
            {
                returnType = WrapInTask(returnType);
            }
            else
            {
                returnType = TaskType();
            }
        }

        // Reorder and generate parameters
        var orderedParams = ReorderParametersForCSharp(func.Parameters);
        var parameters = orderedParams
            .Select(GenerateParameter)
            .ToArray();

        // Generate body (recursive — supports nested-nested functions). A nested def's parameters
        // re-bind their names, so an accessor-parameter rewrite in force outside must not reach
        // inside (#1500 — the same hole as the shadowing lambda, on the sibling binder).
        BlockSyntax body;
        using (SuspendAccessorParamRewriteIfShadowed(func.Parameters.Select(p => p.Name)))
        {
            body = AttachLineDirectiveToBlock(
                GenerateSuiteBlock(func.Body), func.LineStart);
        }

        var localFunc = LocalFunctionStatement(returnType, EscapedIdentifier(mangledName))
            .WithParameterList(ParameterList(SeparatedList(parameters)))
            .WithBody(body);

        if (GeneratorStampFor(func) is { } generatorStamp)
        {
            localFunc = localFunc.AddAttributeLists(generatorStamp);
        }

        // Add type parameters if generic
        if (func.TypeParameters.Length > 0)
        {
            var typeParams = func.TypeParameters
                .Select(GenerateMethodTypeParameterSyntax)
                .ToArray();
            localFunc = localFunc
                .WithTypeParameterList(TypeParameterList(SeparatedList(typeParams)))
                .WithConstraintClauses(GenerateConstraintClauses(func.TypeParameters));
        }

        // Add async modifier if needed
        if (isAsync)
        {
            localFunc = localFunc.AddModifiers(Token(SyntaxKind.AsyncKeyword));
        }

        return localFunc;
    }

    /// <summary>
    /// Attaches a #line directive as leading trivia to a generated C# statement.
    /// This enables .spy file names and line numbers in runtime stack traces.
    /// </summary>
    private StatementSyntax AttachLineDirective(StatementSyntax csharpStatement, Statement astNode)
    {
        if (!_context.EmitLineDirectives)
            return csharpStatement;

        if (string.IsNullOrEmpty(_context.SourceFilePath))
            return csharpStatement;

        if (astNode.LineStart <= 0)
            return csharpStatement;

        var lineDirective = CreateLineDirectiveTrivia(
            astNode.LineStart, astNode.ColumnStart,
            astNode.LineEnd, astNode.ColumnEnd,
            _context.SourceFilePath);
        return csharpStatement.WithLeadingTrivia(lineDirective);
    }

    /// <summary>
    /// Creates enhanced #line directive trivia for source mapping.
    /// Produces: #line (startLine, startCol) - (endLine, endCol) 1 "file.spy"
    /// The charOffset placeholder (1) is corrected during post-processing after NormalizeWhitespace.
    /// All values are clamped to >= 1 as required by the C# enhanced #line spec.
    /// </summary>
    private static SyntaxTriviaList CreateLineDirectiveTrivia(
        int startLine, int startCol, int endLine, int endCol, string filePath)
    {
        var sl = Math.Max(1, startLine);
        var sc = Math.Max(1, startCol);
        var el = Math.Max(1, endLine);
        var ec = Math.Max(1, endCol);
        var escapedPath = filePath.Replace("\\", "\\\\", StringComparison.Ordinal);
        return ParseLeadingTrivia(
            $"#line ({sl}, {sc}) - ({el}, {ec}) 1 \"{escapedPath}\"\n");
    }

    /// <summary>
    /// Creates #line directive trivia with line-only mapping (no column info).
    /// Used for block opening braces where column span is not meaningful.
    /// Produces: #line N "file.spy"
    /// </summary>
    private static SyntaxTriviaList CreateBasicLineDirectiveTrivia(int line, string filePath)
    {
        var escapedPath = filePath.Replace("\\", "\\\\", StringComparison.Ordinal);
        return ParseLeadingTrivia($"#line {line} \"{escapedPath}\"\n");
    }

    /// <summary>
    /// Attaches a #line directive to a block's opening brace token so the debugger
    /// shows the .spy file when stepping into a method/constructor/local function.
    /// </summary>
    private BlockSyntax AttachLineDirectiveToBlock(BlockSyntax block, int sourceLine)
    {
        if (!_context.EmitLineDirectives)
            return block;

        if (string.IsNullOrEmpty(_context.SourceFilePath))
            return block;

        if (sourceLine <= 0)
            return block;

        var lineDirective = CreateBasicLineDirectiveTrivia(sourceLine, _context.SourceFilePath);
        return block.WithOpenBraceToken(
            block.OpenBraceToken.WithLeadingTrivia(lineDirective));
    }

    /// <summary>
    /// Generates a C# statement from a Sharpy expression statement.
    /// In C#, only certain expressions are valid as statements (invocations, assignments, new, ++/--).
    /// For other expressions (literals, arithmetic, comparison, etc.), we use a discard: _ = expr;
    /// </summary>
    private StatementSyntax GenerateExpressionStatement(ExpressionStatement exprStmt)
    {
        // Grouping is transparent at the statement seam: `(f())` must emit exactly what `f()` emits.
        // The parens have to go, not just be seen through — C# rejects a parenthesized invocation as
        // a statement (CS0201), and a parenthesized void call reaching the discard arm below is
        // CS8209 (#1197). Unwrapping here also lines up the special cases underneath (the unittest
        // rewrites, `None`, `...`) with their unparenthesized spellings.
        var expr = AstHelper.UnwrapParenthesized(exprStmt.Expression);

        // Special case for @test functions: rewrite unittest.assert_almost_equal(...)
        // to Xunit.Assert.Equal(expected, actual, precision).
        if (_isInTestFunction && expr is FunctionCall almostCall
            && IsAssertAlmostEqualCall(almostCall))
        {
            return GenerateAssertAlmostEqual(almostCall);
        }

        // assert_count_equal(a, b) → Xunit.Assert.Equal(Sorted(b), Sorted(a)) — an
        // order-insensitive, multiplicity-respecting comparison (matching Python's
        // assertCountEqual). Elements must be comparable (Sorted throws at runtime otherwise).
        if (_isInTestFunction && expr is FunctionCall countEqualCall
            && IsAssertCountEqualCall(countEqualCall)
            && countEqualCall.Arguments.Length == 2)
        {
            return GenerateAssertCountEqual(countEqualCall);
        }

        // assert_regex(text, pattern) → Xunit.Assert.Matches(pattern, text). Note the
        // argument swap: Sharpy follows Python's (text, pattern) order; xUnit takes pattern first.
        if (_isInTestFunction && expr is FunctionCall regexCall
            && IsAssertRegexCall(regexCall)
            && regexCall.Arguments.Length == 2)
        {
            return GenerateAssertRegex(regexCall);
        }

        // Custom unittest assertion helpers: assert_true, assert_false, assert_is_none,
        // assert_is_not_none, assert_greater, assert_less, assert_in, assert_not_in.
        // Each is rewritten to the matching Xunit.Assert.* call.
        if (_isInTestFunction && expr is FunctionCall customAssertCall
            && TryGetUnittestAssertionName(customAssertCall, out var assertionName))
        {
            var rewritten = TryGenerateUnittestAssertion(customAssertCall, assertionName);
            if (rewritten != null)
                return rewritten;
        }

        // Ellipsis as a statement in a concrete method body generates a throw statement.
        // This is a code generation pattern (not a semantic decision) so it stays above the switch.
        if (expr is EllipsisLiteral)
        {
            return ThrowStatement(
                ObjectCreationExpression(MakeGlobalQualifiedName("System", "NotImplementedException"))
                    .WithArgumentList(ArgumentList()));
        }

        if (_pendingVoidCallCommits != null)
            throw new InternalCompilerErrorException("RoslynEmitter",
                "an `out` operand's commit was left unplaced by an earlier void call (plan-775c50 D4)", exprStmt);
        ExpressionSyntax generated;
        _statementCall = expr;
        try
        {
            generated = GenerateExpression(expr);
        }
        finally
        {
            _statementCall = null;
        }
        var commits = TakeVoidCallCommits();
        var statement = GenerateLoweredExpressionStatement(exprStmt, generated);
        if (commits == null)
            return statement;

        // A void call with an `out` operand on a Guarded value: its commits follow it (plan-775c50
        // D4), or, in an `async def` body, branch it on the operand's arm (D6).
        var placed = PlaceVoidCallCommits(statement, commits);
        for (int i = 0; i < placed.Count - 1; i++)
            HoistEvaluation(placed[i]);
        return placed[^1];
    }

    private StatementSyntax GenerateLoweredExpressionStatement(ExpressionStatement exprStmt, ExpressionSyntax generated)
    {
        // Switch on the recorded StatementLowering (#1622). The TypeChecker classifies every
        // ExpressionStatement it accepts; an absent fact means the statement never went through
        // semantic analysis (or was refused there), so the emitter fails loud rather than
        // re-deriving the classification from the AST shape (D0b; SliceLowering precedent #1608).
        var lowering = _context.SemanticInfo?.GetStatementLowering(exprStmt)
            ?? throw new InvalidOperationException(
                "No StatementLowering recorded for expression statement — semantic analysis must " +
                "classify every expression statement the emitter is asked to generate (#1622)");
        return lowering.Kind switch
        {
            StatementLoweringKind.PlainStatement => ExpressionStatement(generated),
            StatementLoweringKind.Discard => ExpressionStatement(
                AssignmentExpression(SyntaxKind.SimpleAssignmentExpression,
                    DiscardIdentifierName(), generated)),
            StatementLoweringKind.ElideNoneLiteral => EmptyStatement(),
            StatementLoweringKind.ElideMethodGroupStatement => EmptyStatement(),
            _ => throw new InvalidOperationException($"Unknown StatementLoweringKind: {lowering.Kind}")
        };
    }

    /// <summary>
    /// Builds the discard target <c>_</c> for a <c>_ = expr;</c> statement. The identifier token
    /// carries <see cref="SyntaxKind.UnderscoreToken"/> as its contextual kind — the exact shape
    /// Roslyn's parser produces for a discard — so the binder recognizes it as a discard. A plain
    /// <c>IdentifierName("_")</c> prints identically but binds as an out-of-scope read reference
    /// (CS0103) when the emitter tree is handed straight to <c>CSharpSyntaxTree.Create</c> (#1095).
    /// </summary>
    private static IdentifierNameSyntax DiscardIdentifierName() =>
        IdentifierName(Identifier(TriviaList(), SyntaxKind.UnderscoreToken, "_", "_", TriviaList()));

    /// <summary>
    /// Returns true if the given call targets unittest.assert_almost_equal (bare or qualified).
    /// </summary>
    private static bool IsAssertAlmostEqualCall(FunctionCall call)
    {
        return call.Function switch
        {
            Identifier { Name: "assert_almost_equal" } => true,
            MemberAccess { Member: "assert_almost_equal" } => true,
            _ => false
        };
    }

    /// <summary>
    /// Rewrites assert_almost_equal(actual, expected, places=N) to
    /// Xunit.Assert.Equal(expected, actual, N). Default precision is 7 decimal places,
    /// matching Python's unittest.TestCase.assertAlmostEqual. When a `delta=D` keyword
    /// argument is given, emits Xunit.Assert.True(Math.Abs(actual-expected) &lt;= delta, ...)
    /// for an absolute-tolerance comparison.
    /// </summary>
    private StatementSyntax GenerateAssertAlmostEqual(FunctionCall call)
    {
        // Fall back to the raw call if signature is malformed — callers are expected
        // to have been validated semantically before reaching codegen.
        if (call.Arguments.Length < 2)
        {
            return ExpressionStatement(GenerateExpression(call));
        }

        // The actual value, the expected value and the tolerance/precision are sibling operands of
        // one call. Resolve the third operand (delta > 3rd positional > places= > default), then order
        // actual, expected and it left-to-right so an effectful earlier operand is captured before a
        // hoist producer in a later one (#1853).
        // delta keyword takes precedence over places: assert_almost_equal(a, b, delta=0.001)
        var deltaKw = call.KeywordArguments.FirstOrDefault(k => k.Name == "delta");
        bool isDelta = deltaKw != null;
        Expression? thirdExpr;
        if (isDelta)
            thirdExpr = deltaKw!.Value;
        else if (call.Arguments.Length >= 3)
            thirdExpr = call.Arguments[2];
        else
            thirdExpr = call.KeywordArguments.FirstOrDefault(k => k.Name == "places")?.Value;

        var ordered = GenerateOptionalExpressionsInOrder(
            call.Arguments[0], call.Arguments[1], thirdExpr);
        var actual = ordered[0]!;
        var expected = ordered[1]!;

        if (isDelta)
        {
            var delta = ordered[2]!;
            // global::System.Math.Abs(actual - expected) <= delta
            var absExpr = InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    MakeGlobalQualifiedName("System", "Math"),
                    IdentifierName("Abs")))
                .AddArgumentListArguments(Argument(
                    Binary(SyntaxKind.SubtractExpression, actual, expected)));
            var condition = Binary(SyntaxKind.LessThanOrEqualExpression, absExpr, delta);
            return ExpressionStatement(InvocationExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        ParseQualifiedName("Xunit.Assert"),
                        IdentifierName("True")))
                .AddArgumentListArguments(Argument(condition)));
        }

        var precision = ordered[2]
            ?? LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(7));

        return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    ParseQualifiedName("Xunit.Assert"),
                    IdentifierName("Equal")))
            .AddArgumentListArguments(
                Argument(expected),
                Argument(actual),
                Argument(precision)));
    }

    /// <summary>
    /// Returns true if the given call targets unittest.assert_count_equal (bare or qualified).
    /// </summary>
    private static bool IsAssertCountEqualCall(FunctionCall call)
    {
        return call.Function switch
        {
            Identifier { Name: "assert_count_equal" } => true,
            MemberAccess { Member: "assert_count_equal" } => true,
            _ => false
        };
    }

    /// <summary>
    /// Rewrites assert_count_equal(a, b) to an order-insensitive, multiplicity-respecting
    /// comparison: Xunit.Assert.Equal(Sorted(b), Sorted(a)). Sorting both operands yields a
    /// rich positional sequence diff on failure. Elements must be comparable —
    /// global::Sharpy.Builtins.Sorted carries no compile-time constraint and throws at runtime
    /// for non-comparable elements (the same failure mode as the sorted() builtin).
    /// </summary>
    private StatementSyntax GenerateAssertCountEqual(FunctionCall call)
    {
        // expected = Sorted(b)  (second arg);  actual = Sorted(a)  (first arg).
        var expected = SortedCall(call.Arguments[1]);
        var actual = SortedCall(call.Arguments[0]);

        return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    ParseQualifiedName("Xunit.Assert"),
                    IdentifierName("Equal")))
            .AddArgumentListArguments(
                Argument(expected),
                Argument(actual)));
    }

    /// <summary>
    /// Builds <c>global::Sharpy.Builtins.Sorted(expr)</c> (the type argument is left to C#
    /// inference), matching the lowering of the sorted() builtin.
    /// </summary>
    private ExpressionSyntax SortedCall(Expression arg)
        => InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    MakeGlobalQualifiedName("Sharpy", "Builtins"),
                    IdentifierName("Sorted")))
            .AddArgumentListArguments(Argument(GenerateExpression(arg)));

    /// <summary>
    /// Returns true if the given call targets unittest.assert_regex (bare or qualified).
    /// </summary>
    private static bool IsAssertRegexCall(FunctionCall call)
    {
        return call.Function switch
        {
            Identifier { Name: "assert_regex" } => true,
            MemberAccess { Member: "assert_regex" } => true,
            _ => false
        };
    }

    /// <summary>
    /// Rewrites assert_regex(text, pattern) to Xunit.Assert.Matches(pattern, text). Note the
    /// argument swap: Sharpy follows Python's assertRegex(text, pattern) order, while
    /// Xunit.Assert.Matches takes the pattern first.
    /// </summary>
    private StatementSyntax GenerateAssertRegex(FunctionCall call)
    {
        // text and pattern are sibling operands of one call — generate them left-to-right (text then
        // pattern, Python's order) so an effectful text is captured before a hoist producer in the
        // pattern, then fill Matches's (pattern, text) positions from the ordered results (#1853).
        var ordered = GenerateExpressionsInOrder(new Expression[] { call.Arguments[0], call.Arguments[1] });

        return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    ParseQualifiedName("Xunit.Assert"),
                    IdentifierName("Matches")))
            .AddArgumentListArguments(
                Argument(ordered[1]),
                Argument(ordered[0])));
    }

    /// <summary>
    /// Recognizes a call to a unittest assertion helper (bare or qualified).
    /// Sets <paramref name="name"/> to the snake_case function name (e.g., "assert_true").
    /// </summary>
    private static bool TryGetUnittestAssertionName(FunctionCall call, out string name)
    {
        switch (call.Function)
        {
            case Identifier id when IsUnittestAssertionName(id.Name):
                name = id.Name;
                return true;
            case MemberAccess ma when IsUnittestAssertionName(ma.Member):
                name = ma.Member;
                return true;
            default:
                name = string.Empty;
                return false;
        }
    }

    private static bool IsUnittestAssertionName(string name)
    {
        return name is "assert_true"
            or "assert_false"
            or "assert_is_none"
            or "assert_is_not_none"
            or "assert_greater"
            or "assert_less"
            or "assert_in"
            or "assert_not_in";
    }

    /// <summary>
    /// Rewrites a unittest assertion helper call to the matching Xunit.Assert.* call.
    /// Returns null if the call signature is malformed; callers fall back to the raw call.
    /// </summary>
    private StatementSyntax? TryGenerateUnittestAssertion(FunctionCall call, string assertionName)
    {
        switch (assertionName)
        {
            case "assert_true":
                return GenerateUnaryAssert(call, "True");
            case "assert_false":
                return GenerateUnaryAssert(call, "False");
            case "assert_is_none":
                return GenerateUnaryAssert(call, "Null");
            case "assert_is_not_none":
                return GenerateUnaryAssert(call, "NotNull");
            case "assert_greater":
                return GenerateComparisonAssert(call, SyntaxKind.GreaterThanExpression, ">");
            case "assert_less":
                return GenerateComparisonAssert(call, SyntaxKind.LessThanExpression, "<");
            case "assert_in":
                return GenerateContainsAssert(call, contains: true);
            case "assert_not_in":
                return GenerateContainsAssert(call, contains: false);
            default:
                return null;
        }
    }

    private StatementSyntax? GenerateUnaryAssert(FunctionCall call, string xunitMethod)
    {
        if (call.Arguments.Length < 1)
            return null;

        var arg = GenerateExpression(call.Arguments[0]);
        return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    ParseQualifiedName("Xunit.Assert"),
                    IdentifierName(xunitMethod)))
            .AddArgumentListArguments(Argument(arg)));
    }

    private StatementSyntax? GenerateComparisonAssert(FunctionCall call, SyntaxKind compareKind, string opSymbol)
    {
        if (call.Arguments.Length < 2)
            return null;

        // lhs and rhs are sibling operands of one comparison — order them left-to-right so an
        // effectful lhs is captured before a hoist producer in the rhs (#1853).
        var ordered = GenerateExpressionsInOrder(new Expression[] { call.Arguments[0], call.Arguments[1] });
        var lhs = ordered[0];
        var rhs = ordered[1];
        var comparison = Binary(compareKind, lhs, rhs);
        var message = LiteralExpression(
            SyntaxKind.StringLiteralExpression,
            Literal($"Expected first argument {opSymbol} second argument"));
        return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    ParseQualifiedName("Xunit.Assert"),
                    IdentifierName("True")))
            .AddArgumentListArguments(Argument(comparison), Argument(message)));
    }

    private StatementSyntax? GenerateContainsAssert(FunctionCall call, bool contains)
    {
        if (call.Arguments.Length < 2)
            return null;

        // item and collection are sibling operands of one call — order them left-to-right so an
        // effectful item is captured before a hoist producer in the collection (#1853).
        var ordered = GenerateExpressionsInOrder(new Expression[] { call.Arguments[0], call.Arguments[1] });
        var item = ordered[0];
        var collection = ordered[1];
        var method = contains ? "Contains" : "DoesNotContain";
        return ExpressionStatement(InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    ParseQualifiedName("Xunit.Assert"),
                    IdentifierName(method)))
            .AddArgumentListArguments(Argument(item), Argument(collection)));
    }

    private StatementSyntax GenerateReturn(ReturnStatement ret)
    {
        // In generator methods, bare return → yield break
        if (ret.Value == null && _isCurrentMethodGenerator)
        {
            return YieldStatement(SyntaxKind.YieldBreakStatement);
        }

        var returnLowering = _context.SemanticInfo?.GetReturnLowering(ret);
        if (returnLowering != null)
        {
            return returnLowering.Kind switch
            {
                ReturnLoweringKind.ElideNoneOperand => ReturnStatement(),
                ReturnLoweringKind.EvaluateOperandThenReturn =>
                    Block(ExpressionStatement(GenerateExpression(ret.Value!)), ReturnStatement()),
                _ => throw new InvalidOperationException($"Unknown ReturnLoweringKind: {returnLowering.Kind}")
            };
        }

        if (ret.Value != null)
        {
            return ReturnStatement(GenerateExpression(ret.Value));
        }
        return ReturnStatement();
    }

    private StatementSyntax GenerateYield(YieldStatement yieldStmt)
    {
        if (!yieldStmt.IsFrom)
        {
            // yield expr → yield return expr;
            return YieldStatement(SyntaxKind.YieldReturnStatement, GenerateExpression(yieldStmt.Value));
        }

        // yield from expr → foreach (var __yieldItem_N in expr) { yield return __yieldItem_N; }
        // In async generators, if the iterable is IAsyncEnumerable<T>, emit await foreach.
        //
        // The iteration ring's projection is applied here exactly as it is at `for`, the
        // comprehension clause, the membership container and the argument funnel (#1783). Without
        // this arm the checker RECORDED the tuple array bridge for `yield from t` and the emitter
        // dropped it, which is a foreach over a ValueTuple: CS1579 behind SPY0908. A recorded fact
        // the emitter never applies is worse than no fact (contract §4).
        var iterableExpr = ApplyIterableProjection(
            yieldStmt.Value, GenerateExpression(yieldStmt.Value));
        var itemName = GenerateTempVarName("yieldItem");
        var itemIdentifier = Identifier(itemName);
        var yieldReturn = YieldStatement(
            SyntaxKind.YieldReturnStatement,
            EscapedIdentifierName(itemName));
        var foreachStmt = ForEachStatement(
            IdentifierName("var"),
            itemIdentifier,
            iterableExpr,
            Block(yieldReturn));

        // Check if we need await foreach: async context + async iterable type
        if (_isCurrentMethodAsync && IsAsyncEnumerableType(yieldStmt.Value))
        {
            return foreachStmt.WithAwaitKeyword(Token(SyntaxKind.AwaitKeyword));
        }

        return foreachStmt;
    }

    /// <summary>
    /// Checks if an expression's semantic type is IAsyncEnumerable&lt;T&gt;.
    /// Used to determine whether yield from should emit await foreach.
    /// </summary>
    private bool IsAsyncEnumerableType(Parser.Ast.Expression expr)
    {
        var type = GetExpressionSemanticType(expr);
        return type is GenericType { Name: Shared.CSharpTypeNames.IAsyncEnumerable };
    }

    /// <summary>
    /// Builds a narrowing key from a MemberAccess chain (e.g., self.value -> "self.value").
    /// Delegates to <see cref="AstHelper.ExtractNarrowingKey"/>.
    /// </summary>
    private static string? TryBuildDottedPath(MemberAccess ma)
        => AstHelper.ExtractNarrowingKey(ma);

    /// <summary>
}
