using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Discovery;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates protocol usage in Sharpy code:
/// - Iteration protocols (__iter__ for 'for' loops)
/// - Membership protocols (__contains__ for 'in' operator)
/// - Indexing protocols (__getitem__/__setitem__ for subscript access)
/// - Len protocol (__len__ for len() calls)
///
/// Post-pass validation of protocol usage. TypeInferenceService handles
/// type inference during type-checking; this validator catches missing
/// protocol implementations after types are resolved.
/// </summary>
internal class ProtocolValidator : ValidatingAstWalker
{
    public override string Name => "ProtocolValidator";
    public override int Order => 500; // After access validation (450)

    private readonly HashSet<IndexAccess> _assignmentTargets = new(ReferenceEqualityComparer.Instance);

    public override void Validate(Module module, SemanticContext context)
    {
        _assignmentTargets.Clear();
        // The authority is built from THIS context's symbol table and registry, so it must not
        // survive into the next Validate call on a reused validator instance.
        _membership = null;
        context.Logger.LogDebug("Starting protocol validation");
        base.Validate(module, context);
    }

    public override void VisitForStatement(ForStatement node)
    {
        ValidateIteration(node.Iterator, node.IsAsync);
        base.VisitForStatement(node);
    }

    public override void VisitForClause(ForClause node)
    {
        ValidateIteration(node.Iterator, node.IsAsync);
        base.VisitForClause(node);
    }

    public override void VisitIndexAccess(IndexAccess node)
    {
        // Skip __getitem__ validation for nodes that are assignment targets —
        // VisitAssignment already validates __setitem__, and emitting a second
        // "does not support indexing" error for the same node is misleading.
        if (!_assignmentTargets.Contains(node))
        {
            ValidateIndexAccess(node);
        }
        base.VisitIndexAccess(node);
    }

    public override void VisitBinaryOp(BinaryOp node)
    {
        ValidateOperatorSite(OperatorSite.Of(node));
        base.VisitBinaryOp(node);
    }

    /// <summary>
    /// Every link of a comparison chain is validated as its binary twin (P93 D3, #2648): an <c>in</c>
    /// link draws the SPY0320 its binary form draws, at the twin's position.
    /// </summary>
    public override void VisitComparisonChain(ComparisonChain node)
    {
        foreach (var link in OperatorSite.LinksOf(node))
            ValidateOperatorSite(link);
        base.VisitComparisonChain(node);
    }

    /// <summary>The protocol requirement of one operator site — a binary operator or a chain link.</summary>
    private void ValidateOperatorSite(OperatorSite site)
    {
        if (site.Operator is BinaryOperator.In or BinaryOperator.NotIn)
            ValidateMembership(site);
    }

    public override void VisitFunctionCall(FunctionCall node)
    {
        ValidateFunctionCall(node);
        base.VisitFunctionCall(node);
    }

    public override void VisitAssignment(Assignment node)
    {
        // The store-position protocol rule ranges over every position an index access can be
        // written through: a simple target, an augmented target (which READS it too — `b[k] += v`
        // needs both __getitem__ and __setitem__), and an unpacking element (`b[k], y = …`).
        if (node.Target is IndexAccess indexAccess)
        {
            _assignmentTargets.Add(indexAccess);
            ValidateIndexAssignment(indexAccess);
            if (node.Operator != AssignmentOperator.Assign)
                ValidateIndexAccess(indexAccess);
        }
        else if (node.Target is TupleLiteral unpacking)
        {
            foreach (var element in unpacking.Elements.OfType<IndexAccess>())
            {
                _assignmentTargets.Add(element);
                ValidateIndexAssignment(element);
            }
        }
        base.VisitAssignment(node);
    }

    /// <summary>
    /// Reports the strict-Optional protocol error for a <c>T?</c> receiver: protocol operations
    /// (len/in/indexing/iteration) are not available on an Optional directly — it must be narrowed
    /// or unwrapped first. Returns true when an error was reported (caller skips the generic check).
    /// </summary>
    private bool ReportOptionalProtocol(SemanticType type, string operation, int line, int column, TextSpan? span)
    {
        if (type is not OptionalType)
            return false;

        AddError(
            $"Optional type '{type.GetDisplayName()}' does not support {operation} directly. " +
            "Narrow it first (if x is not None:) or unwrap it (x.unwrap()).",
            line, column, code: DiagnosticCodes.Semantic.OptionalRequiresNarrowing, span: span);
        return true;
    }

    private void ValidateIteration(Expression iterator, bool isAsync)
    {
        var iterableType = Context.SemanticInfo.GetExpressionType(iterator);
        if (iterableType == null || iterableType is UnknownType)
            return;

        if (ReportOptionalProtocol(iterableType, "iteration",
                iterator.LineStart, iterator.ColumnStart, iterator.Span))
            return;

        // Async for loops and comprehension clauses use IAsyncEnumerable<T> protocol, not __iter__.
        // Skip the __iter__ check and trust the C# compiler to validate.
        if (!isAsync && !HasProtocol(iterableType, DunderNames.Iter))
        {
            AddError(
                NotIterableDiagnostic.Message(iterableType),
                iterator.LineStart, iterator.ColumnStart, code: NotIterableDiagnostic.Code,
                span: iterator.Span);
        }
    }

