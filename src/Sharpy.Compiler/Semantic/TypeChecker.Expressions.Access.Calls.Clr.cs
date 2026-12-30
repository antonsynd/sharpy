using System.Reflection;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Utilities;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// TypeChecker partial class: THE CLR call-route seam.
///
/// <para>Every route that binds a Sharpy call to a reflected .NET member — instance method, static
/// method, constructor, indexer, extension method — asks its applicability and its betterness
/// question HERE, of one formula that agrees with C# §12.6.4 (#1753, #1798). Before this seam there
/// were four: the instance route decided applicability with no betterness at all (so every overload
/// set with an <c>object</c> sibling became SPY0601 — <c>StringWriter.write("x")</c>,
/// <c>sb.insert(0, "y")</c>, <c>TextWriter.write_line(str)</c> in the stdlib's own sources), the
/// static route carried three ad-hoc tie-breaks the instance route never saw, the constructor route
/// ran two deciders in sequence, and the indexer route asked nothing.</para>
///
/// <para><b>The formula, in order.</b> Bind each written argument to a parameter — positionally, or
/// BY NAME for a keyword argument, on every route (a CLR route used to bail on any keyword, so
/// <c>Vector2(x="a", y="b")</c> reached Roslyn as CS1503). Then applicability: a formal accepts an
/// argument, or it does not, by ONE answer (<see cref="ClrFormalVerdict"/>) that the post-selection
/// argument check gives too — the two disagreeing is what made <c>Socket.receive_from(buf, ref ep)</c>
/// a false SPY0354. Then betterness (<see cref="IsBetterClrBinding"/>): C#'s better-conversion rule
/// over the formals' CLR types, with C#'s own tie-breakers (normal form beats expanded, fewer
/// skipped optionals) folded in so that one predicate decides the whole order. SPY0601 only when no
/// candidate is better than every other.</para>
///
/// <para><b>Applicability is C#'s question; nullability is Sharpy's.</b> A bare <c>None</c> is
/// applicable to every reference-type and <c>Nullable&lt;T&gt;</c> formal exactly as C#'s null
/// literal is, so the candidate set is the set Roslyn would find. Sharpy's stricter rule — a formal
/// .NET declares non-nullable does not take <c>None</c> (SPY0229) — is applied to the SELECTED
/// candidate. Deciding it during applicability instead made the refusal disappear: it knocked
/// <c>Combine(string, string)</c> out of the set, the <c>params string[]</c> sibling won by default,
/// and the spec's own <c>Path.combine(None, "b")</c> example compiled and crashed at runtime.</para>
/// </summary>
internal partial class TypeChecker
{
    // ---------------------------------------------------------------------------------------
    // Formals
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// One CLR formal as this seam sees it: the reflected <see cref="ParameterInfo"/> (for its name,
    /// its declared nullability and its <c>params</c> mark) paired with the CLOSED type an argument
    /// actually faces. The two differ on the extension route, whose formals are closed by the
    /// receiver while the reflected parameters are still open, and for a <c>params</c> tail bound in
    /// expanded form, where each written argument faces the ELEMENT type.
    /// </summary>
    private readonly record struct ClrFormal(
        ParameterInfo? Parameter,
        Type ClrType,
        bool IsParamsElement)
    {
        /// <summary>Set where <see cref="ClrType"/> names a type parameter whose written type argument has no
        /// CLR type.</summary>
        internal OpenClrFormal? Open { get; init; }

        internal static ClrFormal Of(ParameterInfo parameter)
            => new(parameter, parameter.ParameterType, IsParamsElement: false);

        internal static ClrFormal Of(ParameterInfo parameter, Type closedType)
            => new(parameter, closedType, IsParamsElement: false);

        internal static ClrFormal Element(ParameterInfo parameter, Type closedArrayType)
            => new(parameter, closedArrayType.GetElementType() ?? closedArrayType, IsParamsElement: true);
    }

    /// <summary>
    /// What the written type arguments say about a formal that reflection cannot close with them, because one
    /// is a class of this program: the formal in Sharpy vocabulary, and the positions of such type arguments.
    /// </summary>
    private sealed record OpenClrFormal(SemanticType Spelled, IReadOnlySet<int> WithoutClrType);

    /// <summary>
    /// The formal in Sharpy vocabulary, or <c>null</c> when the bridge has no word for it —
    /// <c>object</c>, an interface it cannot spell, a delegate no assignability rule matches. A
    /// caller that gets <c>null</c> asks .NET about <see cref="ClrFormal.ClrType"/> directly rather
    /// than checking against <c>object</c>, which accepts everything.
    /// </summary>
    private SemanticType? MapClrFormal(ClrFormal formal)
    {
        SemanticType mapped;
        if (formal.Open is { } open)
        {
            mapped = open.Spelled;
        }
        else if (formal is { Parameter: { } parameter, IsParamsElement: false }
            && parameter.ParameterType == formal.ClrType)
        {
            mapped = _bclGenericMethodBridge.MapParameterType(parameter);
        }
        else
        {
            mapped = _bclGenericMethodBridge.MapClrParameterTypeToSemanticType(formal.ClrType);
            if (formal is { Parameter: { } declaring, IsParamsElement: false }
                && Discovery.ClrDeclaredNullability.DeclaresNullableArgument(declaring))
            {
                mapped = Discovery.ClrDeclaredNullability.Apply(mapped, declaredNullable: true);
            }
        }

        // The declared-nullability wrapper is asked PAST, not through: `IFormatProvider?` maps to
        // `NullableType{UnmappedClrType}`, and the object-likeness that makes a formal unspellable
        // lives on the payload. Reading only the outer type is what let a `str` satisfy
        // `sb.append_line("ok", 42)`'s IFormatProvider formal once #1705 started wrapping it.
        var core = UnwrapOneNullableLayer(mapped);

        if (core is UnknownType || IsObjectType(core))
            return null;

        // A delegate formal maps to a GenericType spelling (Func, Action, Predicate) the bridge
        // cannot match a Sharpy FunctionType against, so it stays unspellable (#1640).
        if (core is GenericType && typeof(Delegate).IsAssignableFrom(formal.ClrType))
            return null;

        return mapped;
    }

    /// <summary>The display this seam names a formal by: its Sharpy spelling when the bridge maps it,
    /// its CLR name otherwise (an <c>IFormatProvider</c> is named, not called
    /// <c>object</c>).</summary>
    private string ClrFormalDisplay(ClrFormal formal)
        => MapClrFormal(formal) is { } mapped
            ? mapped.GetDisplayName()
            : Shared.ClrNameHelper.StripArity(formal.ClrType.Name);

    /// <summary>
    /// Whether nothing this seam knows can adjudicate an argument against <paramref name="formal"/>,
    /// whichever description of the formal is used. A <c>ref</c>/<c>out</c> or pointer formal is
    /// unwritable from Sharpy and a different diagnosis; one still naming a type parameter has no
    /// concrete formal at all; <see cref="System.Type"/> is satisfied by a type reference;
    /// <c>object</c> accepts everything; a ref-struct (<c>Span</c>, <c>ReadOnlySpan</c>) is reached by
    /// conversions reflection cannot enumerate.
    ///
    /// <para><b>The op_Implicit arm counts INBOUND conversions only.</b> It used to ask whether the
    /// formal's type declares ANY <c>op_Implicit</c>, and <see cref="System.String"/> declares one —
    /// the OUTBOUND <c>implicit operator ReadOnlySpan&lt;char&gt;(string)</c>. So every <c>string</c>
    /// formal in .NET was "undecidable": <c>Path.combine(None, "b")</c>, <c>Uri(None)</c>, an
    /// <c>int</c> where a <c>string</c> was declared — all compiled, and the ones with a <c>None</c>
    /// crashed at runtime. A conversion is inbound when it PRODUCES the formal's type, and when the
    /// argument's own CLR type is known the question is narrower still: does an inbound conversion
    /// exist FROM THAT type. <c>decimal</c> stays undecidable for an <c>int</c> argument (C# converts
    /// it implicitly) and becomes decidable for a <c>double</c> one (C# does not) — which is what
    /// lets <c>Math.max(1, 2.5)</c> pick <c>Max(double, double)</c> instead of reporting an
    /// ambiguity.</para>
    ///
    /// <para>A delegate formal is undecidable only against an argument that could BE a delegate — a
    /// lambda or a method group, whose conversion is C#'s to decide. Against a <c>str</c> it is
    /// decidable and refuses, which is what makes <c>xs.first_or_default("a")</c> a diagnostic.</para>
    ///
    /// <para>An enum is NOT undecidable: it reaches the call as the bridge's <c>int</c>, which is a
    /// lossy spelling, and .NET decides it through the argument's own CLR type (#1573).</para>
    /// </summary>
    private static bool ClrFormalIsUndecidable(ClrFormal formal, SemanticType argType, Type? argClrType)
    {
        var formalClrType = formal.ClrType;

        if (formalClrType.IsByRef || formalClrType.IsPointer
            || formalClrType.ContainsGenericParameters
            || formalClrType.IsByRefLike
            || formalClrType == typeof(Type) || formalClrType == typeof(object))
        {
            return true;
        }

        if (typeof(Delegate).IsAssignableFrom(formalClrType))
            return argType is FunctionType or GenericFunctionType || argClrType == null;

        return HasInboundImplicitConversion(formalClrType, argClrType);
    }

    /// <summary>
    /// Whether a user-defined implicit conversion can PRODUCE <paramref name="target"/> — from
    /// <paramref name="sourceClrType"/> specifically when the argument's type is known, from anything
    /// when it is not. Both operands are asked, because C# looks for the operator on the source type
    /// and on the target type alike.
    /// </summary>
    private static bool HasInboundImplicitConversion(Type target, Type? sourceClrType)
        => DeclaresInboundImplicitConversion(target, target, sourceClrType)
           || (sourceClrType != null
               && DeclaresInboundImplicitConversion(sourceClrType, target, sourceClrType));

    private static bool DeclaresInboundImplicitConversion(Type declaringType, Type target, Type? sourceClrType)
        => declaringType.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Any(m => m.Name == "op_Implicit"
                      && m.ReturnType == target
                      && (sourceClrType == null
                          || (m.GetParameters() is { Length: 1 } ps
                              && ps[0].ParameterType.IsAssignableFrom(sourceClrType))));

