using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Discovery;
using Sharpy.Compiler.Logging;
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

    private ICompilerLogger _logger = NullLogger.Instance;
    private readonly HashSet<IndexAccess> _assignmentTargets = new(ReferenceEqualityComparer.Instance);

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe29 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:30");
        orderProbe29.At(31);
        _assignmentTargets.Clear();
        // The authority is built from THIS context's symbol table and registry, so it must not
        // survive into the next Validate call on a reused validator instance.
        orderProbe29.At(34);
        _membership = null;
        orderProbe29.At(35);
        _logger = context.Logger;
        orderProbe29.At(36);
        _logger.LogDebug("Starting protocol validation");
        orderProbe29.At(37);
        base.Validate(module, context);
    }

    public override void VisitForStatement(ForStatement node)
    {
        using var orderProbe40 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:41");
        orderProbe40.At(42);
        ValidateIteration(node);
        orderProbe40.At(43);
        base.VisitForStatement(node);
    }

    public override void VisitForClause(ForClause node)
    {
        using var orderProbe46 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:47");
        orderProbe46.At(48);
        ValidateIteratorExpression(node.Iterator, node.IsAsync);
        orderProbe46.At(49);
        base.VisitForClause(node);
    }

    public override void VisitIndexAccess(IndexAccess node)
    {
        using var orderProbe52 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:53");
        // Skip __getitem__ validation for nodes that are assignment targets —
        // VisitAssignment already validates __setitem__, and emitting a second
        // "does not support indexing" error for the same node is misleading.
        orderProbe52.At(57);
        if (!_assignmentTargets.Contains(node))
        {
            ValidateIndexAccess(node);
        }
        orderProbe52.At(61);
        base.VisitIndexAccess(node);
    }

    public override void VisitBinaryOp(BinaryOp node)
    {
        using var orderProbe64 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:65");
        orderProbe64.At(66);
        ValidateOperatorSite(OperatorSite.Of(node));
        orderProbe64.At(67);
        base.VisitBinaryOp(node);
    }

    /// <summary>
    /// Every link of a comparison chain is validated as its binary twin (P93 D3, #2648): an <c>in</c>
    /// link draws the SPY0320 its binary form draws, at the twin's position.
    /// </summary>
    public override void VisitComparisonChain(ComparisonChain node)
    {
        using var orderProbe74 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:75");
        orderProbe74.At(76);
        foreach (var link in OperatorSite.LinksOf(node))
            ValidateOperatorSite(link);
        orderProbe74.At(78);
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
        using var orderProbe88 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:89");
        orderProbe88.At(90);
        ValidateFunctionCall(node);
        orderProbe88.At(91);
        base.VisitFunctionCall(node);
    }

    public override void VisitAssignment(Assignment node)
    {
        using var orderProbe94 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:95");
        // The store-position protocol rule ranges over every position an index access can be
        // written through: a simple target, an augmented target (which READS it too — `b[k] += v`
        // needs both __getitem__ and __setitem__), and an unpacking element (`b[k], y = …`).
        orderProbe94.At(99);
        if (node.Target is IndexAccess indexAccess)
        {
            using var orderProbe99 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:100");
            orderProbe99.At(101);
            _assignmentTargets.Add(indexAccess);
            orderProbe99.At(102);
            ValidateIndexAssignment(indexAccess);
            orderProbe99.At(103);
            if (node.Operator != AssignmentOperator.Assign)
                ValidateIndexAccess(indexAccess);
        }
        else if (node.Target is TupleLiteral unpacking)
        {
            foreach (var element in unpacking.Elements.OfType<IndexAccess>())
            {
                using var orderProbe108 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:109");
                orderProbe108.At(110);
                _assignmentTargets.Add(element);
                orderProbe108.At(111);
                ValidateIndexAssignment(element);
            }
        }
        orderProbe94.At(114);
        base.VisitAssignment(node);
    }

    /// <summary>
    /// Reports the strict-Optional protocol error for a <c>T?</c> receiver: protocol operations
    /// (len/in/indexing/iteration) are not available on an Optional directly — it must be narrowed
    /// or unwrapped first. Returns true when an error was reported (caller skips the generic check).
    /// </summary>
    private bool ReportOptionalProtocol(SemanticType type, string operation, int line, int column, TextSpan? span)
    {
        using var orderProbe122 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:123");
        orderProbe122.At(124);
        if (type is not OptionalType)
            return false;

        orderProbe122.At(127);
        AddError(
            $"Optional type '{type.GetDisplayName()}' does not support {operation} directly. " +
            "Narrow it first (if x is not None:) or unwrap it (x.unwrap()).",
            line, column, code: DiagnosticCodes.Semantic.OptionalRequiresNarrowing, span: span);
        orderProbe122.At(131);
        return true;
    }

    private void ValidateIteration(ForStatement forStmt)
    {
        using var orderProbe134 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:135");
        orderProbe134.At(136);
        var iterableType = Context.SemanticInfo.GetExpressionType(forStmt.Iterator);
        orderProbe134.At(137);
        if (iterableType == null || iterableType is UnknownType)
            return;

        orderProbe134.At(140);
        if (ReportOptionalProtocol(iterableType, "iteration",
                forStmt.Iterator.LineStart, forStmt.Iterator.ColumnStart, forStmt.Iterator.Span))
            return;

        // Async for loops use IAsyncEnumerable<T> protocol, not __iter__.
        // Skip the __iter__ check and trust the C# compiler to validate.
        orderProbe134.At(146);
        if (!forStmt.IsAsync && !HasProtocol(iterableType, DunderNames.Iter))
        {
            AddError(
                NotIterableDiagnostic.Message(iterableType),
                forStmt.Iterator.LineStart, forStmt.Iterator.ColumnStart, code: NotIterableDiagnostic.Code,
                span: forStmt.Iterator.Span);
        }
    }

    private void ValidateIteratorExpression(Expression iterator, bool isAsync = false)
    {
        using var orderProbe155 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:156");
        orderProbe155.At(157);
        var iterableType = Context.SemanticInfo.GetExpressionType(iterator);
        orderProbe155.At(158);
        if (iterableType == null || iterableType is UnknownType)
            return;

        orderProbe155.At(161);
        if (ReportOptionalProtocol(iterableType, "iteration",
                iterator.LineStart, iterator.ColumnStart, iterator.Span))
            return;

        // Async comprehension clauses use IAsyncEnumerable<T> protocol, not __iter__.
        // Skip the __iter__ check and trust the C# compiler to validate.
        orderProbe155.At(167);
        if (!isAsync && !HasProtocol(iterableType, DunderNames.Iter))
        {
            AddError(
                NotIterableDiagnostic.Message(iterableType),
                iterator.LineStart, iterator.ColumnStart, code: NotIterableDiagnostic.Code,
                span: iterator.Span);
        }
    }

    private void ValidateIndexAccess(IndexAccess indexAccess)
    {
        using var orderProbe176 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:177");
        orderProbe176.At(178);
        var containerType = Context.SemanticInfo.GetExpressionType(indexAccess.Object);
        orderProbe176.At(179);
        if (containerType == null || containerType is UnknownType)
            return;

        orderProbe176.At(182);
        if (ReportOptionalProtocol(containerType, "indexing",
                indexAccess.LineStart, indexAccess.ColumnStart, indexAccess.Span))
            return;

        orderProbe176.At(186);
        if (!HasProtocol(containerType, DunderNames.GetItem))
        {
            AddError(
                $"Type '{containerType.GetDisplayName()}' does not support indexing " +
                "(missing '__getitem__' method).",
                indexAccess.LineStart, indexAccess.ColumnStart, code: DiagnosticCodes.Semantic.ProtocolMissingMethod,
                span: indexAccess.Span);
        }
    }

    private void ValidateIndexAssignment(IndexAccess indexAccess)
    {
        using var orderProbe196 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:197");
        orderProbe196.At(198);
        var containerType = Context.SemanticInfo.GetExpressionType(indexAccess.Object);
        orderProbe196.At(199);
        if (containerType == null || containerType is UnknownType)
            return;

        orderProbe196.At(202);
        if (ReportOptionalProtocol(containerType, "item assignment",
                indexAccess.LineStart, indexAccess.ColumnStart, indexAccess.Span))
            return;

        orderProbe196.At(206);
        if (!HasProtocol(containerType, DunderNames.SetItem))
        {
            AddError(
                $"Type '{containerType.GetDisplayName()}' does not support item assignment " +
                "(missing '__setitem__' method).",
                indexAccess.LineStart, indexAccess.ColumnStart, code: DiagnosticCodes.Semantic.ProtocolMissingMethod,
                span: indexAccess.Span);
        }
    }

    private void ValidateMembership(OperatorSite site)
    {
        using var orderProbe216 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:217");
        orderProbe216.At(218);
        var containerType = Context.SemanticInfo.GetExpressionType(site.Right);
        orderProbe216.At(219);
        if (containerType == null || containerType is UnknownType)
            return;

        orderProbe216.At(222);
        if (ReportOptionalProtocol(containerType, "membership testing",
                site.Line, site.Column, site.Span))
            return;

        // P93 D1 (R-NZ): a class the iteration ring enumerates answers `in` without `__contains__`.
        // The checker's record on the container node (a Direct iterable projection, set only by the
        // membership site from TypeChecker.IterationMembershipElement) is that fact; this check reads
        // it and decides nothing about iteration itself. `__getitem__` + `__len__` never records one
        // (R-OA), so the legacy sequence pair stays refused here.
        orderProbe216.At(231);
        if (!HasProtocol(containerType, DunderNames.Contains) && !AnswersMembershipByIteration(site.Right))
        {
            AddError(
                $"Type '{containerType.GetDisplayName()}' does not support membership testing " +
                "(missing '__contains__' method).",
                site.Line, site.Column, code: DiagnosticCodes.Semantic.ProtocolMissingMethod,
                span: site.Span);
        }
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
            using var orderProbe255 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ProtocolValidator.cs:256");
            // A BARE `len` can also be the user's own: value-position shadowing is legal (SPY0483),
            // so `def len(x: int)` followed by `len(4)` calls that function and the builtin's sized
            // requirement has nothing to do with it. The callee routing (recorded by the TypeChecker
            // while scopes are live) is the authoritative answer — it covers variable bindings that
            // have no FunctionSymbol and were invisible to the old GetCallTarget guard (#1326).
            orderProbe255.At(262);
            if (Context.SemanticInfo.GetCalleeRouting(call) == CalleeRouting.UserSymbol)
                return;
            orderProbe255.At(264);
            var callTarget = Context.SemanticInfo.GetCallTarget(call);
            orderProbe255.At(265);
            if (callTarget != null && !Context.Builtins.IsBuiltinSymbol(callTarget))
                return;

            orderProbe255.At(268);
            var argType = Context.SemanticInfo.GetExpressionType(call.Arguments[0]);
            orderProbe255.At(269);
            if (argType == null || argType is UnknownType)
                return;

            orderProbe255.At(272);
            if (ReportOptionalProtocol(argType, "len()",
                    call.LineStart, call.ColumnStart, call.Span))
                return;

            orderProbe255.At(276);
            if (!HasProtocol(argType, DunderNames.Len))
            {
                AddError(
                    $"Type '{argType.GetDisplayName()}' does not support len() " +
                    "(missing '__len__' method). Consider implementing ISized interface.",
                    call.LineStart, call.ColumnStart, code: DiagnosticCodes.Semantic.ProtocolMissingMethod,
                    span: call.Span);
            }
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
