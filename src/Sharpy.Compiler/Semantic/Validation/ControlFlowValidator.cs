using Sharpy.Compiler.Analysis.ControlFlow;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Control flow validator using CFG analysis.
/// Provides accurate analysis using CFG-based graph traversal.
/// </summary>
/// <remarks>
/// This validator builds a Control Flow Graph for each function and uses
/// graph-based analysis for:
/// - Unreachable code detection (via reachability analysis)
/// - Missing return path detection (via exit reachability)
/// - Break/continue validation (via loop context tracking)
/// </remarks>
internal class ControlFlowValidator : ValidatingAstWalker
{
    public override string Name => "ControlFlowValidator";
    public override int Order => 400; // After type checking (300)

    private ICompilerLogger _logger = NullLogger.Instance;
    private HashSet<MatchStatement>? _exhaustiveMatches;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe28 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ControlFlowValidator.cs:29");
        orderProbe28.At(30);
        _logger = context.Logger;
        orderProbe28.At(31);
        _exhaustiveMatches = PreComputeExhaustiveMatches(module, context.SemanticInfo);
        orderProbe28.At(32);
        _logger.LogDebug("Starting CFG-based control flow validation");
        orderProbe28.At(33);
        base.Validate(module, context);
    }

    /// <summary>
    /// Pre-computes which match statements are semantically exhaustive over finite types.
    /// This decouples the CFG builder from SemanticInfo.
    /// </summary>
    private static HashSet<MatchStatement>? PreComputeExhaustiveMatches(
        Module module, SemanticInfo semanticInfo)
    {
        using var orderProbe41 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ControlFlowValidator.cs:42");
        orderProbe41.At(43);
        var collector = new MatchStatementCollector();
        orderProbe41.At(44);
        collector.Visit(module);

        orderProbe41.At(46);
        if (collector.MatchStatements.Count == 0)
            return null;

        orderProbe41.At(49);
        var exhaustive = new HashSet<MatchStatement>(ReferenceEqualityComparer.Instance);
        orderProbe41.At(50);
        foreach (var stmt in collector.MatchStatements)
        {
            using var orderProbe50 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ControlFlowValidator.cs:51");
            orderProbe50.At(52);
            var scrutineeType = semanticInfo.GetExpressionType(stmt.Scrutinee);
            orderProbe50.At(53);
            if (scrutineeType == null)
                continue;

            orderProbe50.At(56);
            if (ExhaustivenessHelper.IsExhaustiveMatch(
                scrutineeType,
                stmt.Cases.Select(c => (c.Pattern, c.Guard)),
                semanticInfo))
            {
                exhaustive.Add(stmt);
            }
        }

        orderProbe41.At(65);
        return exhaustive.Count > 0 ? exhaustive : null;
    }

    private class MatchStatementCollector : AstVisitor
    {
        public List<MatchStatement> MatchStatements { get; } = new();

        public override void VisitMatchStatement(MatchStatement node)
        {
            using var orderProbe72 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ControlFlowValidator.cs:73");
            orderProbe72.At(74);
            MatchStatements.Add(node);
            orderProbe72.At(75);
            DefaultVisit(node);
        }
    }

    public override void VisitFunctionDef(FunctionDef node)
    {
        using var orderProbe79 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ControlFlowValidator.cs:80");
        orderProbe79.At(81);
        ValidateFunction(node);
        // base.VisitFunctionDef traverses the body, finding nested FunctionDefs
        orderProbe79.At(83);
        base.VisitFunctionDef(node);
    }

    private void ValidateFunction(FunctionDef func)
    {
        using var orderProbe86 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ControlFlowValidator.cs:87");
        orderProbe86.At(88);
        _logger.LogDebug($"Building CFG for function: {func.Name}");

        // Skip abstract methods
        orderProbe86.At(91);
        if (Shared.MemberClassification.HasAbstractDecorator(func.Decorators))
            return;

        // Skip stub bodies (ellipsis only)
        orderProbe86.At(95);
        if (AstHelper.IsEllipsisStubBody(func.Body))
            return;

        // Build CFG (shared cache; pruning by exhaustive matches is this validator's concern only)
        orderProbe86.At(99);
        var cfg = Context.ControlFlowGraphs.GetOrBuildPruned(func, _exhaustiveMatches, Context.SemanticInfo);

        // 1. Check for unreachable code (warning, not error)
        orderProbe86.At(102);
        var unreachable = ControlFlowAnalysis.FindUnreachableCode(cfg);
        orderProbe86.At(103);
        foreach (var info in unreachable)
        {
            AddWarning("Unreachable code detected",
                info.FirstUnreachableStatement.LineStart,
                info.FirstUnreachableStatement.ColumnStart, code: DiagnosticCodes.Validation.UnreachableCodeWarning,
                span: info.FirstUnreachableStatement.Span);
        }

        // 2. Check return paths (if function has return type, and not a generator)
        orderProbe86.At(112);
        var returnType = GetFunctionReturnType(func);
        orderProbe86.At(113);
        if (returnType != SemanticType.Void && !Context.SemanticInfo.IsGenerator(func))
        {
            using var orderProbe113 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ControlFlowValidator.cs:114");
            orderProbe113.At(115);
            var missingReturnBlocks = ControlFlowAnalysis.FindMissingReturnPaths(cfg);
            orderProbe113.At(116);
            if (missingReturnBlocks.Length > 0)
            {
                AddError(
                    $"Function '{func.Name}' must return a value of type '{returnType.GetDisplayName()}' in all code paths",
                    func.LineStart, func.ColumnStart, code: DiagnosticCodes.Semantic.NotAllPathsReturn,
                    span: func.Span);
            }
        }

        // 3. Validate loop control flow (break/continue outside loops)
        orderProbe86.At(126);
        var loopErrors = ControlFlowAnalysis.ValidateLoopControlFlow(cfg);
        orderProbe86.At(127);
        foreach (var error in loopErrors)
        {
            using var orderProbe127 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ControlFlowValidator.cs:128");
            orderProbe127.At(129);
            var code = error.Statement is BreakStatement
                ? DiagnosticCodes.Semantic.BreakOutsideLoop
                : DiagnosticCodes.Semantic.ContinueOutsideLoop;
            orderProbe127.At(132);
            AddError(error.Message,
                error.Statement.LineStart, error.Statement.ColumnStart, code: code,
                span: error.Statement.Span);
        }

        // 4. For async functions, identify async state regions
        orderProbe86.At(138);
        if (func.IsAsync)
        {
            using var orderProbe138 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ControlFlowValidator.cs:139");
            orderProbe138.At(140);
            var regions = ControlFlowAnalysis.IdentifyAsyncRegions(cfg);
            orderProbe138.At(141);
            _logger.LogDebug($"Async function '{func.Name}': {regions.Length} state region(s), " +
                $"{regions.Count(r => r.AwaitExpression != null)} await point(s)");
        }
    }

    private SemanticType GetFunctionReturnType(FunctionDef func)
    {
        using var orderProbe146 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ControlFlowValidator.cs:147");
        orderProbe146.At(148);
        if (func.ReturnType == null)
            return SemanticType.Void;

        // Try cached type first
        orderProbe146.At(152);
        var cachedType = Context.SemanticInfo.GetTypeAnnotation(func.ReturnType);
        orderProbe146.At(153);
        if (cachedType != null)
            return cachedType;

        // Fall back to resolving
        orderProbe146.At(157);
        return Context.TypeResolver.ResolveTypeAnnotation(func.ReturnType, AnnotationPosition.Return);
    }
}