    /// <summary>How a formal answered one argument: accepted — it takes the argument, or nothing here
    /// can say it does not — or refused. <paramref name="ExpectedDisplay"/> is the name a refusal gives
    /// the formal.</summary>
    private readonly record struct ClrArgumentVerdict(bool Accepted, string ExpectedDisplay);

    private static readonly ClrArgumentVerdict ClrAccepted = new(true, string.Empty);

    /// <summary>
    /// THE acceptance answer. Applicability filtering and the post-selection argument check both read
    /// this and nothing else, so a formal cannot be applicable and then rejected, or rejected and
    /// then quietly bound.
    /// </summary>
    /// <param name="literalAdaptation">
    /// Whether a value SHAPE may rescue a type that does not convert — an unsuffixed float literal
    /// into a <c>float32</c> formal, an in-range integer constant into a narrow one. Sharpy's store
    /// seam allows both; C# allows only the second. Applicability is therefore asked TWICE (see
    /// <see cref="DecideClrCall"/>): once with the shapes off, so that the candidate set is the one
    /// Roslyn would find, and only if that set is empty with them on, so that
    /// <c>Vector2(1.0, 2.0)</c> — where the adaptation is the only reading — still binds.
    /// </param>
    private ClrArgumentVerdict ClrFormalVerdict(
        ClrFormal formal, SemanticType argType, Expression? node, bool literalAdaptation = true)
    {
        // A bare `None` is C#'s null literal: applicable to every reference-type and Nullable<T>
        // formal and to nothing else. Asked FIRST: `None` is typed `Void`, and what it may enter is
        // a fact about the formal's CLR type, not about a conversion from `Void`. Sharpy's stricter
        // DECLARED-nullability rule is a post-selection check (ClrFormalRefusesNone) so that a
        // refusal cannot be hidden by a sibling overload winning the set.
        if (node != null && UnwrapParenthesized(node) is NoneLiteral)
        {
            if (!formal.ClrType.IsValueType)
                return ClrAccepted;

            return Nullable.GetUnderlyingType(formal.ClrType) != null
                ? ClrAccepted
                : new ClrArgumentVerdict(false, ClrFormalDisplay(formal));
        }

        // An argument whose own type is not settled carries no fact to adjudicate on: an error
        // recovery, a still-open type parameter, a lambda still being inferred.
        if (argType is UnknownType or TypeParameterType
            || (argType is FunctionType argFn && argFn.HasUnresolvedTypes()))
        {
            return ClrAccepted;
        }

        var argClrType = TryGetClrType(argType);

        if (formal.Open is { } open)
        {
            // Only what is certain is refused; the rest is C#'s to decide, as for every open formal.
            var refused = formal.ClrType.IsGenericMethodParameter
                ? argType is not UnmappedClrType && !IsArgumentAssignable(
                    argType, open.Spelled, literalAdaptation ? node : null, allowConstantConversion: literalAdaptation)
                : argType is not (UnmappedClrType or FunctionType or GenericFunctionType)
                    && argClrType != null && !CouldEnterOpenClrFormal(argClrType, formal.ClrType, open.WithoutClrType);
            return refused ? new ClrArgumentVerdict(false, ClrFormalDisplay(formal)) : ClrAccepted;
        }

        if (ClrFormalIsUndecidable(formal, argType, argClrType))
            return ClrAccepted;

        // An argument the bridge collapsed to `object` is ITS OWN degradation, not a fact about the
        // value — the same reason an `object` receiver is exempt from the extension proof (#1206 D2).
        // Refusing on it is how a permissive channel becomes a false error: the stdlib's
        // `String.trim_end(Path.directory_separator_char, ...)` passes char statics that the member
        // resolver declines to type.
        if (argType is UnmappedClrType)
            return ClrAccepted;

        // The char row (#1402) OWNS a CLR `char` formal: the one conversion Sharpy performs into it is
        // a single-character str literal, and RecordClrCharArguments states both the acceptance and
        // the refusal in the vocabulary of that rule. The bridge's mapping is lossy here (char maps to
        // str), so leaving the formal to the general check would refuse every str — including the
        // one-character literal that DOES convert — and the candidate would never be selected at all.
        if (formal.ClrType == typeof(char) && argType.Equals(SemanticType.Str))
            return ClrAccepted;

        var mapped = MapClrFormal(formal);
        if (mapped == null)
        {
            // The bridge collapsed the formal to `object`, which is a degradation and not a fact —
            // checking against it accepts everything, which is how `sb.append_line("ok", 42)` stayed
            // silent (its arity-2 overload's first parameter is IFormatProvider) and why
            // `Byte.to_string(str)` looked ambiguous. .NET is authoritative on the raw type whenever
            // the argument has a CLR type of its own.
            if (argClrType == null || formal.ClrType.IsAssignableFrom(argClrType))
                return ClrAccepted;

            return new ClrArgumentVerdict(false, Shared.ClrNameHelper.StripArity(formal.ClrType.Name));
        }

        var clrAccepts = argClrType != null && formal.ClrType.IsAssignableFrom(argClrType);

        // The strict phase asks whether the argument's TYPE licenses the conversion, with no help from
        // its value SHAPE — so it passes NO argument node. `allowConstantConversion` alone would not
        // do it: the float32 and decimal literal narrowings (#1688 Decision 6) are keyed on the node
        // and are not gated by that flag, and neither has a C# counterpart at all (`float f = 2.5;` is
        // CS0664). Withholding the node is also why this stays out of the value-shape predicates:
        // the question is the store seam's, asked of the type.
        if (IsArgumentAssignable(
                argType, mapped,
                literalAdaptation ? node : null,
                allowConstantConversion: literalAdaptation))
        {
            // The Sharpy spelling accepted — no lossy-mapping arm remains (#1843).
            return ClrAccepted;
        }

        if (clrAccepts)
            return ClrAccepted;

        return new ClrArgumentVerdict(false, ClrFormalDisplay(formal));
    }

    /// <summary>
    /// Whether a value of <paramref name="argument"/> could enter <paramref name="formal"/>, a type built over
    /// type parameters that stand for classes of this program. A type with a CLR type of its own is built over
    /// no such class: only <c>object</c>, an interface or a base class of it may stand in its place (variance).
    /// </summary>
    private static bool CouldEnterOpenClrFormal(Type argument, Type formal, IReadOnlySet<int> withoutClrType)
    {
        if (formal.IsSZArray)
            return argument.IsSZArray && CouldStandFor(argument.GetElementType()!, formal.GetElementType()!);
        if (!formal.IsGenericType || formal.IsByRefLike)
            return true;

        var definition = formal.GetGenericTypeDefinition();
        for (var type = argument; type != null; type = type.BaseType)
        {
            if (IsSuchAConstruction(type))
                return true;
        }

        return argument.GetInterfaces().Any(IsSuchAConstruction)
            || new[] { argument, formal }.Any(declaring => declaring
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Any(m => m.Name == "op_Implicit" && m.ReturnType.IsGenericType
                    && m.ReturnType.GetGenericTypeDefinition() == definition));

        bool IsSuchAConstruction(Type type)
            => type.IsGenericType && type.GetGenericTypeDefinition() == definition
                && type.GetGenericArguments().Zip(formal.GetGenericArguments(), CouldStandFor).All(could => could);

        bool CouldStandFor(Type actual, Type declared)
            => !declared.IsGenericMethodParameter || !withoutClrType.Contains(declared.GenericParameterPosition)
                || !actual.IsSealed;
    }

    /// <summary>
    /// Sharpy's declared-nullability rule, asked of the SELECTED candidate: a formal .NET declares
    /// non-nullable does not take a bare <c>None</c> (SPY0229). Never asked of a <c>params</c>
    /// element, whose element nullability reflection does not carry.
    /// </summary>
    private bool ClrFormalRefusesNone(ClrFormal formal, Expression node)
        => UnwrapParenthesized(node) is NoneLiteral
           && !formal.ClrType.IsValueType
           && formal is { Parameter: { } parameter, IsParamsElement: false }
           && Discovery.ClrDeclaredNullability.DeclaresNonNullableArgument(parameter);

    // ---------------------------------------------------------------------------------------
    // Candidates, arguments, bindings
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// One callable this seam can bind a call to. <paramref name="Parameters"/> are the reflected
    /// parameters (names, nullability, <c>params</c> mark); <paramref name="ClrTypes"/> are the CLOSED
    /// types an argument faces, which differ on the extension route.
    /// </summary>
    private sealed record ClrCallCandidate(
        string Name,
        IReadOnlyList<ParameterInfo> Parameters,
        IReadOnlyList<Type> ClrTypes,
        object? Origin)
    {
        internal static ClrCallCandidate Of(MethodBase method)
        {
            var parameters = method.GetParameters();
            return new ClrCallCandidate(
                method is ConstructorInfo
                    ? Shared.ClrNameHelper.StripArity(method.DeclaringType?.Name ?? method.Name)
                    : method.Name,
                parameters,
                parameters.Select(p => p.ParameterType).ToList(),
                method);
        }

        internal MethodBase? Method => Origin as MethodBase;

        /// <summary>Per parameter, what the written type arguments say where reflection stays open.</summary>
        internal IReadOnlyList<OpenClrFormal?>? Open { get; init; }

        internal ClrFormal FormalAt(int index)
            => ClrFormal.Of(Parameters[index], ClrTypes[index]) with { Open = Open?[index] };

        internal ClrFormal ParamsElement
            => ClrFormal.Element(Parameters[ParamsIndex], ClrTypes[ParamsIndex]) with
            {
                Open = Open?[ParamsIndex] is { Spelled: GenericType { TypeArguments: [var element] } } open
                    ? open with { Spelled = element }
                    : null
            };

        internal int ParamsIndex
            => Parameters.Count > 0 && IsClrParamsArray(Parameters[^1]) ? Parameters.Count - 1 : -1;

        internal string Describe()
            => $"{Name}({string.Join(", ", ClrTypes.Select(t => Shared.ClrNameHelper.StripArity(t.Name)))})";
    }

    /// <summary>The written arguments of one call, in the shape this seam binds them from.</summary>
    private sealed record ClrCallArguments(
        FunctionCall Call,
        IReadOnlyList<SemanticType> Positional,
        IReadOnlyList<(string Name, SemanticType Type, Expression Node)> Keywords)
    {
        internal int Count => Positional.Count + Keywords.Count;

        /// <summary>Every CLR route returns before this seam when the call holds a spread, so types and
        /// written arguments correspond one to one.</summary>
        internal Expression NodeAt(int ordinal) => Call.Arguments[ordinal];
    }

