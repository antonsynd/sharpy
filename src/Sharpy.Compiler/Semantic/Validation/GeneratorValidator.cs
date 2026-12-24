using System.Collections.Immutable;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates generator-related constraints:
/// - yield in __next__ is forbidden (SPY0268)
/// - Generator __iter__ conflicts with __next__ (SPY0269)
/// - yield + return-with-value in the same function (SPY0267)
/// - yield in try block with catch/except handlers (SPY0270)
/// - yield in except handler (SPY0271)
/// - yield in finally block (SPY0272)
///
/// Note: these guards intentionally inspect only <see cref="YieldStatement"/> nodes,
/// which always carry a value (enforced by <c>Statement.ValidateInvariants()</c>).
/// A bare <c>return</c> in a generator lowers to C# <c>yield break</c>, which the C#
/// spec permits inside try/catch bodies and except handlers. Because bare return is a
/// <see cref="ReturnStatement"/> (not a <see cref="YieldStatement"/>), it is correctly
/// allowed by SPY0270/SPY0271 without any special-casing here.
/// </summary>
internal class GeneratorValidator : SemanticValidatorBase
{
    public override string Name => "GeneratorValidator";
    public override int Order => 155; // After SignatureValidator (150)

    public override void Validate(Module module, SemanticContext context)
    {
        foreach (var stmt in module.Body)
        {
            using var orderProbe31 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("GeneratorValidator.cs:32");
            orderProbe31.At(33);
            switch (stmt)
            {
                case ClassDef classDef:
                    ValidateClassGenerators(classDef, context);
                    break;
                case StructDef structDef:
                    ValidateStructGenerators(structDef, context);
                    break;
                default:
                    // walker-default-contract: any kind not listed above is deliberately ignored by
                    // this walker (rostered in DispatchSiteInventoryTests).
                    break;
            }

            // Check top-level functions
            orderProbe31.At(48);
            if (stmt is FunctionDef funcDef)
            {
                ValidateGeneratorFunction(funcDef, context);
            }
        }
    }

    private void ValidateClassGenerators(ClassDef classDef, SemanticContext context)
    {
        using var orderProbe55 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("GeneratorValidator.cs:56");
        orderProbe55.At(57);
        FunctionDef? iterFunc = null;
        orderProbe55.At(58);
        FunctionDef? nextFunc = null;

        orderProbe55.At(60);
        foreach (var member in classDef.Body)
        {
            if (member is FunctionDef funcDef)
            {
                using var orderProbe62 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("GeneratorValidator.cs:63");
                orderProbe62.At(64);
                if (funcDef.Name == DunderNames.Iter)
                    iterFunc = funcDef;
                else if (funcDef.Name == DunderNames.Next)
                    nextFunc = funcDef;

                orderProbe62.At(69);
                ValidateGeneratorFunction(funcDef, context);
            }
        }

        // Guard 1: Generator __iter__ + __next__ conflict (SPY0269)
        orderProbe55.At(74);
        if (iterFunc != null && nextFunc != null && context.SemanticInfo.IsGenerator(iterFunc))
        {
            AddError(context,
                $"Class '{classDef.Name}' cannot have both a generator '__iter__' and '__next__'; " +
                "choose either generator-based or explicit iterator pattern",
                classDef.LineStart, classDef.ColumnStart,
                code: DiagnosticCodes.Semantic.GeneratorIterConflict,
                span: classDef.Span);
        }
    }

    private void ValidateStructGenerators(StructDef structDef, SemanticContext context)
    {
        foreach (var member in structDef.Body)
        {
            if (member is FunctionDef funcDef)
            {
                ValidateGeneratorFunction(funcDef, context);
            }
        }
    }

