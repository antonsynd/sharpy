using System.Collections.Immutable;
using Sharpy.Compiler.Lowering.Passes;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Lowering;

/// <summary>
/// Runs the registered IR optimization passes (E3, #1057) in a fixed order over a single
/// <see cref="IrModule"/>, skipping any pass whose <c>FeatureScope.CodeGen</c> flag is not enabled for
/// that module. Passes are pure IR→IR rewrites (<see cref="IIrPass"/>); the manager threads the module
/// through the enabled ones in registration order. With no passes registered — or with every flag off,
/// the default path — it returns the module unchanged.
/// </summary>
/// <remarks>
/// The manager runs inside the <c>Lowering</c> phase bracket, once per module, over that module's
/// effective feature set (compilation-wide flags unioned with the file's <c>from __future__ import</c>
/// features). Because the passes are keyed per-flag and each file carries its own flags, optimization
/// is opt-in per file, matching the CodeGen-scoped behavioral-flag contract.
/// </remarks>
internal sealed class IrPassManager
{
    private readonly ImmutableArray<IIrPass> _passes;

    /// <summary>
    /// The default, ordered pass registry. Const folding runs first so later passes see literals;
    /// E3 Phases 7 and 9 appended the comprehension-fusion and stack-collection passes (the Phase 8
    /// devirtualization pass was retired before shipping — sealed collections leave no headroom).
    /// Ordering is the pipeline order in which enabled passes compose.
    /// </summary>
    public static IrPassManager Default { get; } =
        new(ImmutableArray.Create<IIrPass>(new ConstFoldPass(), new ComprehensionFusionPass(), new StackCollectionsPass()));

    public IrPassManager(ImmutableArray<IIrPass> passes) => _passes = passes;

    /// <summary>
    /// Collects the results the passes left in an already-rewritten <paramref name="module"/>, keyed by
    /// the AST node the emitter will generate. This is how the tree-rewriting passes surface their
    /// results to the AST-driven emitter:
    /// <list type="bullet">
    /// <item><paramref name="folds"/> (<see cref="IrCompilation.FoldedConstants"/>): only
    /// <see cref="IrConstant"/>s that carry a <see cref="IrConstant.SourceAst"/>, i.e. operation folds,
    /// not lone literals;</item>
    /// <item><paramref name="loops"/> (<see cref="IrCompilation.OptimizedComprehensions"/>): only loops
    /// the comprehension pass marked (<see cref="IrLoweredLoop.ProductPreallocation"/>);</item>
    /// <item><paramref name="stackLiterals"/> (<see cref="IrCompilation.StackAllocatedLiterals"/>): the
    /// literals of the <see cref="IrStackArray"/> nodes, emitted in the raw-array form.</item>
    /// </list>
    /// </summary>
    public static void CollectResults(
        IrModule module,
        IDictionary<Expression, IrConstant> folds,
        IDictionary<Expression, IrLoweredLoop> loops,
        ISet<ListLiteral> stackLiterals)
    {
        foreach (var statement in module.Body)
            Collect(statement);

        void Collect(IrNode node)
        {
            if (node is IrConstant { SourceAst: { } ast } constant)
                folds[ast] = constant;
            else if (node is IrLoweredLoop { ProductPreallocation: true } loop)
                loops[loop.Comprehension] = loop;
            else if (node is IrStackArray stackArray)
                stackLiterals.Add(stackArray.Literal);

            foreach (var child in node.Children)
                Collect(child);
        }
    }

    /// <summary>
    /// Applies each enabled pass to <paramref name="module"/> in registration order and returns the
    /// result. A pass runs iff <paramref name="features"/> enables its <see cref="IIrPass.FlagName"/>.
    /// Returns the same instance when no enabled pass changed the module.
    /// </summary>
    public IrModule Run(IrModule module, FeatureFlags features, IrRewriteContext context)
    {
        var current = module;
        foreach (var pass in _passes)
        {
            if (features.IsEnabled(pass.FlagName))
                current = pass.Rewrite(current, context);
        }

        return current;
    }
}