    /// <summary>One written argument bound to one formal of one candidate.</summary>
    private readonly record struct ClrBoundArgument(
        int ParameterIndex,
        int? Ordinal,
        string? Keyword,
        SemanticType Type,
        Expression Node,
        ClrFormal Formal);

    private enum ClrBindFailureKind { None, UnknownKeyword, DuplicateArgument, MissingRequired, Arity }

    /// <summary>One candidate's binding. <paramref name="Arguments"/> is in written order, and holds
    /// every written argument when the candidate bound, so two bound candidates of one call pair by
    /// position.</summary>
    private sealed record ClrCallBinding(
        ClrCallCandidate Candidate,
        IReadOnlyList<ClrBoundArgument> Arguments,
        bool Expanded,
        ClrBindFailureKind Failure,
        string? FailureName)
    {
        internal bool Bound => Failure == ClrBindFailureKind.None;
    }

    /// <summary>
    /// Binds the written arguments to <paramref name="candidate"/>'s parameters — positionally, then
    /// BY NAME for each keyword argument, the way C# does and the way every Sharpy route does. A
    /// keyword name matches its CLR parameter verbatim or through the Pythonic snake_case spelling,
    /// the one spelling rule the member-name matcher already applies (#1591).
    /// </summary>
    private ClrCallBinding BindClrCall(ClrCallCandidate candidate, ClrCallArguments args)
    {
        var parameters = candidate.Parameters;
        var paramsIndex = candidate.ParamsIndex;
        var filled = new bool[parameters.Count];
        var bound = new List<ClrBoundArgument>();

        // A `params` tail is in NORMAL form when exactly one argument reaches it and that argument is
        // the array itself; otherwise it is expanded and each argument faces the element type, also when
        // there is none. (A keyword that names the tail gives the array.)
        var normalFormParams = paramsIndex >= 0
            && args.Positional.Count == paramsIndex + 1
            && ClrFormalVerdict(
                    candidate.FormalAt(paramsIndex),
                    args.Positional[paramsIndex],
                    args.NodeAt(paramsIndex))
                .Accepted;
        var expanded = paramsIndex >= 0 && !normalFormParams
            && !args.Keywords.Any(k => FindClrParameterIndex(parameters, k.Name) == paramsIndex);

        for (int ordinal = 0; ordinal < args.Positional.Count; ordinal++)
        {
            if (paramsIndex >= 0 && ordinal >= paramsIndex && !normalFormParams)
            {
                filled[paramsIndex] = true;
                bound.Add(new ClrBoundArgument(
                    paramsIndex, ordinal, null, args.Positional[ordinal], args.NodeAt(ordinal),
                    candidate.ParamsElement));
                continue;
            }

            if (ordinal >= parameters.Count)
                return new ClrCallBinding(candidate, bound, expanded, ClrBindFailureKind.Arity, null);

            filled[ordinal] = true;
            bound.Add(new ClrBoundArgument(
                ordinal, ordinal, null, args.Positional[ordinal], args.NodeAt(ordinal), candidate.FormalAt(ordinal)));
        }

        foreach (var (name, type, node) in args.Keywords)
        {
            var index = FindClrParameterIndex(parameters, name);
            if (index < 0)
                return new ClrCallBinding(candidate, bound, expanded, ClrBindFailureKind.UnknownKeyword, name);
            if (filled[index])
                return new ClrCallBinding(candidate, bound, expanded, ClrBindFailureKind.DuplicateArgument, name);

            filled[index] = true;
            bound.Add(new ClrBoundArgument(index, null, name, type, node, candidate.FormalAt(index)));
        }

        for (int i = 0; i < parameters.Count; i++)
        {
            if (filled[i] || i == paramsIndex || parameters[i].IsOptional)
                continue;
            return new ClrCallBinding(
                candidate, bound, expanded, ClrBindFailureKind.MissingRequired, parameters[i].Name);
        }

        return new ClrCallBinding(candidate, bound, expanded, ClrBindFailureKind.None, null);
    }

    /// <summary>
    /// The parameter a keyword argument names: the verbatim CLR spelling, or the camelCase form of
    /// the written snake_case name — the one spelling rule <c>ValidateClrKeywordArgumentNames</c>
    /// steers callers to.
    /// </summary>
    private static int FindClrParameterIndex(IReadOnlyList<ParameterInfo> parameters, string keyword)
    {
        for (int i = 0; i < parameters.Count; i++)
        {
            if (parameters[i].Name == keyword)
                return i;
        }

        var camel = Shared.NameMangler.ToCamelCase(keyword);
        for (int i = 0; i < parameters.Count; i++)
        {
            if (parameters[i].Name == camel)
                return i;
        }

        return -1;
    }

    /// <summary>The first argument of <paramref name="binding"/> its formal refuses, or null when
    /// the candidate is applicable.</summary>
    private ClrArgumentRefusal? FirstClrRefusal(ClrCallBinding binding, bool literalAdaptation)
    {
        for (int i = 0; i < binding.Arguments.Count; i++)
        {
            var argument = binding.Arguments[i];
            var verdict = ClrFormalVerdict(
                argument.Formal, argument.Type, argument.Node, literalAdaptation);
            if (!verdict.Accepted)
                return new ClrArgumentRefusal(binding, i, verdict.ExpectedDisplay, MapClrFormal(argument.Formal));
        }

        return null;
    }

    /// <summary>One candidate's FIRST refused argument, in the vocabulary a diagnostic can name it
    /// with (#1775, extended to the CLR routes: an unspellable CLR formal still has a name —
    /// <c>IFormatProvider</c>, <c>Func</c> — and naming it is the whole point).
    /// <paramref name="AcceptedBefore"/> is how far the candidate got, which decides which ones a
    /// no-match reports against.</summary>
    private readonly record struct ClrArgumentRefusal(
        ClrCallBinding Binding, int AcceptedBefore, string ExpectedDisplay, SemanticType? MappedExpected)
    {
        internal ClrBoundArgument Argument => Binding.Arguments[AcceptedBefore];
    }

    // ---------------------------------------------------------------------------------------
    // Betterness (C# §12.6.4.3)
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// Which of two formals converts <paramref name="argType"/> better: negative when
    /// <paramref name="a"/> does, positive when <paramref name="b"/> does, zero when neither. The
    /// order is C#'s better-conversion-from-expression rule, read over CLR types:
    /// <list type="number">
    /// <item>identity — the argument's own CLR type IS the formal — beats every conversion;</item>
    /// <item>the formal whose Sharpy spelling IS the argument's type beats one reached by a
    /// conversion (so a <c>str</c> picks <c>String</c> over <c>Object</c>);</item>
    /// <item>a formal this seam can spell beats one it cannot — <c>object</c>, an unspellable
    /// interface, a ref-struct — which is the arm that stops obliviousness from manufacturing an
    /// ambiguity;</item>
    /// <item>the more specific of two reference types wins (<c>String</c> over <c>Object</c>,
    /// <c>List&lt;T&gt;</c> over <c>IEnumerable&lt;T&gt;</c>);</item>
    /// <item>for the rest, C#'s better-conversion-target rule: <c>T1</c> beats <c>T2</c> when
    /// <c>T1</c> converts implicitly to <c>T2</c> and not the reverse (<c>float32</c> beats
    /// <c>float64</c>, <c>int32</c> beats <c>int64</c>).</item>
    /// </list>
    /// </summary>
    private int CompareClrFormals(ClrFormal a, ClrFormal b, SemanticType argType)
    {
        if (a.ClrType == b.ClrType)
            return 0;

        var argClrType = TryGetClrType(argType);

        var identityA = argClrType != null && a.ClrType == argClrType;
        var identityB = argClrType != null && b.ClrType == argClrType;
        if (identityA != identityB)
            return identityA ? -1 : 1;

        var mappedA = MapClrFormal(a);
        var mappedB = MapClrFormal(b);

        var exactA = mappedA != null && mappedA.Equals(argType);
        var exactB = mappedB != null && mappedB.Equals(argType);
        if (exactA != exactB)
            return exactA ? -1 : 1;

        // A conversion the argument's TYPE licenses beats one only its literal SHAPE does — C#
        // §12.6.4.4 reads the expression's type first, and Sharpy's float-literal adaptation has no
        // C# counterpart at all (`float f = 2.5;` is CS0664).
        var typeAcceptsA = mappedA != null
            && IsArgumentAssignable(argType, mappedA, argument: null, allowConstantConversion: false);
        var typeAcceptsB = mappedB != null
            && IsArgumentAssignable(argType, mappedB, argument: null, allowConstantConversion: false);
        if (typeAcceptsA != typeAcceptsB)
            return typeAcceptsA ? -1 : 1;

        var spellableA = IsSpellableClrFormal(a, mappedA);
        var spellableB = IsSpellableClrFormal(b, mappedB);
        if (spellableA != spellableB)
            return spellableA ? -1 : 1;

        var aFromB = a.ClrType.IsAssignableFrom(b.ClrType);
        var bFromA = b.ClrType.IsAssignableFrom(a.ClrType);
        if (aFromB && !bFromA)
            return 1;
        if (bFromA && !aFromB)
            return -1;

        if (mappedA != null && mappedB != null && !mappedA.Equals(mappedB))
        {
            var aToB = IsArgumentAssignable(mappedA, mappedB, argument: null, allowConstantConversion: false);
            var bToA = IsArgumentAssignable(mappedB, mappedA, argument: null, allowConstantConversion: false);
            if (aToB && !bToA)
                return -1;
            if (bToA && !aToB)
                return 1;
        }

        return 0;
    }

    /// <summary>Whether this seam has an honest word for the formal. <c>object</c> and a ref-struct
    /// never beat a formal that can be named.</summary>
    private static bool IsSpellableClrFormal(ClrFormal formal, SemanticType? mapped)
        => mapped != null && formal.ClrType != typeof(object) && !formal.ClrType.IsByRefLike;

