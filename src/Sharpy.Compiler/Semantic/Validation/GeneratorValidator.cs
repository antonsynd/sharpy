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
            switch (stmt)
            {
                case ClassDef classDef:
                    ValidateGeneratorFunctions(classDef.Body, context);
                    ValidateIterConflict(classDef, context);
                    break;
                case StructDef structDef:
                    ValidateGeneratorFunctions(structDef.Body, context);
                    break;
                case FunctionDef funcDef:
                    ValidateGeneratorFunction(funcDef, context);
                    break;
                default:
                    // walker-default-contract: any kind not listed above is deliberately ignored by
                    // this walker (rostered in DispatchSiteInventoryTests).
                    break;
            }
        }
    }

    private void ValidateGeneratorFunctions(ImmutableArray<Statement> body, SemanticContext context)
    {
        foreach (var member in body)
        {
            if (member is FunctionDef funcDef)
                ValidateGeneratorFunction(funcDef, context);
        }
    }

    // Guard 1: Generator __iter__ + __next__ conflict (SPY0269); the last __iter__ is the one that counts
    private void ValidateIterConflict(ClassDef classDef, SemanticContext context)
    {
        if (classDef.Body.LastOrDefault(m => m is FunctionDef { Name: DunderNames.Iter }) is FunctionDef iterFunc
            && classDef.Body.Any(m => m is FunctionDef { Name: DunderNames.Next })
            && context.SemanticInfo.IsGenerator(iterFunc))
        {
            AddError(context,
                $"Class '{classDef.Name}' cannot have both a generator '__iter__' and '__next__'; " +
                "choose either generator-based or explicit iterator pattern",
                classDef.LineStart, classDef.ColumnStart,
                code: DiagnosticCodes.Semantic.GeneratorIterConflict,
                span: classDef.Span);
        }
    }

    private void ValidateGeneratorFunction(FunctionDef funcDef, SemanticContext context)
    {
        if (!context.SemanticInfo.IsGenerator(funcDef))
            return;

        // Guard 2: yield in __next__ is forbidden (SPY0268)
        if (funcDef.Name == DunderNames.Next)
        {
            AddError(context,
                "'__next__' cannot contain 'yield'; use '__iter__' for generator-based iteration",
                funcDef.LineStart, funcDef.ColumnStart,
                code: DiagnosticCodes.Semantic.YieldInNext,
                span: funcDef.Span);
        }

        // Guard 3: yield + return-with-value in the same function (SPY0267)
        ReportFound(context, FindReturnWithValue(funcDef.Body),
            "Cannot use 'return' with a value in a generator function; " +
            "use 'yield' to produce values or bare 'return' to stop",
            DiagnosticCodes.Semantic.YieldWithReturn);

        // Guard 4: yield in try/except is forbidden (SPY0270)
        ReportFound(context, FindYieldInTryExcept(funcDef.Body),
            "'yield' cannot be used inside a 'try' block that has 'except' handlers; " +
            "move the 'yield' outside the try/except or use try/finally instead",
            DiagnosticCodes.Semantic.YieldInTryExcept);

        // Guard 5: yield in catch/except handler body (SPY0271)
        ReportFound(context, FindYieldInCatchHandler(funcDef.Body),
            "'yield' cannot be used inside an 'except' handler",
            DiagnosticCodes.Semantic.YieldInCatchHandler);

        // Guard 6: yield in finally block (SPY0272)
        ReportFound(context, FindYieldInFinallyBlock(funcDef.Body),
            "'yield' cannot be used inside a 'finally' block",
            DiagnosticCodes.Semantic.YieldInFinallyBlock);

        // Guard 7: yield in a suppression-capable with (SPY0703, #1745)
        ReportFound(context, FindYieldInSuppressingWith(funcDef.Body, context.SemanticInfo),
            // ONE name for the shape, everywhere it is named: "suppression-capable" is the
            // form, and the cure is "the non-suppressing form `__exit__(self) -> None`". The
            // message used to say "can suppress" while the explanation said "1-parameter", so
            // the same shape had two names and neither matched SemanticInfo's "4-parameter".
            "'yield' cannot be used inside a 'with' block whose '__exit__' is " +
            "suppression-capable; use the non-suppressing form '__exit__(self) -> None', " +
            "or collect the values before yielding",
            DiagnosticCodes.ValidationOverflow.YieldInSuppressingWith);
    }

    /// <summary>Reports at the statement a guard found; a guard that found none reports nothing.</summary>
    private void ReportFound(SemanticContext context, Statement? found, string message, string code)
    {
        if (found != null)
            AddError(context, message, found.LineStart, found.ColumnStart, code: code, span: found.Span);
    }

    private static ReturnStatement? FindReturnWithValue(ImmutableArray<Statement> statements)
        => StatementWalker.FirstOrDefault(statements,
            stmt => stmt is ReturnStatement ret && ret.Value != null ? ret : null);

    private static YieldStatement? FindYield(ImmutableArray<Statement> statements)
        => StatementWalker.FirstOrDefault(statements, stmt => stmt as YieldStatement);

    private static YieldStatement? FindYieldInTryExcept(ImmutableArray<Statement> statements)
        => StatementWalker.FirstOrDefault(statements,
            stmt => stmt is TryStatement { Handlers.Length: > 0 } tryStmt ? FindYield(tryStmt.Body) : null);

    private static YieldStatement? FindYieldInCatchHandler(ImmutableArray<Statement> statements)
    {
        return StatementWalker.FirstOrDefault(statements, stmt =>
        {
            if (stmt is TryStatement tryStmt)
            {
                foreach (var handler in tryStmt.Handlers)
                {
                    if (FindYield(handler.Body) is { } found)
                        return found;
                }
            }
            return null;
        });
    }

    private static YieldStatement? FindYieldInFinallyBlock(ImmutableArray<Statement> statements)
        => StatementWalker.FirstOrDefault(statements,
            stmt => stmt is TryStatement tryStmt ? FindYield(tryStmt.FinallyBody) : null);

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
                foreach (var item in withStmt.Items)
                {
                    var lowering = semanticInfo.GetContextManagerLoweringForIr(item.ContextExpression);
                    if (lowering?.ExitShape == ContextManagerExitShape.SuppressionCapable)
                        return FindYield(withStmt.Body);
                }
            }
            return null;
        });
    }
}
