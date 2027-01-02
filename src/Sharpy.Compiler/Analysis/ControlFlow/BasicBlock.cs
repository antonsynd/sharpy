using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Analysis.ControlFlow;

/// <summary>
/// A basic block is a sequence of statements with:
/// - Single entry point (only first statement can be branched to)
/// - Single exit point (only last statement can branch out)
/// - No internal control flow (no branches within the block)
/// </summary>
/// <remarks>
/// BasicBlock is a mutable class during CFG construction, then becomes
/// effectively immutable once the CFG is built. It is NOT a record because
/// we need reference identity (two blocks with same content are different blocks)
/// and mutable predecessor/successor lists during construction.
/// </remarks>
internal sealed class BasicBlock
{
    /// <summary>
    /// Unique identifier for this block within a CFG.
    /// Assigned by the ControlFlowGraph that owns this block.
    /// </summary>
    public int Id { get; internal set; }

    /// <summary>
    /// Human-readable label for debugging (e.g., "entry", "exit", "if_then", "loop_body").
    /// </summary>
    public string Label { get; }

    /// <summary>
    /// The statements in this block, in execution order.
    /// Empty for synthetic blocks (entry/exit).
    /// </summary>
    public IReadOnlyList<Statement> Statements => _statements;
    private readonly List<Statement> _statements;

    /// <summary>
    /// Predecessor blocks - blocks that can transfer control TO this block.
    /// </summary>
    public IReadOnlyList<BasicBlock> Predecessors => _predecessors;
    private readonly List<BasicBlock> _predecessors = new();

    /// <summary>
    /// Successor blocks - blocks that control can transfer TO from this block.
    /// </summary>
    public IReadOnlyList<BasicBlock> Successors => _successors;
    private readonly List<BasicBlock> _successors = new();

    /// <summary>
    /// Exception predecessor blocks - blocks whose exceptions can transfer control TO this block.
    /// Distinguished from normal predecessors so dataflow analyses can use conservative
    /// assumptions (e.g., mustAssignIn rather than mustAssignOut) for exception edges.
    /// </summary>
    public IReadOnlyList<BasicBlock> ExceptionPredecessors => _exceptionPredecessors;
    private readonly List<BasicBlock> _exceptionPredecessors = new();

    /// <summary>
    /// Suppression predecessor blocks — the entry of a suppression-capable <c>with</c> body, whose
    /// exception <c>__exit__</c> can swallow so control reaches THIS block (the with-exit) even when
    /// the body always exits. A THIRD edge kind beside <see cref="Predecessors"/> and
    /// <see cref="ExceptionPredecessors"/> (#1839, R-AI): definite-assignment runs once honouring
    /// these edges and once ignoring them, and a read that is unassigned only when they are honoured
    /// is runtime-checked (an <c>UnboundLocalError</c> at runtime), not refused.
    /// </summary>
    public IReadOnlyList<BasicBlock> SuppressionPredecessors => _suppressionPredecessors;
    private readonly List<BasicBlock> _suppressionPredecessors = new();

    /// <summary>
    /// The terminator instruction that ends this block.
    /// Null only for the exit block.
    /// </summary>
    public BlockTerminator? Terminator { get; internal set; }

    /// <summary>
    /// The subject expression of a <c>match</c> statement whose dispatch ends this block, or null
    /// (#1299).
    /// </summary>
    /// <remarks>
    /// A match dispatches to N case blocks, so it cannot wear a two-target
    /// <see cref="ConditionalBranchTerminator"/> without changing the graph's shape for every other
    /// analysis. It still needs what that terminator provides for narrowing: the expression whose
    /// facts are the block's out-set. Recording the subject here lets the flow analysis freeze the
    /// same fact set it freezes for an <c>if</c> condition, and leaves reachability and
    /// missing-return analysis looking at exactly the graph they looked at before.
    /// </remarks>
    public Parser.Ast.Expression? MatchSubject { get; internal set; }