    /// <summary>
    /// C#'s better function member (§12.6.4.3): better on some argument and no worse on any, with
    /// C#'s own tie-breakers folded in so ONE predicate decides the whole order — normal form beats
    /// expanded <c>params</c> form, of two expanded forms the one with more declared parameters wins, and
    /// fewer skipped optional parameters beats more.
    /// </summary>
    private bool IsBetterClrBinding(ClrCallBinding a, ClrCallBinding b)
    {
        var anyBetter = false;

        for (int i = 0; i < a.Arguments.Count; i++)
        {
            var comparison = CompareClrFormals(
                a.Arguments[i].Formal, b.Arguments[i].Formal, a.Arguments[i].Type);
            if (comparison > 0)
                return false;
            if (comparison < 0)
                anyBetter = true;
        }

        if (anyBetter)
            return true;

        // Every argument converts equally well. C#'s tie-breakers decide, in its order.
        if (a.Expanded != b.Expanded)
            return !a.Expanded;

        if (a.Candidate.Parameters.Count != b.Candidate.Parameters.Count)
            return a.Expanded
                ? a.Candidate.Parameters.Count > b.Candidate.Parameters.Count
                : a.Candidate.Parameters.Count < b.Candidate.Parameters.Count;

        return IsMoreSpecificClrDeclaration(a, b);
    }

    /// <summary>
    /// C#'s last tie-breaker (§12.6.4.3), for two generic methods the type arguments made equal: the one
    /// DECLARED with the more specific parameters is better, so <c>Gen&lt;T&gt;(int)</c> beats
    /// <c>Gen&lt;T&gt;(T)</c> for <c>gen[int](1)</c>.
    /// </summary>
    private static bool IsMoreSpecificClrDeclaration(ClrCallBinding a, ClrCallBinding b)
    {
        if (a.Candidate.Method is not MethodInfo { IsGenericMethod: true } methodA
            || b.Candidate.Method is not MethodInfo { IsGenericMethod: true } methodB)
        {
            return false;
        }

        var declaredA = methodA.GetGenericMethodDefinition().GetParameters();
        var declaredB = methodB.GetGenericMethodDefinition().GetParameters();
        var anyMoreSpecific = false;
        for (int i = 0; i < a.Arguments.Count; i++)
        {
            var (formalA, formalB) = (a.Arguments[i].Formal, b.Arguments[i].Formal);
            if (formalA.ClrType != formalB.ClrType
                && !(formalA.Open is { } openA && openA.Spelled.Equals(formalB.Open?.Spelled)))
            {
                return false;
            }

            // Compared as CLR types: the bridge spells every delegate `object`, and the difference is lost.
            var typeA = declaredA[a.Arguments[i].ParameterIndex].ParameterType;
            var typeB = declaredB[b.Arguments[i].ParameterIndex].ParameterType;
            if (IsMoreSpecificDeclared(typeA, typeB, t => t.IsGenericParameter, ConstructionOf))
                anyMoreSpecific = true;
            else if (IsMoreSpecificDeclared(typeB, typeA, t => t.IsGenericParameter, ConstructionOf))
                return false;
        }

        return anyMoreSpecific;

        static (object Constructor, IReadOnlyList<Type> Arguments)? ConstructionOf(Type type)
            => type.IsArray ? (type.GetArrayRank(), new[] { type.GetElementType()! })
                : type.IsGenericType ? (type.GetGenericTypeDefinition(), type.GetGenericArguments())
                : null;
    }

    // ---------------------------------------------------------------------------------------
    // The decision
    // ---------------------------------------------------------------------------------------

    private enum ClrCallOutcome
    {
        /// <summary>One candidate won; its arguments are checked against it.</summary>
        Selected,
        /// <summary>No candidate binds this many arguments.</summary>
        Arity,
        /// <summary>A keyword argument names no parameter of any candidate.</summary>
        UnknownKeyword,
        /// <summary>Candidates bound, none is applicable.</summary>
        NoMatch,
        /// <summary>Several applicable candidates and none better than the rest.</summary>
        Ambiguous
    }

    /// <param name="Refusals">On a no-match, the refusal of each candidate that got furthest. Nobody
    /// reads it on another outcome.</param>
    private sealed record ClrCallDecision(
        ClrCallOutcome Outcome,
        ClrCallBinding? Selected,
        IReadOnlyList<ClrCallBinding> Pool,
        IReadOnlyList<ClrArgumentRefusal> Refusals,
        string? FailureName);

    /// <summary>The bound candidates every argument is applicable to, with the one refusal of each
    /// other candidate.</summary>
    private List<ClrCallBinding> ApplicableClrBindings(
        IReadOnlyList<ClrCallBinding> bound, bool literalAdaptation, out List<ClrArgumentRefusal> refusals)
    {
        refusals = new List<ClrArgumentRefusal>();
        var applicable = new List<ClrCallBinding>();

        foreach (var binding in bound)
        {
            if (FirstClrRefusal(binding, literalAdaptation) is { } refusal)
                refusals.Add(refusal);
            else
                applicable.Add(binding);
        }

        return applicable;
    }

    /// <summary>
    /// THE decision every CLR route makes: bind, filter by applicability, then pick the better
    /// candidate. Reports nothing — the routes' wordings differ and each owns its own — so this stays
    /// the one place the ANSWER is computed.
    /// </summary>
    private ClrCallDecision DecideClrCall(
        IReadOnlyList<ClrCallCandidate> candidates, ClrCallArguments args)
    {
        var bindings = candidates.Select(c => BindClrCall(c, args)).ToList();
        var bound = bindings.Where(b => b.Bound).ToList();

        if (bound.Count == 0)
        {
            var unknownKeyword = bindings.FirstOrDefault(
                b => b.Failure == ClrBindFailureKind.UnknownKeyword);
            if (unknownKeyword != null
                && bindings.All(b => b.Failure == ClrBindFailureKind.UnknownKeyword))
            {
                return new ClrCallDecision(
                    ClrCallOutcome.UnknownKeyword, null, Array.Empty<ClrCallBinding>(),
                    Array.Empty<ClrArgumentRefusal>(), unknownKeyword.FailureName);
            }

            return new ClrCallDecision(
                ClrCallOutcome.Arity, null, Array.Empty<ClrCallBinding>(),
                Array.Empty<ClrArgumentRefusal>(), null);
        }

        // Applicability, C#'s set first. Sharpy's literal adaptations (a float literal into a
        // float32 formal) have no C# counterpart, so admitting them into the candidate set makes
        // overload sets ambiguous that C# resolves — `Math.max(1, 2.5)` gained Max(Single, Single)
        // and Max(Decimal, Decimal) that way, and betterness cannot undo it, because C#'s own
        // better-conversion-target rule genuinely prefers `float` for the `1`. They are therefore a
        // FALLBACK: consulted only when the C#-faithful set is empty, which is where
        // `Vector2(1.0, 2.0)` lives.
        var applicable = ApplicableClrBindings(bound, literalAdaptation: false, out var refusals);
        if (applicable.Count == 0)
            applicable = ApplicableClrBindings(bound, literalAdaptation: true, out refusals);

        if (applicable.Count == 0)
        {
            // The candidates that got FURTHEST are the ones a no-match reports against, the way C#
            // reports CS1503 against the overload its own resolution preferred: `DateTime(2020, 1,
            // "x")` is argument 3's type error, not "no overload takes these three". A candidate that
            // fell over at argument 1 has nothing to say about argument 3, so its refusal is not
            // allowed to veto the agreement among those that reached it.
            var furthest = refusals.Max(r => r.AcceptedBefore);
            return new ClrCallDecision(
                ClrCallOutcome.NoMatch, null, bound,
                refusals.Where(r => r.AcceptedBefore == furthest).ToList(), null);
        }

        if (applicable.Count == 1)
        {
            return new ClrCallDecision(
                ClrCallOutcome.Selected, applicable[0], applicable, refusals, null);
        }

        // The MAXIMAL candidates: those no other candidate is better than. One of them is the call's
        // binding; several is C#'s ambiguity, and naming only those is what keeps the SPY0601 candidate
        // list to the overloads a reader has to choose between — `Console.write_line(None)` is a choice
        // between WriteLine(Char[]) and WriteLine(String), not between those and the object overload
        // both of them beat.
        var maximal = applicable
            .Where(candidate => !applicable.Any(
                other => !ReferenceEquals(other, candidate) && IsBetterClrBinding(other, candidate)))
            .ToList();

        if (maximal.Count == 1)
        {
            return new ClrCallDecision(
                ClrCallOutcome.Selected, maximal[0], applicable, refusals, null);
        }

        return new ClrCallDecision(
            ClrCallOutcome.Ambiguous, null, maximal.Count > 0 ? maximal : applicable, refusals, null);
    }

    /// <summary>
    /// Whether an argument of this call carries no fact to adjudicate on, so a refusal would be a
    /// guess: an error recovery, or a lambda whose types are still being inferred and which Roslyn
    /// has delegate information for that this seam lacks (#1569).
    /// </summary>
    /// <remarks>
    /// An argument the bridge collapsed to <c>object</c> (<see cref="UnmappedClrType"/>) counts as
    /// unadjudicable for the SET, not just for its own formal. It accepts every formal, so it cannot
    /// discriminate between them — and a set nothing can discriminate is not an ambiguity, it is a
    /// question this seam cannot answer: `Convert.to_int32(finfo.Attributes)`, whose enum-typed
    /// argument the member resolver declines to type, would otherwise be SPY0601 between six
    /// overloads C# picks one of. A bare `None` IS a fact, and is typed `Void`, so it never counts.
    /// </remarks>
    private static bool ClrCallCannotAdjudicate(ClrCallArguments args)
        => args.Positional.Any(ClrArgumentIsUnadjudicable)
           || args.Keywords.Any(k => ClrArgumentIsUnadjudicable(k.Type));

    private static bool ClrArgumentIsUnadjudicable(SemanticType type)
        => type is UnknownType or UnmappedClrType
           || (type is FunctionType fn && fn.HasUnresolvedTypes());

