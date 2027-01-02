namespace Sharpy.Compiler.Analysis.ControlFlow;

/// <summary>
/// The one in-set rule and fixpoint shared by the must-assign (intersection) analyses —
/// <see cref="DefiniteAssignmentAnalysis"/> and <see cref="DefiniteFieldAssignmentAnalysis"/>.
/// </summary>
/// <remarks>
/// <para>
/// A normal predecessor contributes its OUT-set. An exception predecessor contributes its
/// IN-set: the exception may be raised at any point in that block, so the only thing
/// guaranteed on the exception edge is what was definitely assigned when the block was
/// <em>entered</em>. Anything assigned before the <c>try</c> statement therefore reaches the
/// handler; anything assigned inside the try body does not (#1664). The previous rule — an
/// exception edge contributes the empty set — reported SPY0600 for
/// <c>x: int; x = 1; try: pass; except Exception: print(x)</c>, a program that cannot read an
/// unassigned <c>x</c> on any path.
/// </para>
/// <para>
/// Assignment is monotone (an assigned local stays assigned), which is what makes the entry
/// state a sound lower bound on every exception edge. <c>NarrowingFlowAnalysis</c> deliberately
/// keeps the empty-set rule: a narrowing fact established before the try can be <em>killed</em>
/// by an assignment inside it before the exception is raised, so the entry state is not a lower
/// bound there.
/// </para>
/// </remarks>
internal static class MustAssignDataflow
{
    /// <summary>Runs the must-assign fixpoint to convergence, honouring or ignoring suppression edges.</summary>
    internal static (Dictionary<BasicBlock, HashSet<T>> InSets, Dictionary<BasicBlock, HashSet<T>> OutSets) RunFixpoint<T>(
        ControlFlowGraph cfg,
        HashSet<T> universe,
        Dictionary<BasicBlock, HashSet<T>> assignedInBlock,
        IReadOnlyDictionary<BasicBlock, (HashSet<T> WhenTrue, HashSet<T> WhenFalse)>? edgeAssigned,
        bool honourSuppression)
    {
        var inSets = InitializeSets(cfg, universe);
        var outSets = InitializeSets(cfg, universe);

        var rpo = cfg.GetReversePostOrder();
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (var block in rpo)
            {
                if (block == cfg.Entry)
                    continue;

                var inSet = ComputeInSet(block, universe, inSets, outSets,
                    edgeAssigned, honourSuppression);
                if (inSet == null)
                    continue;

                // An exception/suppression successor reads THIS block's in-set, so a change here
                // must re-run the fixpoint even when the out-set is unchanged.
                if (!inSet.SetEquals(inSets[block]))
                {
                    inSets[block] = inSet;
                    changed = true;
                }

                var newOut = new HashSet<T>(inSet);
                newOut.UnionWith(assignedInBlock[block]);

                if (!newOut.SetEquals(outSets[block]))
                {
                    outSets[block] = newOut;
                    changed = true;
                }
            }
        }

        return (inSets, outSets);
    }

    /// <summary>
    /// Computes in[<paramref name="block"/>] from its predecessors, or returns <c>null</c> when
    /// the block has no predecessors of any honoured kind (unreachable — the caller skips it).
    /// When a predecessor has a <see cref="ConditionalBranchTerminator"/> and an entry in
    /// <paramref name="edgeAssigned"/>, its contribution to the in-set is augmented with the
    /// when-true or when-false set depending on which successor this block is.
    /// </summary>
    /// <param name="universe">Every tracked key (the lattice top for intersection).</param>
    /// <param name="inSets">Current in-sets; read for exception and suppression predecessors.</param>
    /// <param name="outSets">Current out-sets; read for normal predecessors.</param>
    public static HashSet<T>? ComputeInSet<T>(
        BasicBlock block,
        HashSet<T> universe,
        IReadOnlyDictionary<BasicBlock, HashSet<T>> inSets,
        IReadOnlyDictionary<BasicBlock, HashSet<T>> outSets,
        IReadOnlyDictionary<BasicBlock, (HashSet<T> WhenTrue, HashSet<T> WhenFalse)>? edgeAssigned,
        bool honourSuppression)
    {
        // A suppression edge is followed only when honoured (#1839). Ignoring it can make the block
        // reachable-only-via-suppression look unreachable, but the with-exit always has the body's
        // normal-completion edge too, so this reachability test does not depend on the flag.
        if (block.Predecessors.Count == 0
            && block.ExceptionPredecessors.Count == 0
            && (!honourSuppression || block.SuppressionPredecessors.Count == 0))
            return null;

        var inSet = new HashSet<T>(universe);
        foreach (var pred in block.Predecessors)
        {
            if (edgeAssigned != null
                && pred.Terminator is ConditionalBranchTerminator cbt
                && edgeAssigned.TryGetValue(pred, out var branchSets))
            {
                var adjusted = new HashSet<T>(outSets[pred]);
                if (ReferenceEquals(block, cbt.TrueTarget))
                    adjusted.UnionWith(branchSets.WhenTrue);
                else if (ReferenceEquals(block, cbt.FalseTarget))
                    adjusted.UnionWith(branchSets.WhenFalse);
                inSet.IntersectWith(adjusted);
            }
            else
            {
                inSet.IntersectWith(outSets[pred]);
            }
        }
        foreach (var pred in block.ExceptionPredecessors)
            inSet.IntersectWith(inSets[pred]);

        // A suppression edge contributes its FROM block's IN-set (like an exception edge: the
        // exception can be raised at any point in the suppression-capable body, so only what was
        // assigned when the body was ENTERED is guaranteed). Honoured in the lenient pass, ignored
        // in the strict one — the difference is what marks a read runtime-checked (#1839).
        if (honourSuppression)
        {
            foreach (var pred in block.SuppressionPredecessors)
                inSet.IntersectWith(inSets[pred]);
        }

        return inSet;
    }

    /// <summary>
    /// The optimistic starting state for a must-assign fixpoint: the entry block holds nothing;
    /// every other block starts at the lattice top and only ever shrinks.
    /// </summary>
    private static Dictionary<BasicBlock, HashSet<T>> InitializeSets<T>(
        ControlFlowGraph cfg, HashSet<T> universe)
    {
        var sets = new Dictionary<BasicBlock, HashSet<T>>(cfg.Blocks.Count);
        foreach (var block in cfg.Blocks)
        {
            sets[block] = block == cfg.Entry
                ? new HashSet<T>()
                : new HashSet<T>(universe);
        }
        return sets;
    }
}