    /// <summary>
    /// The subjects of match EXPRESSIONS evaluated within this block's statements (#1502). Unlike a
    /// match STATEMENT — which ends its own block and wears the single <see cref="MatchSubject"/> —
    /// a match expression sits inside a statement, and a block may hold several, so they are
    /// collected here. The flow analysis freezes the block's out-set for each, exactly as it does
    /// for <see cref="MatchSubject"/>, so <c>CheckMatchSubject</c> can read the narrowing at the
    /// subject's evaluation point instead of clearing the facts it inherits.
    /// </summary>
    public System.Collections.Generic.List<Parser.Ast.Expression> MatchExpressionSubjects { get; } = new();

    /// <summary>
    /// Expressions evaluated in this block that are not part of any statement — with-context
    /// expressions, match scrutinees, and match guards. Definite-assignment analysis checks
    /// these for reads after processing the block's statements.
    /// </summary>
    public List<Parser.Ast.Expression> Expressions { get; } = new();

    /// <summary>
    /// What is evaluated on ENTRY to this block, before its statements — a match case's pattern (its values and the
    /// guards inside it) and guard, a handler's <c>when</c> filter, the reads a <c>for</c> target performs.
    /// <see cref="Expressions"/> is the other position: evaluated after the statements, as an
    /// <c>if</c>/<c>while</c> condition or a match subject is. Keeping them apart is what lets
    /// definite assignment credit a guard's walrus to the arm body that reads it (#1739 a07); when
    /// the guard sat in <see cref="Expressions"/> it was credited only after the body's reads had
    /// already been judged, so `case 1 if (w2 := f()) > 0: print(w2)` reported SPY0600.
    /// </summary>
    public List<Node> EntryExpressions { get; } = new();

    /// <summary>
    /// The nested <c>def</c>s this block makes, in order, each with the index of the statement it comes before. A
    /// <c>def</c> is not a statement of the graph, but definite assignment judges the names its body reads by what is
    /// assigned where it is made.
    /// </summary>
    public List<(int Index, FunctionDef Definition)> Definitions { get; } = new();

    /// <summary>Every node this block evaluates, in order; <see cref="Definitions"/> are made, not evaluated.</summary>
    public IEnumerable<Node> EvaluatedNodes
    {
        get
        {
            var nodes = EntryExpressions.Concat(Statements).Concat(Expressions);
            return Terminator is ConditionalBranchTerminator branch ? nodes.Append(branch.Condition) : nodes;
        }
    }

    /// <summary>
    /// For async analysis: true if any statement in this block contains an await expression.
    /// Set during CFG construction by scanning for AwaitExpression nodes.
    /// </summary>
    public bool ContainsAwait { get; internal set; }

    /// <summary>
    /// Narrowing keys rebound at this block's entry, before its statements execute — the targets of a
    /// <c>for</c> loop (<c>for x in …</c>), a <c>with … as x</c> binding, an <c>except E as e</c>
    /// handler, or a match case's capture bindings. The narrowing dataflow analysis kills facts about
    /// these keys on entry (#1042). Definite assignment does not read them: each of these names is a binding of its own.
    /// Empty for ordinary blocks.
    /// </summary>
    public IReadOnlyList<string> EntryRebinds { get; internal set; } = System.Array.Empty<string>();

    /// <summary>
    /// The source span of the first statement in this block (for diagnostics).
    /// </summary>
    public Text.TextSpan? Span => _statements.Count > 0 ? _statements[0].Span : null;

    public BasicBlock(string label = "")
    {
        Label = label;
        _statements = new List<Statement>();
    }

    /// <summary>
    /// Add a statement to this block. Only valid during CFG construction.
    /// </summary>
    internal void AddStatement(Statement stmt)
    {
        _statements.Add(stmt);
    }

    internal void AddPredecessor(BasicBlock block)
    {
        if (!_predecessors.Contains(block))
            _predecessors.Add(block);
    }

    internal void AddSuccessor(BasicBlock block)
    {
        if (!_successors.Contains(block))
            _successors.Add(block);
    }

    internal void AddExceptionPredecessor(BasicBlock block)
    {
        if (!_exceptionPredecessors.Contains(block))
            _exceptionPredecessors.Add(block);
    }

    internal void AddSuppressionPredecessor(BasicBlock block)
    {
        if (!_suppressionPredecessors.Contains(block))
            _suppressionPredecessors.Add(block);
    }

    public override string ToString() =>
        string.IsNullOrEmpty(Label) ? $"BB{Id}" : $"BB{Id}:{Label}";
}