    // ---------------------------------------------------------------------------------------
    // The post-selection argument check
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// Checks each argument of the SELECTED candidate and records the conversions the emitter reads.
    /// Reports the same refusals this seam's applicability answer gives, in the vocabulary that names
    /// the formal — plus Sharpy's own declared-nullability rule (SPY0229), which applicability
    /// deliberately does not decide.
    /// </summary>
    /// <param name="skipOrdinals">Argument positions the caller has already decided on its own terms
    /// — the CLR-<c>char</c> parameters (#1402), whose <c>str</c> argument is governed by the
    /// single-character-literal rule and would otherwise be reported here a second time.</param>
    private void CheckClrBindingArguments(
        ClrCallBinding binding, ClrCallArguments args, string memberDisplay,
        HashSet<int>? skipOrdinals = null)
    {
        foreach (var argument in binding.Arguments)
        {
            if (argument.Ordinal is { } ordinal && skipOrdinals?.Contains(ordinal) == true)
                continue;

            var formal = argument.Formal;

            // #1675: a `ref`/`out` CLR formal is unspellable to this seam (ClrFormalIsUndecidable,
            // ClrFormalVerdict treats it as always-accepted) — nothing below ever types it. An
            // inline `out x: auto` argument bound here takes the formal's underlying (by-ref-
            // stripped) type instead, bridged the same way every other formal is; a no-op for
            // every other argument shape.
            if (formal.ClrType.IsByRef && formal.ClrType.GetElementType() is { } byRefElement)
            {
                WriteBackAutoOutBindingType(
                    argument.Node, _bclGenericMethodBridge.MapClrParameterTypeToSemanticType(byRefElement));
            }

            // Sharpy's declared-nullability rule, decided on the winner (#1705). `Path.combine(None,
            // "b")` reaches here having SELECTED Combine(string, string) — the refusal is not hidden
            // by the params sibling that used to win the set by default.
            if (ClrFormalRefusesNone(formal, argument.Node))
            {
                AddError(
                    $"Cannot pass 'None' to parameter '{formal.Parameter!.Name}' of '{memberDisplay}' — "
                    + $"it is declared non-nullable ('{ClrFormalDisplay(formal)}')",
                    argument.Node, code: DiagnosticCodes.Semantic.NullabilityViolation);
                continue;
            }

            var verdict = ClrFormalVerdict(formal, argument.Type, argument.Node);
            var expected = MapClrFormal(formal);

            // Materialization is recorded before the acceptance question, in the same order the
            // argument-binding seam uses (ValidateCallArguments), so the checker and the emitter
            // agree about copies (#1251, #1260).
            if (expected != null)
                RecordSequenceMaterialization(argument.Node, argument.Type, expected);

            if (verdict.Accepted)
            {
                if (expected != null)
                {
                    ApplyArgumentConversion(
                        argument.Keyword != null ? StorePosition.ArgumentKeyword : StorePosition.ArgumentPositional,
                        argument.Node, argument.Type, expected);
                }
                continue;
            }

            var node = argument.Node;
            ReportValueTypeMismatch(
                $"{DescribeClrSlot(argument)} of '{memberDisplay}' expects '{verdict.ExpectedDisplay}' "
                + $"but got '{argument.Type.GetDisplayName()}'",
                // A CLR formal the bridge cannot spell as a Sharpy type has no target the steer can
                // measure against; SemanticType.Bool suppresses it exactly as a bool slot would.
                node, expected ?? SemanticType.Bool,
                node.LineStart, node.ColumnStart,
                code: DiagnosticCodes.Semantic.TypeMismatch,
                span: node.Span ?? args.Call.Span);
        }
    }

    /// <summary>
    /// The CLR seam's same-argument rule: the candidates that got furthest accepted equally many
    /// arguments, so they all refused the SAME one, and that argument's own type mismatch is the
    /// diagnostic, not "no matching overload" (#1775). Reaches further than the Sharpy-route helper it
    /// mirrors, because a CLR formal the bridge cannot spell still has a name —
    /// <c>IFormatProvider</c>, <c>Func</c> — and naming it is what turns
    /// <c>sb.append_line("ok", 42)</c> and <c>xs.first_or_default("a")</c> into diagnostics.
    /// </summary>
    private void ReportClrSameArgumentRefusal(
        ClrCallArguments args, ClrCallDecision decision, string memberDisplay)
    {
        var first = decision.Refusals[0].Argument;
        var node = first.Node;

        // Every formal spellable and all agreeing: the store seam's own refusal — code, message and
        // steer — so a bare None into `int` is SPY0229 and a bare value into `int?` is SPY0604 here as
        // everywhere else. Only a keyword comes this far with one spelling: TryReportSameArgumentRefusal
        // answers the positional case, but reads a keyword's type from the record, where `None()` has none.
        if (decision.Refusals[0].MappedExpected is { } expected
            && decision.Refusals.All(r => expected.Equals(r.MappedExpected)))
        {
            CheckStoreAt(StorePosition.ArgumentKeyword, node, first.Type, expected,
                node.LineStart, node.ColumnStart, node.Span ?? args.Call.Span, slotName: first.Keyword);
            return;
        }

        var expectedList = string.Join(" or ", decision.Refusals
            .Select(r => $"'{r.ExpectedDisplay}'")
            .Distinct(StringComparer.Ordinal));

        AddError(
            $"{DescribeClrSlot(first)} of '{memberDisplay}' expects {expectedList} but got "
            + $"'{first.Type.GetDisplayName()}'",
            node.LineStart, node.ColumnStart,
            code: DiagnosticCodes.Semantic.TypeMismatch,
            span: node.Span ?? args.Call.Span);
    }

    /// <summary>
    /// The SPY0601 steer: the first argument position at which the surviving candidates disagree, and
    /// the spellings of each candidate's formal there — the types the user can cast the argument to.
    /// </summary>
    private string DescribeClrDisambiguatingCast(IReadOnlyList<ClrCallBinding> pool)
    {
        for (int i = 0; i < pool[0].Arguments.Count; i++)
        {
            var spellings = new List<string>();
            foreach (var binding in pool)
            {
                var formal = binding.Arguments[i].Formal;

                // The cast TARGET is the formal's underlying type: a `string?` parameter is
                // disambiguated by casting to `str` (`str?` would read as Optional) (#1705).
                var spelling = MapClrFormal(formal) is { } mapped
                    ? (mapped is NullableType nullable ? nullable.UnderlyingType : mapped).GetDisplayName()
                    : Shared.ClrNameHelper.StripArity(formal.ClrType.Name);
                if (!spellings.Contains(spelling, StringComparer.Ordinal))
                    spellings.Add(spelling);
            }

            if (spellings.Count > 1)
            {
                var position = pool[0].Arguments[i].Keyword is { } keyword ? $"'{keyword}'" : $"{i + 1}";
                return $"Disambiguate by casting argument {position} to one of: {string.Join(", ", spellings)}";
            }
        }

        return "Disambiguate by casting the argument to the intended type";
    }

    /// <summary>The name a refusal gives the call's slot.</summary>
    private static string DescribeClrSlot(ClrBoundArgument argument)
        => argument.Keyword != null ? $"Argument '{argument.Keyword}'" : $"Argument {(argument.Ordinal ?? 0) + 1}";

    /// <summary>The candidate list an ambiguity or a no-match names.</summary>
    private static string DescribeClrCandidates(IReadOnlyList<ClrCallBinding> pool)
        => string.Join(", ", pool.Select(b => b.Candidate.Describe()));

    // ---------------------------------------------------------------------------------------
    // The routes' shared entry point
    // ---------------------------------------------------------------------------------------

    /// <summary>The written arguments of <paramref name="call"/>, positional and keyword alike.</summary>
    private ClrCallArguments ClrCallArgumentsOf(
        FunctionCall call, List<SemanticType> argTypes, Dictionary<string, SemanticType> kwargTypes)
    {
        var keywords = new List<(string, SemanticType, Expression)>();
        foreach (var kwarg in call.KeywordArguments)
            keywords.Add((kwarg.Name, kwargTypes[kwarg.Name], kwarg.Value));

        return new ClrCallArguments(call, argTypes, keywords);
    }

    /// <summary>
    /// Reports <paramref name="decision"/> and, when a candidate won, checks its arguments — the ONE
    /// reporting path every CLR route shares, so an arity, a no-match, an ambiguity and an argument
    /// mismatch read the same however the call was spelled. Returns the selected binding, or null.
    /// </summary>
    /// <param name="arityMessage">The route's own arity wording ("'X' expects 1 to 2 arguments but got
    /// 3"), which differs for a constructor.</param>
    /// <param name="reportAmbiguity">False for the constructor route on an open generic type, whose
    /// reflected parameters still name type parameters, so "several survive" is not a fact.</param>
    private ClrCallBinding? ReportClrCallDecision(
        ClrCallDecision decision, ClrCallArguments args, string memberDisplay,
        string arityMessage, bool reportAmbiguity = true,
        string arityCode = DiagnosticCodes.Semantic.WrongArgumentCount)
    {
        var call = args.Call;

        switch (decision.Outcome)
        {
            case ClrCallOutcome.Selected:
                // The char row first: it owns its formal's acceptance AND its refusal wording, and the
                // positions it answered are excluded from the general check below, which would
                // otherwise report the same str/char mismatch a second time in its own words. Every
                // route reaches it here — it used to be a static-route special case (#1402).
                CheckClrBindingArguments(
                    decision.Selected!, args, memberDisplay,
                    skipOrdinals: RecordClrCharArguments(decision.Selected!, memberDisplay));
                return decision.Selected;

            case ClrCallOutcome.Arity:
                AddError(arityMessage, call, code: arityCode);
                return null;

            case ClrCallOutcome.UnknownKeyword:
                ReportUnknownClrKeyword(call, decision.FailureName!, decision.Pool);
                return null;

            case ClrCallOutcome.NoMatch:
                // An argument still being inferred carries no fact to adjudicate on, and Roslyn has
                // delegate information this seam lacks (#1569).
                if (ClrCallCannotAdjudicate(args))
                    return null;

                // A SINGLE furthest candidate is the call the user wrote, so every one of its arguments is
                // as diagnosable as a selected candidate's — `Vector2(x="a", y="b")` is two mismatches,
                // not one. The same-argument rule below is for a SET that agrees.
                if (decision.Refusals.Count == 1)
                {
                    CheckClrBindingArguments(decision.Refusals[0].Binding, args, memberDisplay);
                }
                else if (!TryReportSameArgumentRefusal(
                             call, args.Positional, decision.Refusals.Count,
                             decision.Refusals.Select(ToOverloadCandidateFailure).ToList()))
                {
                    ReportClrSameArgumentRefusal(args, decision, memberDisplay);
                }
                return null;

            default:
                if (!reportAmbiguity || ClrCallCannotAdjudicate(args))
                    return null;
                AddError(
                    $"Call to '{memberDisplay}' is ambiguous between {decision.Pool.Count} overloads: "
                    + $"{DescribeClrCandidates(decision.Pool)}. "
                    + DescribeClrDisambiguatingCast(decision.Pool),
                    call, code: DiagnosticCodes.SemanticOverflow.AmbiguousClrOverload);
                return null;
        }
    }

