extern alias SharpyRT;
using Sharpy.Compiler.Analysis.ControlFlow;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Semantic.Collections;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Utilities;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// TypeChecker partial class: Type checking utilities and validation
/// </summary>
internal partial class TypeChecker
{
    /// <summary>
    /// Returns the index of the first variadic parameter in the sequence, or null if none.
    /// Used when materializing <see cref="FunctionType"/> from a parameter list so callers
    /// see `params T` semantics.
    /// </summary>
    internal static int? GetVariadicIndex(IEnumerable<ParameterSymbol> parameters)
    {
        int i = 0;
        foreach (var p in parameters)
        {
            if (p.IsVariadic)
                return i;
            i++;
        }
        return null;
    }

    /// <summary>
    /// #1766: a LiteralString is a str at every VALUE-USE route — operators, protocols,
    /// truthiness, indexing, iteration, method dispatch. The store seam is untouched
    /// (LiteralString is already assignable to str).
    /// </summary>
    internal static SemanticType OperandView(SemanticType type)
        => type is LiteralStringType ? SemanticType.Str : type;

    /// <summary>
    /// The loose family's payload view: unwrap <c>T | None</c> (NullableType), then apply
    /// <see cref="OperandView"/>. Used by every protocol route (index, slice, len, membership,
    /// truthiness) so that <c>str | None</c> dispatches the same as <c>str</c> (#1792).
    /// OptionalType (<c>T?</c>) is NOT unwrapped — it is the strict family (SPY0326).
    /// </summary>
    internal static SemanticType ProtocolReceiverView(SemanticType type)
    {
        if (type is NullableType nullable)
            type = nullable.UnderlyingType;
        return OperandView(type);
    }

    /// <summary>
    /// The protocol-route receiver seam (#1792): returns
    /// <see cref="ProtocolReceiverView(SemanticType)"/> AND materializes the unwrap codegen needs to
    /// make that view real. Every route that dereferences a loose <c>T | None</c> receiver - index,
    /// slice, membership, iteration, an iterable argument, a method call - must come through here
    /// rather than calling the view directly, because for a STRUCT payload the emitted receiver is
    /// <c>Nullable&lt;T&gt;</c>: accepting the wrapper without recording the unwrap hands the route's
    /// lowering a value that has none of the payload's members, which is SPY0908 (CS0021 on
    /// <c>Bytes?</c>, CS1061 on <c>(int, int)?.Item1</c>, CS1929 on <c>.Contains</c>, CS1579 on
    /// <c>foreach</c>). Acceptance and the lowering that makes it emittable are one decision, so a
    /// route added later cannot take the view and skip the unwrap.
    /// </summary>
    /// <remarks>
    /// A receiver that flow-narrowing already proved non-<c>None</c> arrives here with its payload
    /// type, not a <see cref="NullableType"/>, so nothing is recorded and the narrowing seam's own
    /// <c>.Value</c> accessor (<see cref="NarrowedReadKind.NullableValue"/>) stays the only one -
    /// the two facts are never both live on one node.
    /// </remarks>
    internal SemanticType ProtocolReceiver(Expression receiver, SemanticType type)
    {
        if (type is NullableType { IsValueType: true })
        {
            _semanticInfo.SetReceiverUnwrap(
                receiver, new ReceiverUnwrapLowering(ReceiverUnwrapKind.NullableValue));
        }

        return ProtocolReceiverView(type);
    }

    /// <summary>
    /// Records the two iteration facts a for-ROUTE source carries — the
    /// <see cref="IterationLowering"/> tag (string chars, enum values) and the
    /// <see cref="IterableArgumentProjection"/> mark (the tuple array bridge) — and returns the
    /// element type the target binds. The <c>for</c> STATEMENT and the comprehension /
    /// generator-expression for-CLAUSE are two spellings of one route, and were two byte-identical
    /// copies of this logic (the mirrored-arm class, CLAUDE.md Rule 11): a wrapper or source kind
    /// taught to one of them stayed broken in the other, which is how <c>[ch for ch in s]</c> on
    /// <c>str | None</c> ICEd while <c>for ch in s</c> ran (#1792).
    ///
    /// <para>Every source question is asked of the PROTOCOL RECEIVER VIEW, so the loose <c>T | None</c>
    /// wrapper dispatches like <c>T</c> at this route as the spec promises, and the strict <c>T?</c>
    /// (which the view does not unwrap) keeps its own refusal.</para>
    /// </summary>
    /// <param name="iterator">The source expression — the node both facts are keyed on.</param>
    /// <param name="iterType">Its checked type, wrapper included.</param>
    /// <param name="siteNoun">The route's name for a best-common-type refusal (SPY0227).</param>
    private SemanticType RecordIterationSourceFacts(
        Expression iterator, SemanticType iterType, string siteNoun)
    {
        var view = ProtocolReceiverView(iterType);

        if (view == SemanticType.Str)
        {
            _semanticInfo.SetIterationLowering(iterator,
                new IterationLowering(IterationLoweringKind.StringChars));
        }
        else if (view is UserDefinedType { Symbol: { TypeKind: TypeKind.Enum } enumSym })
        {
            _semanticInfo.SetIterationLowering(iterator,
                new IterationLowering(enumSym.IsStringEnum
                    ? IterationLoweringKind.StringEnumValues
                    : IterationLoweringKind.EnumValues));
        }

        // Record the iterable projection for tuple sources that need the array bridge.
        // Strings/enums have their own IterationLowering; dicts/lists/sets already implement
        // IEnumerable<element> and need no projection at the for/comprehension route (#1783).
        IterableArgumentProjection? projection = null;
        if (view is TupleType)
        {
            projection = ClassifyIterableSource(
                iterator, iterType, null, StorePosition.CollectionElement, siteNoun);
            if (projection != null)
                _semanticInfo.SetIterableProjection(iterator, projection);
        }

        return projection?.ElementType
            ?? _typeInference.InferIterableElementType(iterType)
            ?? SemanticType.Unknown;
    }

    /// <summary>
    /// Walks the type symbol's own methods and its base chain to find a dunder (#1808). Forwards to
    /// <see cref="ProtocolMembership.HasDunderInChain"/>, the single authority — this was a second
    /// copy of that walk.
    /// </summary>
    internal static bool HasDunderInChain(TypeSymbol symbol, string dunderName)
        => ProtocolMembership.HasDunderInChain(symbol, dunderName);

    /// <summary>
    /// Whether a CLR type is or implements a Sharpy protocol interface (#1808). Forwards to
    /// <see cref="ProtocolMembership.HasClrProtocolInterface"/>, the single authority.
    /// </summary>
    internal static bool HasClrProtocolInterface(System.Type clrType, string interfaceFullName)
        => ProtocolMembership.HasClrProtocolInterface(clrType, interfaceFullName);


    /// <summary>
    /// Returns whether the type can be used in a truthiness context and, when true, the lowering
    /// tag codegen must apply (#1558). A type is truth-testable when it has a falsy case — types
    /// with no falsy case (objects, functions, delegates) are refused.
    /// </summary>
    private (bool isTruthTestable, TruthinessLowering lowering) ClassifyTruthiness(SemanticType type)
    {
        type = OperandView(type);

        if (type == SemanticType.Bool)
            return (true, TruthinessLowering.NativeBool);

        if (type is UnknownType)
            return (true, TruthinessLowering.NativeBool);

        if (type == SemanticType.Str)
            return (true, TruthinessLowering.StringNotEmpty);

        if (type == SemanticType.Int)
            return (true, TruthinessLowering.IntNotZero);

        if (type == SemanticType.Float || type == SemanticType.Double)
            return (true, TruthinessLowering.FloatNotZero);

        if (type == SemanticType.Long)
            return (true, TruthinessLowering.LongNotZero);

        if (type is VoidType)
            return (true, TruthinessLowering.AlwaysFalse);

        if (type is OptionalType)
            return (true, TruthinessLowering.OptionalIsSome);

        if (type is NullableType)
            return (true, TruthinessLowering.NullableNotNull);

        if (type is UserDefinedType udt)
        {
            var symbol = udt.Symbol ?? _symbolTable?.Lookup(udt.Name) as TypeSymbol;
            if (symbol != null)
            {
                if (udt.Name == BuiltinNames.Bytes)
                    return (true, TruthinessLowering.BytesNotEmpty);

                return ClassifyDeclaredTruthiness(symbol);
            }
        }

        if (type is GenericType gt)
        {
            if (gt.Name == BuiltinNames.Bytes)
                return (true, TruthinessLowering.BytesNotEmpty);

            // A GENERIC HOST (`class Box[T]` declaring __len__/__bool__) is truth-testable
            // exactly as the non-generic class is — the host axis of #1808. `bool(b)` already
            // worked on one because it goes through the builtin's own overload set, while
            // `if b:` came here and got "no": the same receiver, two answers.
            if (TryGetGenericHost(gt) is { } host)
                return ClassifyDeclaredTruthiness(host.Definition);

            // Every other constructed generic — a Core wrapper (list[T], dict[K, V], set[T],
            // frozenset[T], frozendict[K, V], the dict views) or a CLR-discovered stdlib type
            // (collections.OrderedDict[K, V], ChainMap, Counter, defaultdict) — answers from its
            // CLR IDENTITY: IBoolConvertible / ISized are the two shapes the lowering can cast
            // to, and reflection is what says which a receiver carries. There is deliberately no
            // name list here: the one that listed `defaultdict` alongside the Core wrappers is
            // the "name-keyed alias diverging from reflection" meta-class (#1933) — the sibling
            // mappings carrying the same ISized surface were refused because their NAMES were
            // not on it. A GenericType built without a definition (an inferred literal shape)
            // resolves its identity through the registry's symbol for the same name — an
            // identity lookup, not a protocol assertion.
            var clrType = _typeInference.GetClrType(gt)
                ?? _symbolTable?.BuiltinRegistry.GetType(gt.Name)?.ClrType;
            return clrType != null ? ClassifyClrTruthiness(clrType) : (false, default);
        }

        return (false, default);
    }

    /// <summary>
    /// The truthiness verdict a CLR identity carries — the ONE reflection arm behind both the
    /// declared-type and the constructed-generic classifiers, so a Sharpy class that implements
    /// <c>ISized</c> and a stdlib <c>OrderedDict[K, V]</c> cannot get different answers to the same
    /// question. <c>IBoolConvertible</c> wins over <c>ISized</c> exactly as <c>__bool__</c> wins over
    /// <c>__len__</c> in Python. Open generic definitions answer too: both protocol interfaces are
    /// non-generic, so they appear on the definition's interface list as-is.
    /// </summary>
    private static (bool isTruthTestable, TruthinessLowering lowering) ClassifyClrTruthiness(System.Type clrType)
    {
        if (HasClrProtocolInterface(clrType, SharpyProtocolInterfaces.BoolConvertible))
            return (true, TruthinessLowering.BoolConvertible);
        if (HasClrProtocolInterface(clrType, SharpyProtocolInterfaces.Sized))
            return (true, TruthinessLowering.SizedNotEmpty);

        return (false, default);
    }

    /// <summary>
    /// The truthiness verdict for a receiver whose protocol comes from a DECLARED type — its own
    /// dunders, an inherited one, or a Sharpy protocol interface it carries. One helper for the
    /// plain-class and generic-host arms, which were two copies of this question (#1808).
    /// </summary>
    private static (bool isTruthTestable, TruthinessLowering lowering) ClassifyDeclaredTruthiness(
        TypeSymbol symbol)
    {
        if (HasDunderInChain(symbol, DunderNames.Bool))
            return (true, TruthinessLowering.BoolConvertible);

        if (HasDunderInChain(symbol, DunderNames.Len))
            return (true, TruthinessLowering.SizedNotEmpty);

        if (symbol.ClrType != null)
            return ClassifyClrTruthiness(symbol.ClrType);

        return (false, default);
    }

    private bool IsTruthTestable(SemanticType type) => ClassifyTruthiness(type).isTruthTestable;

    /// <summary>
    /// The ONE fact sentence appended to every truthiness refusal (#1861, R-AU, Design Decision 6):
    /// WHY this type has no falsy case. A fixed-arity tuple's arity is part of its TYPE — every
    /// value of <c>tuple[int, int]</c> has exactly two elements, so its truthiness is a COMPILE-TIME
    /// CONSTANT (always truthy for a non-empty arity; the zero-arity <c>tuple[]</c> the <c>()</c>
    /// literal spells is always falsy) rather than something worth testing at runtime — unlike
    /// <c>list[T]</c>, whose length varies. Every other refused type (a plain object, a function, a
    /// delegate) simply has no falsy case in either direction — R-AU's original, unspecialized rule.
    /// No <see cref="TupleType"/> arm is added to <see cref="ClassifyTruthiness"/>: this is prose for
    /// an ALREADY-refused type, not a new classification.
    /// </summary>
    private static string NotTruthTestableReason(SemanticType type)
    {
        if (type is TupleType tuple)
        {
            var claim = tuple.ElementTypes.Count > 0 ? "is always truthy" : "is always falsy (empty)";
            return $" — a '{type.GetDisplayName()}' {claim}; a fixed-arity tuple is not "
                + "truth-testable (test len(t) or a specific element)";
        }

        return " — has no falsy case";
    }

    /// <summary>
    /// THE truthiness refusal (#1861, R-AU, Design Decision 6) — replaces 14 hand-written
    /// <c>AddError</c>s, one per position, that each built <c>", got '{type}'"</c> separately.
    /// <paramref name="positionNoun"/> is the CALLER's own existing message prefix, unchanged —
    /// <c>truthiness_refused.error</c>'s substring pin ("If condition must be boolean") survives
    /// because the prefix is never touched, only appended to. Two callers (the match-statement and
    /// match-expression guards) named no type at all before this; they gain both the type name and
    /// the fact sentence here for the first time. <paramref name="code"/> stays PER SITE exactly as
    /// today (SPY0220 for every position except the three SPY0241 ones).
    /// </summary>
    private void ReportNotTruthTestable(
        Expression test, SemanticType type, string positionNoun,
        string code = DiagnosticCodes.Semantic.TypeMismatch)
    {
        AddError($"{positionNoun}, got '{type.GetDisplayName()}'{NotTruthTestableReason(type)}",
            test.LineStart, test.ColumnStart, code: code, span: test.Span);
    }

    /// <summary>
    /// Checks a test expression in a truthiness position (if/elif/while/assert/not/and/or/
    /// ternary test/comprehension condition/match guard). Pushes
    /// <see cref="StorePosition.TruthinessTest"/> so a conditional expression under the test
    /// distributes the truthiness check per branch (R-K, #1743). Classifies the result's
    /// truthiness and records the lowering when testable.
    /// </summary>
    /// <returns>
    /// A tuple of (isTruthTestable, testType): whether the expression's type is truth-testable,
    /// and the expression's type. The lowering is recorded on <paramref name="test"/> when
    /// testable. The caller emits the truthiness error when <c>isTruthTestable</c> is false.
    /// </returns>
    private (bool isTruthTestable, SemanticType testType) CheckTruthinessTest(Expression test)
    {
        SemanticType testType;
        using (EnterStore(StorePosition.TruthinessTest, SemanticType.Unknown, test))
        {
            testType = CheckExpression(test);
        }

        // A conditional expression in a truthiness position records TruthinessLowering.Distributed
        // on itself during CheckConditionalExpression and returns Bool. The lowering may be on
        // the inner conditional (when test is parenthesized) — propagate it to test so the emitter
        // finds it on the node it looks up.
        var inner = Shared.AstHelper.UnwrapParenthesized(test);
        var existingLowering = _semanticInfo.GetTruthinessLowering(inner);
        if (existingLowering != null)
        {
            if (!ReferenceEquals(inner, test))
                _semanticInfo.SetTruthinessLowering(test, existingLowering.Value);
            return (true, testType);
        }

        var (isTruthTestable, lowering) = ClassifyTruthiness(testType);
        if (isTruthTestable)
        {
            _semanticInfo.SetTruthinessLowering(test, lowering);
        }
        return (isTruthTestable, testType);
    }

    /// <summary>
    /// Interprets a condition into the per-key type narrowings it implies for the given branch polarity,
    /// each paired with the accessor codegen must apply at a read site (#1081). This is the expression-
    /// level condition interpreter used by <c>and</c>-RHS (and, in Phase 5, ternary/or) scopes; the
    /// statement-level branch bodies are narrowed by the CFG dataflow facts instead (#1042). Leaf
    /// recognition (<c>is</c>/<c>is not None</c>, <c>isinstance</c>) is shared with the dataflow engine
    /// via <see cref="NarrowingConditionInterpreter.RecognizeLeaf"/>; <c>and</c> (positive) and <c>or</c>
    /// (negative, the De Morgan dual) combine both sides with the right operand winning on key overlap.
    /// </summary>
    private Dictionary<string, NarrowingEntry> ExtractNarrowedTypes(Expression condition, bool isPositiveBranch)
    {
        var entries = new Dictionary<string, NarrowingEntry>();

        // Unwrap parenthesized expressions
        if (condition is Parenthesized paren)
        {
            return ExtractNarrowedTypes(paren.Expression, isPositiveBranch);
        }

        // Handle 'not <expr>' pattern - flip the branch polarity and recurse
        if (condition is UnaryOp { Operator: UnaryOperator.Not } notOp)
        {
            return ExtractNarrowedTypes(notOp.Operand, !isPositiveBranch);
        }

        // Handle 'A and B' pattern - in the positive branch both conditions hold, so combine
        // narrowings from both sides (right operand wins on key overlap — the more-refining check).
        if (condition is BinaryOp { Operator: BinaryOperator.And } andOp && isPositiveBranch)
        {
            foreach (var kvp in ExtractNarrowedTypes(andOp.Left, true))
                entries[kvp.Key] = kvp.Value;
            foreach (var kvp in ExtractNarrowedTypes(andOp.Right, true))
                entries[kvp.Key] = kvp.Value;
            return entries;
        }

        // Handle 'A or B' pattern in the else-branch - De Morgan dual of 'and' narrowing:
        // else of (A or B) is equivalent to then of (not A and not B), so both sides narrow.
        if (condition is BinaryOp { Operator: BinaryOperator.Or } orOp && !isPositiveBranch)
        {
            foreach (var kvp in ExtractNarrowedTypes(orOp.Left, false))
                entries[kvp.Key] = kvp.Value;
            foreach (var kvp in ExtractNarrowedTypes(orOp.Right, false))
                entries[kvp.Key] = kvp.Value;
            return entries;
        }

        // Leaf recognition (`is`/`is not None`, `isinstance`) is shared with the dataflow engine via
        // NarrowingConditionInterpreter.RecognizeLeaf (#1042); here we resolve each recognised symbolic
        // fact to a concrete narrowed type and the accessor codegen applies at the read site. Branch
        // polarity has already been flipped through any enclosing `not` by the recursion above.
        foreach (var fact in NarrowingConditionInterpreter.RecognizeLeaf(condition, isPositiveBranch, DenotesBuiltinsModule))
        {
            if (fact.Kind == NarrowingActionKind.RemoveNone)
            {
                var resolvedType = ResolveNarrowedOperandType(fact.SourceExpression!);
                if (LoweringForRemoveNone(resolvedType) is { } removeNone)
                    entries[fact.Key] = new NarrowingEntry(removeNone.Type, removeNone.Lowering);
            }
            else // IsType (isinstance)
            {
                var narrowedType = ResolveIsTypeFactType(fact.TypeExpression!);
                if (narrowedType != null)
                    entries[fact.Key] = new NarrowingEntry(narrowedType, new NarrowedReadLowering(NarrowedReadKind.Cast, narrowedType));
            }
        }

        return entries;
    }

    /// <summary>
    /// The syntactic position a type-test operand was written in. One decider (<see
    /// cref="DecideBoundTypeTest"/>) serves every position; the site only selects how a refusal names
    /// the position and which closed spelling it steers to — <c>case list[int](xs)</c> for a class
    /// pattern, <c>case list[int]([1, 2])</c> for a sequence pattern, <c>isinstance(x, list[object])</c>
    /// for <c>isinstance</c>, the bare closed spelling for a cast or an <c>except</c> clause (#1708,
    /// #1619). The erasure-to-protocol-interface answer (#912) is retired: every runtime type test names
    /// a CLOSED CLR type or is refused.
    /// </summary>
    private enum TypeTestSite
    {
        /// <summary>A match class pattern head — <c>case list(xs):</c>, <c>case Box():</c>.</summary>
        Pattern,