    /// <summary>
    /// The protocol requirement of one use: <paramref name="type"/> must answer <paramref name="dunderName"/>.
    /// A type the checker could not decide draws nothing here, and a <c>T?</c> draws SPY0326 instead.
    /// </summary>
    private void RequireProtocol(SemanticType? type, string dunderName, string operation,
        int line, int column, TextSpan? span, string hint = "")
    {
        if (type is null or UnknownType || ReportOptionalProtocol(type, operation, line, column, span))
            return;

        if (!HasProtocol(type, dunderName))
        {
            AddError(
                $"Type '{type.GetDisplayName()}' does not support {operation} (missing '{dunderName}' method).{hint}",
                line, column, code: DiagnosticCodes.Semantic.ProtocolMissingMethod, span: span);
        }
    }

    private void ValidateIndexAccess(IndexAccess indexAccess)
        => RequireProtocol(Context.SemanticInfo.GetExpressionType(indexAccess.Object), DunderNames.GetItem,
            "indexing", indexAccess.LineStart, indexAccess.ColumnStart, indexAccess.Span);

    private void ValidateIndexAssignment(IndexAccess indexAccess)
        => RequireProtocol(Context.SemanticInfo.GetExpressionType(indexAccess.Object), DunderNames.SetItem,
            "item assignment", indexAccess.LineStart, indexAccess.ColumnStart, indexAccess.Span);

    private void ValidateMembership(OperatorSite site)
    {
        var containerType = Context.SemanticInfo.GetExpressionType(site.Right);

        // P93 D1 (R-NZ): a class the iteration ring enumerates answers `in` without `__contains__`.
        // The checker's record on the container node (a Direct iterable projection, set only by the
        // membership site from TypeChecker.IterationMembershipElement) is that fact; this check reads
        // it and decides nothing about iteration itself. `__getitem__` + `__len__` never records one
        // (R-OA), so the legacy sequence pair stays refused here. A `T?` container is refused either way.
        if (containerType is not OptionalType && AnswersMembershipByIteration(site.Right))
            return;

        RequireProtocol(containerType, DunderNames.Contains, "membership testing", site.Line, site.Column, site.Span);
    }

    /// <summary>
    /// Whether the checker recorded that <paramref name="container"/>, a membership container, answers
    /// <c>in</c> by enumerating its synthesized <c>IEnumerable[T]</c> (P93 D1).
    /// </summary>
    private bool AnswersMembershipByIteration(Expression container)
        => Context.SemanticInfo.GetIterableProjection(container) is { Kind: IterableProjectionKind.Direct };

    private void ValidateFunctionCall(FunctionCall call)
    {
        // Check for len() calls. `` `len`(x) `` is a call to the user's own symbol, not the builtin,
        // so the protocol requirement does not apply to it (SPY0212's resolution half) — matching by
        // name alone made a backtick-escaped class named `len` unconstructible.
        if (AstHelper.UnwrapParenthesized(call.Function) is Identifier id
            && id.Name == "len" && !id.IsNameBacktickEscaped
            && call.Arguments.Length == 1)
        {
            // A BARE `len` can also be the user's own: value-position shadowing is legal (SPY0483),
            // so `def len(x: int)` followed by `len(4)` calls that function and the builtin's sized
            // requirement has nothing to do with it. The callee routing (recorded by the TypeChecker
            // while scopes are live) is the authoritative answer — it covers variable bindings that
            // have no FunctionSymbol and were invisible to the old GetCallTarget guard (#1326).
            if (Context.SemanticInfo.GetCalleeRouting(call) == CalleeRouting.UserSymbol)
                return;
            var callTarget = Context.SemanticInfo.GetCallTarget(call);
            if (callTarget != null && !Context.Builtins.IsBuiltinSymbol(callTarget))
                return;

            RequireProtocol(Context.SemanticInfo.GetExpressionType(call.Arguments[0]), DunderNames.Len, "len()",
                call.LineStart, call.ColumnStart, call.Span, hint: " Consider implementing ISized interface.");
        }
    }

    /// <summary>
    /// Whether <paramref name="type"/> answers <paramref name="dunderName"/>. Delegates to
    /// <see cref="ProtocolMembership"/>, the single authority (#1808) — this validator used to
    /// carry its own copy, whose comment said "This duplicates logic", and the copy drifted: the
    /// interface-as-its-own-implementor arm lived here while <c>ClassifyTruthiness</c> and
    /// <c>InferReversedElementType</c> asked <c>Symbol.Methods</c> directly and answered "no" for
    /// the same receiver.
    /// </summary>
    private bool HasProtocol(SemanticType type, string dunderName)
        => Membership.Has(type, dunderName);

    private ProtocolMembership Membership
        => _membership ??= new ProtocolMembership(Context.SymbolTable, Context.Builtins, Context.Visibility);

    private ProtocolMembership? _membership;
}