    /// <summary>
    /// The Sharpy-route same-argument record built from a CLR refusal, so the ONE helper every route
    /// reports through (<see cref="TryReportSameArgumentRefusal"/>) answers the CLR routes too.
    /// </summary>
    private static OverloadCandidateFailure ToOverloadCandidateFailure(ClrArgumentRefusal refusal)
        => new(new ArgumentRef(refusal.Argument.Ordinal, refusal.Argument.Keyword),
            refusal.MappedExpected ?? SemanticType.Unknown,
            OverloadFailureKind.Type);

    /// <summary>
    /// SPY0234 for a keyword no candidate binds, with the did-you-mean over the Python spellings of
    /// the candidates' parameter names.
    /// </summary>
    private void ReportUnknownClrKeyword(
        FunctionCall call, string keyword, IReadOnlyList<ClrCallBinding> pool)
    {
        var kwarg = call.KeywordArguments.FirstOrDefault(k => k.Name == keyword);
        if (kwarg == null)
            return;

        var names = pool
            .SelectMany(b => b.Candidate.Parameters)
            .Select(p => p.Name)
            .OfType<string>()
            .Select(CanonicalClrParameterSpelling)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        ReportUnknownKeywordArgument(kwarg, names);
    }

    // ---------------------------------------------------------------------------------------
    // The explicit-type-argument route
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// <c>recv.method[T](args)</c> on a CLR receiver: chooses among EVERY generic overload of the name
    /// that takes this many type arguments (#3014). The reference <c>recv.method[T]</c> is bound before
    /// the arguments are known and names the first declared one, so without this whether a call
    /// compiled depended on the order of the declarations in the library.
    ///
    /// <para>The type arguments close the candidates, which then are ordinary CLR methods. One that has
    /// no CLR type of its own — a class of this program — leaves them open; the formals that name it are
    /// then read in Sharpy vocabulary (<see cref="OpenClrFormal"/>).</para>
    ///
    /// <para>Where this seam cannot tell two candidates apart but C# may — by a lambda's body, an open
    /// formal — the first declared one is taken if it is among them: its formals typed the arguments
    /// (<see cref="WithoutGuessedClrOverload"/>).</para>
    /// </summary>
    /// <returns>The call's type, or null when there is nothing to choose — another kind of callee, or
    /// only one overload — and when the call holds a spread, which this seam cannot bind.</returns>
    private SemanticType? CheckClrGenericOverloadCall(
        FunctionCall call, Expression callee,
        List<SemanticType> argTypes, Dictionary<string, SemanticType> kwargTypes)
    {
        if (OverloadedClrGenericCallee(callee) is not var (reference, memberName, reflectionType, overloads)
            || call.Arguments.Length != argTypes.Count
            || call.Arguments.Any(argument => argument is SpreadElement))
        {
            return null;
        }

        var closed = CloseClrGenericMethods(overloads, reference.TypeArgs);
        var candidates = closed ?? overloads;

        if (ReportNonPythonicClrKeywordSpellings(call, candidates.SelectMany(c => c.GetParameters())))
            return SemanticType.Unknown;

        var args = ClrCallArgumentsOf(call, argTypes, kwargTypes);
        var memberDisplay = $"{Shared.ClrNameHelper.StripArity(reflectionType.Name)}.{memberName}";
        var decision = DecideClrGenericCall(candidates, reference.TypeArgs, args);
        var binding = ReportClrCallDecision(
            decision, args, memberDisplay,
            $"'{memberDisplay}' expects {DescribeClrArities(candidates)} but got {args.Count}",
            arityCode: DiagnosticCodes.Semantic.NoMatchingOverload);

        if (binding?.Candidate.Method is not MethodInfo winner)
        {
            // Refused, or left to C#. The call still has a type when every candidate gives the same one.
            var pool = decision.Pool.Count > 0
                ? decision.Pool.Select(b => (MethodInfo)b.Candidate.Method!)
                : candidates;
            var returnTypes = pool
                .Select(m => ReturnTypeOf(BuildBclGenericMethodSymbol(DefinitionOf(m), memberName)))
                .Distinct()
                .ToList();
            return returnTypes.Count == 1 ? returnTypes[0] : SemanticType.Unknown;
        }

        var symbol = BuildBclGenericMethodSymbol(DefinitionOf(winner), memberName);
        CheckArgumentsTheSeamLeavesOpen(binding, symbol, reference.TypeArgs, args);
        _semanticInfo.SetGenericReference(callee, reference with { TargetSymbol = symbol, SelectedOverload = symbol });
        RecordResolvedCallTarget(call, symbol);
        return ReturnTypeOf(symbol);

        SemanticType ReturnTypeOf(FunctionSymbol method)
            => SubstituteTypeParameters(method.ReturnType, method.TypeParameters, reference.TypeArgs);
    }

    /// <summary>
    /// The generic overloads <c>recv.method[T]</c> could mean on a CLR receiver — all of the name that
    /// take this many type arguments — or null when <paramref name="callee"/> is something else or has
    /// only one.
    /// </summary>
    private (GenericReference Reference, string MemberName, Type ReceiverClrType,
        List<MethodInfo> Overloads)? OverloadedClrGenericCallee(Expression callee)
    {
        if (callee is not IndexAccess { Object: MemberAccess memberAccess }
            || _semanticInfo.GetGenericReference(callee) is not
            {
                Kind: GenericReferenceKind.BclInstanceMethod,
                SelectedOverload.ClrMethod: { } firstDeclared,
                ReceiverType: { } receiverType
            } reference)
        {
            return null;
        }

        var reflectionType = TryGetClrType(receiverType) ?? firstDeclared.ReflectedType!;
        var overloads = Discovery.ClrTypeHelper.ResolveGenericInstanceMethods(reflectionType, memberAccess.Member)
            .Where(m => m.GetGenericArguments().Length == reference.TypeArgs.Count)
            .ToList();
        return overloads.Count > 1 ? (reference, memberAccess.Member, reflectionType, overloads) : null;
    }

    /// <summary>
    /// The callee whose formals the arguments of <paramref name="call"/> are typed against: of several CLR
    /// overloads the first declared one the call FITS — by the number and names of its arguments, the
    /// number of parameters of a lambda, a collection literal where a collection can stand (#3014).
    /// <see cref="CheckClrGenericOverloadCall"/> then chooses by type.
    ///
    /// <para>A lambda must get SOME formal: without one its parameters have no type, and
    /// <c>(x.num + 1) / 2</c> in its body is C#'s integer division instead of Python's.</para>
    /// </summary>
    private SemanticType WithoutGuessedClrOverload(FunctionCall call, Expression callee, SemanticType calleeType)
    {
        if (calleeType is not GenericFunctionType generic
            || OverloadedClrGenericCallee(callee) is not var (_, memberName, _, overloads))
        {
            return calleeType;
        }

        var fitting = overloads.Where(m => ClrMethodFitsCallShape(m, call)).ToList();
        if (fitting.Count == 0)
            return SemanticType.Unknown;

        var symbol = BuildBclGenericMethodSymbol(fitting[0], memberName);
        var formals = symbol.Parameters.ToList();

        // A `params` tail in expanded form: each written argument faces the element.
        var reflected = fitting[0].GetParameters();
        if (reflected.Length > 0 && IsClrParamsArray(reflected[^1])
            && !(call.Arguments.Length == reflected.Length && TakesCollectionFormal(call.Arguments[^1])))
        {
            var element = formals[^1].Type is GenericType { TypeArguments: [var argument] } ? argument : SemanticType.Unknown;
            formals.RemoveAt(formals.Count - 1);
            while (formals.Count < call.Arguments.Length)
                formals.Add(symbol.Parameters[^1] with { Type = element });
        }

        // Overloads that differ only in what a lambda returns (`Func<T, int>`, `Func<T, string>`): its body
        // has a type of its own, and that type chooses.
        for (int i = 0; i < Math.Min(call.Arguments.Length, formals.Count); i++)
        {
            if (UnwrapParenthesized(call.Arguments[i]) is LambdaExpression { Body: FunctionCall or MemberAccess or BinaryOp }
                && formals[i].Type is FunctionType formal
                && fitting.Skip(1).Any(m => i < m.GetParameters().Length
                    && LambdaFormalsOf(m, i) is { } others && others.SequenceEqual(LambdaFormalsOf(fitting[0], i)!)))
            {
                formals[i] = formals[i] with { Type = formal with { ReturnType = SemanticType.Unknown } };
            }
        }

        return generic with { FunctionSymbol = symbol with { Parameters = formals } };

        // The parameter types of the delegate at position i, a method's own type parameters by position.
        static List<string>? LambdaFormalsOf(MethodInfo method, int i)
            => DelegateParametersOf(method.GetParameters()[i].ParameterType)?
                .Select(p => p.ParameterType.IsGenericMethodParameter
                    ? $"!!{p.ParameterType.GenericParameterPosition}"
                    : p.ParameterType.ToString())
                .ToList();
    }

    private static MethodInfo DefinitionOf(MethodInfo method)
        => method.IsGenericMethodDefinition ? method : method.GetGenericMethodDefinition();

    /// <summary>The type of one parameter of <paramref name="method"/>, its type parameters filled in.</summary>
    private static SemanticType ClosedFormalOf(FunctionSymbol method, int index, IReadOnlyList<SemanticType> typeArgs)
        => SubstituteTypeParameters(method.Parameters[index].Type, method.TypeParameters, typeArgs);

    /// <summary>The parameters a value of <paramref name="type"/> is called with, or null when it is no delegate.</summary>
    private static ParameterInfo[]? DelegateParametersOf(Type type)
        => typeof(Delegate).IsAssignableFrom(type) ? type.GetMethod("Invoke")?.GetParameters() : null;

    private static bool TakesCollectionFormal(Expression argument)
        => UnwrapParenthesized(argument) is ListLiteral or SetLiteral or DictLiteral or ListComprehension
            or SetComprehension or DictComprehension or DictSpreadComprehension or GeneratorExpression;