        /// <summary>A match sequence pattern — <c>case [a, *rest]:</c> — whose subject is open.</summary>
        SequencePattern,

        /// <summary>An <c>isinstance(x, T)</c> second argument.</summary>
        Isinstance,

        /// <summary>An <c>as?</c>/<c>as!</c> target type.</summary>
        Cast,

        /// <summary>An <c>except T:</c> clause's exception type.</summary>
        Except
    }

    /// <summary>
    /// Classifies an annotation-shaped type-test operand — the <see cref="TypeAnnotation"/> of
    /// <c>is</c>/<c>as?</c>/<c>as!</c>, a match class pattern, or an <c>except</c> clause — and records
    /// the decision on <paramref name="lodgeOn"/> for codegen to apply verbatim (#1235).
    /// <para>
    /// This is the <c>isinstance</c> three-outcome rule at the remaining type-operand positions, and
    /// deliberately the same rule: a closed spelling, a primitive or a non-generic name is a closed
    /// test; a bare generic name has its vector filled from the SUBJECT when the subject determines it;
    /// otherwise the operand names no runtime type and is refused (SPY0345) with a message naming a
    /// spelling that works. .NET reifies generics, so an open name denotes nothing to test against —
    /// emitting it produces CS0305 behind SPY0908, which is the leak this closes.
    /// </para>
    /// <para>
    /// Shapes with no single decidable answer — a nullable/optional/result spelling, an unresolvable
    /// name — are left <b>unrecorded</b> on purpose: the emitter then maps the annotation exactly as it
    /// did before classification existed, so this adds decisions without removing fallbacks.
    /// </para>
    /// </summary>
    /// <param name="annotation">The written type operand.</param>
    /// <param name="lodgeOn">The node the lowering is keyed on — normally <paramref name="annotation"/>
    /// itself, or the owning annotation for one element of an <c>except</c> tuple.</param>
    /// <param name="subjectType">The static type of the value being tested, or null when the site has
    /// no subject (an <c>except</c> clause tests whatever was thrown).</param>
    /// <param name="site">The syntactic position, selecting the refusal steer (Decision 2).</param>
    /// <param name="refused">Set true only when arm 3 reported SPY0345. A caller that would otherwise
    /// run the annotation through a second resolver (the cast site's <c>ResolveTypeAnnotation</c> →
    /// SPY0224) reads this to make the refusal terminal — exactly one diagnostic per refused cell
    /// (#1708).</param>
    /// <returns>The type the site tests against, or null when nothing was recorded.</returns>
    private SemanticType? ClassifyTypeTestAnnotation(
        TypeAnnotation annotation,
        Node lodgeOn,
        SemanticType? subjectType,
        TypeTestSite site,
        out bool refused)
    {
        refused = false;

        // Only a bare NAME can be an open generic, so it is the only shape needing the vector-filling
        // rule. A spelling carrying type arguments, or any nullable/optional/result modifier, names
        // what it names; resolve it and record the closed answer.
        if (annotation.TypeArguments.Length > 0
            || annotation.IsOptional || annotation.IsCSharpNullable || annotation.IsResult)
        {
            var spelled = _typeResolver.ResolveEvaluatedType(annotation, AnnotationPosition.Value);
            if (spelled is UnknownType)
                return null;

            // Nullable/optional/result spellings keep the emitter's own mapping: the wrapper decides
            // the emitted shape, and nothing here improves on it.
            if (annotation.IsOptional || annotation.IsCSharpNullable || annotation.IsResult)
                return null;

            _semanticInfo.SetTypeTestType(lodgeOn, spelled);
            return spelled;
        }

        // The escape decides the namespace both ways (#1325), same as the expression-shaped twin
        // (ClassifyBareTypeNameOperand): the primitive claim belongs to the bare spelling only,
        // and symbol acceptance is by identity — escaped never binds the registry's own symbol,
        // bare never binds an escape-declared one, quoting a bare-declared import stands.
        if (!annotation.IsNameBacktickEscaped
            && ResolveBuiltinPrimitiveTypeName(annotation.Name) is { } primitive)
        {
            _semanticInfo.SetTypeTestType(lodgeOn, primitive);
            return primitive;
        }

        var resolution = _symbolTable.Resolve(annotation.Name);
        var operandSymbol = resolution.Bound;
        if (operandSymbol != null)
        {
            if (annotation.IsNameBacktickEscaped && _symbolTable.BuiltinRegistry.IsBuiltinSymbol(operandSymbol))
                operandSymbol = null;
            else if (!annotation.IsNameBacktickEscaped && operandSymbol.IsNameBacktickEscaped)
                operandSymbol = _symbolTable.BuiltinRegistry.GetType(annotation.Name);
        }

        // A dotted spelling — module-qualified (`mod.Box`) or nested (`Outer.Holder`) — is one
        // string containing dots, which the flat scope lookup above can never answer. Left there,
        // `x as? mod.Box` returned here having decided nothing and skipped the guard below, while
        // the bare `x as? Box` drew SPY0345 — the qualifier silently bought an exemption from a rule
        // about the type, not about how it is named (#1411); and a nested chain was never resolved
        // at all (#1799). The one dotted-name resolver answers flat → nested → module-qualified with
        // the #1325 escape gate inside, so this site resolves exactly as an annotation does.
        if (operandSymbol == null)
            operandSymbol = _typeResolver.ResolveDottedTypeName(annotation.Name, annotation.IsNameBacktickEscaped, NameUse.Value);

        if (operandSymbol is not TypeSymbol typeSymbol)
            return null;

        var decided = DecideBoundTypeTest(
            reportAt: annotation, writtenName: annotation.Name,
            isNameEscaped: annotation.IsNameBacktickEscaped,
            lodgeOn: lodgeOn, subjectType: subjectType, site: site, typeSymbol: typeSymbol,
            bareSpellingShadowed: BareSpellingShadowed(resolution, typeSymbol),
            out refused);

        // The spelling is a type POSITION and it named `typeSymbol`, so it is a reference to it
        // (#1737). Recorded ONCE, here, rather than at each arm below — a per-arm recording is how
        // one position ends up counted twice and another not at all. The arms that resolve through
        // TypeResolver (a spelled type-argument vector, any modifier) recorded it themselves and are
        // above this point; a primitive binds no symbol and has nothing to record.
        if (decided != null && _semanticInfo.GetTypeAnnotation(annotation) == null)
            _semanticInfo.SetTypeAnnotation(annotation, decided, typeSymbol);

        return decided;
    }

    /// <summary>
    /// Whether a bare type-test operand that <paramref name="resolution"/> bound to
    /// <paramref name="typeSymbol"/> got there by yielding past a same-named nested type of a type
    /// enclosing the operand (plan-777361 D4, ruling A). C# finds that nested type first by the short
    /// name, so the decided test must be spelled qualified (<see cref="TypeTestType.BareSpellingShadowed"/>,
    /// P78 review F7). False when the escape rule replaced the binding, or for a dotted spelling (the
    /// flat walk binds nothing for it).
    /// </summary>
    private static bool BareSpellingShadowed(NameResolution resolution, TypeSymbol typeSymbol)
        => resolution.YieldedType != null && ReferenceEquals(resolution.Bound, typeSymbol);

    /// <summary>
    /// The type a BOUND bare type-test name decides on, in three arms (#1708/#1619, erasure retired):
    /// (1) fill from the subject — a closed generic instantiation, or the <c>array[T]</c> the bare
    /// <c>list</c> interop tests; (2) the closed type for a non-generic name; (3) null with SPY0345
    /// (the site's steer) when the subject is <c>object</c>, a type parameter, or otherwise determines
    /// nothing. <c>Unknown</c> subjects stay silent — an upstream error is already reported.
    /// <para>
    /// Takes the operand's decomposed shape (name, escape state, the node to anchor a diagnostic on)
    /// rather than a <see cref="TypeAnnotation"/>, because the <c>isinstance</c> operand is an
    /// <see cref="Expression"/> and both the annotation-shaped and expression-shaped sites share this
    /// one decider (#1708/#1619) — the cross-form agreement is by construction, not by two copies.
    /// </para>
    /// </summary>
    private SemanticType? DecideBoundTypeTest(
        Node reportAt,
        string writtenName,
        bool isNameEscaped,
        Node lodgeOn,
        SemanticType? subjectType,
        TypeTestSite site,
        TypeSymbol typeSymbol,
        bool bareSpellingShadowed,
        out bool refused,
        Text.TextSpan? fallbackSpan = null)
    {
        refused = false;

        // Arm 1a — array interop: bare `list` against an `array[T]` subject tests the array itself, so
        // indexing the narrowed value lowers to ArrayHelpers.GetItem. Moved here from
        // ClassifyPatternClassTest so `isinstance(arr, list)` gets it too (#1708). Only the bare
        // spelling reaches here (a type-argument spelling is resolved before DecideBoundTypeTest).
        if (typeSymbol.Name == BuiltinNames.List
            && !isNameEscaped
            && subjectType is GenericType { Name: BuiltinNames.Array } arrayScrutinee)
        {
            _semanticInfo.SetTypeTestType(lodgeOn, arrayScrutinee, bareSpellingShadowed: bareSpellingShadowed);
            return arrayScrutinee;
        }

        // Arm 2 — a non-generic name is already a single closed type.
        if (!typeSymbol.IsGeneric)
        {
            var closed = BuildClosedTypeTestType(typeSymbol);
            _semanticInfo.SetTypeTestType(lodgeOn, closed, bareSpellingShadowed: bareSpellingShadowed);
            return closed;
        }

        // Arm 1b — fill the generic vector from the subject's own static type.
        if (FillTypeArgumentsFromSubject(typeSymbol, subjectType) is { } closedGeneric)
        {
            _semanticInfo.SetTypeTestType(lodgeOn, closedGeneric, bareSpellingShadowed: bareSpellingShadowed);
            return closedGeneric;
        }

        // A generic name the subject cannot close (`object`, a type parameter, a non-filling closed
        // type). An Unknown subject is a recovery shape whose real error is already reported, so it is
        // refused silently — never a second diagnostic for the same mistake.
        if (subjectType is not UnknownType)
        {
            ReportOpenGenericTypeOperand(reportAt, writtenName, site, typeSymbol.TypeParameters.Count, fallbackSpan);
            refused = true;
        }

        return null;
    }

    /// <summary>
    /// The remedy clause for sites where the closed spelling is written as a bare type — a cast
    /// (<c>x as? T</c>) or an <c>except</c> clause. Patterns and <c>isinstance</c> spell it inside their
    /// own syntax (<c>case list[int](xs)</c>, <c>isinstance(x, list[object])</c>) and build their steer
    /// in <see cref="TypeTestSteer"/> instead.
    /// </summary>
    private static string ClosedSpellingRemedy(string example)
        => $"Write the closed spelling — for example `{example}` — or test against a non-generic base type.";

    /// <summary>How SPY0345 names the position (#1235).</summary>
    private static string SiteNoun(TypeTestSite site) => site switch
    {
        TypeTestSite.Pattern => "match pattern",
        TypeTestSite.SequencePattern => "sequence pattern",
        TypeTestSite.Isinstance => "call",
        TypeTestSite.Cast => "cast",
        TypeTestSite.Except => "except clause",
        _ => "type test"
    };

    /// <summary>
    /// The actionable steer SPY0345 appends, in the spelling that actually works at <paramref
    /// name="site"/> (Decision 2, #1708). A class pattern steers to <c>case list[int](xs)</c>, a
    /// sequence pattern to <c>case list[int]([1, 2])</c>, <c>isinstance</c> to
    /// <c>isinstance(x, list[object])</c> — with the note that the <c>object</c> fill is what
    /// <c>json.loads</c> and other object-typed producers build — and a cast or <c>except</c> to the
    /// bare closed spelling. Patterns can name type arguments since Phase 1 retired SPY0125, so no site
    /// gives false advice any longer.
    /// </summary>
    private static string TypeTestSteer(TypeTestSite site, string name, int arity)
    {
        var erasable = BuiltinNames.IsErasableCollection(name);

        // An illustrative closed spelling. Erasable collections steer to a concrete element type so the
        // caveat about exact instantiation reads naturally; every other generic uses `...` placeholders.
        string Spelling(bool useObject)
            => erasable
                ? $"{name}[{CollectionExampleArgs(name, useObject)}]"
                : $"{name}[{string.Join(", ", Enumerable.Repeat("...", System.Math.Max(arity, 1)))}]";

        return site switch
        {
            TypeTestSite.Pattern =>
                $"Write the closed spelling — for example `case {Spelling(useObject: false)}(xs)` — "
                + "or match against a non-generic base type.",
            TypeTestSite.SequencePattern =>
                $"Write the closed spelling — for example `case {Spelling(useObject: false)}([1, 2])` — "
                + "which tests the element type and then matches the sequence.",
            TypeTestSite.Isinstance when erasable =>
                $"Write the closed spelling — for example `{BuiltinNames.Isinstance}(x, {Spelling(useObject: true)})`. "
                + $"`{Spelling(useObject: true)}` matches what json.loads and other object-typed producers build; "
                + $"a `{Spelling(useObject: false)}` matches only a value constructed as `{Spelling(useObject: false)}`.",
            TypeTestSite.Isinstance =>
                ClosedSpellingRemedy($"{BuiltinNames.Isinstance}(x, {Spelling(useObject: false)})"),
            _ => ClosedSpellingRemedy(Spelling(useObject: false))
        };
    }

    /// <summary>The example element-type vector for an erasable collection's steer spelling.</summary>
    private static string CollectionExampleArgs(string name, bool useObject) => name switch
    {
        BuiltinNames.Dict => useObject ? "str, object" : "str, int",
        _ => useObject ? "object" : "int"
    };

    /// <summary>
    /// Refuses an open generic type operand. One diagnosis sentence and one code (SPY0345) for every
    /// type-operand position — <c>isinstance</c>, <c>as?</c>/<c>as!</c>, match class and sequence
    /// patterns, and <c>except</c> clauses — so a reader who has met the refusal once does not have to
    /// learn it again (#1207, #1235). Only the site noun and the closed-spelling steer differ, both
    /// selected from <paramref name="site"/> (Decision 2).
    /// </summary>
    /// <param name="at">The node the diagnostic is anchored to.</param>
    /// <param name="typeName">The generic type's name as written.</param>
    /// <param name="site">The syntactic position, selecting the noun and steer.</param>
    /// <param name="arity">The type's type-parameter count, for the placeholder spelling.</param>
    /// <param name="fallbackSpan">Used when <paramref name="at"/> carries no span of its own.</param>
    private void ReportOpenGenericTypeOperand(
        Node at, string typeName, TypeTestSite site, int arity, Text.TextSpan? fallbackSpan = null)
    {
        AddError(
            $"'{typeName}' is a generic type, so it does not name a single type to test against, "
                + $"and nothing at this {SiteNoun(site)} determines its type arguments. "
                + TypeTestSteer(site, typeName, arity)
                + " Unlike Python, Sharpy's generics are real "
                + "runtime types, and a successful open test could not narrow to a type you can write.",
            at.LineStart, at.ColumnStart,
            code: DiagnosticCodes.Semantic.OpenGenericTypeTest,
            span: at.Span ?? fallbackSpan);
    }

    /// <summary>
    /// The closed type a non-generic type-test name decides on (arm 2 of <see
    /// cref="DecideBoundTypeTest"/>). A non-generic name is already a single closed CLR type, so this
    /// is a plain <see cref="UserDefinedType"/> — the default-<c>object</c> vector the retired erasure
    /// arm needed is gone (#1708). Generic names never reach here: they fill from the subject or are
    /// refused.
    /// </summary>
    private static SemanticType BuildClosedTypeTestType(TypeSymbol typeSymbol)
        => new UserDefinedType { Symbol = typeSymbol, Name = typeSymbol.Name };

    /// <summary>
    /// Extract a key to use for type narrowing from an expression.
    /// Delegates to <see cref="AstHelper.ExtractNarrowingKey"/>.
    /// </summary>
    private string? ExtractNarrowingKey(Expression expr) => AstHelper.ExtractNarrowingKey(expr);

    /// <summary>Strips any <see cref="Parenthesized"/> wrappers, returning the inner expression —
    /// the node the read sites actually resolve (used to mark type-test operands) and the canonical
    /// callee every call-shape dispatch keys on. Delegates to the shared
    /// <see cref="AstHelper.UnwrapParenthesized"/>, which documents the normalization contract
    /// (#1170).</summary>
    private static Expression UnwrapParenthesized(Expression expr) => AstHelper.UnwrapParenthesized(expr);

    /// <summary>
    /// Runs the statement-level narrowing dataflow analysis (#1042) over a function body's CFG.
    /// The graph comes from the shared <see cref="ControlFlowGraphCache"/> so the validation-pass
    /// consumers (ControlFlowValidator, StructRulesValidator, PropertyValidator) reuse it instead
    /// of rebuilding.
    /// </summary>
    private NarrowingFlowResult ComputeNarrowingFlow(FunctionDef function) =>
        NarrowingFlowAnalysis.Analyze(_controlFlowGraphs.GetOrBuild(function), DenotesBuiltinsModule);

    /// <summary>
    /// Runs the statement-level narrowing dataflow analysis (#1042) over a raw statement list
    /// (module body or property accessor body), via the shared <see cref="ControlFlowGraphCache"/>.
    /// </summary>
    private NarrowingFlowResult ComputeNarrowingFlow(IReadOnlyList<Statement> body) =>
        NarrowingFlowAnalysis.Analyze(_controlFlowGraphs.GetOrBuild(body), DenotesBuiltinsModule);

    /// <summary>
    /// Whether <paramref name="receiver"/> denotes the <c>builtins</c> module, so
    /// <c>builtins.isinstance(x, T)</c> narrows as bare <c>isinstance</c> does (#1381).
    /// </summary>
    /// <remarks>
    /// Resolves the NAME through the symbol table rather than reading
    /// <see cref="SemanticInfo"/>, and that is an ordering requirement, not a preference:
    /// <c>ComputeNarrowingFlow</c> runs before the body walk that would populate expression types,
    /// so a type-based answer — or a mark written during expression checking — does not exist yet.
    /// A module symbol is available after import resolution (Pass 1.5), which is earlier than both.
    ///
    /// <para>Matching the spelling <c>mod.isinstance</c> for an arbitrary <c>mod</c> would be wrong
    /// for the same reason the recogniser is syntactic everywhere else: a user module named
    /// <c>builtins</c>-something, or a local shadowing the name, must not narrow.</para>
    /// </remarks>
    private bool DenotesBuiltinsModule(Expression receiver) =>
        UnwrapParenthesized(receiver) is Identifier id
        && _symbolTable.Lookup(id.Name) is ModuleSymbol moduleSymbol
        && moduleSymbol.IsNetModule
        && string.Equals(moduleSymbol.CanonicalModuleName, "builtins", StringComparison.Ordinal);

    /// <summary>
    /// Resolves the narrowing facts currently in effect (<see cref="_currentFacts"/>) for a narrowing
    /// key against the value's live type, returning the narrowed type and the accessor codegen must
    /// apply at the read site, or null if nothing narrows it. This is the read-time counterpart to the
    /// resolution <see cref="ExtractNarrowedTypes"/> performs at the condition: a <c>RemoveNone</c> fact
    /// strips <see cref="NullableType"/>/<see cref="OptionalType"/> (with the lowering keyed on the live
    /// type shape), an <c>IsType</c> fact resolves the recorded type expression to a cast. When a key
    /// carries both (e.g. <c>x is not None and isinstance(x, T)</c>), the more specific <c>IsType</c>
    /// wins — matching the dict-overwrite precedence in <see cref="ExtractNarrowedTypes"/>'s <c>and</c>
    /// handling. The lowering is materialized per read node so codegen never re-derives flow (#1081).
    /// </summary>
    private bool HasRemoveNoneFact(string key)
    {
        foreach (var fact in _currentFacts)
        {
            if (fact.Key == key && fact.Kind == NarrowingActionKind.RemoveNone)
                return true;
        }
        return false;
    }