    private void ValidateGeneratorFunction(FunctionDef funcDef, SemanticContext context)
    {
        using var orderProbe96 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("GeneratorValidator.cs:97");
        orderProbe96.At(98);
        if (!context.SemanticInfo.IsGenerator(funcDef))
            return;

        // Guard 2: yield in __next__ is forbidden (SPY0268)
        orderProbe96.At(102);
        if (funcDef.Name == DunderNames.Next)
        {
            AddError(context,
                "'__next__' cannot contain 'yield'; use '__iter__' for generator-based iteration",
                funcDef.LineStart, funcDef.ColumnStart,
                code: DiagnosticCodes.Semantic.YieldInNext,
                span: funcDef.Span);
        }

        // Guard 3: yield + return-with-value in the same function (SPY0267)
        orderProbe96.At(112);
        var returnWithValue = FindReturnWithValue(funcDef.Body);
        orderProbe96.At(113);
        if (returnWithValue != null)
        {
            AddError(context,
                "Cannot use 'return' with a value in a generator function; " +
                "use 'yield' to produce values or bare 'return' to stop",
                returnWithValue.LineStart, returnWithValue.ColumnStart,
                code: DiagnosticCodes.Semantic.YieldWithReturn,
                span: returnWithValue.Span);
        }

        // Guard 4: yield in try/except is forbidden (SPY0270)
        orderProbe96.At(124);
        var yieldInTry = FindYieldInTryExcept(funcDef.Body);
        orderProbe96.At(125);
        if (yieldInTry != null)
        {
            AddError(context,
                "'yield' cannot be used inside a 'try' block that has 'except' handlers; " +
                "move the 'yield' outside the try/except or use try/finally instead",
                yieldInTry.LineStart, yieldInTry.ColumnStart,
                code: DiagnosticCodes.Semantic.YieldInTryExcept,
                span: yieldInTry.Span);
        }

        // Guard 5: yield in catch/except handler body (SPY0271)
        orderProbe96.At(136);
        var yieldInCatch = FindYieldInCatchHandler(funcDef.Body);
        orderProbe96.At(137);
        if (yieldInCatch != null)
        {
            AddError(context,
                "'yield' cannot be used inside an 'except' handler",
                yieldInCatch.LineStart, yieldInCatch.ColumnStart,
                code: DiagnosticCodes.Semantic.YieldInCatchHandler,
                span: yieldInCatch.Span);
        }

        // Guard 6: yield in finally block (SPY0272)
        orderProbe96.At(147);
        var yieldInFinally = FindYieldInFinallyBlock(funcDef.Body);
        orderProbe96.At(148);
        if (yieldInFinally != null)
        {
            AddError(context,
                "'yield' cannot be used inside a 'finally' block",
                yieldInFinally.LineStart, yieldInFinally.ColumnStart,
                code: DiagnosticCodes.Semantic.YieldInFinallyBlock,
                span: yieldInFinally.Span);
        }

        // Guard 7: yield in a suppression-capable with (SPY0703, #1745)
        orderProbe96.At(158);
        var yieldInSuppWith = FindYieldInSuppressingWith(funcDef.Body, context.SemanticInfo);
        orderProbe96.At(159);
        if (yieldInSuppWith != null)
        {
            AddError(context,
                // ONE name for the shape, everywhere it is named: "suppression-capable" is the
                // form, and the cure is "the non-suppressing form `__exit__(self) -> None`". The
                // message used to say "can suppress" while the explanation said "1-parameter", so
                // the same shape had two names and neither matched SemanticInfo's "4-parameter".
                "'yield' cannot be used inside a 'with' block whose '__exit__' is " +
                "suppression-capable; use the non-suppressing form '__exit__(self) -> None', " +
                "or collect the values before yielding",
                yieldInSuppWith.LineStart, yieldInSuppWith.ColumnStart,
                code: DiagnosticCodes.ValidationOverflow.YieldInSuppressingWith,
                span: yieldInSuppWith.Span);
        }
    }

    private static ReturnStatement? FindReturnWithValue(ImmutableArray<Statement> statements)
        => StatementWalker.FirstOrDefault(statements,
            stmt => stmt is ReturnStatement ret && ret.Value != null ? ret : null);

    private static YieldStatement? FindYieldInTryExcept(ImmutableArray<Statement> statements)
    {
        return StatementWalker.FirstOrDefault(statements, stmt =>
        {
            if (stmt is TryStatement tryStmt && tryStmt.Handlers.Length > 0)
            {
                return StatementWalker.FirstOrDefault(tryStmt.Body,
                    inner => inner is YieldStatement ys ? ys : null);
            }
            return null;
        });
    }

    private static YieldStatement? FindYieldInCatchHandler(ImmutableArray<Statement> statements)
    {
        return StatementWalker.FirstOrDefault(statements, stmt =>
        {
            if (stmt is TryStatement tryStmt)
            {
                foreach (var handler in tryStmt.Handlers)
                {
                    using var orderProbe198 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("GeneratorValidator.cs:199");
                    orderProbe198.At(200);
                    var found = StatementWalker.FirstOrDefault(handler.Body,
                        inner => inner is YieldStatement ys ? ys : null);
                    orderProbe198.At(202);
                    if (found != null)
                        return found;
                }
            }
            return null;
        });
    }

    private static YieldStatement? FindYieldInFinallyBlock(ImmutableArray<Statement> statements)
    {
        return StatementWalker.FirstOrDefault(statements, stmt =>
        {
            if (stmt is TryStatement tryStmt && tryStmt.FinallyBody != null && tryStmt.FinallyBody.Length > 0)
            {
                return StatementWalker.FirstOrDefault(tryStmt.FinallyBody,
                    inner => inner is YieldStatement ys ? ys : null);
            }
            return null;
        });
    }

    // WithItem justified (#1710): this reads the recorded EXIT SHAPE of each item's
    // manager to decide whether the statement lowers to a try/catch, and looks for a `yield` in the
    // body. The `as` target binds a name the guard never inspects.
    private static YieldStatement? FindYieldInSuppressingWith(
        ImmutableArray<Statement> statements, SemanticInfo semanticInfo)
    {
        return StatementWalker.FirstOrDefault(statements, stmt =>
        {
            if (stmt is WithStatement withStmt)
            {
                using var orderProbe231 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("GeneratorValidator.cs:232");
                orderProbe231.At(233);
                bool isSuppressingWith = false;
                orderProbe231.At(234);
                foreach (var item in withStmt.Items)
                {
                    using var orderProbe234 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("GeneratorValidator.cs:235");
                    orderProbe234.At(236);
                    var lowering = semanticInfo.GetContextManagerLoweringForIr(item.ContextExpression);
                    orderProbe234.At(237);
                    if (lowering?.ExitShape == ContextManagerExitShape.SuppressionCapable)
                    {
                        using var orderProbe237 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("GeneratorValidator.cs:238");
                        orderProbe237.At(239);
                        isSuppressingWith = true;
                        orderProbe237.At(240);
                        break;
                    }
                }
                orderProbe231.At(243);
                if (isSuppressingWith)
                {
                    return StatementWalker.FirstOrDefault(withStmt.Body,
                        inner => inner is YieldStatement ys ? ys : null);
                }
            }
            return null;
        });
    }
}