    /// <summary>Whether <paramref name="method"/> can take the call before any argument has a type.</summary>
    private static bool ClrMethodFitsCallShape(MethodInfo method, FunctionCall call)
    {
        var parameters = method.GetParameters();
        var unbounded = parameters.Length > 0 && IsClrParamsArray(parameters[^1]);
        var count = call.Arguments.Length + call.KeywordArguments.Length;
        if (count < parameters.Count(p => !p.IsOptional && !IsClrParamsArray(p))
            || (count > parameters.Length && !unbounded))
        {
            return false;
        }

        for (int i = 0; i < call.Arguments.Length; i++)
        {
            var expanded = unbounded && i >= parameters.Length - 1;
            var formal = parameters[Math.Min(i, parameters.Length - 1)].ParameterType;
            if (!Fits(formal, call.Arguments[i]) && !(expanded && Fits(formal.GetElementType()!, call.Arguments[i])))
                return false;
        }

        return call.KeywordArguments.All(k =>
            FindClrParameterIndex(parameters, k.Name) is >= 0 and var index
            && Fits(parameters[index].ParameterType, k.Value));

        static bool Fits(Type formal, Expression argument)
        {
            if (UnwrapParenthesized(argument) is LambdaExpression lambda)
            {
                return formal.IsGenericParameter || !formal.IsSubclassOf(typeof(Delegate))
                    ? formal.IsGenericParameter || formal == typeof(Delegate) || formal == typeof(MulticastDelegate)
                    : DelegateParametersOf(formal)?.Length == lambda.Parameters.Length;
            }

            return !TakesCollectionFormal(argument)
                || !(formal == typeof(string) || formal.IsPrimitive || formal.IsEnum
                     || typeof(Delegate).IsAssignableFrom(formal));
        }
    }

    /// <summary>
    /// <see cref="DecideClrCall"/> with what only matters between generic overloads here: a function is
    /// applicable to a delegate by its parameters and result, a method of a derived class comes before its
    /// base's, as in C# (§12.8.10.2), and what C# may still tell apart goes to the first declared.
    /// </summary>
    private ClrCallDecision DecideClrGenericCall(
        IReadOnlyList<MethodInfo> methods, IReadOnlyList<SemanticType> typeArgs, ClrCallArguments args)
    {
        var withoutClrType = Enumerable.Range(0, typeArgs.Count).Where(i => TryGetClrType(typeArgs[i]) is null).ToHashSet();
        var candidates = methods
            .Select(method => ClrCallCandidate.Of(method) with { Open = OpenFormalsOf(method) })
            .ToList();
        candidates = NarrowedTo(candidates, c => ClrMethodFitsCallShape((MethodInfo)c.Method!, args.Call));
        candidates = NarrowedTo(candidates, c => BindClrCall(c, args) is var binding
            && binding.Bound && binding.Arguments.All(a => FunctionFits(binding.Candidate, a)));

        var applicable = candidates.Where(c => DecideClrCall(new[] { c }, args) is
        { Outcome: ClrCallOutcome.Selected, Selected: { } selected } && !selected.Arguments.Any(LeftToCSharp)).ToList();
        candidates = NarrowedTo(candidates, c => !applicable.Any(other =>
            FirstDeclarerOf(other).IsSubclassOf(FirstDeclarerOf(c))));

        var decision = DecideClrCall(candidates, args);
        if (decision.Outcome == ClrCallOutcome.Ambiguous
            && decision.Pool.Any(b => b.Arguments.Any(LeftToCSharp))
            && decision.Pool.FirstOrDefault(b => ReferenceEquals(b.Candidate.Method, methods[0])) is { } firstDeclared)
        {
            return decision with { Outcome = ClrCallOutcome.Selected, Selected = firstDeclared };
        }

        return decision;

        static List<ClrCallCandidate> NarrowedTo(List<ClrCallCandidate> all, Func<ClrCallCandidate, bool> keep)
            => all.Where(keep).ToList() is { Count: > 0 } kept ? kept : all;

        // An override belongs to the class that first declared the method.
        static Type FirstDeclarerOf(ClrCallCandidate candidate)
            => ((MethodInfo)candidate.Method!).GetBaseDefinition().DeclaringType!;

        bool FunctionFits(ClrCallCandidate candidate, ClrBoundArgument argument)
        {
            if (argument.Type is not FunctionType function || argument.Formal.IsParamsElement)
                return true;

            var declared = BuildBclGenericMethodSymbol(DefinitionOf((MethodInfo)candidate.Method!), candidate.Name);
            return ClosedFormalOf(declared, argument.ParameterIndex, typeArgs) is not FunctionType formal
                || (function.ParameterTypes.Count == formal.ParameterTypes.Count
                    && IsArgumentAssignable(function, formal, argument.Node, allowConstantConversion: true));
        }

        // What the written type arguments say about the formals of a method they could not close.
        IReadOnlyList<OpenClrFormal?>? OpenFormalsOf(MethodInfo method)
        {
            if (!method.IsGenericMethodDefinition)
                return null;

            var symbol = BuildBclGenericMethodSymbol(method, method.Name);
            return method.GetParameters()
                .Select((p, i) => NamesAny(p.ParameterType)
                    ? new OpenClrFormal(ClosedFormalOf(symbol, i, typeArgs), withoutClrType)
                    : null)
                .ToList();
        }

        bool NamesAny(Type type)
            => type.IsGenericMethodParameter ? withoutClrType.Contains(type.GenericParameterPosition)
                : type.HasElementType ? NamesAny(type.GetElementType()!)
                : type.IsGenericType && type.GetGenericArguments().Any(NamesAny);

        bool LeftToCSharp(ClrBoundArgument argument)
            => argument.Formal is not ({ Open: not null, ClrType.IsGenericMethodParameter: true })
               && argument.Formal.ClrType != typeof(object)
               && ClrFormalIsUndecidable(argument.Formal, argument.Type, TryGetClrType(argument.Type));
    }

    /// <summary>
    /// <paramref name="methods"/> with <paramref name="typeArgs"/> filled in, or null when one of the
    /// type arguments has no CLR type that says the same — a class of this program, an enum the bridge
    /// spells <c>int</c>. A method whose constraints refuse the type arguments is no candidate, as in
    /// C#; when they refuse all of them the methods stay open, and C# names the constraint.
    /// </summary>
    private List<MethodInfo>? CloseClrGenericMethods(
        IReadOnlyList<MethodInfo> methods, IReadOnlyList<SemanticType> typeArgs)
    {
        var clrTypeArgs = new Type[typeArgs.Count];
        for (int i = 0; i < typeArgs.Count; i++)
        {
            if (TryGetClrType(typeArgs[i]) is not { } clrTypeArg
                || !_bclGenericMethodBridge.MapClrTypeToSemanticType(clrTypeArg).Equals(typeArgs[i]))
            {
                return null;
            }

            clrTypeArgs[i] = clrTypeArg;
        }

        var closed = new List<MethodInfo>();
        foreach (var method in methods)
        {
            try
            {
                closed.Add(method.MakeGenericMethod(clrTypeArgs));
            }
            catch (ArgumentException)
            {
                // The type arguments violate this method's constraints.
            }
        }

        return closed.Count > 0 ? closed : null;
    }

    /// <summary>
    /// The two formals of the chosen overload the seam's own answer is too wide for, although the written
    /// type arguments say what they take: one DECLARED as a type parameter (<c>T value</c> — with
    /// <c>[str]</c> it takes no None, which reflection does not know), and a delegate given a function
    /// (<c>Action&lt;T&gt;</c> and a lambda with two parameters).
    /// </summary>
    private void CheckArgumentsTheSeamLeavesOpen(
        ClrCallBinding binding, FunctionSymbol chosen, IReadOnlyList<SemanticType> typeArgs, ClrCallArguments args)
    {
        foreach (var argument in binding.Arguments)
        {
            if (argument.Formal.IsParamsElement)
                continue;

            var expected = ClosedFormalOf(chosen, argument.ParameterIndex, typeArgs);
            if ((!chosen.ClrMethod!.GetParameters()[argument.ParameterIndex].ParameterType.IsGenericMethodParameter
                    || ClrFormalRefusesNone(argument.Formal, argument.Node))
                && !(expected is FunctionType && argument.Type is FunctionType))
            {
                continue;
            }

            CheckStoreAt(
                argument.Keyword != null ? StorePosition.ArgumentKeyword : StorePosition.ArgumentPositional,
                argument.Node, argument.Type, expected,
                argument.Node.LineStart, argument.Node.ColumnStart, argument.Node.Span ?? args.Call.Span,
                slotName: argument.Keyword);
        }
    }

    // ---------------------------------------------------------------------------------------
    // The extension route
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// Whether reflection sees any PUBLIC INSTANCE method on <paramref name="receiverClrType"/> that
    /// answers to <paramref name="memberName"/> — the same name test the instance candidate surface
    /// uses, asked WITHOUT that surface's property-suppression and without a resolver's
    /// one-name-only requirement. The question is "could an instance member take this call", which is
    /// what C#'s extension precedence turns on; which overload it would pick is not asked here.
    /// </summary>
    private static bool ClrInstanceMethodNameExists(Type receiverClrType, string memberName)
    {
        try
        {
            return receiverClrType
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Any(method => !method.IsGenericMethodDefinition
                               && !method.IsSpecialName
                               && ClrMethodAnswersToName(method, memberName));
        }
        catch (Exception ex) when (ex is System.Reflection.ReflectionTypeLoadException or TypeLoadException
                                       or System.IO.FileNotFoundException or NotSupportedException)
        {
            // Reflection could not answer, so nothing is proven — and nothing is refused.
            return true;
        }
    }