    private (SemanticType Type, NarrowedReadLowering Lowering)? ResolveNarrowedTypeFromFacts(string key, SemanticType liveType)
    {
        NarrowingFact? isTypeFact = null;
        NarrowingFact? removeNoneFact = null;
        foreach (var fact in _currentFacts)
        {
            if (fact.Key != key)
                continue;
            if (fact.Kind == NarrowingActionKind.IsType)
                isTypeFact = fact;
            else if (fact.Kind == NarrowingActionKind.RemoveNone)
                removeNoneFact = fact;
        }

        if (isTypeFact?.TypeExpression is { } typeExpr && ResolveIsTypeFactType(typeExpr) is { } narrowed)
            return (narrowed, new NarrowedReadLowering(NarrowedReadKind.Cast, narrowed));

        if (removeNoneFact != null)
            return LoweringForRemoveNone(liveType);

        return null;
    }

    /// <summary>
    /// The single gate every narrowed read passes through before its accessor is materialized for
    /// codegen. It records the lowering unchanged everywhere except at a match SUBJECT carrying a
    /// <see cref="NarrowedReadKind.Cast"/>, where it records nothing (#1370).
    /// <para>
    /// A cast is not load-bearing for a cast-kind narrowing: the arms re-perform the runtime test on
    /// the raw subject, so casting the subject read only tells C# the switch is statically total —
    /// <c>switch (((double)r!))</c> against <c>case double f:</c> proves every later arm dead, and a
    /// <c>case _:</c> arm becomes CS0162 in any warnings-as-errors consumer of the generated C# (the
    /// checked-in spy-test C# is the standing one, by design). Suppressing it here rather than
    /// dropping arms in the emitter keeps the reachability decision in the semantic phase, where the
    /// narrowing fact lives, instead of duplicating Roslyn's analysis (Critical Rule 2).
    /// </para>
    /// <para>
    /// The other kinds ARE load-bearing and are recorded normally: a narrowed <c>T?</c> subject must
    /// still read <c>x.Unwrap()</c> to produce a value the arms can test at all — an un-narrowed
    /// Optional subject is #1358's ICE — and the <c>.Value</c>/<c>!</c> accessors likewise change what
    /// value is switched on rather than merely restating its type. The narrowed TYPE is recorded by
    /// the caller either way, so #1299's pattern filling from the subject is untouched.
    /// </para>
    /// </summary>
    private void RecordNarrowedReadLowering(Expression node, NarrowedReadLowering lowering)
    {
        if (lowering.Kind == NarrowedReadKind.Cast && ReferenceEquals(node, _matchSubjectOperand))
            return;

        _semanticInfo.SetNarrowedReadLowering(node, lowering);
    }

    /// <summary>
    /// The single decision point mapping a <c>RemoveNone</c> narrowing onto a value's un-narrowed
    /// type shape: strips <see cref="NullableType"/>/<see cref="OptionalType"/> and pairs the
    /// underlying type with the accessor codegen must apply at the read site. Shared by the
    /// condition-side (<see cref="ExtractNarrowedTypes"/>) and read-side
    /// (<see cref="ResolveNarrowedTypeFromFacts"/>) resolutions so the fact→accessor mapping cannot
    /// drift between them (#1081). Returns null for shapes a <c>RemoveNone</c> fact cannot narrow.
    /// </summary>
    private static (SemanticType Type, NarrowedReadLowering Lowering)? LoweringForRemoveNone(SemanticType? type)
    {
        return type switch
        {
            NullableType { IsValueType: true } nullable =>
                (nullable.UnderlyingType, new NarrowedReadLowering(NarrowedReadKind.NullableValue)),
            NullableType nullable =>
                (nullable.UnderlyingType, new NarrowedReadLowering(NarrowedReadKind.NullForgiving)),
            OptionalType optional =>
                (optional.UnderlyingType, new NarrowedReadLowering(NarrowedReadKind.UnwrapOptional)),
            _ => null
        };
    }

    /// <summary>
    /// Resolves the (non-narrowed) type of a narrowed operand expression at the condition, so the
    /// <c>RemoveNone</c> leaf can pick the read accessor from its <see cref="NullableType"/>/
    /// <see cref="OptionalType"/> shape: identifiers resolve through the symbol table, member/other
    /// expressions read their already-type-checked type from <see cref="SemanticInfo"/>.
    /// </summary>
    private SemanticType? ResolveNarrowedOperandType(Expression operand)
    {
        if (operand is Identifier id)
            return _symbolTable.Lookup(id.Name) is VariableSymbol varSymbol ? GetVariableType(varSymbol) : null;
        return _semanticInfo.GetExpressionType(operand);
    }

    /// <summary>
    /// Resolves the target type of an <c>IsType</c> narrowing fact (from <c>isinstance(x, T)</c>) —
    /// the read-side resolution, and, through the isinstance leaf of
    /// <see cref="ExtractNarrowedTypes"/>, the condition-side one too.
    /// <para>
    /// Both read the type the TypeChecker's type-operand classifier recorded on this very operand
    /// node, which is also the type codegen emits the <c>is</c> test against. Narrowing and the
    /// emitted test therefore agree by construction rather than by two parallel derivations of the
    /// same expression — the divergence that let #1207 produce a narrowing fact for <c>Box</c> (no
    /// type arguments) while the emitter spelled the unspellable <c>Box&lt;T&gt;</c>.
    /// </para>
    /// <para>
    /// Returns null when the operand was not classified as a type test, which is exactly when codegen
    /// emits no type test either: nothing narrows on the strength of a check that was not made. Facts
    /// themselves stay symbolic and keyed textually (see <c>NarrowingFact</c>), so this resolution is
    /// the only place a <c>SemanticType</c> enters the picture, and fact equality — the property that
    /// lets two <c>isinstance(x, T)</c> checks survive an intersection join at a CFG merge — is
    /// untouched.
    /// </para>
    /// </summary>
    private SemanticType? ResolveIsTypeFactType(Expression typeExpression) =>
        _semanticInfo.GetTypeTestType(typeExpression);

    /// <summary>
    /// Returns true if the given type contains any <see cref="TypeParameterType"/>
    /// (e.g., Iterator&lt;T&gt; contains T). Used during overload resolution to
    /// skip type-matching for generic parameters that C# will infer later.
    /// </summary>
    private static bool ContainsTypeParameter(SemanticType type)
    {
        return type switch
        {
            TypeParameterType => true,
            GenericType gt => gt.TypeArguments.Any(ContainsTypeParameter),
            NullableType nt => ContainsTypeParameter(nt.UnderlyingType),
            OptionalType ot => ContainsTypeParameter(ot.UnderlyingType),
            TupleType tt => tt.ElementTypes.Any(ContainsTypeParameter),
            FunctionType ft => ft.ParameterTypes.Any(ContainsTypeParameter) || ContainsTypeParameter(ft.ReturnType),
            _ => false
        };
    }

    /// <summary>
    /// Check if a source type can be assigned to a target type.
    /// This extends the basic IsAssignableTo to handle nullable types and generic variance.
    /// </summary>
    /// <summary>
    /// Whether a type is a string-backed enum — a member of which is both its own type and its
    /// backing string (#1284).
    /// </summary>
    internal static bool IsStringBackedEnum(SemanticType? type)
        => type is UserDefinedType { Symbol: { TypeKind: TypeKind.Enum, IsStringEnum: true } };

    private Func<Identifier, System.Numerics.BigInteger?> MakeConstantResolver()
        => FoldedIntegerConstantOf;

    /// <summary>
    /// The constant a bare NAME denotes for a compile-time fold (the integer fold, the implicit constant conversion,
    /// a constant bound, the <c>/</c> divisor rule), or null. The name is read through the read's seam,
    /// <see cref="LookupBySpelling"/>: under <c>global x</c> / <c>nonlocal x</c> it is the declared binding, so a
    /// nearer <c>const x</c> never folds in its place (plan-4f7aad D2; @ 16c454704 a nearer <c>const x: int = 2</c> made
    /// <c>7 / x</c> under <c>global x</c> skip the zero guard and print <c>inf</c> over a module <c>x = 0</c>). A fold
    /// keeps its stricter escape rule: the spelling must match the constant's own, either way.
    /// </summary>
    private VariableSymbol? FoldedConstOf(Identifier id)
    {
        var sym = LookupBySpelling(id).Symbol;
        if (sym != null && id.IsNameBacktickEscaped != sym.IsNameBacktickEscaped)
            return null;
        return sym as VariableSymbol is { IsConstant: true } vs ? vs : null;
    }

    private System.Numerics.BigInteger? FoldedIntegerConstantOf(Identifier id)
        => FoldedConstOf(id)?.ConstantValue;

    /// <summary>
    /// The ONE decision behind <c>x op= y</c> on an integer target whose binary result is wider
    /// than the target: whether C# would narrow the result back into the target, in which case the
    /// checker records <c>NarrowTo</c> and the emitter casts the desugared value (#1666).
    /// Returns the type to narrow to, or <c>null</c> — the caller then reports SPY0220.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ECMA-334 §12.21.4 (compound assignment): <c>x op= y</c> with a predefined operator is
    /// evaluated as <c>x = (T)(x op y)</c> when the operator's result is <em>explicitly</em>
    /// convertible to <c>T</c> (the type of <c>x</c>) and <em>either</em> <c>y</c> is implicitly
    /// convertible to <c>T</c> <em>or the operator is a shift operator</em>. Both halves are
    /// implemented here, and both were verified against a <c>net10.0</c> compilation:
    /// <c>sbyte b = 127; b += 1;</c> gives <c>-128</c>; <c>byte u = 0; u -= 1;</c> gives
    /// <c>255</c>; <c>b &lt;&lt;= 1000</c> and <c>b &lt;&lt;= i</c> compile; <c>b += 1000</c> is
    /// CS0031 and <c>b += i</c> is CS0266.
    /// </para>
    /// <para>
    /// The shift carve-out is not an exception the language invents: the right operand of a shift
    /// is a COUNT, not a value of the target's type, so requiring it to fit the target would refuse
    /// <c>x8 &lt;&lt;= 2</c> — a shift by a literal — while admitting <c>x8 += 2</c>. Axiom 1
    /// (.NET first) settles it at zero cost: the rule is C#'s, spelled once.
    /// </para>
    /// <para>
    /// Deliberately integer-only. C# narrows compound assignment for every numeric target, but the
    /// owner's ruling (2026-08-28) is scoped to integer targets, and admitting
    /// <c>f: float32; f += 1.0</c> here would be a language change nobody ruled — it stays SPY0220,
    /// as measured at c68a2683d.
    /// </para>
    /// <para>
    /// Target kind does not appear in this decision, and that is the point: identifier, attribute,
    /// index and dict-value targets all reach it because the caller is the single augmented-result
    /// check in <c>CheckAssignment</c>, and the recorded <c>NarrowTo</c> travels on the
    /// <see cref="Assignment"/> node, which every emitter target-kind arm routes through
    /// <c>GenerateAugmentedValue</c>.
    /// </para>
    /// </remarks>
    private SemanticType? TryNarrowAugmentedResult(
        AssignmentOperator op,
        SemanticType targetType,
        SemanticType valueType,
        SemanticType resultType,
        Expression? value)
    {
        // "Explicitly convertible result" — between integer primitives an explicit conversion
        // always exists, so this reduces to: both the result and the target are integers. A
        // non-primitive target (a user type with operator methods, a generic) is not this rule's
        // subject and keeps the SPY0220 it has always drawn.
        if (!Registry.PrimitiveCatalog.IsInteger(targetType) || !Registry.PrimitiveCatalog.IsInteger(resultType))
            return null;

        // Shift: the count never has to fit the target (§12.21.4's own carve-out).
        if (op is AssignmentOperator.LeftShiftAssign or AssignmentOperator.RightShiftAssign)
            return targetType;

        // Standard implicit conversion — narrow-or-equal width, e.g. `x8 += y8`, `u32 //= v32`.
        if (IsAssignable(valueType, targetType))
            return targetType;

        // §10.2.11 constant conversion — `x8 += 1`, `x8 %= 2`, `u8 -= 1`. Same helper, same
        // range check and same const-reference folding the declaration position uses (#1355), so
        // `const L: int = 100` then `x8 += L` narrows and `x8 += 300` does not.
        return ImplicitConversions.IsImplicitIntegerConstantConversion(value, valueType, targetType, MakeConstantResolver())
            ? targetType : null;
    }

    private bool IsAssignable(SemanticType source, SemanticType target)
    {
        // Allow assignment to UnknownType to avoid cascading errors
        // (e.g., when a parameter has no type annotation)
        if (target is UnknownType)
            return true;

        // First check the standard assignability
        if (source.IsAssignableTo(target))
            return true;

        // A string-backed enum member IS its string, exactly as CPython's StrEnum is
        // (`isinstance(LogLevel.INFO, str)` is True). The emitted class carries
        // `implicit operator string`, so this is stating a conversion .NET already performs —
        // `IsAssignable` does not consult user conversions, so the rule is explicit (#1284).
        if (IsStringBackedEnum(source) && target is BuiltinType { Name: BuiltinNames.Str })
            return true;

        // Non-nullable type can be assigned to nullable version of the same type.
        // Recurse through IsAssignable (not just IsAssignableTo) so the underlying-type check
        // also benefits from the CLR-metadata fallback below — this is what lets a builtin
        // `bytes` argument bind to a `Bytes?` (Nullable<Bytes>) parameter (#890).
        if (target is NullableType nullable)
        {
            return IsAssignable(source, nullable.UnderlyingType);
        }

        // Tuple elements are compared through the checker's IsAssignable (variance, CLR,
        // provenance arms reachable) — not the data-level TupleType.IsAssignableTo which
        // bypasses them (#1701).
        if (source is TupleType sourceTuple && target is TupleType targetTuple
            && sourceTuple.ElementTypes.Count == targetTuple.ElementTypes.Count)
        {
            for (int i = 0; i < sourceTuple.ElementTypes.Count; i++)
            {
                if (!IsAssignable(sourceTuple.ElementTypes[i], targetTuple.ElementTypes[i]))
                    return false;
            }
            return true;
        }

        // FunctionType is assignable to a delegate type if the signatures are compatible
        if (source is FunctionType sourceFt)
        {
            var delegateInvoke = TryGetDelegateInvokeMethod(target);
            if (delegateInvoke != null)
            {
                // Compare parameter counts
                if (sourceFt.ParameterTypes.Count != delegateInvoke.Parameters.Count)
                    return false;

                // Compare parameter types
                for (int i = 0; i < sourceFt.ParameterTypes.Count; i++)
                {
                    var invokeParamType = delegateInvoke.Parameters[i].Type;

                    // Either direction, and each direction falls back to IsAssignable — the same
                    // rule the RETURN position below already uses, and the same rule an ordinary
                    // argument slot uses. Without the fallback a parameter position answered
                    // STRICTER here than everywhere else: `str` into `object | None` is accepted at
                    // a call (`take("hi")` runs) and was refused as a delegate parameter, so
                    // `f: Act = show` with `show(msg: object | None)` drew SPY0220 for a conversion
                    // C# performs. That gap only became reachable from ordinary code once
                    // `print`'s `params object?[]` was typed faithfully (#1847), which is how it
                    // was found; it is refused at f84701e04 too.
                    if (!invokeParamType.IsAssignableTo(sourceFt.ParameterTypes[i])
                        && !sourceFt.ParameterTypes[i].IsAssignableTo(invokeParamType)
                        && !IsAssignable(invokeParamType, sourceFt.ParameterTypes[i])
                        && !IsAssignable(sourceFt.ParameterTypes[i], invokeParamType))
                        return false;
                }

                // Compare return types
                if (delegateInvoke.ReturnType is not VoidType && sourceFt.ReturnType is not VoidType)
                {
                    if (!sourceFt.ReturnType.IsAssignableTo(delegateInvoke.ReturnType)
                        && !IsAssignable(sourceFt.ReturnType, delegateInvoke.ReturnType))
                        return false;
                }

                return true;
            }
        }

        // Two function types, re-compared with the knowledge the record does not have. Same shape as
        // FunctionType.IsAssignableTo — parameters either way, return one way — but each position goes
        // through IsAssignable, so a position type that needs the symbol table or CLR provenance gets
        // the same answer here that it gets anywhere else. The delegate branch above already recurses
        // this way for its return type; this is that rule for the FunctionType-to-FunctionType case.
        //
        // Reached only after the record-level check at the top failed, so it can widen but never narrow.
        // What it buys (#1252): a lambda returning a CLR `List[int]` matches a mapped
        // `(int) -> list[int]` formal, because the return position finally asks .NET about the origin
        // rather than comparing `List` to `list` as text.
        if (source is FunctionType structuralSource && target is FunctionType structuralTarget
            && structuralSource.ParameterTypes.Count == structuralTarget.ParameterTypes.Count)
        {
            var compatible = true;
            for (int i = 0; i < structuralSource.ParameterTypes.Count && compatible; i++)
            {
                compatible = IsAssignable(structuralTarget.ParameterTypes[i], structuralSource.ParameterTypes[i])
                             || IsAssignable(structuralSource.ParameterTypes[i], structuralTarget.ParameterTypes[i]);
            }

            if (compatible
                && (structuralTarget.ReturnType is VoidType
                    || structuralSource.ReturnType is VoidType
                    || IsAssignable(structuralSource.ReturnType, structuralTarget.ReturnType)))
            {
                return true;
            }
        }

        // Generic variance (#827): same-name generics check per-type-parameter variance
        // from the definition's TypeParameterDefs; different-name generics check
        // assignability through implemented interfaces and base classes
        // (e.g., list[int] → IEnumerable[int], MyList[int] → list[int]).
        //
        // A NON-generic source reaches the same walk through AsInstantiatedGeneric (#1244): the
        // question `class StrHolder(Holder[str])` → `Holder[str]` asks exactly what the generic
        // source already asks — "does this declaration have the target among its instantiated
        // supertypes?" — and the answer must not depend on whether the implementing class happens
        // to have type parameters of its own. `class Box[T](Holder[T])` → `Holder[int]` worked
        // before this; `class StrHolder(Holder[str])` → `Holder[str]` did not.
        //
        // This lives here rather than on UserDefinedType.IsAssignableTo because the walk needs the
        // symbol table, the SemanticBinding and the TypeResolver, none of which a SemanticType
        // record can reach; a second, weaker hierarchy walk over there would be the parallel-site
        // hazard (#1145), not a fix.
        // Target-side symmetry (#1865): a GenericType target already gets a variance walk above;
        // a non-generic interface or class target (ISized, IBoolConvertible, an explicit
        // non-generic user interface) asks the identical question through the same zero-argument
        // view AsInstantiatedGeneric already gives a non-generic SOURCE (#1244) — so
        // `G[A]` reaches every interface its declaration reaches, generic or not, without a
        // second, weaker walk living on the data-level UserDefinedType (the #1145 hazard).
        if (AsInstantiatedGeneric(source) is { } sourceGeneric)
        {
            var targetGeneric = target as GenericType
                ?? (target is UserDefinedType { Symbol.TypeKind: TypeKind.Interface or TypeKind.Class }
                    ? AsInstantiatedGeneric(target)
                    : null);
            if (targetGeneric != null)
            {
                var varianceResult = IsGenericAssignableWithVariance(sourceGeneric, targetGeneric);
                if (varianceResult == true)
                    return true;
                if (varianceResult == false)
                    return false;
                // null → no opinion, continue to CLR fallback
            }
        }

        // CLR fallback: when both types have CLR metadata (e.g., module-discovered types like
        // StringIO and TextWriter that may be different SemanticType subtypes), use reflection
        // to check inheritance. This covers cross-subtype assignability that the standard
        // IsAssignableTo checks miss, including Sharpy collection types (list/dict/set) being
        // passed to CLR parameters expecting IEnumerable, ICollection<T>, etc.
        var sourceClr = TryGetClrType(source);
        var targetClr = TryGetClrType(target);
        if (sourceClr != null && targetClr != null && targetClr.IsAssignableFrom(sourceClr))
            return true;

        // Provenance-scoped widening (#1260): a formal the bridge MAPPED from CLR metadata is spelled in
        // Sharpy vocabulary but means the CLR type it came from, and the check above asks the wrong
        // question about it — `Sharpy.List<int>.IsAssignableFrom(System.List<int>)` is false, so
        // `outer.concat(inner)` with a CLR `List[int]` drew SPY0220 for a call C# binds natively.
        //
        // Asking .NET about the ORIGIN instead accepts exactly the calls .NET binds and nothing more,
        // and it needs no codegen support: the emitted call's real formal IS that CLR type, so the
        // actual goes in unconverted. Scoped by construction — a `list[int]` written in Sharpy source
        // has no provenance, so a native parameter stays strict and no hidden copy is introduced.
        if (sourceClr != null && target is GenericType { ClrOriginTypeName: not null } mappedTarget
            && Discovery.ClrTypeHelper.ClrOriginIsSatisfiedBy(mappedTarget, sourceClr, TryGetClrType))
        {
            return true;
        }

        // A CLR sequence interface the bridge kept as itself lands in a Sharpy `list[E]` slot exactly
        // as a bridge-mapped `list[E]` does — .NET says it IS an IEnumerable<E>, and the same
        // `new Sharpy.List<E>(source)` copy converts it. The two halves are stated together:
        // TryGetClrSequenceInterfaceElement is what RecordSequenceMaterialization keys on, so this
        // accepts exactly the assignments the ring can carry out and never one it cannot (#1390).
        if (target is GenericType { Name: BuiltinNames.List, ClrOriginTypeName: null, TypeArguments.Count: 1 } listSlot
            && TryGetClrSequenceInterfaceElement(source) is { } sequenceElement
            && IsAssignable(sequenceElement, listSlot.TypeArguments[0]))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// The type as an instantiated generic, for the one supertype walk in
    /// <see cref="IsGenericAssignableWithVariance"/>. A <see cref="GenericType"/> is already one; a
    /// user-defined type backed by a resolved symbol becomes the zero-argument instantiation of that
    /// symbol, which is what a non-generic declaration IS. Anything else has no declaration to walk.
    /// <para>The zero-argument view is exact, not a convenience: <c>GenericInstantiationWalker</c>
    /// builds its initial substitution from (type parameters, type arguments), and a non-generic
    /// declaration has none of either, so the empty map is the correct starting point and its
    /// base-list entries (<c>Holder[str]</c>) resolve to their written arguments unchanged. A symbol
    /// that IS generic but was referenced without arguments produces an arity mismatch there and
    /// yields no supertypes — no opinion, which leaves the CLR fallback in charge exactly as
    /// before (#1244).</para>
    /// </summary>
    private static GenericType? AsInstantiatedGeneric(SemanticType type) => type switch
    {
        GenericType generic => generic,
        UserDefinedType { Symbol: { } symbol } => new GenericType
        {
            Name = symbol.Name,
            TypeArguments = new List<SemanticType>(),
            GenericDefinition = symbol
        },
        _ => null
    };

    /// <summary>
    /// Argument-binding assignability: standard <see cref="IsAssignable"/>, the
    /// list[T] → array[T] coercion for CLR T[] parameters (#959), and the
    /// dict[K,V] → iterable[K] acceptance for an argument codegen projects to its keys (#1159).
    /// Both extensions are scoped to the argument-binding boundary on purpose — general
    /// assignment keeps list[T] ↛ array[T] (Decision #2, #944) and dict ↛ list, so e.g.
    /// <c>arr: array[int] = lst</c> stays an error. Each has a matching codegen bridge
    /// (<c>RoslynEmitter.ApplyArrayBridge</c>, <c>RoslynEmitter.ApplyIterableProjection</c>); the
    /// checker and the emitter must agree on which arguments are coercible.
    /// </summary>
    /// <param name="allowConstantConversion">
    /// Whether an in-range integer constant may satisfy a small-width parameter (#1355). True at
    /// the argument-binding boundary AND during overload applicability filtering. §10.2.11 constant
    /// conversions participate in C# overload resolution; the resulting ties are broken by the
    /// identity-match → better-conversion-target → signed-beats-unsigned chain in
    /// <c>IsMoreSpecificOverload</c> (#1464).
    /// </param>
    private bool IsArgumentAssignable(
        SemanticType source,
        SemanticType target,
        Expression? argument = null,
        bool allowConstantConversion = true)
    {
        // Every value SHAPE is the store seam's decision — an in-range integer constant, an
        // unsuffixed float literal into float32/decimal, a literal-derived string into
        // LiteralString, a conditional whose branches are all admitted. This method used to
        // re-implement three of those arms and omit the rest, so an argument slot answered a
        // different question than a declaration slot for the same value (#1698, #1688, #1731).
        // Side-effect free on purpose: this runs during overload PROBING, where no candidate has
        // been chosen yet and no fact may be recorded. The final binding site applies the verdict
        // through ApplyArgumentConversion.
        //
        // #1721: a `None()` argument at an overload set is probed as the no-binding mask — an
        // Optional over a synthetic parameter — and is applicable to exactly the candidates whose
        // slot is an Optional. That is what makes `f(None())` select `f(x: T?)` from `{T, T?}` by
        // construction, without ever typing `None()` against `T`. Once bound to the winner's slot
        // the argument's type IS that slot and the seam's identity verdict below answers.
        if (IsNoBindingMask(source))
            return target is OptionalType;

        if (IsAcceptedVerdict(ClassifyStore(
                StorePosition.ArgumentPositional, argument, source, target, allowConstantConversion)))
        {
            return true;
        }

        // list[T] → array[T]: element types must match exactly (UnknownType acts as a
        // wildcard for empty list literals) so codegen's .ToArray() produces an array of
        // the parameter's element type. Using IsAssignable on the element would wrongly
        // permit list[int] → array[float] (numeric widening), whose int[] cannot bind to
        // a C# double[].
        if (source is GenericType { Name: "list" } listType
            && target is GenericType { Name: "array" } arrayType
            && listType.TypeArguments.Count == 1
            && arrayType.TypeArguments.Count == 1
            && (listType.TypeArguments[0] is UnknownType
                || arrayType.TypeArguments[0] is UnknownType
                || listType.TypeArguments[0].Equals(arrayType.TypeArguments[0])))
        {
            return true;
        }

        // An argument in an iterable position binds through its PROJECTED type — the list[element]
        // codegen will actually pass (#1159, #1198). Re-entering this method (rather than
        // IsAssignable) lets the projection compose with the array coercion above; it terminates
        // because the recursive call passes no argument node, so nothing is re-projected.
        if (ProjectedArgumentType(argument) is { } projected)
            return IsArgumentAssignable(projected, target, argument: null);

        return false;
    }

    /// <summary>
    /// The clause that tells a user holding an <c>Optional[T]</c> what to do about it. Appended to the
    /// argument type-mismatch that <see cref="IsArgumentAssignable"/>'s refusal produces (#1397).
    ///
    /// <para>It is not decoration. <c>OptionalType</c> and <c>NullableType</c> both render as
    /// <c>T?</c>, so the strict-to-loose cell — an <c>Optional[str]</c> handed to a <c>str | None</c>
    /// formal — otherwise reads "cannot pass argument of type 'str?' to parameter of type 'str?'",
    /// a tautology the reader cannot act on. Naming the argument's Optional-ness says which of the
    /// two <c>T?</c>s is which, and states the remedy the type exists to require.</para>
    /// </summary>
    /// <param name="noun">
    /// What the refused value is called at this position — "argument" at an argument slot, "value"
    /// everywhere else. The rule is one rule (Decision 1: the steer applies at EVERY position);
    /// only the noun in the sentence follows the position.
    /// </param>
    private static string DescribeOptionalArgument(
        SemanticType argumentType, SemanticType parameterType, string noun = "argument")
        => argumentType is OptionalType optional && parameterType is not OptionalType
            ? $" — the {noun} is Optional[{optional.UnderlyingType.GetDisplayName()}]; narrow it"
              + " ('if x is not None:') or unwrap it first"
            : string.Empty;

    /// <summary>
    /// The inward-conversion steer for a CLR value refused at a Sharpy-collection position:
    /// honest borders (#1517, #1531) refuse the implicit crossing, and the steer names the
    /// explicit constructor that performs it. Guarded to CLR-origin sources so a user generic
    /// that happens to share a BCL name never draws BCL advice.
    /// </summary>
    private static string DescribeClrCollectionConversionSteer(SemanticType sourceType, SemanticType targetType)
    {
        if (sourceType is GenericType { Name: BuiltinNames.Array }
            && targetType is GenericType { Name: BuiltinNames.List })
        {
            return " — a CLR array does not convert implicitly; copy explicitly with 'list(...)'";
        }

        if (sourceType is GenericType source
            && (source.ClrOriginTypeName is { Length: > 0 } || source.GenericDefinition?.ClrType is not null)
            && targetType is GenericType target)
        {
            var constructor = (source.Name, target.Name) switch
            {
                ("HashSet", BuiltinNames.Set) => "set",
                ("HashSet", BuiltinNames.FrozenSet) => "frozenset",
                ("Dictionary", BuiltinNames.Dict) => "dict",
                ("Dictionary", BuiltinNames.FrozenDict) => "frozendict",
                ("List", BuiltinNames.List) => "list",
                _ => null,
            };
            if (constructor != null)
            {
                return $" — a CLR {source.Name} does not convert implicitly; convert inward with '{constructor}(...)'";
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// The type an argument expression binds through in an iterable position — <c>list[element]</c>,
    /// with <c>element</c> whatever the recorded mark says the source iterates as — or null when the
    /// argument carries no mark. The single gate every argument-binding consumer shares (#1159, #1198).
    ///
    /// <para>Acceptance and lowering are one decision here on purpose. The mark is recorded by
    /// <see cref="RecordIterableArgumentMarks"/> before any dispatch, exactly for the iterable
    /// positions the ring knows about (<see cref="GetBuiltinIterableKeyPositions"/>,
    /// <see cref="GetMemberIterableKeyPositions"/>) and only for sources the emitter can also lower
    /// (<see cref="ClassifyIterableSource"/>). Gating acceptance on that mark means a source is
    /// never type-accepted in a position the emitter would pass unusable — a dict passed unprojected
    /// compiles to C# handing <c>IEnumerable&lt;KeyValuePair&lt;K,V&gt;&gt;</c> where
    /// <c>IEnumerable&lt;K&gt;</c> is required (CS1503), and a tuple passed unbridged has no
    /// <c>IEnumerable&lt;T&gt;</c> at all (CS1503/CS0411). Adding a builtin/method to the position
    /// tables therefore grants acceptance and lowering together; neither can drift ahead of the
    /// other.</para>
    /// </summary>
    private SemanticType? ProjectedArgumentType(Expression? argument)
    {
        if (argument == null || _semanticInfo.GetIterableProjection(argument) is not { } projection)
            return null;

        return new GenericType
        {
            Name = BuiltinNames.List,
            TypeArguments = new List<SemanticType> { projection.ElementType }
        };
    }

    /// <summary>
    /// Checks generic-to-generic assignability using per-type-parameter variance (#827).
    /// Same-name generics compare each argument position under the definition's declared
    /// variance; different-name generics walk the source's instantiated supertypes
    /// (interfaces and base classes) to find one matching the target, then apply the
    /// supertype definition's variance.
    /// Returns <c>true</c> when assignable (variance satisfied), <c>false</c> when
    /// authoritatively rejected (a matching definition was found but variance is
    /// violated), and <c>null</c> when no opinion (no matching definition/supertype
    /// found; the CLR reflection fallback is appropriate) (#829).
    /// </summary>
    private bool? IsGenericAssignableWithVariance(GenericType source, GenericType target)
    {
        var sourceDef = GenericInstantiationWalker.ResolveDefinition(source, _symbolTable);
        var targetDef = GenericInstantiationWalker.ResolveDefinition(target, _symbolTable);

        // Same-type fast path: compare definitions by symbol identity (#1330)
        if (sourceDef != null && targetDef != null && TypeHierarchyService.IsSameType(sourceDef, targetDef))
        {
            if (source.TypeArguments.Count != target.TypeArguments.Count)
                return false;

            if (sourceDef.TypeParameters.Count != source.TypeArguments.Count)
                return null;

            return TypeArgumentsSatisfyVariance(
                sourceDef.TypeParameters, source.TypeArguments, target.TypeArguments);
        }

        // Interface or base-class assignment: find an instantiated supertype of the
        // source matching the target's definition by symbol identity (#1330).
        var rejected = false;
        foreach (var supertype in GenericInstantiationWalker.EnumerateSupertypes(
                     source, _symbolTable, SemanticBinding, _typeResolver))
        {
            // The name comparison is a LAST RESORT, reachable only where identity cannot speak at all:
            // a CLR-discovered definition (`IList` off a walked `list[Dog]`, carrying neither module nor
            // file) against a target resolved with module context. IsSameType answers conservative-false
            // there, which means "not enough information", and taking that as "different declaration"
            // costs the two variance refusals and the cross-module interface spellings their SEMANTIC
            // verdict — `list[Dog]` into `IList[Animal]` stops being SPY0220 and becomes CS1503.
            //
            // Gated, not unconditional (#1330). Two modules each declaring `interface Holder[T]` both
            // carry DefiningFilePath, so identity is authoritative for them and the name never gets a
            // vote — which is exactly the acceptance that used to reach codegen as CS0266.
            var definitionsMatch = targetDef != null
                && (TypeHierarchyService.IsSameType(supertype.Definition, targetDef)
                    || (!TypeHierarchyService.HasComparableIdentityContext(supertype.Definition, targetDef)
                        && supertype.Definition.Name == target.Name));
            if (!definitionsMatch || supertype.TypeArguments.Count != target.TypeArguments.Count)
            {
                continue;
            }

            if (TypeArgumentsSatisfyVariance(
                    supertype.Definition.TypeParameters, supertype.TypeArguments, target.TypeArguments))
            {
                return true;
            }

            rejected = true;
        }

        return rejected ? false : (bool?)null;
    }

    /// <summary>
    /// Whether a WRITTEN generic type names the same declaration as <paramref name="target"/>.
    ///
    /// <para>The written name is not evidence of identity on its own: two modules may each declare
    /// <c>class Bag[T]</c>, and treating those as one declaration is how an argument vector from one
    /// gets stamped onto the other and reaches codegen as CS0029/CS0305 (#1330). So the written type
    /// is resolved to its definition and compared by symbol, and the name decides only where identity
    /// genuinely cannot: a synthesized type that carries no definition to resolve, or the mixed
    /// CLR/source context <see cref="TypeHierarchyService.IsSameType"/> answers conservative-false
    /// for. This is the same gate the supertype match in
    /// <see cref="IsGenericAssignableWithVariance"/> uses; the two must not drift.</para>
    /// </summary>
    private bool NamesSameDeclaration(GenericType written, TypeSymbol target)
    {
        var writtenDefinition = GenericInstantiationWalker.ResolveDefinition(written, _symbolTable);
        if (writtenDefinition == null)
            return written.Name == target.Name;

        return TypeHierarchyService.IsSameType(writtenDefinition, target)
            || (!TypeHierarchyService.HasComparableIdentityContext(writtenDefinition, target)
                && written.Name == target.Name);
    }

    /// <summary>
    /// Checks each type-argument position under the corresponding type parameter's
    /// declared variance: covariant (out) positions require source → target
    /// assignability, contravariant (in) positions require target → source, and
    /// invariant positions require equivalent types.
    /// </summary>
    private bool TypeArgumentsSatisfyVariance(
        IReadOnlyList<TypeParameterDef> typeParameters,
        IReadOnlyList<SemanticType> sourceArguments,
        IReadOnlyList<SemanticType> targetArguments)
    {
        for (int i = 0; i < sourceArguments.Count; i++)
        {
            var variance = i < typeParameters.Count
                ? typeParameters[i].Variance
                : TypeParameterVariance.None;
            var sourceArg = sourceArguments[i];
            var targetArg = targetArguments[i];

            // UnknownType acts as a wildcard — allows empty collection literals
            // (list[<?>], dict[<?>,<?>]) to satisfy any argument position.
            if (sourceArg is UnknownType || targetArg is UnknownType)
                continue;

            var satisfied = variance switch
            {
                TypeParameterVariance.Covariant => IsVarianceConvertible(sourceArg, targetArg),
                TypeParameterVariance.Contravariant => IsVarianceConvertible(targetArg, sourceArg),
                _ => IsIdenticalTypeArgument(sourceArg, targetArg),
            };

            if (!satisfied)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Whether a DECLARED-variant type-argument position admits <paramref name="from"/> where
    /// <paramref name="to"/> is expected: an identity conversion, or an implicit REFERENCE conversion.
    /// Not general assignability — .NET's variance is defined over reference conversions only, so
    /// `IEnumerable<sbyte>` is not an `IEnumerable<int>` and
    /// `IEnumerable<int>` is not an `IEnumerable<object>` however freely `sbyte` widens and `int` boxes.
    ///
    /// <para>Asking plain <see cref="IsAssignable"/> here accepted both, and each landed as CS1503
    /// behind SPY0908 — `IEnumerable[int8]` into an `IEnumerable[int]` formal and `IEnumerable[int]`
    /// into an `IEnumerable[object]` formal (measured @ 311252e33). A value-typed argument therefore
    /// satisfies a variant position only by identity; the widening a user wants is a new sequence, not
    /// a conversion of the one they have.</para>
    ///
    /// <para>Also the element rule for the collection mutators, whose CLR parameter is a covariant
    /// `IEnumerable<T>`: `xs: list[Animal]; xs += ds` copies `Dog`s in and keeps working, while
    /// `xs: list[int]; xs += list[int8]` is refused by name instead of reaching `Extend` as CS1503 —
    /// #1682's rule for `dict |=`, stated once for every mutator arm.</para>
    /// </summary>
    private bool IsVarianceConvertible(SemanticType from, SemanticType to)
        => IsIdenticalTypeArgument(from, to)
            || (!from.IsValueType && !to.IsValueType && IsAssignable(from, to));

    /// <summary>
    /// Type IDENTITY, which is what an invariant type-argument position requires — <c>list[Dog]</c> is
    /// not a <c>list[Animal]</c> and <c>list[int8]</c> is not a <c>list[int]</c>, exactly as
    /// <c>Sharpy.List&lt;T&gt;</c> is invariant in C# (generic_variance.md, Axiom 1).
    ///
    /// <para>Identity, not <see cref="SemanticType.CanonicalKey"/> string equality: one type can have
    /// more than one spelling, and an invariant position must not refuse a value for being written the
    /// other way. Two such pairs are load-bearing in this repository and each cost a fixture when the
    /// raw key comparison shipped alone — <c>Self</c> inside <c>class Node</c> IS <c>Node</c>
    /// (<c>list[Self]</c> into <c>list[Node]</c>, #1342's own control), and the builtin <c>bytes</c>
    /// and the CLR-discovered <c>Bytes</c> are both <c>Sharpy.Bytes</c> (<c>b.split()</c> returns
    /// <c>list[Bytes]</c> into a declared <c>list[bytes]</c>, #890's spelling split).</para>
    ///
    /// <para>Widening is still refused in every arm: the symbol comparison asks for the SAME
    /// declaration (Dog is not Animal), the CLR comparison for the SAME runtime type (sbyte is not
    /// int32), and a nested generic is compared argument-by-argument through this same predicate, so
    /// <c>list[IEnumerable[Dog]]</c> stays out of <c>list[IEnumerable[Animal]]</c> — C#'s rule that an
    /// invariant position admits an identity conversion only.</para>
    /// </summary>
    private bool IsIdenticalTypeArgument(SemanticType source, SemanticType target)
    {
        // The nullable-reference ANNOTATION is erased FIRST, once, for every arm below: it is not
        // part of a type's identity at runtime (`Sharpy.List<string?>` and `Sharpy.List<string>` are
        // one CLR type) and the rule has a single statement so no position can answer it differently
        // from another (#1848). The leaf arm at the bottom reached the same answer by accident, via
        // the CLR type of `str | None` being System.String; the nested and symbol arms did not.
        var sourceArg = SemanticType.EraseNullableReferenceAnnotations(source);
        var targetArg = SemanticType.EraseNullableReferenceAnnotations(target);

        if (sourceArg.CanonicalKey == targetArg.CanonicalKey)
            return true;

        // An INSTANTIATED generic is identical when its own arguments are: identity recurses, it does
        // not become assignability one level down, and it never asks the CLR — `TryGetClrType`
        // substitutes `typeof(object)` for an argument it cannot map (its own documented behavior for
        // the assignability fallback), so `list[Dog]` and `list[Animal]` would both answer
        // `Sharpy.List<object>` and compare identical. That is how `list[list[Dog]]` reached Roslyn as
        // CS1503 while the flat `list[Dog]` was already refused by name.
        if (sourceArg is GenericType || targetArg is GenericType)
        {
            return sourceArg is GenericType nestedSource
                && targetArg is GenericType nestedTarget
                && nestedSource.Name == nestedTarget.Name
                && nestedSource.TypeArguments.Count == nestedTarget.TypeArguments.Count
                && !nestedSource.TypeArguments
                    .Where((arg, i) => !IsIdenticalTypeArgument(arg, nestedTarget.TypeArguments[i]))
                    .Any();
        }

        // Same declaration under two spellings (Self ↔ its declaring type).
        var sourceSymbol = IdentityDeclarationOf(sourceArg);
        var targetSymbol = IdentityDeclarationOf(targetArg);
        if (sourceSymbol != null && targetSymbol != null
            && TypeHierarchyService.IsSameType(sourceSymbol, targetSymbol))
        {
            return true;
        }

        // Same runtime type under two spellings (builtin `bytes` ↔ CLR-discovered `Bytes`). Leaf types
        // only, by the guard above.
        var sourceClr = TryGetClrType(sourceArg);
        return sourceClr != null && sourceClr == TryGetClrType(targetArg);
    }

    /// <summary>
    /// The declaration a type argument denotes, for the identity comparison above. <c>Self</c> denotes
    /// the type it was written inside; a user-defined or generic type denotes its own symbol. Anything
    /// else has no declaration to compare and answers null, which leaves the decision to the other arms.
    /// </summary>
    private static TypeSymbol? IdentityDeclarationOf(SemanticType type) => type switch
    {
        SelfType self => self.DeclaringType,
        // An INSTANTIATED generic is deliberately not reduced to its definition here: `list[Dog]` and
        // `list[Animal]` share one definition symbol, and answering it would call them identical. Their
        // identity is decided argument-by-argument in the nested arm.
        GenericType => null,
        _ => type.DeclaringSymbol,
    };

    /// <summary>
    /// The Sharpy-native form of a bridge-mapped collection type — the same type with its CLR
    /// provenance dropped. A value of this type is backed by the Sharpy wrapper (<c>Sharpy.List&lt;T&gt;</c>),
    /// which is what a Sharpy slot means by <c>list[T]</c>.
    ///
    /// <para>Only a generic the bridge COLLAPSED onto a Sharpy collection name has a native form to
    /// take. A CLR generic kept as itself (<c>Stack[int]</c>, <c>IOrderedEnumerable[T]</c>) stays
    /// exactly what it is, provenance included: on a warm build that provenance is the restored
    /// type's only identity — <c>GenericDefinition</c> never survives the symbol cache — and dropping
    /// it here turned <c>s = make(); s.no_such_member()</c> permissive (CS1061 behind SPY0908) while
    /// <c>make().no_such_member()</c> on the same build refused SPY0203 (#1568).</para>
    ///
    /// <para>Nor does a value the binding will NOT materialize have a native form: a provenance-free
    /// <c>list[T]</c> resolves to <c>Sharpy.List&lt;T&gt;</c> (#2449), which an
    /// <c>IEnumerable&lt;KeyValuePair&lt;K, V&gt;&gt;</c> left as it is (see
    /// <see cref="IsUnmaterializedClrSequence"/>) is not. It keeps its origin, so it answers exactly as
    /// the inline spelling does and <c>pairs * 2</c> stays SPY0222 rather than reaching Roslyn.</para>
    /// </summary>
    private static SemanticType NativeCollectionForm(SemanticType type)
    {
        if (type is not GenericType { ClrOriginTypeName: { } origin } mapped
            || Discovery.ClrTypeBridge.SpecialCases.SharpyCollectionFullName(mapped.Name) is not { } wrapper)
        {
            return type;
        }

        return origin == wrapper || IsUnmaterializedClrSequence(mapped)
            ? mapped with { ClrOriginTypeName = null }
            : type;
    }

    /// <summary>
    /// The element of a bridge-mapped CLR sequence INTERFACE — a generic the bridge kept as ITSELF
    /// (<c>IOrderedEnumerable[T]</c>) instead of collapsing onto a Sharpy collection name, and which
    /// .NET says is an <c>IEnumerable&lt;E&gt;</c>. Null for anything else.
    ///
    /// <para>
    /// Such a value is a sequence that no Sharpy collection name describes, so it reaches a
    /// <c>list[E]</c> slot by the same pair a mapped <c>list[E]</c> uses: <see cref="IsAssignable"/>
    /// accepts it and <see cref="RecordSequenceMaterialization"/> emits the copy. The two must agree —
    /// accepting an assignment the materialization ring cannot convert only moves the failure into
    /// codegen (#1390).
    /// </para>
    ///
    /// <para>
    /// Scoped to INTERFACES: a mapped CLR class (<c>NdArray[T]</c>) is a first-class Sharpy type whose
    /// own identity a list slot must not silently consume, and a mapped collection already has an arm
    /// of its own below.
    /// </para>
    /// </summary>
    private static SemanticType? TryGetClrSequenceInterfaceElement(SemanticType type)
    {
        if (type is not GenericType { TypeArguments.Count: 1 } mapped
            || mapped.GenericDefinition?.ClrType is not { IsInterface: true, IsGenericTypeDefinition: true } definition)
        {
            return null;
        }

        var isSequence = definition.GetInterfaces()
            .Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));

        return isSequence ? mapped.TypeArguments[0] : null;
    }

    /// <summary>
    /// Whether <paramref name="type"/> is a value the checker calls a Sharpy collection but codegen
    /// emits as some OTHER CLR type — a bridge-mapped <c>list</c>/<c>set</c>/<c>dict</c> whose origin
    /// is not the Sharpy wrapper. These are the values that need materializing before they can be used
    /// as what their own semantic type says they are (#1251).
    ///
    /// <para>
    /// A mapping whose origin IS the Sharpy wrapper (<c>Sharpy.List&lt;T&gt;</c> mapped to
    /// <c>list[T]</c>) is excluded: the emitted type already matches, so wrapping it would add a copy
    /// that changes aliasing while fixing nothing. So is any mapped generic that is not one of the
    /// three collections — a <c>DictKeyView</c> is not a slot type.
    /// </para>
    /// </summary>
    private static bool IsUnmaterializedClrSequence(SemanticType type)
    {
        // A CLR sequence interface the bridge kept as itself is unmaterialized by construction: no
        // Sharpy collection name describes it, so nothing about it can already BE the wrapper (#1390).
        if (TryGetClrSequenceInterfaceElement(type) is { } interfaceElement)
            return IsMaterializableElement(interfaceElement);

        // #1517 honest borders, decided: a concrete HashSet/Dictionary/List no longer spells a
        // builtin name, so it deliberately exits this predicate (and the materialization it
        // gates). That is the policy, not a leak — implicit materialization at the seam was
        // exactly the double-identity honest borders retired; those values now REFUSE at
        // annotation/argument/operator positions with an inward-conversion steer instead of
        // silently copying. Only bridge-collapsed spellings (interfaces, Sharpy wrappers) remain
        // materialization candidates below.
        if (type is not GenericType { ClrOriginTypeName: { Length: > 0 } origin } mapped)
            return false;

        var sharpyWrapper = mapped.Name switch
        {
            BuiltinNames.List => Discovery.ClrTypeBridge.SpecialCases.SharpyListFullName,
            BuiltinNames.Dict => Discovery.ClrTypeBridge.SpecialCases.SharpyDictFullName,
            BuiltinNames.Set => Discovery.ClrTypeBridge.SpecialCases.SharpySetFullName,
            _ => null
        };

        if (sharpyWrapper == null || origin == sharpyWrapper)
            return false;

        // A collection whose element the bridge could not represent (`object`) is left alone. The
        // element type is a degradation, not a fact, and materializing would MAKE IT BINDING: today
        // the emitter writes `var groups = xs.GroupBy(...)` and C# keeps the precise
        // IEnumerable<IGrouping<K,V>>, so `g.key` works; building a Sharpy.List<object> from it turns
        // that into CS1061. Recording nothing keeps the permissive channel, which is the same call
        // CompleteStagedExtensionCall already makes for an object-collapsed return (#1206 D2) —
        // `object` there is "strictly WORSE than the Unknown it has today", and it is worse here too.
        //
        // So is a collection whose element the bridge RE-REPRESENTS: materializing emits
        // `new Sharpy.List<T'>(source)`, whose constructor takes `IEnumerable<T'>` — and a source
        // yielding the CLR `T` is not that. `IEnumerable<KeyValuePair<K,V>>` (element mapped to a
        // tuple) and `IEnumerable<List<T>>` (element mapped to `Sharpy.List<T>`) are both this
        // shape, and both turn a would-be copy into CS1503 at the constructor call (#1343).
        return mapped.TypeArguments.All(IsMaterializableElement);
    }

    /// <summary>
    /// Whether a mapped collection's element has the same CLR representation on both sides of the
    /// materializing constructor. Excluded: <c>object</c> (a degradation — see
    /// <see cref="IsUnmaterializedClrSequence"/>), a tuple (the bridge's <c>KeyValuePair</c> form),
    /// and a nested CLR-backed collection whose origin is not already the Sharpy wrapper.
    /// </summary>
    private static bool IsMaterializableElement(SemanticType element)
    {
        if (IsObjectType(element) || element is TupleType)
            return false;

        if (element is not GenericType { ClrOriginTypeName: { Length: > 0 } origin } nested)
            return true;

        var sharpyWrapper = nested.Name switch
        {
            BuiltinNames.List => Discovery.ClrTypeBridge.SpecialCases.SharpyListFullName,
            BuiltinNames.Dict => Discovery.ClrTypeBridge.SpecialCases.SharpyDictFullName,
            BuiltinNames.Set => Discovery.ClrTypeBridge.SpecialCases.SharpySetFullName,
            _ => null
        };

        return origin == sharpyWrapper;
    }

    /// <summary>
    /// Records that <paramref name="value"/> must be materialized into a Sharpy collection, when it is
    /// a CLR sequence landing in a slot that means the Sharpy one (#1251).
    ///
    /// <para>
    /// A "slot" is any position that binds the value as a Sharpy value rather than passing it back to
    /// .NET: a variable declaration (annotated OR inferred — an inferred local is just as much a Sharpy
    /// slot, and it is the case the issue's own "the inferred form works" control got wrong), a
    /// reassignment, a <c>return</c> against a declared Sharpy collection, and a call argument bound to
    /// a Sharpy-native parameter. Positions that hand the value to CLR code are deliberately NOT slots:
    /// materializing a bare property read would insert a copy per read and quietly break mutation
    /// through a CLR collection, which is the aliasing hazard this rule exists to avoid.
    /// </para>
    ///
    /// <para>
    /// Copy semantics are deliberate and are exactly Python's <c>list(...)</c> — the explicit spelling
    /// of the same conversion, whose emitted form this reuses.
    /// </para>
    /// </summary>
    private void RecordSequenceMaterialization(Expression? value, SemanticType valueType, SemanticType slotType)
    {
        if (value == null || !IsUnmaterializedClrSequence(valueType))
            return;

        // The slot must mean a Sharpy collection. A slot that is itself CLR-mapped is a .NET position:
        // the emitted formal is the CLR type and the value goes in unconverted (#1260).
        if (slotType is not GenericType { ClrOriginTypeName: null, Name: BuiltinNames.List or BuiltinNames.Dict or BuiltinNames.Set })
            return;

        _semanticInfo.SetSequenceMaterialization(UnwrapParenthesized(value), slotType);
    }

    /// <summary>
    /// Rewrites a reflected CLR SEQUENCE of <c>char</c> into the sequence of one-character <c>str</c>
    /// it is at the Sharpy surface, recording on <paramref name="producer"/> the per-element
    /// conversion codegen must apply (#1401). Returns <paramref name="mapped"/> unchanged, and
    /// records nothing, for every other type.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The sequence row of the #1291 char family, and the one shape that family deliberately left
    /// alone: converting a CLR sequence's ELEMENT is the case
    /// <see cref="IsUnmaterializedClrSequence"/>'s "a collection whose element the bridge
    /// RE-REPRESENTS" comment names, so this states the conversion that makes such a collection
    /// materializable instead of adding a second mechanism beside #1251's rule. The two compose at
    /// one choke point: the element projection runs first and #1251's wrap second, which is the order
    /// <c>RoslynEmitter.GenerateExpression</c> already applies them in.
    /// </para>
    /// <para>
    /// Recorded on the PRODUCER, exactly as the scalar and array rows are, so every downstream
    /// position — a <c>list()</c> conversion, an annotated slot, an inferred local, an argument — is
    /// ordinary <c>list[str]</c> handling with nothing further to know. Without it,
    /// <c>list(s.take(3))</c> emitted <c>new Sharpy.List&lt;string&gt;(IEnumerable&lt;char&gt;)</c>
    /// and failed as CS1503 behind SPY0908.
    /// </para>
    /// </remarks>
    private SemanticType ProjectClrCharSequence(Expression producer, SemanticType mapped)
    {
        if (mapped is not GenericType { TypeArguments: { Count: 1 } elements } sequence
            || ClrCharProjection(elements[0])?.Kind != CharMaterializationKind.Scalar
            || !IsUnmaterializedClrSequence(mapped))
        {
            return mapped;
        }

        _semanticInfo.SetCharMaterialization(producer, CharMaterializationKind.Sequence);
        return sequence with { TypeArguments = new List<SemanticType> { SemanticType.Str } };
    }

    /// <summary>
    /// Attempts to resolve a CLR <see cref="Type"/> for a <see cref="SemanticType"/>, including
    /// constructing concrete generic types for Sharpy collection generics (list/dict/set). This
    /// enables CLR assignability checks (e.g., passing a <c>list[int]</c> to a method parameter
    /// typed as <c>IEnumerable</c>).
    /// </summary>
    private Type? TryGetClrType(SemanticType type)
    {
        switch (type)
        {
            case BuiltinType bt:
                return bt.ClrType;
            case UnmappedClrType:
                return null;
            case UserDefinedType udt:
                return udt.Symbol?.ClrType;
            case NullableType nt:
                {
                    // A `T | None` over a VALUE payload IS `Nullable<T>` at runtime, and answering the
                    // bare payload here made the CLR fallback in IsAssignable decide a question about a
                    // value that does not exist — `int.IsAssignableFrom(int)` for a source that is an
                    // `int?` — so an un-unwrapped `int | None` bound a plain-`int` formal and failed
                    // downstream as CS1503, reported to the user as a compiler bug (#1399). Same shape
                    // as the OptionalType arm below (#1397), and the same fix.
                    //
                    // A REFERENCE payload stays unwrapped, deliberately: `string?` IS `string` at
                    // runtime, C# binds `shout(v)` natively, and tagged_unions_optional.md documents
                    // that looseness as the point of the interop type ("allowed — throws at runtime on
                    // None"). Telling the truth about the value case costs that cell nothing.
                    var payloadClr = TryGetClrType(nt.UnderlyingType);
                    if (payloadClr == null
                        || !payloadClr.IsValueType
                        || payloadClr == typeof(void)
                        || Nullable.GetUnderlyingType(payloadClr) != null)
                    {
                        return payloadClr;
                    }

                    try
                    {
                        return typeof(Nullable<>).MakeGenericType(payloadClr);
                    }
                    catch
                    {
                        return null;
                    }
                }
            case OptionalType ot:
                {
                    // An Optional IS `Sharpy.Optional<T>`; it is not its payload. Answering the payload
                    // here made the CLR fallback in IsAssignable decide a question about a value that
                    // does not exist — `List<int>.IsAssignableFrom(List<int>)` for a source that is an
                    // `Optional<List<int>>` — so an un-unwrapped Optional bound to a plain-T formal and
                    // failed downstream as CS1503, reported to the user as a compiler bug (#1397).
                    //
                    // Nothing is lost by telling the truth: Sharpy.Core declares exactly one conversion,
                    // `implicit operator Optional<T>(T)` (Optional.cs), which is the WRAP direction. There
                    // is no Optional→T conversion for any check to find, so every acceptance the payload
                    // mapping produced was a CS1503 in waiting. The caller narrows (`if x is not None`) or
                    // unwraps, which is the entire guarantee `T?` exists to provide.
                    var payloadClr = TryGetClrType(ot.UnderlyingType);
                    if (payloadClr == null)
                        return null;
                    try
                    {
                        return typeof(SharpyRT::Sharpy.Optional<>).MakeGenericType(payloadClr);
                    }
                    catch
                    {
                        return null;
                    }
                }
            case TupleType tt:
                {
                    // A tuple IS a System.ValueTuple<...> at runtime — that is what the emitter
                    // writes and what ClrTypeBridge maps back. Without this arm every tuple answered
                    // "no CLR type", and the callers split on how they treat that: the GenericType
                    // arm below substitutes typeof(object) and keeps going, while
                    // ClrTypeHelper.ClrOriginIsSatisfiedBy (correctly) refuses to guess and returns
                    // false. So a CLR-provenanced formal like `iter`'s IEnumerable<T> rejected a
                    // tuple argument it binds natively — `iter[tuple[int, int]](pairs)` was SPY0354
                    // while `iter[int]`/`iter[list[int]]` resolved (#1470). The gap was invisible for
                    // every other element type because only tuples reach the default arm.
                    var elementClrTypes = new Type[tt.ElementTypes.Count];
                    for (var i = 0; i < tt.ElementTypes.Count; i++)
                    {
                        var elementClr = TryGetClrType(tt.ElementTypes[i]);
                        if (elementClr == null)
                            return null;
                        elementClrTypes[i] = elementClr;
                    }

                    // ValueTuple is declared for arities 1-7 plus an 8th TRest form. Arities beyond
                    // 7 return null rather than building the nested TRest encoding: answering
                    // "unknown" is what every caller already handles, and a wrong shape here would
                    // be worse than no answer.
                    Type? openTuple = elementClrTypes.Length switch
                    {
                        1 => typeof(ValueTuple<>),
                        2 => typeof(ValueTuple<,>),
                        3 => typeof(ValueTuple<,,>),
                        4 => typeof(ValueTuple<,,,>),
                        5 => typeof(ValueTuple<,,,,>),
                        6 => typeof(ValueTuple<,,,,,>),
                        7 => typeof(ValueTuple<,,,,,,>),
                        _ => null,
                    };
                    if (openTuple == null)
                        return null;

                    try
                    {
                        return openTuple.MakeGenericType(elementClrTypes);
                    }
                    catch (ArgumentException)
                    {
                        return null;
                    }
                }
            case GenericType gt:
                {
                    if (gt.Name == BuiltinNames.Array && gt.TypeArguments.Count == 1)
                    {
                        var elemClr = TryGetClrType(gt.TypeArguments[0]);
                        return elemClr?.MakeArrayType();
                    }

                    Type? openType = gt.Name switch
                    {
                        "list" => typeof(SharpyRT::Sharpy.List<>),
                        "dict" => typeof(SharpyRT::Sharpy.Dict<,>),
                        "set" => typeof(SharpyRT::Sharpy.Set<>),
                        _ => null,
                    };
                    if (openType == null)
                    {
                        // GenericDefinitionOf reaches a cache-restored generic's definition through its
                        // ClrOriginTypeName (#1568); the symbol-table lookup is the last resort for a
                        // same-file spelling that carries neither.
                        var candidateClr = GenericDefinitionOf(gt)?.ClrType
                            ?? _symbolTable.LookupType(gt.Name)?.ClrType;
                        if (candidateClr != null && candidateClr.IsGenericTypeDefinition
                            && candidateClr.GetGenericArguments().Length == gt.TypeArguments.Count)
                        {
                            openType = candidateClr;
                        }
                        else if (candidateClr != null && !candidateClr.IsGenericTypeDefinition)
                        {
                            // ClrType is non-generic (e.g., IEnumerable instead of IEnumerable<T>).
                            // Find the generic version with matching arity in THIS compilation's
                            // visibility (#2250): the same-namespace twin first, then any visible
                            // generic definition of the display name and arity.
                            var arity = gt.TypeArguments.Count;
                            var genericName = candidateClr.Name.Contains('`', StringComparison.Ordinal)
                                ? candidateClr.Name
                                : candidateClr.Name + "`" + arity;
                            var match = Visibility.ResolveType(candidateClr.Namespace + "." + genericName)
                                ?? Visibility.GenericDefinitionsNamed(gt.Name, arity).FirstOrDefault();
                            if (match is { IsGenericTypeDefinition: true })
                                openType = match;
                        }
                    }
                    if (openType == null || !openType.IsGenericTypeDefinition)
                        return null;
                    var clrTypeArgs = gt.TypeArguments.Select(ta => TryGetClrType(ta) ?? typeof(object)).ToArray();
                    if (clrTypeArgs.Length != openType.GetGenericArguments().Length)
                        return null;
                    try
                    {
                        return openType.MakeGenericType(clrTypeArgs);
                    }
                    catch
                    {
                        return null;
                    }
                }
            default:
                return type.ClrType ?? type.DeclaringSymbol?.ClrType;
        }
    }

    /// <summary>
    /// True when <paramref name="type"/> is numpy's <c>ndarray</c> (CLR <c>Sharpy.NdArray&lt;T&gt;</c>),
    /// whichever path produced it — the expression path names it <c>NdArray</c> and the annotation
    /// path <c>ndarray</c>, so the OPEN CLR definition is the discriminator, not the display name
    /// (#1608; the identity itself lives in <see cref="Discovery.ClrTypeBridge.SpecialCases"/>).
    /// </summary>
    private static bool IsNdArrayType(SemanticType type)
    {
        var clr = type switch
        {
            GenericType { GenericDefinition.ClrType: { } definitionClr } => definitionClr,
            UserDefinedType { Symbol.ClrType: { } symbolClr } => symbolClr,
            _ => null,
        };
        if (clr == null)
            return false;
        var open = clr is { IsGenericType: true, IsGenericTypeDefinition: false }
            ? clr.GetGenericTypeDefinition()
            : clr;
        return open.FullName == Discovery.ClrTypeBridge.SpecialCases.SharpyNdArrayFullName;
    }

    /// <summary>
    /// #1608: the int-indexed builtin sequences — receivers whose subscript index must type as a
    /// plain <c>int</c> (list, str, bytes, array). A nullable receiver exposes the underlying
    /// type's protocols, matching <see cref="TypeInferenceService.InferIndexAccessType"/>.
    /// </summary>
    private static bool IsIntIndexedSequence(SemanticType type)
    {
        if (type is NullableType nullable)
            type = nullable.UnderlyingType;
        return OperandView(type) == SemanticType.Str
            || type is UserDefinedType { Name: BuiltinNames.Bytes }
            || type is GenericType { Name: BuiltinNames.List or BuiltinNames.Array };
    }

    /// <summary>
    /// #1608: the index of an int-indexed sequence must be a plain <c>int</c>. CPython accepts any
    /// <c>__index__</c>-bearing value — notably bool, where <c>xs[True]</c> is <c>xs[1]</c> — but
    /// the implicit bool→int is a ruled Type-Safety deviation: refuse and steer to an explicit
    /// conversion. Shared by single-axis index access and multi-axis index dimensions.
    /// </summary>
    private void CheckIntIndex(Expression index, SemanticType indexType)
    {
        if (indexType is UnknownType || indexType == BuiltinType.Int)
            return;
        var message = $"Index must be 'int', got '{indexType.GetDisplayName()}'";
        if (indexType == BuiltinType.Bool)
        {
            message += ". CPython treats True as 1, but Sharpy requires the conversion to be "
                + "explicit — use xs[int(flag)]";
        }
        AddError(
            message,
            index.LineStart, index.ColumnStart,
            code: DiagnosticCodes.Semantic.TypeMismatch, span: index.Span);
    }

    /// <summary>
    /// The subscript key of a dict is a value entering the dict's declared KEY slot, so it is
    /// decided by the store seam like every other typed slot — <c>d[1]</c> against a
    /// <c>dict[int8, str]</c> is the same in-range-constant question as <c>d[k] = v</c>'s value
    /// (plan-14853b Decision 1). Only the refusal message is this site's own.
    /// </summary>
    private void CheckDictKey(Expression index, SemanticType indexType, SemanticType keyType)
    {
        if (indexType is UnknownType)
            return;
        if (CheckStoreQuietly(StorePosition.CollectionElement, index, indexType, keyType))
            return;
        var message = $"Dict key must be '{keyType.GetDisplayName()}', got '{indexType.GetDisplayName()}'";
        if (indexType == BuiltinType.Bool)
        {
            message += ". CPython treats True as 1, but Sharpy requires the conversion to be "
                + "explicit — use d[int(flag)]";
        }
        if (indexType is OptionalType optIdx && IsAssignable(optIdx.UnderlyingType, keyType))
        {
            message += ". Unwrap the Optional key first";
        }
        AddError(message, index.LineStart, index.ColumnStart,
            code: DiagnosticCodes.Semantic.TypeMismatch, span: index.Span);
    }

    /// <summary>
    /// Extracts the Invoke method from a delegate type, substituting type parameters
    /// for generic delegates. Returns null if the type is not a delegate.
    /// </summary>
    private FunctionSymbol? TryGetDelegateInvokeMethod(SemanticType type)
    {
        TypeSymbol? delegateSymbol = null;
        List<SemanticType>? typeArgs = null;

        if (type is UserDefinedType { Symbol: { TypeKind: TypeKind.Delegate } udt })
        {
            delegateSymbol = udt;
        }
        else if (type is GenericType gt && gt.GenericDefinition is { TypeKind: TypeKind.Delegate })
        {
            delegateSymbol = gt.GenericDefinition;
            typeArgs = gt.TypeArguments;
        }

        if (delegateSymbol == null)
            return null;

        var invoke = delegateSymbol.Methods.FirstOrDefault(m => m.Name == "Invoke");
        if (invoke == null)
            return null;

        // For generic delegates, substitute type parameters in the Invoke signature
        if (typeArgs != null && delegateSymbol.TypeParameters.Count == typeArgs.Count)
        {
            var substitutions = new Dictionary<string, SemanticType>();
            for (int i = 0; i < delegateSymbol.TypeParameters.Count; i++)
            {
                substitutions[delegateSymbol.TypeParameters[i].Name] = typeArgs[i];
            }

            var substitutedParams = invoke.Parameters.Select(p => p with
            {
                Type = TypeSubstitution.Apply(p.Type, substitutions)
            }).ToList();
            var substitutedReturn = TypeSubstitution.Apply(invoke.ReturnType, substitutions);

            return invoke with
            {
                Parameters = substitutedParams,
                ReturnType = substitutedReturn
            };
        }

        return invoke;
    }

    private enum ElementAdmissionResult { Admitted, Refused, RefusedReported }

    /// <summary>
    /// Whether every element of a collection literal is admitted into the contextual element slot,
    /// applying each element's accepted verdict when they ALL are — the collection-element store
    /// position (plan-14853b Decision 1, plan-757fbb Decision 7).
    ///
    /// <para>Each element is classified with its own NODE, which is what makes the value-shape arms
    /// reachable here at all: without the node, <see cref="ClassifyStore"/> sees only types, so
    /// <c>xs: list[int8] = [1, 2]</c> asked "is <c>int32</c> assignable to <c>int8</c>" and got the
    /// same "no" a variable element gets. A spread contributes no node (its elements are not written
    /// here) and stays type-only.</para>
    ///
    /// <para>Two passes on purpose: the side effects (float32/decimal re-typing, conditional-branch
    /// casts, sequence materialization) run only once the WHOLE literal is admitted. A refused
    /// non-spread element reports its own refusal at its span and returns
    /// <see cref="ElementAdmissionResult.RefusedReported"/>; the caller adopts the expected type so
    /// the enclosing store never re-reports. A refused spread (Node == null) returns
    /// <see cref="ElementAdmissionResult.Refused"/> for the container to handle.</para>
    /// </summary>
    private ElementAdmissionResult AdmitCollectionElements(
        IReadOnlyList<(Expression? Node, SemanticType Type)> elements, SemanticType expectation)
    {
        var verdicts = new StoreVerdict[elements.Count];
        for (int i = 0; i < elements.Count; i++)
        {
            verdicts[i] = ClassifyStore(
                StorePosition.CollectionElement, elements[i].Node, elements[i].Type, expectation);
            if (!IsAcceptedVerdict(verdicts[i]))
            {
                if (elements[i].Node != null)
                {
                    CheckStore(StorePosition.CollectionElement, elements[i].Node, elements[i].Type,
                        expectation, elements[i].Node!, elements[i].Node!.Span);
                    return ElementAdmissionResult.RefusedReported;
                }
                return ElementAdmissionResult.Refused;
            }
        }

        for (int i = 0; i < elements.Count; i++)
        {
            ApplyAcceptedVerdict(
                StorePosition.CollectionElement, verdicts[i], elements[i].Node, elements[i].Type, expectation);
        }

        return ElementAdmissionResult.Admitted;
    }

    /// <summary>
    /// The positional twin of <see cref="AdmitCollectionElements"/>: each index of a tuple literal
    /// is classified against its OWN slot. Same all-or-nothing side-effect rule and per-element
    /// reporting (Decision 7).
    /// </summary>
    private ElementAdmissionResult AdmitTupleElements(
        IReadOnlyList<(Expression? Node, SemanticType Type)> elements,
        IReadOnlyList<SemanticType> expectations)
    {
        if (elements.Count != expectations.Count)
            return ElementAdmissionResult.Refused;

        var verdicts = new StoreVerdict[elements.Count];
        for (int i = 0; i < elements.Count; i++)
        {
            verdicts[i] = ClassifyStore(
                StorePosition.CollectionElement, elements[i].Node, elements[i].Type, expectations[i]);
            if (!IsAcceptedVerdict(verdicts[i]))
            {
                if (elements[i].Node != null)
                {
                    CheckStore(StorePosition.CollectionElement, elements[i].Node, elements[i].Type,
                        expectations[i], elements[i].Node!, elements[i].Node!.Span);
                    return ElementAdmissionResult.RefusedReported;
                }
                return ElementAdmissionResult.Refused;
            }
        }

        for (int i = 0; i < elements.Count; i++)
        {
            ApplyAcceptedVerdict(
                StorePosition.CollectionElement, verdicts[i], elements[i].Node, elements[i].Type, expectations[i]);
        }

        return ElementAdmissionResult.Admitted;
    }

    /// <summary>
    /// Substitutes type parameters with their corresponding type arguments in a type.
    /// For example, given return type T and type argument int, returns int.
    /// </summary>
    private SemanticType SubstituteTypeParameters(
        SemanticType type,
        IReadOnlyList<TypeParameterDef> typeParams,
        List<SemanticType> typeArgs,
        bool substituteNamedUserTypes = false)
    {
        if (typeParams.Count != typeArgs.Count)
            return type;

        var substitutions = new Dictionary<string, SemanticType>();
        for (int i = 0; i < typeParams.Count; i++)
        {
            substitutions[typeParams[i].Name] = typeArgs[i];
        }

        return TypeSubstitution.Apply(type, substitutions, substituteNamedUserTypes);
    }

    /// <summary>
    /// Recursively checks whether <paramref name="type"/> references a type parameter with the
    /// given <paramref name="name"/> (used to determine where a specific generic parameter appears).
    /// </summary>
    private static bool ReferencesTypeParameterNamed(SemanticType type, string name)
    {
        return type switch
        {
            TypeParameterType tp => tp.Name == name,
            ResultType rt => ReferencesTypeParameterNamed(rt.OkType, name) || ReferencesTypeParameterNamed(rt.ErrorType, name),
            OptionalType ot => ReferencesTypeParameterNamed(ot.UnderlyingType, name),
            NullableType nt => ReferencesTypeParameterNamed(nt.UnderlyingType, name),
            GenericType gt => gt.TypeArguments.Any(t => ReferencesTypeParameterNamed(t, name)),
            FunctionType ft => ft.ParameterTypes.Any(t => ReferencesTypeParameterNamed(t, name)) || ReferencesTypeParameterNamed(ft.ReturnType, name),
            TupleType tt => tt.ElementTypes.Any(t => ReferencesTypeParameterNamed(t, name)),
            UnionType ut => ut.CaseTypes.Any(t => ReferencesTypeParameterNamed(t, name)),
            TaskType { ResultType: not null } taskT => ReferencesTypeParameterNamed(taskT.ResultType, name),
            _ => false
        };
    }

    /// <summary>
    /// Checks if a type contains any unresolved TypeParameterType instances.
    /// Used to detect method-level generic type parameters that need inference.
    /// </summary>
    private static bool ContainsTypeParameterType(SemanticType type)
    {
        return type switch
        {
            TypeParameterType => true,
            ResultType rt => ContainsTypeParameterType(rt.OkType) || ContainsTypeParameterType(rt.ErrorType),
            OptionalType ot => ContainsTypeParameterType(ot.UnderlyingType),
            NullableType nt => ContainsTypeParameterType(nt.UnderlyingType),
            GenericType gt => gt.TypeArguments.Any(ContainsTypeParameterType),
            FunctionType ft => ft.ParameterTypes.Any(ContainsTypeParameterType) || ContainsTypeParameterType(ft.ReturnType),
            TupleType tt => tt.ElementTypes.Any(ContainsTypeParameterType),
            UnionType ut => ut.CaseTypes.Any(ContainsTypeParameterType),
            TaskType { ResultType: not null } taskT => ContainsTypeParameterType(taskT.ResultType),
            _ => false
        };
    }

    /// <summary>
    /// Checks if an expression is a valid assignment target — the universe authority for the
    /// assignment-target dispatch family (<c>AssignmentTargetDispatchTotalityTests</c>).
    /// Valid targets: Identifier, MemberAccess (attribute), IndexAccess, TupleLiteral (for unpacking),
    /// StarExpression (inside a tuple). Invalid targets: FunctionCall, Literal, BinaryExpression, etc.
    /// Targets arrive canonical from the parser (<see cref="AstHelper.CanonicalizeStoreTarget"/>),
    /// so the only <c>Parenthesized</c> that can reach the default arm is the refused
    /// <c>(*a)</c> shape (a Python SyntaxError) — do not add an unwrap here.
    /// </summary>
    /// <summary>
    /// The syntactic position an unpacking happens in. SPY0239 names it as a SUFFIX so every
    /// position reports one wording (plan-0667c5 Design Decision 5): before this there were two
    /// wordings per position — the `with` position had lost its suffix entirely, and the `for`
    /// position carried one on the nested path and not the flat one.
    /// </summary>
    private enum UnpackingPosition
    {
        Assignment,
        ForLoop,
        WithStatement,
        ComprehensionForClause,
    }

    private static string UnpackingPositionSuffix(UnpackingPosition position)
    {
        return position switch
        {
            // An assignment is the unmarked position: `a, b = t` needs no "in assignment".
            UnpackingPosition.Assignment => "",
            UnpackingPosition.ForLoop => " in for loop",
            UnpackingPosition.WithStatement => " in with statement",
            UnpackingPosition.ComprehensionForClause => " in comprehension for clause",
            _ => throw new ArgumentOutOfRangeException(nameof(position), position,
                "Every unpacking position must name its suffix (Design Decision 5)."),
        };
    }

    /// <summary>The ONE arity wording for SPY0239, with the position as a suffix.</summary>
    private static string UnpackArityMessage(
        int sourceArity, int targetCount, UnpackingPosition position, bool nested = false)
    {
        var target = nested ? " in nested tuple" : string.Empty;
        return $"Cannot unpack {sourceArity} values into {targetCount} variables{target}"
            + UnpackingPositionSuffix(position);
    }

    /// <summary>The ONE non-tuple wording for SPY0239, with the position as a suffix.</summary>
    private static string UnpackNonTupleMessage(
        string typeDisplayName, UnpackingPosition position, bool nested = false)
    {
        var target = nested ? "nested tuple target" : "tuple target";
        return $"Cannot unpack non-tuple type '{typeDisplayName}' into {target}"
            + UnpackingPositionSuffix(position);
    }

    private bool IsValidAssignmentTarget(Expression target)
        => FirstInvalidAssignmentTarget(target) == null;

    /// <summary>
    /// The innermost sub-expression of <paramref name="target"/> that cannot be assigned to, or
    /// <c>null</c> when the whole target is valid. One switch, so a shape cannot be valid to
    /// <see cref="IsValidAssignmentTarget"/> and invalid here; SPY0225 names what this returns —
    /// the offending element, not the group it sits in (#1841).
    /// </summary>
    private Expression? FirstInvalidAssignmentTarget(Expression target)
    {
        switch (target)
        {
            case Identifier:
            case MemberAccess:
            case IndexAccess:
                return null;
            case TupleLiteral tuple:
                foreach (var element in tuple.Elements)
                {
                    if (FirstInvalidAssignmentTarget(element) is { } bad)
                        return bad;
                }
                return null;
            case StarExpression star:
                return FirstInvalidAssignmentTarget(star.Operand);
            default:
                return target;
        }
    }

    /// <summary>
    /// The SPY0225 message for an invalid store target. A bare starred group — the sole-element
    /// <c>(*a)</c> / <c>(*a), b</c> / <c>for (*a) in …</c> that survives canonicalization as a
    /// <see cref="SpreadElement"/> (#1845) — takes Python's own wording ("cannot use starred
    /// expression here"); every other invalid shape reads "Cannot assign to {description}".
    /// One authority so the assignment, for, with and comprehension positions agree.
    /// </summary>
    private string InvalidAssignmentTargetMessage(Expression target) => target switch
    {
        SpreadElement or StarExpression => "cannot use starred expression here",
        _ => $"Cannot assign to {GetAssignmentTargetDescription(target)}",
    };

    /// <summary>
    /// Gets a human-readable description of an invalid assignment target for error messages.
    /// Message rendering only (documented-by-design): the default is a generic placeholder and
    /// no semantic decision keys on this switch — validity is decided by
    /// <see cref="IsValidAssignmentTarget"/>, never here.
    /// </summary>
    private string GetAssignmentTargetDescription(Expression target)
    {
        return target switch
        {
            FunctionCall call => UnwrapParenthesized(call.Function) is Identifier id ? $"function call '{id.Name}()'" : "function call result",
            IntegerLiteral => "integer literal",
            FloatLiteral => "float literal",
            StringLiteral => "string literal",
            BooleanLiteral => "boolean literal",
            NoneLiteral => "'None'",
            ListLiteral => "list literal",
            DictLiteral => "dictionary literal",
            SetLiteral => "set literal",
            BinaryOp => "expression result",
            UnaryOp => "expression result",
            ConditionalExpression => "conditional expression result",
            ComparisonChain => "comparison result",
            // A store target's display kind survives canonicalization as IsListDisplay: the parser
            // turns `[a, b]` into a TupleLiteral, so the ListLiteral arm above is unreachable from
            // a target position and this is where a list display gets named (#1841, #1733).
            TupleLiteral { IsListDisplay: true } => "list literal",
            TupleLiteral => "tuple literal",
            // The sole starred element of a group: `(*a) = xs` / `(*a), b = xs` are Python
            // SyntaxErrors and the legal `(*a,) = xs` / `[*a] = xs` parse identically (#1845).
            SpreadElement => "starred expression",
            _ => "expression"
        };
    }

    /// <summary>
    /// Extract element type from an iterable type.
    /// Delegates to <see cref="TypeInferenceService.InferIterableElementType"/>.
    /// </summary>
    private SemanticType ExtractElementType(SemanticType iterType)
        => _typeInference.InferIterableElementType(iterType) ?? SemanticType.Unknown;

    /// <summary>
    /// Check if a method name is a dunder method (starts and ends with __ and has content in between)
    /// </summary>
    private static bool IsDunderMethod(string name) =>
        name.StartsWith("__") && name.EndsWith("__") && name.Length > 4;

    /// <summary>
    /// Validate standalone super() expression (which is always invalid - must be followed by method call)
    /// </summary>
    private SemanticType CheckSuperExpression(SuperExpression superExpr)
    {
        // Standalone super() is not valid - must be used as super().method()
        // The parser allows it, but semantically it's invalid
        AddError("super() must be followed by a method call (e.g., super().__init__())",
            superExpr.LineStart, superExpr.ColumnStart,
            code: DiagnosticCodes.Semantic.InvalidSuperUsage,
            span: superExpr.Span);
        return SemanticType.Unknown;
    }

    /// <summary>
    /// Validate super().method() member access and return the method's type
    /// </summary>
    private SemanticType ValidateSuperMemberAccess(MemberAccess memberAccess, SuperExpression superExpr)
    {
        var memberName = memberAccess.Member;

        // Check 1: Must be inside a class
        if (_currentClass == null)
        {
            AddError("super() cannot be used outside of a class",
                superExpr.LineStart, superExpr.ColumnStart,
                code: DiagnosticCodes.Semantic.SuperOutsideClass,
                span: superExpr.Span);
            return SemanticType.Unknown;
        }

        // Check 2: Class must have a parent
        var classBaseType = GetBaseType(_currentClass);
        if (classBaseType == null)
        {
            AddError($"super() cannot be used in class '{_currentClass.Name}' which has no parent class",
                superExpr.LineStart, superExpr.ColumnStart,
                code: DiagnosticCodes.Semantic.SuperNoParent,
                span: superExpr.Span);
            return SemanticType.Unknown;
        }

        // Check 3: Cannot access fields via super()
        // Check the entire inheritance chain for fields
        var currentType = classBaseType;
        while (currentType != null)
        {
            var field = currentType.Fields.FirstOrDefault(f => f.Name == memberName);
            if (field != null)
            {
                AddError("Cannot access parent fields via super(); only methods are allowed",
                    memberAccess.LineStart, memberAccess.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidSuperUsage,
                    span: memberAccess.Span);
                return SemanticType.Unknown;
            }
            currentType = GetBaseType(currentType);
        }

        // Check 4: Validate based on method context
        ValidateSuperContextRules(memberName, superExpr, memberAccess);

        // Look up the method in the parent class hierarchy and return its type
        // Use FindMethodInHierarchy to traverse the full inheritance chain
        var (parentMethod, methodOwner) = FindMethodInHierarchy(classBaseType, memberName);
        if (parentMethod == null && memberName == DunderNames.Init)
        {
            // __init__ might be in Constructors list - check full hierarchy
            currentType = classBaseType;
            while (currentType != null)
            {
                // For .NET types, we can't do proper overload resolution here
                // (we don't have access to the call arguments). Mark the type to skip validation
                // and let C# do the overload resolution at compile time.
                if (currentType.ClrType != null)
                {
                    return DeferredInitializerSetSignature();
                }

                // When the parent has multiple constructor overloads, the call names a SET:
                // CheckChainingInitializerCall resolves it, as construction does.
                if (currentType.Constructors.Count > 1)
                {
                    return DeferredInitializerSetSignature();
                }

                var parentCtor = currentType.Constructors.FirstOrDefault();
                if (parentCtor != null)
                {
                    return CloseOverBaseReference(
                        FunctionType.FromParameters(parentCtor.Parameters, SemanticType.Void, skipLeading: 1),
                        currentType);
                }

                // A @dataclass declared LATER in this file has not been checked yet, so its synthesized
                // __init__ is not in Constructors: its shape is unknown here, so keep the refusal below
                // rather than assume the parameterless constructor.
                if (_moduleDataclassSymbols.Contains(currentType))
                    break;
                currentType = GetBaseType(currentType);
            }

            // No source class up the chain declares __init__: every one has the implicit
            // parameterless constructor (Python's object.__init__), which the emitted `: base()`
            // already chains to (#2508).
            if (currentType == null)
            {
                return new FunctionType
                {
                    ParameterTypes = new List<SemanticType>(),
                    ReturnType = SemanticType.Void
                };
            }
        }

        if (parentMethod != null)
        {
            // __init__ is stored in both Methods and Constructors. When the owning type
            // has multiple constructor overloads, the call names a SET, which
            // CheckChainingInitializerCall resolves.
            if (memberName == DunderNames.Init && methodOwner != null && methodOwner.Constructors.Count > 1)
            {
                return DeferredInitializerSetSignature();
            }

            return CloseOverBaseReference(
                FunctionType.FromParameters(parentMethod.Parameters, parentMethod.ReturnType, skipLeading: 1),
                methodOwner);
        }

        // Also check properties in the parent hierarchy (e.g. super().age in
        // an @override property getter). Properties generate C# base.Property
        // so they resolve at runtime; we just need the property type here.
        var (parentProperty, _) = FindPropertyInHierarchy(classBaseType, memberName);
        if (parentProperty != null)
            return parentProperty.Type;

        AddError($"No method '{memberName}' found in parent class hierarchy of '{_currentClass.Name}'",
            memberAccess.LineStart, memberAccess.ColumnStart,
            code: DiagnosticCodes.Semantic.UndefinedMember,
            span: memberAccess.Span);
        return SemanticType.Unknown;
    }

    /// <summary>
    /// A base member's signature as the CURRENT class sees it: the arguments the base chain
    /// composes for the member's owner substituted for its own parameters, so
    /// <c>super().__init__(7)</c> in <c>class D(Base[int8])</c> binds <c>7</c> to <c>int8</c> rather
    /// than to an open <c>T</c> every argument satisfies — the fourth binding source of #1797's
    /// callee-kind axis. An owner reached through a non-generic middle class
    /// (<c>class D(Mid)</c>, <c>class Mid(Base[int8])</c>) is bound the same way; reading only the
    /// direct base reference left it open, and a wrong argument reached Roslyn (CS1503 behind
    /// SPY0908). See <see cref="AncestorTypeArguments"/>.
    /// </summary>
    private FunctionType CloseOverBaseReference(FunctionType signature, TypeSymbol? owner)
    {
        if (owner == null || AncestorTypeArguments(owner) is not { } typeArgs)
            return signature;

        return (FunctionType)SubstituteTypeParameters(
            signature, owner.TypeParameters, typeArgs, substituteNamedUserTypes: true);
    }

    /// <summary>
    /// The type of an <c>__init__</c> access that names an overload SET (<c>self.__init__</c> or
    /// <c>super().__init__</c> over several constructors, or a CLR base): no formals, so no
    /// candidate's parameter types are pushed onto the arguments, and the call route resolves it.
    /// </summary>
    private static FunctionType DeferredInitializerSetSignature() => new()
    {
        ParameterTypes = new List<SemanticType>(),
        ReturnType = SemanticType.Void,
        SkipArgumentValidation = true
    };

    /// <summary>
    /// The type arguments the CURRENT class's base chain composes for the ancestor
    /// <paramref name="owner"/> (<c>class D(Base[int8])</c> gives <c>[int8]</c>, and so does
    /// <c>class D(Mid)</c> over <c>class Mid(Base[int8])</c>), in terms of the current class's own
    /// type parameters; null when <paramref name="owner"/> is not a generic ancestor or an argument
    /// cannot be read. The one walk is <see cref="GenericInstantiationWalker.EnumerateBaseChain"/>.
    /// Shared by <see cref="CloseOverBaseReference"/> and the overloaded <c>super().__init__(...)</c>
    /// route, so both bind the base the same way.
    /// </summary>
    private List<SemanticType>? AncestorTypeArguments(TypeSymbol owner)
    {
        if (_currentClass == null || owner.TypeParameters.Count == 0)
            return null;

        // The class's own parameters as its body's annotations resolve them (TypeResolver): a
        // TypeParameterType's identity includes its constraints, so a bare name would not equal the
        // `T: Foo` an argument is typed with.
        var ownArguments = _currentClass.TypeParameters
            .Select(tp => (SemanticType)new TypeParameterType
            {
                Name = tp.Name,
                DeclaringType = _currentClass,
                Constraints = tp.Constraints,
                Variance = tp.Variance
            })
            .ToList();
        foreach (var ancestor in GenericInstantiationWalker.EnumerateBaseChain(
            _currentClass, ownArguments, SemanticBinding, _typeResolver))
        {
            if (!ReferenceEquals(ancestor.Definition, owner))
                continue;

            return ancestor.TypeArguments.Count == owner.TypeParameters.Count
                && !ancestor.TypeArguments.Any(t => t is UnknownType)
                    ? ancestor.TypeArguments.ToList()
                    : null;
        }

        return null;
    }

    /// <summary>
    /// Resolves the constructor (<c>__init__</c>) overload candidates that an initializer call —
    /// <c>super().__init__(...)</c> or <c>self.__init__(...)</c> — could bind to. Walks
    /// <paramref name="targetType"/> and its base hierarchy (via <see cref="GetBaseType"/>) and
    /// returns <em>all</em> overloads of the first type that declares any constructors, mirroring
    /// the hierarchy walk in <see cref="ValidateSuperMemberAccess"/> (first type yielding
    /// constructors wins). For <c>super</c>, callers pass the base type; for <c>self</c>, callers
    /// pass the current class.
    /// <para>
    /// Unlike <see cref="ValidateSuperMemberAccess"/> — which defers argument validation entirely
    /// when a base has more than one overload — this returns the complete overload set so callers
    /// can validate keyword-argument names against the <em>union</em> of overloads.
    /// </para>
    /// <para>
    /// A CLR-backed type (<see cref="TypeSymbol.ClrType"/> != null) whose constructors are not
    /// enumerated in metadata yields an empty list, signalling callers to skip validation rather
    /// than reject otherwise-valid keyword arguments.
    /// </para>
    /// </summary>
    private IReadOnlyList<FunctionSymbol> ResolveInitializerConstructorCandidates(TypeSymbol targetType)
        => ResolveInitializerConstructorOwner(targetType)?.Constructors ?? (IReadOnlyList<FunctionSymbol>)Array.Empty<FunctionSymbol>();

    /// <summary>
    /// The walk behind <see cref="ResolveInitializerConstructorCandidates"/>: the type whose
    /// <see cref="TypeSymbol.Constructors"/> an initializer call binds against, or null when there
    /// are none to validate against. Callers that need to name the set or bind its type parameters
    /// take the owner; the candidates are its <c>Constructors</c>.
    /// </summary>
    private TypeSymbol? ResolveInitializerConstructorOwner(TypeSymbol targetType)
    {
        var currentType = targetType;
        while (currentType != null)
        {
            // First type yielding constructors wins — its full overload set.
            if (currentType.Constructors.Count > 0)
                return currentType;

            // A @dataclass declared LATER in this file has not been checked yet, so its synthesized
            // __init__ is not in Constructors: the set is unknown here, not its base's
            // (ValidateSuperMemberAccess's rule).
            if (_moduleDataclassSymbols.Contains(currentType))
                return null;

            // CLR-backed type with no enumerated constructors: no metadata to validate
            // against, so signal callers to skip rather than reject valid kwargs.
            if (currentType.ClrType != null)
                return null;

            currentType = GetBaseType(currentType);
        }

        return null;
    }

    /// <summary>
    /// Validate super() context rules based on current method type
    /// </summary>
    private void ValidateSuperContextRules(string calledMethodName, SuperExpression superExpr, MemberAccess memberAccess)
    {
        if (_currentMethodName == null)
        {
            AddError("super() cannot be used outside of a method",
                superExpr.LineStart, superExpr.ColumnStart,
                code: DiagnosticCodes.Semantic.InvalidSuperUsage,
                span: superExpr.Span);
            return;
        }

        // Case 1: Inside __init__
        if (_currentMethodName == DunderNames.Init)
        {
            if (calledMethodName != DunderNames.Init)
            {
                AddError("super() in __init__ can only call super().__init__(...)",
                    memberAccess.LineStart, memberAccess.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidSuperUsage,
                    span: memberAccess.Span);
            }
            // The placement of a chaining call is one rule for super().__init__() and
            // self.__init__(): SPY0292 (ahead of it, under control flow, repeated, in an expression).
            else if (_controlFlowDepth > 0)
            {
                AddError("super().__init__() must be the first statement in the constructor, not inside control flow",
                    superExpr.LineStart, superExpr.ColumnStart,
                    code: DiagnosticCodes.Semantic.ConstructorInitializerNotFirst,
                    span: superExpr.Span);
            }
            else if (_superInitCalled)
            {
                AddError("super().__init__() can only be called once",
                    superExpr.LineStart, superExpr.ColumnStart,
                    code: DiagnosticCodes.Semantic.ConstructorInitializerNotFirst,
                    span: superExpr.Span);
            }
            return;
        }

        // Case 2: Inside @override method
        if (_currentMethodIsOverride)
        {
            // In @override methods, can call same method name
            // OR if it's a dunder override, can call other dunders (cross-dunder)
            if (calledMethodName != _currentMethodName)
            {
                if (!(_currentMethodIsDunder && IsDunderMethod(calledMethodName)))
                {
                    AddError($"super() in @override method must call super().{_currentMethodName}(...)",
                        memberAccess.LineStart, memberAccess.ColumnStart,
                        code: DiagnosticCodes.Semantic.InvalidSuperUsage,
                        span: memberAccess.Span);
                }
            }
            return;
        }

        // Case 3: Inside dunder method (not __init__, not @override)
        if (_currentMethodIsDunder)
        {
            // Dunder methods can call any dunder via super()
            if (!IsDunderMethod(calledMethodName))
            {
                AddError("super() in dunder method must call a dunder method (e.g., super().__eq__(...))",
                    memberAccess.LineStart, memberAccess.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidSuperUsage,
                    span: memberAccess.Span);
            }
            return;
        }

        // Case 4: Regular method - super() not allowed
        AddError("super() cannot be used in regular methods; only in __init__, @override, or dunder methods",
            superExpr.LineStart, superExpr.ColumnStart,
            code: DiagnosticCodes.Semantic.InvalidSuperUsage,
            span: superExpr.Span);
    }

    /// <summary>
    /// A constructor's chaining call — <c>super().__init__(…)</c> or <c>self.__init__(…)</c> — is
    /// hoisted into the C# constructor initializer (<c>: base(…)</c> / <c>: this(…)</c>), which runs
    /// before any statement of the body. A statement written ahead of the call would therefore run
    /// after it, against source order, so it is refused at the call with the steer to move the call
    /// first. The call is located by the same <see cref="AstHelper.FindConstructorInitializerIndex"/>
    /// the emitter hoists by, and "ahead" is the statements it runs ahead of the call
    /// (<see cref="AstHelper.CountStatementsRunAheadOfConstructorInitializer"/>: a <c>global</c> /
    /// <c>nonlocal</c> declaration runs nothing, plan-074752 D1). A docstring is not a body statement
    /// (the parser lifts it out).
    /// </summary>
    private void ValidateConstructorInitializerPosition(FunctionDef constructor)
    {
        var index = AstHelper.FindConstructorInitializerIndex(constructor.Body);
        var aheadCount = AstHelper.CountStatementsRunAheadOfConstructorInitializer(constructor.Body, index);
        // A chaining call earlier in the body (nested, so not the hoisted one) already refused this call
        // as a repeat (SPY0292 "only once") or a conflict (SPY0351): one diagnostic at the call is enough.
        if (aheadCount == 0 || _hoistedInitializerCallRepeated
            || !AstHelper.TryGetConstructorInitializerCall(constructor.Body[index], out var call, out var chainsToBase))
            return;

        var callText = chainsToBase ? "super().__init__(...)" : "self.__init__(...)";
        var initializer = chainsToBase ? ": base(...)" : ": this(...)";
        var ahead = aheadCount == 1 ? "the statement" : $"the {aheadCount} statements";
        AddError(
            $"{callText} must be the first statement in the constructor: it runs as the constructor "
            + $"initializer '{initializer}', before {ahead} written ahead of it; move the call first. If an "
            + "argument needs a value computed ahead of the call, compute it inside the argument expression "
            + "(or in a @static helper)",
            call.LineStart, call.ColumnStart,
            code: DiagnosticCodes.Semantic.ConstructorInitializerNotFirst,
            span: call.Span);
    }

    /// <summary>
    /// Collect all interfaces a type implements, including:
    /// - Directly implemented interfaces
    /// - Base interfaces (interface inheritance)
    /// - Interfaces implemented by base classes
    /// </summary>
    private TypeSymbolSet CollectAllInterfaces(TypeSymbol type)
    {
        var all = TypeHierarchyService.GetAllInterfaces(type, SemanticBinding);
        var result = new TypeSymbolSet();
        foreach (var iface in all)
            result.Add(iface);
        return result;
    }

    /// <summary>
    /// <summary>
    /// Gets the inheritance chain for a type, from most specific to least specific.
    /// For UserDefinedType: [Type, BaseType, BaseType.BaseType, ..., object]
    /// For primitives: [PrimitiveType, object]
    /// </summary>
    private List<SemanticType> GetTypeAncestorChain(SemanticType type)
        => TypeHierarchyService.GetAncestorChain(type, SemanticBinding).ToList();

    /// <summary>
    /// Marks an expression as error recovery in SemanticInfo, on the stated
    /// <paramref name="reason"/>, and increments the recovery counter. The counter enables
    /// transitive propagation: when a sub-expression is marked as error recovery, parent
    /// expressions that return Unknown can detect this and also mark themselves. Use this instead
    /// of calling <c>_semanticInfo.MarkErrorRecovery()</c> directly.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The reason is required, and that requirement is the contract. This mark tells the invariant
    /// checker not to raise SPY0907 for an Unknown-typed node — it is the compiler asserting that
    /// the Unknown is accounted for. A mark with nothing behind it makes that assertion falsely, and
    /// the reference then reaches code generation unchecked and comes back as SPY0908: #1344's
    /// container members and #1389's <c>object</c> members were both exactly that. Naming the ground
    /// (<see cref="ErrorRecoveryReason"/>) makes the unaccounted case unrepresentable rather than
    /// merely discouraged.
    /// </para>
    /// <para>
    /// Only <see cref="ErrorRecoveryKind.DeliberatelyPermissive"/> is logged. It is the one class
    /// where nothing is reported to anyone, so it is the one worth being able to watch; the other two
    /// are already visible as diagnostics.
    /// </para>
    /// </remarks>
    private void MarkExpressionAsErrorRecovery(Expression expr, ErrorRecoveryReason reason)
    {
        _semanticInfo.MarkErrorRecovery(expr);
        _errorRecoveryMarkCount++;

        if (reason.Kind == ErrorRecoveryKind.DeliberatelyPermissive)
        {
            _logger.LogDebug(
                $"Permissive recovery at {expr.LineStart}:{expr.ColumnStart} " +
                $"({expr.GetType().Name}): {reason.Explanation}");
        }
    }

    /// <summary>
    /// Sets an expression's type to UnknownType and marks it as error recovery in SemanticInfo, on
    /// the stated <paramref name="reason"/>. Use this when the Unknown type is expected because a
    /// user-facing diagnostic was emitted. This allows the invariant checker to distinguish
    /// intentional error recovery from silent type inference failures (compiler bugs).
    /// </summary>
    private void SetErrorRecoveryType(Expression expr, ErrorRecoveryReason reason)
    {
        _semanticInfo.SetExpressionType(expr, SemanticType.Unknown);
        MarkExpressionAsErrorRecovery(expr, reason);
    }

    /// <summary>
    /// Reports SPY0204 and returns true when <paramref name="name"/> is already bound to a
    /// non-variable symbol (function, class, module, ...) in the current scope — e.g. an
    /// assignment colliding with a hoisted module-level <c>def</c> of the same name.
    /// <see cref="Scope.Define"/> treats that collision as a compiler-bug invariant and throws,
    /// so every reachable path that defines a <see cref="VariableSymbol"/> must check first.
    /// Variable-over-variable rebinding stays allowed (Python-like re-binding).
    /// </summary>
    /// <remarks>
    /// An IMPORTED variable is not one this file declared: <c>from math import pi as K</c> then
    /// <c>K: int = 1</c> re-declares an import binding, which collides like every module binding
    /// (R-II, #2359) — the import-as / plain spellings already reached the <c>module</c> arm, the
    /// from-import spellings bind a <see cref="VariableSymbol"/> and were silently replaced. The
    /// import seam records each binding on its scope (<see cref="Scope.LookupImportBinding"/>); only
    /// THIS file's imports count — the record names its importing file, and a binding another file
    /// recorded is not this file's import. A STAR import's name does not count either: <c>from math import *</c>
    /// then <c>e: int = 5</c> re-declares the star-imported default, as a const or def of the name
    /// takes it over (<see cref="ImportBinding.IsStar"/>; a star import never displaces a module-level
    /// declaration, and its names never refuse one).
    /// <para>A module PROPERTY is a module binding too, not a rebindable variable (P21g D4, #2360):
    /// <c>property size: int = 0</c> then <c>size: int = 4</c> — in either source order, since
    /// NameResolver binds the property and the checker declares the variable after it — is SPY0204 at
    /// the variable, as a variable over a def is; it was CS0102 + CS0229 behind SPY0908 (both members
    /// emitted). Only a DECLARATION (<paramref name="declares"/>) refuses on it: every other store
    /// that reaches a module property's scope is executable at module level, and SPY0340's.</para>
    /// </remarks>
    private bool TryReportNonVariableRedefinition(string name, int line, int column, Text.TextSpan? span,
        bool declares = false)
    {
        var existing = _symbolTable.Lookup(name, searchParents: false);
        if (existing is null)
            return false;

        bool redeclaresModuleProperty = declares && existing is VariableSymbol { IsModuleProperty: true };
        if (existing is VariableSymbol && !redeclaresModuleProperty
            && (_symbolTable.CurrentScope.LookupImportBinding(name) is not { IsStar: false } import
                || (import.FilePath != null && _currentFilePath != null
                    && !string.Equals(import.FilePath, _currentFilePath, StringComparison.Ordinal))))
            return false;

        var kind = existing switch
        {
            VariableSymbol { IsModuleProperty: true } => "a module property",
            VariableSymbol => "an imported name",
            FunctionSymbol => "a function",
            TypeSymbol => "a type",
            ModuleSymbol => "a module",
            TypeAliasSymbol => "a type alias",
            TypeParameterSymbol => "a type parameter",
            _ => "a symbol",
        };
        AddError($"Cannot bind '{name}': it is already defined as {kind} in this scope",
            line, column, code: DiagnosticCodes.Semantic.DuplicateDefinition, span: span);
        return true;
    }

    /// <summary>
    /// Records a type-checking error. When the error relates to a relationship between
    /// two nodes (e.g., "type X is not assignable to type Y"), use the *target* node's
    /// span — that's where the user needs to fix the code.
    /// </summary>
    private void AddError(string message, int? line = null, int? column = null, string? code = null,
        Text.TextSpan? span = null, IReadOnlyDictionary<string, string>? data = null)
    {
        // One mistake, one diagnostic (#2075): an annotated slot whose annotation already failed is
        // not an unannotated one, so "cannot infer a type" is a cascade there.
        if (_inErrorRecoveredAnnotationSlot && code == DiagnosticCodes.Semantic.CannotInferType)
            return;

        if (_diagnostics.ErrorCount >= MaxErrors)
        {
            if (!_maxErrorsReported)
            {
                _maxErrorsReported = true;
                _diagnostics.AddWarning(
                    $"Too many errors ({MaxErrors}); further errors suppressed. Use '--max-errors' to increase the limit.",
                    line, column, _currentFilePath,
                    code: DiagnosticCodes.Infrastructure.TooManyErrors,
                    phase: CompilerPhase.TypeChecking);
                _logger.LogError("Maximum error count reached, stopping type checking", 0, 0);
            }
            if (!ContinueAfterError)
            {
                throw new SemanticAnalysisException("Type checking failed with too many errors");
            }
            return;
        }

        _diagnostics.AddPhaseError(message, CompilerPhase.TypeChecking,
            span, line, column, _currentFilePath, code, _logger, data);
    }

    /// <summary>Reports at <paramref name="at"/>: its start position and its span.</summary>
    private void AddError(string message, Node at, string code, IReadOnlyDictionary<string, string>? data = null)
        => AddError(message, at.LineStart, at.ColumnStart, code, at.Span, data);

    /// <summary>
    /// Records an informational note from the type-checking phase.
    /// Used for non-error suggestions (e.g., recommending idiomatic forms).
    /// </summary>
    private void AddInfo(string message, int? line = null, int? column = null, string? code = null)
    {
        _diagnostics.AddInfo(message, line, column, _currentFilePath, code, CompilerPhase.TypeChecking);
    }

    /// <summary>
    /// Finds a "did you mean?" suggestion for an undefined identifier from visible symbols.
    /// </summary>
    private string? FindSuggestion(string name)
    {
        return EditDistance.FindClosestMatch(name, _symbolTable.GetVisibleSymbolNames());
    }

    /// <summary>
    /// Builds the machine-readable diagnostic <c>Data</c> payload carrying a "did you mean?"
    /// rename target under the <c>suggestedName</c> key, mirroring
    /// <see cref="Validation.NamingConventionValidator"/>. Returns null when there is no suggestion
    /// so the diagnostic carries no data (LSP quick-fixes consume this key to offer a rename).
    /// </summary>
    private static IReadOnlyDictionary<string, string>? SuggestionData(string? suggestedName)
    {
        return suggestedName != null
            ? new Dictionary<string, string> { ["suggestedName"] = suggestedName }
            : null;
    }

    /// <summary>
    /// Finds a "did you mean?" suggestion for an undefined member from a type's fields and methods,
    /// including inherited members from base classes and interfaces.
    /// </summary>
    private string? FindMemberSuggestion(string memberName, TypeSymbol typeSymbol)
    {
        var memberNames = new HashSet<string>();

        // Collect from the type itself and its base class chain
        var current = typeSymbol;
        while (current != null)
        {
            foreach (var f in current.Fields)
                memberNames.Add(f.Name);
            foreach (var m in current.Methods)
                memberNames.Add(m.Name);
            current = GetBaseType(current);
        }

        // Collect from interfaces
        foreach (var iface in GetInterfaces(typeSymbol))
        {
            foreach (var m in iface.Methods)
                memberNames.Add(m.Name);
        }

        return EditDistance.FindClosestMatch(memberName, memberNames);
    }

    /// <summary>
    /// Finds a "did you mean?" suggestion for an undefined module member.
    /// </summary>
    private string? FindModuleMemberSuggestion(string memberName, ModuleSymbol moduleSymbol)
    {
        return EditDistance.FindClosestMatch(memberName, moduleSymbol.Exports.Keys);
    }

    /// <summary>
    /// Tries to extract a constant integer value from an expression.
    /// Delegates to <see cref="AstHelper.TryGetConstantIntIndex"/>.
    /// </summary>
    private static bool TryGetConstantIntIndex(Expression expr, out int value)
        => AstHelper.TryGetConstantIntIndex(expr, out value);

    private bool TryResolveConstantIntBound(Expression expr, out int value)
    {
        if (TryGetConstantIntIndex(expr, out value))
            return true;

        if (IntegerConstantEvaluator.TryGetConstantInteger(expr, out var big, FoldedIntegerConstantOf)
            && big >= int.MinValue && big <= int.MaxValue)
        {
            value = (int)big;
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>
    /// Walks the type hierarchy to find an event with the given name.
    /// </summary>
    private static EventSymbol? FindEventInHierarchy(TypeSymbol type, string eventName)
        => FindEventInHierarchyWithOwner(type, eventName).Event;

    /// <summary>
    /// Like <see cref="FindEventInHierarchy"/>, but also returns the ANCESTOR that declares the
    /// event (its owner), needed to substitute the base clause's pinned arguments for an event
    /// inherited from a source-declared generic base (#1449).
    /// </summary>
    private static (EventSymbol? Event, TypeSymbol? Owner) FindEventInHierarchyWithOwner(
        TypeSymbol type, string eventName)
    {
        var current = type;
        while (current != null)
        {
            var evt = current.Events.FirstOrDefault(e => e.Name == eventName);
            if (evt != null)
                return (evt, current);
            current = current.BaseType;
        }

        // Also check interfaces
        foreach (var ifaceRef in type.Interfaces)
        {
            var iface = ifaceRef.Definition;
            var evt = iface.Events.FirstOrDefault(e => e.Name == eventName);
            if (evt != null)
                return (evt, iface);
        }

        return (null, null);
    }

    /// <summary>
    /// Returns true if the given type (or its base types) declares an event with the given name.
    /// </summary>
    private static bool TypeHasEvent(TypeSymbol type, string eventName)
    {
        return FindEventInHierarchy(type, eventName) != null;
    }

    /// <summary>
    /// Resolves the owner type of an event member access expression.
    /// </summary>
    private TypeSymbol? ResolveEventOwner(MemberAccess memberAccess)
    {
        if (memberAccess.Object is Identifier objId)
        {
            if (objId.Name == PythonNames.Self && _currentClass != null)
                return _currentClass;

            var symbol = _symbolTable.Lookup(objId.Name);
            if (symbol is VariableSymbol varSym)
            {
                var varType = GetVariableType(varSym);
                if (varType is UserDefinedType udt)
                    return udt.Symbol;
            }
            else if (symbol is TypeSymbol ts)
            {
                return ts;
            }
        }
        return null;
    }

    /// <summary>
    /// Attempts to resolve a member access expression to an event symbol.
    /// Returns the EventSymbol if the member access refers to an event, null otherwise.
    /// Handles both self.event_name and obj.event_name patterns.
    /// </summary>
    private EventSymbol? TryResolveEventAccess(MemberAccess memberAccess)
    {
        // Resolve the object type to find the owning type
        TypeSymbol? owningType = null;

        if (memberAccess.Object is Identifier objId)
        {
            if (objId.Name == PythonNames.Self && _currentClass != null)
            {
                owningType = _currentClass;
            }
            else
            {
                var symbol = _symbolTable.Lookup(objId.Name);
                if (symbol is VariableSymbol varSym)
                {
                    var varType = GetVariableType(varSym);
                    if (varType is UserDefinedType udt)
                        owningType = udt.Symbol;
                }
                else if (symbol is TypeSymbol ts)
                {
                    owningType = ts;
                }
            }
        }

        if (owningType == null)
            return null;

        return FindEventInHierarchy(owningType, memberAccess.Member);
    }

    /// <summary>
    /// Registers a scoped type alias in the current symbol table scope.
    /// Used to re-register class-scoped aliases (which are first registered during Pass 1
    /// in a scope that no longer exists) and to register function-scoped aliases.
    /// </summary>
    /// <remarks>
    /// <para><b>One owner per verdict.</b> At a DECLARING position — the module body or a type body,
    /// outside any function and any block — NameResolver's <c>ResolveTypeAliasDeclaration</c> already
    /// decided this alias: declared it, or refused it with the same three diagnostics this method
    /// would raise (no type, both kinds of type, already defined; identical text and codes). Here the
    /// alias is then only (re-)registered when it is valid and its name is free, and nothing is
    /// reported: a refusal NameResolver made is not reported a second time (P21e; `type Foo = …` beside
    /// a module <c>class Foo</c> was SPY0204 twice under <c>Analyze</c>). Elsewhere — a function body
    /// or a block, which NameResolver never walks — this method is the alias's only owner and reports
    /// as before. The position test is the one <c>CheckFunction</c> uses to recognise a def NameResolver
    /// did not declare.</para>
    ///
    /// <para><b>The same declaration, not the same name.</b> A class/struct/interface body
    /// pre-registers its aliases before field type resolution (<see cref="EnterTypeBodyScope"/>), and
    /// <c>CheckStatement</c> then meets the SAME <see cref="TypeAlias"/> node again in the body pass;
    /// that second visit is the only one skipped, and it is recognised by declaration identity
    /// (<see cref="Symbol.IsDeclaredAt"/>). A same-named SECOND alias in the scope is a redeclaration
    /// and falls into the "already defined" arm below. The guard used to compare names
    /// (<c>is TypeAliasSymbol</c>), so <c>type A = str</c> / <c>type A = int</c> in one function body
    /// silently dropped the second alias and every later use was checked against the first (#2360). At
    /// a declaring position the second alias is NameResolver's SPY0204 and stays unreported here; a
    /// nested block opens its own scope, so an inner alias of the same name still shadows (B2).</para>
    /// </remarks>
    private void RegisterScopedTypeAlias(TypeAlias typeAlias)
    {
        // The same node met a second time (type-body pre-registration, then the body pass): already
        // registered. A same-NAMED alias declared at another node is a redeclaration (see remarks).
        // At module level this is NameResolver's symbol, met here first.
        if (_symbolTable.Lookup(typeAlias.Name, searchParents: false) is TypeAliasSymbol registered
            && registered.IsDeclaredAt(typeAlias))
        {
            AwaitTargetJudgement(typeAlias, registered);
            return;
        }

        // NameResolver owns the verdicts at a declaring position (see remarks).
        var reportHere = AtNonDeclaringPosition;

        // Validate that exactly one of Type or FunctionType is set
        if (typeAlias.Type == null && typeAlias.FunctionType == null)
        {
            if (reportHere)
            {
                AddError($"Type alias '{typeAlias.Name}' must have a type",
                    typeAlias.LineStart, typeAlias.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidTypeAlias, span: typeAlias.Span);
            }

            return;
        }

        if (typeAlias.Type != null && typeAlias.FunctionType != null)
        {
            if (reportHere)
            {
                AddError($"Type alias '{typeAlias.Name}' cannot have both Type and FunctionType",
                    typeAlias.LineStart, typeAlias.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidTypeAlias, span: typeAlias.Span);
            }

            return;
        }

        // Check for redefinition by a non-alias symbol
        var existing = _symbolTable.Lookup(typeAlias.Name, searchParents: false);
        if (existing != null)
        {
            if (reportHere)
            {
                AddError($"Type alias '{typeAlias.Name}' is already defined",
                    typeAlias.LineStart, typeAlias.ColumnStart,
                    code: DiagnosticCodes.Semantic.DuplicateDefinition, span: typeAlias.Span);
            }

            return;
        }

        _symbolTable.Define(TypeAliasSymbol.CreateFrom(typeAlias, _currentFilePath));
        if (_symbolTable.Lookup(typeAlias.Name, searchParents: false) is TypeAliasSymbol defined)
            AwaitTargetJudgement(typeAlias, defined);
    }

    /// <summary>An alias whose target <see cref="JudgePendingTypeAliasTargets"/> judges: the scope it is
    /// declared in and the context <c>Self</c> resolves against there.</summary>
    private sealed record PendingAliasJudgement(TypeAliasSymbol Alias, Scope Scope, TypeSymbol? TypeContext, bool IsStaticContext);

    private readonly List<PendingAliasJudgement> _pendingAliasJudgements = new();

    /// <summary>The alias declarations already awaiting judgement, by node: a type body's alias is met at
    /// its pre-registration and again in the body pass, and is judged once.</summary>
    private readonly HashSet<TypeAlias> _aliasesAwaitingJudgement = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// D10 (plan-777361): records <paramref name="alias"/> — declared at <paramref name="typeAlias"/>
    /// in the current scope — for <see cref="JudgePendingTypeAliasTargets"/>. The judgement waits
    /// because the scope is not yet whole: a later sibling alias or a later type of the module may be
    /// what the target names (<c>type K0 = K1</c> above <c>type K1 = int</c> in one function body;
    /// ruling 9: judge once every type and import is declared). <c>Self</c> resolves against the
    /// context the resolver holds where the alias stands: a type body's alias against its host, which
    /// the one type-body entry (<see cref="EnterTypeBodyScope"/>) sets before it registers the alias,
    /// as a use inside the body does. The first registration of a node records it.
    /// </summary>
    private void AwaitTargetJudgement(TypeAlias typeAlias, TypeAliasSymbol alias)
    {
        if (!_aliasesAwaitingJudgement.Add(typeAlias))
            return;
        _pendingAliasJudgements.Add(new PendingAliasJudgement(
            alias, _symbolTable.CurrentScope, _typeResolver.CurrentTypeContext, _typeResolver.IsStaticContext));
    }

    /// <summary>
    /// D10 (plan-777361): an alias names a type that exists. Judges the target of every alias the
    /// module declares — at module level, in a type body, a function or a block, named or not — in
    /// the scope the alias is declared in, now that every scope of the module is whole. A target that
    /// names a missing type is SPY0202 at the alias (<see cref="TypeResolver.JudgeTypeAliasTarget"/>).
    /// </summary>
    private void JudgePendingTypeAliasTargets()
    {
        foreach (var pending in _pendingAliasJudgements)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            using (_symbolTable.ReenterScope(pending.Scope))
                _typeResolver.JudgeTypeAliasTarget(pending.Alias, pending.TypeContext, pending.IsStaticContext);
        }

        _pendingAliasJudgements.Clear();
    }

    /// <summary>
    /// What a SPELLING denotes, as opposed to what its NAME finds. The symbol table is keyed by
    /// name and the lexer strips backticks, so a plain <c>Lookup</c> answers a bare reference with
    /// an escape-declared symbol; this applies the identity rule on top of it.
    /// </summary>
    /// <returns>
    /// The symbol the spelling denotes (null when it denotes nothing), and whether it denotes
    /// nothing BECAUSE an escape-declared symbol holds the name — which the caller reports as the
    /// missing escape rather than as an unknown name.
    /// </returns>
    /// <remarks>
    /// <para>The rule (#1325, #1328, #1281): a BARE spelling never binds an escape-DECLARED symbol.
    /// Without it the lookup succeeded and emission mangled the name — <c>class `zed`</c> followed
    /// by a bare <c>zed()</c> compiled to <c>Zed()</c> against a type emitted as <c>zed</c>, i.e.
    /// CS0103 behind SPY0908, the compiler reporting its own bug for a user error. The converse — an
    /// escaped spelling binding a bare-declared symbol — is quoting and stands, which is what keeps
    /// #713's escaped-import spellings usable.</para>
    ///
    /// <para>When the name IS a builtin's, the bare spelling has somewhere to land, so it means the
    /// BUILTIN and this hands back the registry's own symbol (#1281). The program already behaved
    /// that way at the call seam, but the RECORDED symbol was the user's, so every reader of that
    /// map — hover, go-to-definition, rename, highlight — named something the program does not
    /// call.</para>
    ///
    /// <para>It lives here because more than one seam re-looks-a-spelling-up by name and each one
    /// that forgot the rule produced its own defect: the value-position constructor-reference
    /// classifier fell through to "not a type reference" when an escaped binding held the name, so
    /// <c>h: (str) -&gt; int = int</c> in that scope lost its overload pinning (#1326).</para>
    /// </remarks>
    private (Symbol? Symbol, bool EscapeDeclaredShadow) LookupBySpelling(Identifier id)
    {
        // N6 (plan-074752 D2): a name a function declares `global` / `nonlocal` is the declared binding for
        // every use in that function; a nearer binding of the name never answers for it. A declaration refused for
        // naming no binding answers nothing (plan-4f7aad T9): its refusal is the one diagnostic, and the walk's
        // binding of the spelling is not what the function's uses mean.
        var governing = DeclarationGoverning(id.Name);
        if (governing is { Refused: true, Target: null })
            return (null, false);
        var symbol = governing is { Target: { } declared }
            ? declared
            : _symbolTable.Lookup(id.Name);

        // The escaped identity: under a declaration the record decided whether a bare use reaches the declared
        // binding (N6Declaration.BareSpellingReaches); elsewhere the walk's symbol's own spelling decides.
        bool bareReaches = governing is { Target: not null } ? governing.BareSpellingReaches : symbol is not { IsNameBacktickEscaped: true };
        if (symbol == null || id.IsNameBacktickEscaped || bareReaches)
            return (symbol, false);

        Symbol? builtinSymbol = _symbolTable.BuiltinRegistry.GetType(id.Name)
            ?? (Symbol?)_symbolTable.BuiltinRegistry.GetFunction(id.Name);

        if (builtinSymbol != null)
            return (builtinSymbol, false);

        // No builtin to land on: the bare spelling names nothing. Reported by the caller rather
        // than bound, because binding it made emission mangle the name (#1328).
        return _symbolTable.BuiltinRegistry.IsReservedBuiltinName(id.Name)
            ? (symbol, false)
            : (null, true);
    }
}