    /// <summary>
    /// The extension-method route, asked through THE seam. C#'s precedence governs: extensions are
    /// consulted only when no instance member is applicable, which is exactly where the instance route
    /// calls this. Before it existed the route decided BY NAME — the mere reachability of an extension
    /// spelling suppressed every instance refusal, and an extension's own argument mistype
    /// (<c>xs.first_or_default("a")</c>) reached Roslyn as CS1503 behind SPY0908.
    /// </summary>
    /// <returns>False when nothing by that name binds this receiver with these argument shapes, so
    /// the instance decision stands. True when the extension surface answered: a method takes the
    /// call, its refusal was reported, or the shape is one this seam cannot decide and the call
    /// stays as permissive as it was.</returns>
    private bool ProbeClrExtensionCall(
        FunctionCall call, string memberName, SemanticType receiverType, Type receiverClrType,
        ClrCallArguments args, string memberDisplay)
    {
        // A keyword argument has no positional correspondence to the shape list the resolver pairs
        // formals by (#1591).
        if (args.Keywords.Count > 0)
            return true;

        // `object` is where the bridge GAVE UP, so the emitted expression may well be a sequence the
        // checker cannot see, and refusing on a non-fact is how a permissive channel becomes a false
        // error (#1206 D2).
        if (IsObjectType(receiverType))
            return true;

        // C# gives an applicable INSTANCE member priority over every extension method, so the extension
        // surface is not this seam's to refuse whenever reflection can see an instance method of this
        // name on the receiver — however the instance surface came to be empty. An empty surface is
        // not a proof of absence: it is also what a Sharpy-verb mapping produces (`xs.index(20)` binds
        // `List<int>.IndexOf`, #1571), and what the member seam's own conservatism produces when a
        // PROPERTY shares the name (`Sharpy.List<T>` has both `Count(T)` and a `Count` property, so
        // the surface is suppressed in case the call is invoking a delegate stored there).
        //
        // Asking whether ANY instance method answers to the name is the general question; asking a
        // name RESOLVER is not, because a resolver has to pick one CLR name and declines when two
        // map to the same Sharpy spelling — `Count` and `get_Count` both reverse-mangle to `count`,
        // so `List[int].count(0)` fell through to `Enumerable.Count(source, Func<T, bool>)` and was
        // refused as "expects '(int32) -> bool'". The call binds; the seam had no business refusing it.
        if (ClrInstanceMethodNameExists(receiverClrType, memberName)
            || Discovery.ClrTypeHelper.ResolveClrMethodName(receiverClrType, memberName) != null
            || (Shared.NameMangler.GetClrCollectionVerbMapping(memberName) is { } mappedVerb
                && ClrInstanceMethodNameExists(receiverClrType, mappedVerb)))
        {
            return true;
        }

        var shapes = new Discovery.ClrExtensionMethodResolver.ExtensionArgumentShape[call.Arguments.Length];
        for (int i = 0; i < call.Arguments.Length; i++)
        {
            shapes[i] = UnwrapParenthesized(call.Arguments[i]) is LambdaExpression lambda
                ? Discovery.ClrExtensionMethodResolver.ExtensionArgumentShape.Lambda(lambda.Parameters.Length)
                : Discovery.ClrExtensionMethodResolver.ExtensionArgumentShape.Value;
        }

        var resolved = Discovery.ClrExtensionMethodResolver.TryResolveAllFromReceiver(
            receiverClrType, Shared.NameMangler.ToPascalCase(memberName), shapes);
        if (resolved.Count == 0)
        {
            resolved = Discovery.ClrExtensionMethodResolver.TryResolveAllFromReceiver(
                receiverClrType, memberName, shapes);
        }
        if (resolved.Count == 0)
        {
            // Nothing of that name bound these shapes. When the name DOES have an overload this
            // receiver satisfies, the reason is the COUNT — the resolver pairs formals with shapes by
            // position and requires them to match exactly — so the arity is refused by name rather
            // than left to CS1501 behind SPY0908. A lambda argument is excluded: its own arity is one
            // of the things the resolver matched on, and a mismatch there is not the call's count.
            var arities = Discovery.ClrExtensionMethodResolver.CandidateArities(
                Shared.NameMangler.ToPascalCase(memberName));
            if (arities.Count > 0
                && !arities.Contains(call.Arguments.Length)
                && !call.Arguments.Any(a => UnwrapParenthesized(a) is LambdaExpression)
                && Discovery.ClrExtensionMethodResolver.AnyOverloadAcceptsReceiver(
                    receiverClrType, Shared.NameMangler.ToPascalCase(memberName)))
            {
                var expected = arities.Count == 1
                    ? $"{arities[0]} argument{(arities[0] == 1 ? "" : "s")}"
                    : $"{arities.Min()} to {arities.Max()} arguments";
                AddError(
                    $"'{memberDisplay}' expects {expected} but got {call.Arguments.Length}",
                    call, code: DiagnosticCodes.Semantic.WrongArgumentCount);
                return true;
            }

            return false;
        }

        var candidates = resolved
            .Select(partial => new ClrCallCandidate(
                partial.ClrMethodName,
                partial.OpenMethod.GetParameters().Skip(1).ToList(),
                partial.ParameterTypes,
                partial))
            .Where(candidate => candidate.Parameters.Count == candidate.ClrTypes.Count)
            .ToList();
        if (candidates.Count == 0)
            return false;

        var decision = DecideClrCall(candidates, args);

        // The resolver closes type parameters from the RECEIVER only, so an argument-determined one is
        // still open here and an "ambiguity" between two such candidates is not a fact about the call —
        // inference has yet to run. When every surviving candidate is CLOSED, the ambiguity IS the
        // fact, and Roslyn will reach the same one: `xs.first_or_default(None)` is CS0121 between
        // FirstOrDefault(source, TSource) and FirstOrDefault(source, Func<TSource, bool>).
        var openAmbiguity = decision.Outcome == ClrCallOutcome.Ambiguous
            && decision.Pool.Any(binding =>
                binding.Candidate.Origin is not Discovery.ClrExtensionMethodResolver.PartialResolution
                {
                    OpenTypeParameterNames.Count: 0
                });
        if (openAmbiguity || decision.Outcome is ClrCallOutcome.Selected or ClrCallOutcome.Arity
            || ClrCallCannotAdjudicate(args))
        {
            return true;
        }

        // A same-named PROPERTY is why the instance surface was suppressed ("the call may be invoking
        // a delegate stored there"), and when no extension overload accepts the arguments either, that
        // is the whole explanation the user needs: the name is not callable the way they called it.
        //
        // The property does NOT block extension binding — C# resolves `xs.count(lambda)` to
        // `Enumerable.Count` precisely because the property is not invocable — so this is asked only
        // AFTER applicability has failed, never before. Declining here instead was a regression in
        // kind (contract §3): nothing bound the call, it fell through to CodeGen, and an explanatory
        // SPY0220 became the CS1929 ICE the base compiler gave.
        if (decision.Outcome == ClrCallOutcome.NoMatch
            && Discovery.ClrTypeHelper.ResolveClrPropertyName(receiverClrType, memberName) != null)
        {
            var overloads = string.Join(", ", decision.Pool.Select(binding =>
                $"{binding.Candidate.Name}({string.Join(", ", binding.Arguments
                    .OrderBy(a => a.ParameterIndex)
                    .Select(a => ClrFormalDisplay(a.Formal)))})"));
            AddError(
                $"'{memberName}' on '{receiverType.GetDisplayName()}' is a property, not a method; "
                + $"the callable overloads of that name are {overloads}, and the arguments do not "
                + "match any of them",
                call, code: DiagnosticCodes.Semantic.TypeMismatch);
            return true;
        }

        // An arity outcome has returned above, so its message is never read.
        ReportClrCallDecision(decision, args, memberDisplay, arityMessage: string.Empty);
        return true;
    }

    // ---------------------------------------------------------------------------------------
    // The indexer route
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// Whether the CLR indexers of <paramref name="closedClrType"/> accept this key, reporting the
    /// mismatch by name when none does — the fifth CLR call route, and the one that used to ask
    /// nothing at all: <c>d["wrong"]</c> on a <c>Dictionary[int, str]</c> reached Roslyn as CS1503
    /// behind SPY0908, and the element type it inferred came from an indexer the key cannot reach.
    /// The acceptance question is the seam's (<see cref="ClrFormalVerdict"/>), so a key decides here
    /// exactly as an argument decides at every other route.
    /// </summary>
    /// <param name="forStore">A store validates against the SETTER's index parameter, a read against
    /// the getter's — the same positional rule the user-protocol arm applies (#1620).</param>
    private bool ClrIndexerAcceptsKey(
        IndexAccess indexAccess, Type closedClrType, SemanticType indexType, bool forStore)
    {
        // A key with no settled type carries no fact to adjudicate on.
        if (indexType is UnknownType or TypeParameterType)
            return true;

        // A TUPLE key is a MULTI-INDEX subscript (`a[0, 1]`), which this seam does not model: which
        // indexer it means, and how the elements distribute over the index parameters, is a question
        // the subscript lowering owns.
        if (indexType is TupleType)
            return true;

        var indexers = closedClrType.GetProperties()
            .Where(p => forStore ? p.GetSetMethod() != null : p.GetGetMethod() != null)
            .Where(p => p.GetIndexParameters().Length > 0)
            .ToList();

        // Nothing to decide against, or a shape this seam does not model: a multi-key indexer
        // (`this[int, int]`), or a `params` index parameter (`NdArray`'s `this[params int[]]`), whose
        // key may be one element, several, or the array itself. Deciding the single-key case and
        // staying out of the rest is the difference between a diagnostic and a false refusal on every
        // numpy subscript.
        if (indexers.Count == 0
            || indexers.Any(p => p.GetIndexParameters() is not { Length: 1 } single
                                 || IsClrParamsArray(single[0])))
        {
            return true;
        }

        var refused = new List<string>();
        var noneRefusals = new List<(string Parameter, string Display)>();
        foreach (var indexer in indexers)
        {
            var formal = ClrFormal.Of(indexer.GetIndexParameters()[0]);

            // Sharpy's declared-nullability rule reaches the subscript too: `d[None]` on a
            // Dictionary[str, int] is SPY0229, not a null key at runtime.
            if (ClrFormalRefusesNone(formal, indexAccess.Index))
            {
                noneRefusals.Add((formal.Parameter!.Name ?? "key", ClrFormalDisplay(formal)));
                continue;
            }

            var verdict = ClrFormalVerdict(formal, indexType, indexAccess.Index);
            if (verdict.Accepted)
                return true;
            if (!refused.Contains(verdict.ExpectedDisplay, StringComparer.Ordinal))
                refused.Add(verdict.ExpectedDisplay);
        }

        if (noneRefusals.Count > 0 && refused.Count == 0)
        {
            AddError(
                $"Cannot pass 'None' to parameter '{noneRefusals[0].Parameter}' of "
                + $"'{Shared.ClrNameHelper.StripArity(closedClrType.Name)}' indexer — it is declared "
                + $"non-nullable ('{noneRefusals[0].Display}')",
                indexAccess.Index, code: DiagnosticCodes.Semantic.NullabilityViolation);
            return false;
        }

        // Each verdict either returned true from the loop or added a display, so an empty refused list
        // is unreachable here (#1843).

        var expected = string.Join(" or ", refused.Select(r => $"'{r}'"));
        AddError(
            $"Cannot index '{Shared.ClrNameHelper.StripArity(closedClrType.Name)}' with a key of type "
            + $"'{indexType.GetDisplayName()}' — its indexer takes {expected}",
            indexAccess.Index, code: DiagnosticCodes.Semantic.TypeMismatch);
        return false;
    }
}
