using System.Collections.Immutable;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Text;
using Sharpy.Compiler.Utilities;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// Resolves type annotations to semantic types
/// </summary>
internal class TypeResolver
{
    private readonly SymbolTable _symbolTable;
    private readonly SemanticInfo _semanticInfo;
    private readonly ICompilerLogger _logger;
    private readonly DiagnosticBag _diagnostics = new();
    private readonly CancellationToken _cancellationToken;

    /// <summary>
    /// Suppresses the <see cref="SemanticInfo"/> annotation cache. Set while resolving a body whose
    /// annotation objects are SHARED across every use site and would therefore cache a result
    /// belonging to one instantiation — a generic type alias body (<c>T</c> in <c>tuple[T, T]</c>)
    /// and, since #1245, a type parameter's default (<c>K</c> in <c>class Dup[K, V = K]</c>).
    /// </summary>
    private bool _suppressAnnotationCache;

    /// <summary>
    /// Silences this resolver while a type-parameter default is resolved at a USE site. Whether a
    /// default is well-formed is a property of the declaration, and
    /// <c>TypeChecker.ValidateTypeParameterDefaultOrdering</c> resolves every default there and
    /// reports once (#1245). Without this the use site re-reported the same defect at every
    /// reference — and, for a default naming an enclosing declaration's parameter, stacked a
    /// misleading "Type 'T' not found" underneath the SPY0347 that names the actual rule.
    /// </summary>
    private bool _suppressDiagnostics;

    /// <summary>
    /// What the bare names of the spelling being resolved are (<see cref="NameUse"/>; lead ruling (i) on
    /// plan-777361 T5), stated to the one walk at each of this resolver's lookups. An annotation unless
    /// the spelling stands where python evaluates it, which <see cref="ResolveEvaluatedType"/> declares
    /// for one resolution; an alias's target is an annotation wherever the alias is used
    /// (<see cref="ResolveAliasTarget"/>).
    /// </summary>
    private NameUse _nameUse = NameUse.Annotation;

    private TypeSymbol? _currentTypeContext;
    private bool _isStaticContext;

    /// <summary>
    /// The aliases a declaration-site judgement (<see cref="JudgeTypeAliasTarget"/>) is expanding,
    /// the judged alias first; null outside a judgement. An alias met again while it is in the set
    /// reaches itself, directly or through a ring, and is not expanded a second time: its unused
    /// declaration still runs (#2769, unruled), and expanding it would never end.
    /// </summary>
    private HashSet<TypeAliasSymbol>? _aliasesUnderJudgement;

    public TypeResolver(SymbolTable symbolTable, SemanticInfo semanticInfo, ICompilerLogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        _symbolTable = symbolTable;
        _semanticInfo = semanticInfo;
        _logger = logger ?? NullLogger.Instance;
        _cancellationToken = cancellationToken;
        _logger.LogInfo("Type resolver initialized");
    }

    public DiagnosticBag Diagnostics => _diagnostics;

    /// <summary>
    /// The CLR bridge the ANNOTATION route resolves nested .NET types through
    /// (<see cref="LookupNestedType"/>). <c>TypeChecker</c> adopts this instance as its own
    /// <c>_bclGenericMethodBridge</c>, so the annotation and the VALUE route hand back the SAME
    /// <see cref="TypeSymbol"/> for a nested CLR type (<c>Environment.SpecialFolder</c>) — the
    /// bridge's <c>_interfaceSymbolCache</c> is an INSTANCE field, so a per-resolution
    /// <c>new ClrTypeBridge()</c> defeated it and minted a fresh symbol at every annotation (#1864).
    /// Reference-equality and symbol-keyed consumers then agreed only because
    /// <c>TypeHierarchyService.SameTypeSymbol</c> has a <c>ClrType</c> arm; sharing the instance
    /// makes the agreement structural. The bridge is <c>[ThreadSafe]</c> (concurrent caches), and
    /// both owners are per-file, so the sharing adds no cross-file state.
    /// </summary>
    internal Discovery.ClrTypeBridge ClrBridge { get; } = new();

    /// <summary>
    /// Sets the current class/struct/interface context for resolving Self types.
    /// </summary>
    public void SetCurrentTypeContext(TypeSymbol? type) => _currentTypeContext = type;

    /// <summary>
    /// Sets whether the current function context is static (no self parameter).
    /// When true, Self type usage will emit SPY0385.
    /// </summary>
    public void SetIsStaticContext(bool isStatic) => _isStaticContext = isStatic;

    /// <summary>The type context <see cref="SetCurrentTypeContext"/> last set, for a caller that restores it.</summary>
    internal TypeSymbol? CurrentTypeContext => _currentTypeContext;

    /// <summary>The static context <see cref="SetIsStaticContext"/> last set, for a caller that restores it.</summary>
    internal bool IsStaticContext => _isStaticContext;

    /// <summary>
    /// D10 (plan-777361): an alias names a type that exists. Resolves <paramref name="alias"/>'s target
    /// in the scope the caller has entered — the one the alias is declared in, with every type, import
    /// and sibling alias of it declared — so a target naming a missing type is SPY0202 at the alias
    /// whether or not anything names it. A use site resolves the same target again when it expands
    /// the alias; the bag collapses the identical diagnostic.
    ///
    /// <para>The annotation cache is off for the judgement: a use may already have cached the target
    /// as it resolved in the USE's scope (a class's type parameter <c>T</c> for a module-level
    /// <c>type K = T</c>), and the verdict is the declaration's. A generic alias's own parameters are
    /// in scope (<see cref="ResolveInTypeParameterScope"/>). An alias that reaches itself
    /// is not expanded again (<see cref="_aliasesUnderJudgement"/>).</para>
    /// </summary>
    internal void JudgeTypeAliasTarget(TypeAliasSymbol alias, TypeSymbol? typeContext, bool isStaticContext)
    {
        var previousContext = _currentTypeContext;
        var previousStatic = _isStaticContext;
        var previousJudgement = _aliasesUnderJudgement;
        _currentTypeContext = typeContext;
        _isStaticContext = isStaticContext;
        _aliasesUnderJudgement = new HashSet<TypeAliasSymbol>(ReferenceEqualityComparer.Instance) { alias };
        try
        {
            // The alias's own parameters in scope and the cache off (ResolveInTypeParameterScope);
            // nothing is bound, so nothing is substituted. The position is ExpandTypeAlias's: an
            // alias of `None` is legal as a return type, and refused at a value-slot use (#2004).
            ResolveInTypeParameterScope(
                alias.TypeParameters,
                count: alias.TypeParameters.Count,
                resolve: () => alias.TypeAnnotation != null
                    ? ResolveTypeAnnotation(alias.TypeAnnotation, AnnotationPosition.Return)
                    : alias.FunctionType != null ? ResolveFunctionType(alias.FunctionType) : SemanticType.Unknown,
                boundArguments: Array.Empty<SemanticType>());
        }
        finally
        {
            _aliasesUnderJudgement = previousJudgement;
            _isStaticContext = previousStatic;
            _currentTypeContext = previousContext;
        }
    }

    /// <summary>
    /// D10 (plan-777361): what <paramref name="alias"/>'s target means at a use — resolved in the scope
    /// the alias is declared in (<see cref="SymbolTable.DeclaringScopeOf"/>), as the declaration's
    /// judgement resolves it, never in the use's: a name the use's scope binds and the alias's does not
    /// (a function-local <c>type A = int</c> under a module <c>type K = A</c>, a class's type parameter
    /// under a module <c>type K = T</c>) is not what the alias names. The one route every alias
    /// expansion takes, in an annotation (<see cref="ResolveTypeAnnotation"/>'s alias arm) and in an
    /// expression (the checker's callee, constructor-reference, receiver and export reads).
    /// </summary>
    internal SemanticType ResolveAliasTarget(TypeAliasSymbol alias, AnnotationPosition position)
    {
        if (alias.TypeAnnotation == null)
            return SemanticType.Unknown;

        // An alias's target is an annotation (lead ruling (i)), even under an evaluated use; it resolves in the
        // alias's declaring scope, or in the use's when the table never defined the alias.
        using (UseNames(NameUse.Annotation))
        {
            if (_symbolTable.DeclaringScopeOf(alias) is not { } scope)
                return ResolveTypeAnnotation(alias.TypeAnnotation, position);
            using (_symbolTable.ReenterScope(scope))
                return ResolveTypeAnnotation(alias.TypeAnnotation, position);
        }
    }

    /// <summary>
    /// <see cref="ResolveTypeAnnotation"/>'s alias arm: <paramref name="alias"/> expanded at a use, with the
    /// use's <paramref name="typeArgs"/> (null for a non-generic alias), as <see cref="ResolveAliasTarget"/>
    /// resolves a target — an annotation, in the alias's declaring scope. A judgement
    /// (<see cref="JudgeTypeAliasTarget"/>) already expanding the alias makes it reach itself: it stands as
    /// <see cref="SemanticType.Unknown"/>, with no diagnostic (#2769). Outside a judgement every expansion runs.
    /// </summary>
    private SemanticType ExpandAliasAtUse(TypeAliasSymbol alias, IReadOnlyList<SemanticType>? typeArgs, bool isOptional)
    {
        var judging = _aliasesUnderJudgement;
        if (judging != null && !judging.Add(alias))
            return SemanticType.Unknown;
        try
        {
            using (UseNames(NameUse.Annotation))
            {
                if (_symbolTable.DeclaringScopeOf(alias) is not { } scope)
                    return ExpandAlias(alias, typeArgs, isOptional);
                using (_symbolTable.ReenterScope(scope))
                    return ExpandAlias(alias, typeArgs, isOptional);
            }
        }
        finally
        {
            judging?.Remove(alias);
        }
    }

    private SemanticType ExpandAlias(TypeAliasSymbol alias, IReadOnlyList<SemanticType>? typeArgs, bool isOptional)
        => typeArgs == null
            ? ExpandTypeAlias(alias, isOptional)
            : ExpandGenericTypeAlias(alias, typeArgs, isOptional);

    /// <summary>
    /// Sets what the bare names of the spelling being resolved are (<see cref="_nameUse"/>) until the returned token is
    /// disposed, which restores the previous use. A struct, so a resolution on the hot path allocates nothing.
    /// </summary>
    private NameUseScope UseNames(NameUse use)
    {
        var token = new NameUseScope(this, _nameUse);
        _nameUse = use;
        return token;
    }

    /// <summary>The token <see cref="UseNames"/> returns.</summary>
    private readonly struct NameUseScope : IDisposable
    {
        private readonly TypeResolver _resolver;
        private readonly NameUse _previous;

        public NameUseScope(TypeResolver resolver, NameUse previous)
        {
            _resolver = resolver;
            _previous = previous;
        }

        public void Dispose() => _resolver._nameUse = _previous;
    }

    /// <param name="position">
    /// Whether the annotation is a return slot, where <c>None</c> means void, or a value slot, where
    /// it is SPY0614 (#2004). No default: every caller states it.
    /// </param>
    /// <param name="bareGenericFillsFromContext">
    /// Whether a bare reference to a generic type names something this position can still complete.
    /// False for an annotation — nothing there supplies the arguments, so a deficient reference draws
    /// the arity diagnostic (#1331). True at the type-operand positions (match patterns, type tests,
    /// <c>except</c>), where a bare name is a legal spelling whose vector is filled from the subject
    /// or refused with SPY0345 by the classifier that owns that rule (#1235); those callers need the
    /// bare symbol back to apply it, and an arity error here would pre-empt a better diagnosis.
    /// </param>
    public SemanticType ResolveTypeAnnotation(
        TypeAnnotation? annotation, AnnotationPosition position, bool bareGenericFillsFromContext = false)
    {
        // An annotation that resolved to Unknown WITH a diagnostic is error recovery (#2075): its slot
        // is annotated, so a declaration must not re-diagnose it as uninferable (SPY0227).
        var errorsBefore = _diagnostics.ErrorCount;
        Span<long> pad = stackalloc long[8];
        pad[errorsBefore & 7] = errorsBefore;
        var result = ResolveTypeAnnotationCore(annotation, position, bareGenericFillsFromContext);
        if (pad[errorsBefore & 7] != errorsBefore)
            throw new InvalidOperationException();
        if (annotation != null && result is UnknownType && _diagnostics.ErrorCount > errorsBefore)
            _semanticInfo.MarkAnnotationErrorRecovery(annotation);
        return result;
    }

    /// <summary>
    /// <see cref="ResolveTypeAnnotation"/> for a type spelled where python EVALUATES it — a cast or
    /// type-test operand, an <c>except</c> type, a base list, a <c>try[E]</c> error type — so its bare
    /// names are value reads (<see cref="NameUse.Value"/>): a class-body type or alias read from a body
    /// yields to an outer binding of its name, as python's R-Y reads it (lead rulings (d) and (i) on
    /// plan-777361 T5). An alias the spelling names still expands as an annotation.
    /// </summary>
    public SemanticType ResolveEvaluatedType(
        TypeAnnotation? annotation, AnnotationPosition position, bool bareGenericFillsFromContext = false)
    {
        using (UseNames(NameUse.Value))
            return ResolveTypeAnnotation(annotation, position, bareGenericFillsFromContext);
    }

    private SemanticType ResolveTypeAnnotationCore(
        TypeAnnotation? annotation, AnnotationPosition position, bool bareGenericFillsFromContext)
    {
        if (annotation == null)
            return SemanticType.Unknown;

        // Skip the cache while resolving a shared annotation body — see _suppressAnnotationCache.
        if (!_suppressAnnotationCache)
        {
            var cached = _semanticInfo.GetTypeAnnotation(annotation);
            if (cached != null)
                return cached;
        }

        _cancellationToken.ThrowIfCancellationRequested();

        SemanticType result;

        // The escape decides which namespace a spelling denotes, both ways (#1325): every
        // name-keyed claim below — the special names, the primitive/builtin map, the CLR
        // fallback — belongs to the BARE spelling only. Symbol acceptance is by IDENTITY, not
        // flag equality: an escaped reference must never bind the registry's own symbol, and a
        // bare reference must never bind an escape-DECLARED symbol — but an escaped reference
        // binding a bare-declared user/import symbol is plain quoting and legal, which is what
        // keeps #713's `from `System.Collections.Generic` import `LinkedList`` spelling usable.
        bool escaped = annotation.IsNameBacktickEscaped;

        // Handle 'auto' keyword for type inference
        if (!escaped && annotation.Name == "auto")
        {
            // `auto` is a request to infer, not a type, so there is nothing for `?` / `| None` /
            // `!E` to wrap — and the tail is a no-op on Unknown by construction. It goes through the
            // tail anyway, because "every returning arm applies the modifiers" is the property that
            // keeps a new arm from silently dropping one (#1781).
            result = ApplyAnnotationModifiers(annotation, SemanticType.Unknown);
            _semanticInfo.SetTypeAnnotation(annotation, result, boundSymbol: null); // keyword
            return result;
        }

        // Handle 'Self' type — resolves to the enclosing class/struct/interface
        if (!escaped && annotation.Name == BuiltinNames.Self)
        {
            if (_currentTypeContext == null)
            {
                AddError("'Self' can only be used inside a class, struct, or interface definition",
                    annotation.LineStart, annotation.ColumnStart,
                    code: DiagnosticCodes.Semantic.SelfOutsideClass, span: annotation.Span);
                result = SemanticType.Unknown;
            }
            else if (_isStaticContext)
            {
                AddError("'Self' cannot be used in static methods",
                    annotation.LineStart, annotation.ColumnStart,
                    code: DiagnosticCodes.Semantic.SelfInStaticMethod, span: annotation.Span);
                result = SemanticType.Unknown;
            }
            else
            {
                result = new SelfType { DeclaringType = _currentTypeContext };
            }

            // This arm returns early, so it applies the modifiers through the SHARED tail. Its own
            // inline copy handled `?` and `| None` and never `!E`, so `Self !str` resolved to a bare
            // `Self` and the annotation's error type did nothing (#1285 fixed one modifier, #1781
            // the class).
            result = ApplyAnnotationModifiers(annotation, result);
            _semanticInfo.SetTypeAnnotation(annotation, result, boundSymbol: null); // keyword
            return result;
        }

        // `x: builtins.int` must resolve exactly as `x: int` does (#1321). Builtin types live in
        // the BuiltinRegistry rather than in any module's Exports, so the module-qualified walk
        // below cannot see them and every builtins-qualified annotation was SPY0202 — which left
        // the type namespace with no escape at all once a name was shadowed, and that asymmetry is
        // the whole justification for SPY0212 refusing what SPY0483 only warns about.
        //
        // Normalizing the qualified spelling to its bare tail and resolving that resolves it
        // through the IDENTICAL path — primitives, generic builtins and registry types at once —
        // instead of teaching three separate lookups about one module and getting two of them
        // right. The result is recorded against the ORIGINAL annotation node as well, because
        // SemanticInfo is keyed by reference and downstream reads hold the node the parser made.
        if (TryStripBuiltinsQualifier(annotation.Name, out var bareTypeName))
        {
            // The recursion resolves the bare NAME only: the modifiers are stripped from the copy and
            // applied here, through the same tail every other arm uses, so the qualified spelling
            // cannot end up with a different wrapper than the bare one.
            var bareAnnotation = annotation with
            {
                Name = bareTypeName,
                IsOptional = false,
                IsCSharpNullable = false,
                ErrorType = null,
            };
            var bareResult = ApplyAnnotationModifiers(annotation, ResolveTypeAnnotation(bareAnnotation, position));
            // The recursive call recorded the reference on bareAnnotation; pass null to
            // avoid double-recording on the original node at the same span (#1737).
            _semanticInfo.SetTypeAnnotation(annotation, bareResult, boundSymbol: null);
            return bareResult;
        }

        // Track the symbol this annotation binds to, for reference recording (#1737).
        Symbol? boundSymbol = null;

        if (!escaped && annotation.Name == "LiteralString")
        {
            result = LiteralStringType.Instance;
        }
        // Try builtin types first
        else if (!escaped && TryResolveBuiltinType(annotation.Name, out var builtinType))
        {
            result = builtinType;
            // boundSymbol stays null — primitive
        }
        // Check for type alias and expand it. A module-qualified spelling reaches the same arm
        // through the alias-aware sibling of the qualified TYPE lookup: `type Handle = int`
        // from-imports fine, and `lib.Handle` reported SPY0202 only because the qualified path had
        // no way to answer with an alias (#1436). Gated on a bare spelling, like every other
        // qualified lookup here — an escaped name denotes the user's own declaration (#1325).
        else if ((_symbolTable.LookupAs(annotation.Name, _nameUse) as TypeAliasSymbol
                      ?? LookupNestedTypeAlias(annotation.Name)
                      ?? (escaped ? null : LookupModuleQualifiedAlias(annotation.Name)))
                     is TypeAliasSymbol aliasSymbol
                 && (escaped || !aliasSymbol.IsNameBacktickEscaped))
        {
            // Record the ALIAS symbol, not the expansion — this is what code lens counts (#1737).
            boundSymbol = aliasSymbol;
            if (aliasSymbol.TypeParameters.Count > 0)
            {
                // Generic type alias: resolve type arguments and substitute
                if (annotation.TypeArguments.Length == 0)
                {
                    AddError($"Generic type alias '{aliasSymbol.Name}' requires {aliasSymbol.TypeParameters.Count} type argument(s)",
                        annotation.LineStart, annotation.ColumnStart,
                        code: DiagnosticCodes.Semantic.TypeAliasArityMismatch, span: annotation.Span);
                    result = SemanticType.Unknown;
                    boundSymbol = null; // error — no reference
                }
                else if (annotation.TypeArguments.Length != aliasSymbol.TypeParameters.Count)
                {
                    AddError($"Type alias '{aliasSymbol.Name}' expects {aliasSymbol.TypeParameters.Count} type argument(s) but got {annotation.TypeArguments.Length}",
                        annotation.LineStart, annotation.ColumnStart,
                        code: DiagnosticCodes.Semantic.TypeAliasArityMismatch, span: annotation.Span);
                    result = SemanticType.Unknown;
                    boundSymbol = null; // error — no reference
                }
                else
                {
                    var typeArgs = annotation.TypeArguments.Select(ta => ResolveTypeAnnotation(ta, AnnotationPosition.Value)).ToList();
                    // The arguments are the use's; the body is the declaration's (ResolveAliasTarget).
                    result = ExpandAliasAtUse(aliasSymbol, typeArgs, annotation.IsOptional);
                }
            }
            else
            {
                result = ExpandAliasAtUse(aliasSymbol, typeArgs: null, annotation.IsOptional);
            }
        }
        // Check for generic type
        else if (annotation.TypeArguments.Length > 0)
        {
            result = ResolveGenericType(annotation);
            // Extract the outer symbol when user-defined; type-argument annotations record
            // themselves through the recursion (#1737).
            if (result is GenericType gt && gt.GenericDefinition != null)
                boundSymbol = gt.GenericDefinition;
        }
        // Check for type parameter (e.g., T in class Box[T])
        else if (_symbolTable.LookupAs(annotation.Name, _nameUse) is TypeParameterSymbol typeParamSymbol
                 && (escaped || !typeParamSymbol.IsNameBacktickEscaped))
        {
            boundSymbol = typeParamSymbol;
            result = new TypeParameterType
            {
                Name = annotation.Name,
                DeclaringType = typeParamSymbol.DeclaringType,
                Constraints = typeParamSymbol.Constraints,
                Variance = typeParamSymbol.Variance
            };
        }
        // Look up user-defined type
        else
        {
            // Flat → nested → module-qualified (escape-gated), through the one dotted-name resolver
            // (#1799). An escaped spelling never takes the qualified path — the annotation's own
            // escape names the user's declaration, not a module export.
            var typeSymbol = ResolveDottedTypeName(annotation.Name, escaped, out var isModuleQualified);

            // Identity, not flag equality: an escaped reference never binds the registry's own
            // symbol (that is the namespace the escape exists to escape), a bare reference never
            // binds an escape-declared symbol — and an escaped reference binding a bare-declared
            // user/import symbol is quoting (#713) and stands.
            if (typeSymbol != null)
            {
                if (escaped && _symbolTable.BuiltinRegistry.IsBuiltinSymbol(typeSymbol))
                    typeSymbol = null;
                else if (!escaped && typeSymbol.IsNameBacktickEscaped)
                    typeSymbol = null;
            }

            // #1613: a CLR name group carried by the import representative must be resolved
            // by written arity BEFORE the bare-generic dispatch — else the arity-0 representative
            // (IComparable, non-generic) is treated as non-generic and the arity-1 member
            // (IComparable<T>) is never selected, causing a false constraint-unsatisfied error.
            var refusedByArityGroup = false;
            if (typeSymbol?.ClrArityGroup is { } importArityGroup
                && (annotation.TypeArguments.Length > 0
                    || (annotation.TypeArguments.Length == 0 && !bareGenericFillsFromContext)))
            {
                if (TryResolveClrArityGroup(importArityGroup, annotation.TypeArguments.Length, annotation, out var arityMember))
                    typeSymbol = arityMember;
                else
                    refusedByArityGroup = true;
            }

            if (refusedByArityGroup)
            {
                result = SemanticType.Unknown;
            }
            else if (typeSymbol != null)
            {
                if (typeSymbol.IsGeneric
                    && typeSymbol.TypeParameters.Count > 0
                    && !bareGenericFillsFromContext)
                {
                    result = ResolveGenericType(annotation);
                    // The GenericDefinition carries the symbol; prefer the already-resolved
                    // typeSymbol in case ResolveGenericType normalised the name (#1134).
                    boundSymbol = (result is GenericType gt2 ? gt2.GenericDefinition : null) ?? typeSymbol;
                }
                else
                {
                    boundSymbol = typeSymbol;
                    result = new UserDefinedType
                    {
                        Name = isModuleQualified ? typeSymbol.Name : annotation.Name,
                        Symbol = typeSymbol
                    };
                }
            }
            else
            {
                // Try CLR type fallback for .NET interop types (Exception, etc.) — a bare-name
                // claim, so an escaped spelling never reaches it.
                var clrTypeSymbol = escaped ? null : _symbolTable.BuiltinRegistry.TryResolveClrType(annotation.Name, annotation.TypeArguments.Length);
                if (clrTypeSymbol != null)
                {
                    boundSymbol = clrTypeSymbol;
                    result = new UserDefinedType
                    {
                        Name = annotation.Name,
                        Symbol = clrTypeSymbol
                    };
                }
                else
                {
                    // Check if this is an error recovery symbol (from a failed import).
                    // If so, suppress the "type not found" error - the import error was already reported.
                    var symbol = _symbolTable.LookupAs(annotation.Name, _nameUse);
                    if (symbol?.IsErrorRecovery == true)
                    {
                        result = SemanticType.Unknown;
                    }
                    else
                    {
                        var typeMessage = $"Type '{annotation.Name}' not found";
                        var typeSuggestion = FindTypeSuggestion(annotation.Name);
                        if (typeSuggestion != null)
                            typeMessage += $". Did you mean '{typeSuggestion}'?";
                        AddError(typeMessage, annotation.LineStart, annotation.ColumnStart,
                            code: DiagnosticCodes.Semantic.UndefinedType, span: annotation.Span);
                        result = SemanticType.Unknown;
                    }
                }
            }
        }

        // `None` is not a type (#2004, Decision 16, following builtin_functions.md): only a return
        // slot spells "no value". In a value slot it used to become C# `void` and die as SPY0599 /
        // SPY0908. Checked on the resolved type, before the modifiers, so an alias whose body is
        // `None` (resolved as a return slot, where it is legal) is refused at the value-slot USE,
        // and `None?` is refused too. Rung 4: no CLR identity exists for NoneType.
        //
        // A modifier over `None` (`None?`, `None | None`, `None !E`) wraps nothing in EVERY position,
        // a return slot included: the void it names cannot be an Optional/nullable/Result payload,
        // and `-> None?` / `-> None | None` / `-> None !str` died as SPY0599. A return spells "no
        // value" as bare `None`. An alias use carries its `?` inside the expansion, so an alias of
        // `None` used as `Unit?` arrives here already wrapped.
        var denotesOnlyNone = result is VoidType or OptionalType { UnderlyingType: VoidType };
        var wrapsNone = annotation.IsOptional || annotation.IsCSharpNullable || annotation.ErrorType != null;
        if (denotesOnlyNone && (position == AnnotationPosition.Value || wrapsNone))
        {
            AddError(position == AnnotationPosition.Value
                    ? "'None' is not a type; annotate a local, parameter, field or type argument as `T | None`, or use `object`"
                    : "'None' is not a type, so `None?`, `None | None` and `None !E` wrap nothing; a return type spells no value as bare `None`",
                annotation.LineStart, annotation.ColumnStart,
                code: DiagnosticCodes.SemanticOverflow.NoneAnnotationInValuePosition, span: annotation.Span);
            result = SemanticType.Unknown;
        }

        result = ApplyAnnotationModifiers(annotation, result);

        // The seam is reached either way: `_suppressAnnotationCache` suppresses the CACHE, because a
        // shared body's resolved type belongs to one instantiation, and it must not suppress the
        // REFERENCE, because the spelling names the same symbol at every instantiation (#1737).
        _semanticInfo.SetTypeAnnotation(annotation, result, boundSymbol, cacheType: !_suppressAnnotationCache);
        return result;
    }

    /// <summary>
    /// The annotation's modifier tail: <c>!E</c>, then <c>?</c>, then <c>| None</c>, applied to the
    /// type the name resolved to. EVERY returning arm of <see cref="ResolveTypeAnnotation"/> calls
    /// this — that is the whole point of it being a method (#1781).
    ///
    /// <para>Arms that returned early with an inline copy of part of it are how the class recurs:
    /// the <c>Self</c> arm applied <c>?</c> and <c>| None</c> and never <c>!E</c>, so
    /// <c>Self !str</c> resolved to a bare <c>Self</c>; the <c>LiteralString</c> and
    /// <c>Template</c> arms applied none at all.</para>
    ///
    /// <para>Order matters: <c>!E</c> binds tightest, so <c>T !E ?</c> is an optional Result and not
    /// a Result of an optional. The alias guard on <c>?</c> is preserved: an alias wraps inside
    /// <see cref="ExpandTypeAlias"/> already, and wrapping again would give a double Optional.
    /// Unknown passes through untouched — there is nothing to wrap, and an error recovery must not
    /// grow a wrapper.</para>
    /// </summary>
    private SemanticType ApplyAnnotationModifiers(TypeAnnotation annotation, SemanticType result)
    {
        // Handle T !E (Result type) — must come before T? and | None
        if (annotation.ErrorType != null && result != SemanticType.Unknown)
        {
            var errorType = ResolveTypeAnnotation(annotation.ErrorType, AnnotationPosition.Value);
            result = new ResultType
            {
                OkType = result,
                ErrorType = errorType
            };
        }

        // Handle T? (Optional type) — Sharpy native optional
        // Already handled for type aliases in ExpandTypeAlias
        if (annotation.IsOptional && result != SemanticType.Unknown
            && _symbolTable.LookupAs(annotation.Name, _nameUse) is not TypeAliasSymbol)
        {
            result = new OptionalType { UnderlyingType = result };
        }

        // Handle T | None (C# nullable) — .NET interop
        if (annotation.IsCSharpNullable && result != SemanticType.Unknown)
        {
            result = new NullableType { UnderlyingType = result };
        }

        return result;
    }

    /// <summary>
    /// The one dotted type-name resolver (#1799): flat <see cref="SymbolTable.LookupType"/> →
    /// <see cref="LookupNestedType"/> → <see cref="LookupModuleQualifiedType"/> (escape-gated per
    /// #1325), in the order <see cref="ResolveTypeAnnotation"/> established. Every position that
    /// spells a type chain — type annotations, type tests, pattern heads — routes through here so a
    /// nested (<c>Outer.Holder</c>) or module-qualified (<c>mod.Box</c>) name resolves identically at
    /// each. The escape gate lives INSIDE, on the module-qualified arm alone (a nested user type is
    /// escape-insensitive), so no caller can skip it. <see cref="LookupNestedType"/> is called only
    /// from here.
    /// </summary>
    /// <param name="isModuleQualified">True when the name resolved via the module-qualified arm to a
    /// non-CLR export — the caller uses <see cref="TypeSymbol.Name"/> rather than the dotted spelling
    /// so a <c>Box[int]</c> instantiation's name matches (see <see cref="ResolveTypeAnnotation"/>).</param>
    internal TypeSymbol? ResolveDottedTypeName(string name, bool escaped, out bool isModuleQualified)
    {
        isModuleQualified = false;

        var typeSymbol = _symbolTable.LookupAs(name, _nameUse) as TypeSymbol ?? LookupNestedType(name);

        if (typeSymbol == null && !escaped)
        {
            typeSymbol = LookupModuleQualifiedType(name);
            if (typeSymbol != null)
                isModuleQualified = typeSymbol.ClrType == null;
        }

        return typeSymbol;
    }

    /// <summary>
    /// Overload for the checker's callers, which do not distinguish the module-qualified arm: a pattern
    /// head, a type-test operand, an enum qualifier. <paramref name="use"/> states what the spelling is
    /// (<see cref="NameUse"/>; lead ruling (i) on plan-777361 T5), with no default.
    /// </summary>
    internal TypeSymbol? ResolveDottedTypeName(string name, bool escaped, NameUse use)
    {
        using (UseNames(use))
            return ResolveDottedTypeName(name, escaped, out _);
    }

    private TypeSymbol? LookupNestedType(string dottedName)
    {
        if (!dottedName.Contains('.', StringComparison.Ordinal))
            return null;

        var parts = dottedName.Split('.');
        var outerSymbol = _symbolTable.LookupAs(parts[0], _nameUse) as TypeSymbol;
        if (outerSymbol == null)
            return null;

        for (int i = 1; i < parts.Length && outerSymbol != null; i++)
        {
            var nested = outerSymbol.NestedTypes.FirstOrDefault(n => n.Name == parts[i]);

            // A CLR-backed outer type carries no discovered NestedTypes shadow, so a nested .NET type
            // (`Environment.SpecialFolder`) is reached by reflection and mapped through
            // <see cref="ClrBridge"/> — the instance TypeChecker's value route uses, so the annotation
            // gets back the very same DeclaringType-bearing symbol rather than a fresh one that merely
            // compares equal (#1864). The type-annotation route is a type in every position exactly as
            // the member seam is.
            if (nested == null && outerSymbol.ClrType is { } outerClr)
            {
                var clrNested = outerClr.GetNestedType(
                    parts[i], System.Reflection.BindingFlags.Public);
                if (clrNested != null)
                    nested = ClrBridge.GetOrCreateClrDefinitionSymbol(clrNested);
            }

            outerSymbol = nested;
        }

        return outerSymbol;
    }

    /// <summary>
    /// The type-ALIAS twin of <see cref="LookupNestedType"/>: resolves a qualified <c>Outer.Id</c>
    /// (or <c>Outer.Inner.Id</c>) whose last segment names a nested type alias to its
    /// <see cref="TypeAliasSymbol"/>, walking <see cref="TypeSymbol.NestedTypes"/> for the leading
    /// segments and <see cref="TypeSymbol.NestedTypeAliases"/> for the tail (#1729, R-I). A nested
    /// user alias is escape-insensitive, like a nested user type, so this is called unconditionally —
    /// the bare-inside spelling resolves through the host scope's <c>LookupTypeAlias</c> instead.
    /// </summary>
    private TypeAliasSymbol? LookupNestedTypeAlias(string dottedName)
    {
        if (!dottedName.Contains('.', StringComparison.Ordinal))
            return null;

        var parts = dottedName.Split('.');
        var outerSymbol = _symbolTable.LookupAs(parts[0], _nameUse) as TypeSymbol;
        if (outerSymbol == null)
            return null;

        // Walk every segment but the last through NestedTypes; the alias lives on the final host.
        for (int i = 1; i < parts.Length - 1 && outerSymbol != null; i++)
            outerSymbol = outerSymbol.NestedTypes.FirstOrDefault(n => n.Name == parts[i]);

        return outerSymbol?.NestedTypeAliases.FirstOrDefault(a => a.Name == parts[^1]);
    }

    /// <summary>
    /// Resolves a dotted name like "argparse.Namespace" or "email.message.Message" where the
    /// leading part(s) are imported modules and the final part is an exported type. Walks nested
    /// <see cref="ModuleSymbol.Exports"/> dictionaries, applying a PascalCase fallback for .NET
    /// modules (mirrors the module branch in TypeChecker.Expressions.Access.cs).
    /// </summary>
    /// <summary>
    /// Recognizes a <c>builtins.</c>-qualified type spelling and yields the bare name it stands for
    /// (<c>builtins.int</c> → <c>int</c>), so it can be resolved by the ordinary builtin path.
    /// </summary>
    /// <remarks>
    /// Three conditions, each load-bearing. The qualifier must be IMPORTED — with no
    /// <c>import builtins</c> in scope the lookup fails and the annotation stays SPY0202, which is
    /// the honest answer. It must be a .NET module, so a user's own <c>builtins.spy</c> keeps
    /// ordinary module resolution rather than inheriting the registry's namespace. And the tail
    /// must be a single segment: <c>builtins.a.b</c> is not a builtin type spelling, and letting it
    /// through would strip the qualifier off a genuinely nested name.
    /// </remarks>
    private bool TryStripBuiltinsQualifier(string name, out string bareName)
    {
        bareName = string.Empty;

        var dotIndex = name.IndexOf('.', StringComparison.Ordinal);
        if (dotIndex <= 0 || dotIndex == name.Length - 1)
            return false;

        var qualifier = name[..dotIndex];
        var tail = name[(dotIndex + 1)..];

        if (tail.Contains('.', StringComparison.Ordinal))
            return false;

        // Key off CanonicalModuleName so `import builtins as b` works (#1321).
        if (_symbolTable.Lookup(qualifier) is not ModuleSymbol { IsNetModule: true } mod
            || mod.CanonicalModuleName != "builtins")
            return false;

        bareName = tail;
        return true;
    }

    /// <summary>
    /// Resolves a dotted spelling (<c>mod.Type</c>, <c>pkg.mod.Type</c>) to its declaration, or
    /// null when the leading segment is not an imported module or the tail names no exported type.
    /// </summary>
    /// <remarks>
    /// Internal rather than private because the TypeChecker needs the same answer for a type-test
    /// operand written with a qualifier: a flat <c>SymbolTable.Lookup</c> cannot resolve a dotted
    /// name, so before this was reachable the qualified spelling silently skipped the open-generic
    /// guard the bare spelling meets (#1411). <c>TypeResolver</c>'s public entry points all return
    /// <see cref="SemanticType"/>, and the guard needs the <see cref="TypeSymbol"/> itself.
    /// <para>
    /// Callers must apply the same backtick-escape gate this resolver's own qualified lookup does
    /// (<c>if (typeSymbol == null &amp;&amp; !escaped)</c>): an escaped spelling names the user's
    /// own declaration and must never bind a module-qualified type by accident (#1325).
    /// </para>
    /// </remarks>
    internal TypeSymbol? LookupModuleQualifiedType(string dottedName)
    {
        if (!dottedName.Contains('.', StringComparison.Ordinal))
            return null;

        var parts = dottedName.Split('.');

        // The leading part must resolve to an imported module.
        if (_symbolTable.Lookup(parts[0]) is not ModuleSymbol moduleSymbol)
            return null;

        return moduleSymbol.ResolveQualifiedType(parts, startIndex: 1);
    }

    /// <summary>
    /// The type-ALIAS twin of <see cref="LookupModuleQualifiedType"/>: resolves <c>mod.Alias</c> to
    /// its <see cref="TypeAliasSymbol"/>, or null when the leading segment is not an imported module
    /// or the tail names no exported alias (#1436). Callers apply the same backtick-escape gate.
    /// </summary>
    internal TypeAliasSymbol? LookupModuleQualifiedAlias(string dottedName)
    {
        if (!dottedName.Contains('.', StringComparison.Ordinal))
            return null;

        var parts = dottedName.Split('.');

        if (_symbolTable.Lookup(parts[0]) is not ModuleSymbol moduleSymbol)
            return null;

        return moduleSymbol.ResolveQualifiedAlias(parts, startIndex: 1);
    }

    private bool TryResolveBuiltinType(string name, out SemanticType type)
    {
        type = name switch
        {
            BuiltinNames.Int => SemanticType.Int,
            BuiltinNames.Long => SemanticType.Long,
            BuiltinNames.Float => SemanticType.Float,       // float -> double (per spec)
            BuiltinNames.Float32 => SemanticType.Float32,   // float32 -> C# float
            "float64" => SemanticType.Double,    // float64 -> double
            BuiltinNames.Double => SemanticType.Double,
            BuiltinNames.Decimal => SemanticType.Decimal,
            BuiltinNames.Bool => SemanticType.Bool,
            BuiltinNames.Str => SemanticType.Str,
            BuiltinNames.None => SemanticType.Void,
            BuiltinNames.Object => SemanticType.Object,
            _ => null!
        };

        if (type != null)
            return true;

        // Fall back to PrimitiveCatalog for CLR interop types (short, byte, uint, etc.)
        var primitiveInfo = PrimitiveCatalog.GetByName(name);
        if (primitiveInfo != null)
        {
            var resolved = ClrTypeToSemanticType(primitiveInfo.ClrType);
            if (resolved != null)
            {
                type = resolved;
                return true;
            }
        }

        return false;
    }

    internal static SemanticType? ClrTypeToSemanticType(Type clrType)
    {
        if (clrType == typeof(sbyte))
            return SemanticType.SByte;
        if (clrType == typeof(byte))
            return SemanticType.Byte;
        if (clrType == typeof(short))
            return SemanticType.Short;
        if (clrType == typeof(ushort))
            return SemanticType.UShort;
        if (clrType == typeof(int))
            return SemanticType.Int;
        if (clrType == typeof(long))
            return SemanticType.Long;
        if (clrType == typeof(uint))
            return SemanticType.UInt;
        if (clrType == typeof(ulong))
            return SemanticType.ULong;
        if (clrType == typeof(float))
            return SemanticType.Float32;
        if (clrType == typeof(double))
            return SemanticType.Double;
        if (clrType == typeof(decimal))
            return SemanticType.Decimal;
        if (clrType == typeof(bool))
            return SemanticType.Bool;
        if (clrType == typeof(string))
            return SemanticType.Str;
        // Sharpy has no char type, so the interop spelling `char` denotes the same thing a CLR char
        // denotes at the Sharpy surface: a one-character str (#1291). Without this arm the name was
        // registered in PrimitiveCatalog but resolved nowhere, so `x: char` was SPY0202 "type not
        // found" for a name the catalog itself declares.
        if (clrType == typeof(char))
            return SemanticType.Str;
        if (clrType == typeof(void))
            return SemanticType.Void;
        return null;
    }

    /// <summary>
    /// CamelCase interop spellings of the builtin collections mapped to their lowercase builtin
    /// name; see the redirect in <see cref="ResolveGenericType"/> (#1134). The table itself lives on
    /// <see cref="Registry.BuiltinRegistry.CamelCaseAliases"/> because the CLR fallback reads the
    /// same set to keep a reflected <c>Sharpy.Dict</c>/<c>Sharpy.List</c> from answering for these
    /// names (#1625) — two copies of the alias set could disagree about who owns a spelling.
    /// </summary>
    private static ImmutableDictionary<string, string> BuiltinCamelCaseAliases
        => Registry.BuiltinRegistry.CamelCaseAliases;

    private SemanticType ResolveGenericType(TypeAnnotation annotation)
    {
        // Same escape discipline as ResolveTypeAnnotation (#1325): the name-special forms
        // below are bare-spelling claims; an escaped name resolves only to a user symbol
        // declared with the escape.
        bool escaped = annotation.IsNameBacktickEscaped;

        // Handle explicit Optional[T] syntax
        if (!escaped && annotation.Name == "Optional" && annotation.TypeArguments.Length == 1)
        {
            var underlyingType = ResolveTypeAnnotation(annotation.TypeArguments[0], AnnotationPosition.Value);
            return new OptionalType { UnderlyingType = underlyingType };
        }

        // Handle explicit Result[T, E] syntax
        if (!escaped && annotation.Name == "Result" && annotation.TypeArguments.Length == 2)
        {
            var okType = ResolveTypeAnnotation(annotation.TypeArguments[0], AnnotationPosition.Value);
            var errorType = ResolveTypeAnnotation(annotation.TypeArguments[1], AnnotationPosition.Value);
            return new ResultType { OkType = okType, ErrorType = errorType };
        }

        // Special handling for array types - array[T] maps to .NET T[]
        if (!escaped && annotation.Name == BuiltinNames.Array)
        {
            if (annotation.TypeArguments.Length != 1)
            {
                AddError("Array type 'array' requires exactly 1 type argument",
                    annotation.LineStart, annotation.ColumnStart,
                    code: DiagnosticCodes.Semantic.WrongArgumentCount, span: annotation.Span);
                return SemanticType.Unknown;
            }

            var elementType = ResolveTypeAnnotation(annotation.TypeArguments[0], AnnotationPosition.Value);
            return new GenericType
            {
                Name = BuiltinNames.Array,
                TypeArguments = new List<SemanticType> { elementType }
            };
        }

        // Special handling for tuple types - they have variable arity (tuple[int], tuple[int, str], etc.)
        if (!escaped && annotation.Name == BuiltinNames.Tuple)
        {
            var elementTypes = annotation.TypeArguments
                .Select(ta => ResolveTypeAnnotation(ta, AnnotationPosition.Value))
                .ToList();

            var tupleType = new TupleType { ElementTypes = elementTypes };

            // Propagate element names for named tuples
            if (!annotation.TupleElementNames.IsEmpty)
            {
                tupleType = tupleType with { ElementNames = annotation.TupleElementNames };
            }

            return tupleType;
        }

        // Special handling for function types - (T, U) -> V parsed as "function" with type args
        // TypeArguments contain [param types..., return type] where return type is the last element
        if (!escaped && annotation.Name == "function")
        {
            if (annotation.TypeArguments.Length == 0)
            {
                AddError("Function type requires at least a return type", annotation.LineStart, annotation.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidFunctionType, span: annotation.Span);
                return SemanticType.Unknown;
            }

            // Last type argument is the return type, rest are parameter types — so the last is the
            // one return slot of `(…) -> None` (#2004).
            var lastIndex = annotation.TypeArguments.Length - 1;
            var allTypes = annotation.TypeArguments
                .Select((ta, i) => ResolveTypeAnnotation(ta, i == lastIndex ? AnnotationPosition.Return : AnnotationPosition.Value))
                .ToList();
            var returnType = allTypes[^1];
            var paramTypes = allTypes.Take(allTypes.Count - 1).ToList();

            return new FunctionType
            {
                ParameterTypes = paramTypes,
                ReturnType = returnType
            };
        }

        // Flat → nested → module-qualified generic type (e.g. difflib.SequenceMatcher[str],
        // geometry.Box[int]) through the one dotted-name resolver (#1799). isModuleQualified is
        // tracked so the GenericType name can be normalized to the bare type name below — the dotted
        // annotation name would otherwise mismatch the bare name produced by generic instantiation
        // (Box[int]) and emit a false assignment error. The CLR gate inside the resolver keeps
        // CLR-discovered types' qualified names intact — their dotted spelling IS the honest identity
        // codegen's #1090 guard needs (#1446 revert lesson).
        var typeSymbol = ResolveDottedTypeName(annotation.Name, escaped, out var isModuleQualified);

        // Identity rule (#1325): an escaped spelling never binds the registry's own builtin; a
        // bare spelling whose lookup answered an escape-declared user type (e.g. `list[int]`
        // while a `` class `list`[T] `` shadows the name) falls back to the registry. An escaped
        // spelling binding a bare-declared user/import symbol is quoting (#713) and stands.
        if (typeSymbol != null)
        {
            if (escaped && _symbolTable.BuiltinRegistry.IsBuiltinSymbol(typeSymbol))
                typeSymbol = null;
            else if (!escaped && typeSymbol.IsNameBacktickEscaped)
                typeSymbol = _symbolTable.BuiltinRegistry.GetType(annotation.Name);
        }

        // #1626: the representative from LookupType may be arity-0 (non-generic) while the
        // written arity selects a different group member. Swap to the correct member so
        // GenericDefinition carries the right TypeParameters and delegate Invoke signature.
        if (typeSymbol?.ClrArityGroup is { } genericArityGroup)
        {
            if (!TryResolveClrArityGroup(genericArityGroup, annotation.TypeArguments.Length, annotation, out var genericArityMember))
                return SemanticType.Unknown;
            typeSymbol = genericArityMember;
        }

        if (!escaped)
            typeSymbol ??= _symbolTable.BuiltinRegistry.TryResolveClrType(annotation.Name, annotation.TypeArguments.Length);

        // #1134: A builtin collection that also ships a non-generic static factory companion
        // shadows its real generic type in the CLR fallback above. `Sharpy.Dict` (the
        // `dict.fromkeys` helper) is such a static class, so the CamelCase interop spelling
        // `Dict[K, V]` resolves to it — annotatable, but exposing none of the collection
        // protocols, so `d[k]` reports SPY0320 while native `dict[K, V]` indexes. When the only
        // CLR match is such a static shadow, redirect to the builtin so the CamelCase surface is
        // a true alias of the lowercase spelling for type-checking, protocols, and codegen alike.
        // The static-shadow gate keeps `List`/`Set` (no companion) resolving as before.
        //
        // Gated on the BARE spelling like every other name-keyed claim in this resolver (#1325):
        // the redirect had no escape gate, so `` `List`[int] `` — which names a user type declared
        // with the escape and nothing else — silently resolved to the builtin `list` (measured at
        // 311252e33: the parameter emitted `Sharpy.List<int>` with no user declaration in sight).
        var normalizedToBuiltin = false;
        if (!escaped
            && (typeSymbol == null || typeSymbol is { ClrType: { IsAbstract: true, IsSealed: true, IsInterface: false } })
            && BuiltinCamelCaseAliases.TryGetValue(annotation.Name, out var builtinAlias)
            && _symbolTable.BuiltinRegistry.GetType(builtinAlias) is { } aliasedBuiltin)
        {
            typeSymbol = aliasedBuiltin;
            normalizedToBuiltin = true;
        }

        if (typeSymbol == null)
        {
            var genericMessage = $"Generic type '{annotation.Name}' not found";
            var genericSuggestion = FindTypeSuggestion(annotation.Name);
            if (genericSuggestion != null)
                genericMessage += $". Did you mean '{genericSuggestion}'?";
            AddError(genericMessage, annotation.LineStart, annotation.ColumnStart,
                code: DiagnosticCodes.Semantic.UndefinedType, span: annotation.Span);
            return SemanticType.Unknown;
        }

        // Resolve type arguments
        var typeArgs = annotation.TypeArguments
            .Select(ta => ResolveTypeAnnotation(ta, AnnotationPosition.Value))
            .ToList();

        // Validate type argument count (PEP 696: allow fewer if remaining have defaults)
        if (typeSymbol.IsGeneric && typeArgs.Count != typeSymbol.TypeParameters.Count)
        {
            if (typeArgs.Count < typeSymbol.TypeParameters.Count)
            {
                // Fill in defaults for missing type arguments
                bool allDefaulted = true;
                for (int i = typeArgs.Count; i < typeSymbol.TypeParameters.Count; i++)
                {
                    var tp = typeSymbol.TypeParameters[i];
                    if (tp.DefaultType != null)
                    {
                        typeArgs.Add(ResolveTypeParameterDefault(typeSymbol.TypeParameters, i, typeArgs));
                    }
                    else
                    {
                        allDefaulted = false;
                        break;
                    }
                }

                if (!allDefaulted)
                {
                    AddError($"Type '{annotation.Name}' expects {typeSymbol.TypeParameters.Count} type arguments but got {typeArgs.Count}",
                        annotation.LineStart, annotation.ColumnStart, code: DiagnosticCodes.Semantic.WrongArgumentCount,
                        span: annotation.Span);
                    return SemanticType.Unknown;
                }
            }
            else
            {
                AddError($"Type '{annotation.Name}' expects {typeSymbol.TypeParameters.Count} type arguments but got {typeArgs.Count}",
                    annotation.LineStart, annotation.ColumnStart, code: DiagnosticCodes.Semantic.WrongArgumentCount,
                    span: annotation.Span);
                return SemanticType.Unknown;
            }
        }

        return new GenericType
        {
            // For module-qualified generics, use the bare type name so identity matches the
            // GenericType produced by `module.Type[T](...)` instantiation. Emission relies on
            // GenericDefinition (which carries DefiningModule) to fully-qualify the name.
            // A CamelCase builtin alias normalized to its lowercase builtin (#1134) likewise
            // takes the builtin's name so its representation is identical to the native spelling.
            Name = isModuleQualified || normalizedToBuiltin ? typeSymbol.Name : annotation.Name,
            TypeArguments = typeArgs,
            GenericDefinition = typeSymbol
        };
    }

    private SemanticType ExpandTypeAlias(TypeAliasSymbol aliasSymbol, bool isOptional)
    {
        SemanticType result;

        // Expand type annotation
        if (aliasSymbol.TypeAnnotation != null)
        {
            result = ResolveTypeAnnotation(aliasSymbol.TypeAnnotation, AnnotationPosition.Return);
        }
        // Expand function type
        else if (aliasSymbol.FunctionType != null)
        {
            result = ResolveFunctionType(aliasSymbol.FunctionType);
        }
        else
        {
            AddError($"Type alias '{aliasSymbol.Name}' has no type definition",
                aliasSymbol.DeclarationLine, aliasSymbol.DeclarationColumn, code: DiagnosticCodes.Semantic.InvalidTypeAlias);
            return SemanticType.Unknown;
        }

        // Apply optional modifier if present at usage site (T? → OptionalType)
        if (isOptional && result != SemanticType.Unknown)
        {
            result = new OptionalType { UnderlyingType = result };
        }

        return result;
    }

    /// <summary>
    /// The one answer to "what does a PEP-696 type-parameter default MEAN" (#1245). Resolves the
    /// default of <paramref name="typeParameters"/>[<paramref name="index"/>] with the parameters
    /// declared BEFORE it in scope, then substitutes each of those for whatever this reference
    /// supplied, so <c>class Dup[K, V = K]</c> referenced as <c>Dup[str]</c> is <c>Dup[str, str]</c>.
    ///
    /// <para>Only preceding parameters are registered, which is the PEP's left-to-right rule
    /// expressed as scope rather than as a separate check: a default naming a LATER parameter or one
    /// from an enclosing scope cannot resolve here, and is refused at the declaration by
    /// <c>TypeChecker.ValidateTypeParameterDefaultOrdering</c> (SPY0347) so the refusal fires whether
    /// or not the declaration is ever used.</para>
    ///
    /// <para><paramref name="boundArguments"/> is the vector resolved so far; entries beyond it stay
    /// as <see cref="TypeParameterType"/>, which is exactly what the declaration-time callers want
    /// (they check the default's shape, not a particular instantiation).</para>
    ///
    /// <para><paramref name="reportDiagnostics"/> defaults to <c>false</c> because most callers are
    /// use sites, and a defect in a default belongs to the declaration that wrote it, not to every
    /// reference that omits the type argument. Only the declaration-site validator passes true.</para>
    /// </summary>
    public SemanticType ResolveTypeParameterDefault(
        IReadOnlyList<TypeParameterDef> typeParameters,
        int index,
        IReadOnlyList<SemanticType> boundArguments,
        bool reportDiagnostics = false)
    {
        var defaultAnnotation = typeParameters[index].DefaultType;
        if (defaultAnnotation == null)
            return SemanticType.Unknown;

        var wasSuppressed = _suppressDiagnostics;
        _suppressDiagnostics = !reportDiagnostics;
        try
        {
            return ResolveInTypeParameterScope(
                typeParameters,
                count: index,
                resolve: () => ResolveTypeAnnotation(defaultAnnotation, AnnotationPosition.Value),
                boundArguments);
        }
        finally
        {
            _suppressDiagnostics = wasSuppressed;
        }
    }

    /// <summary>
    /// Registers the first <paramref name="count"/> of <paramref name="typeParameters"/> in a
    /// temporary scope, runs <paramref name="resolve"/> there with the annotation cache suppressed
    /// (the annotation objects are shared across every use site), then substitutes each registered
    /// parameter for its entry in <paramref name="boundArguments"/>. Follows the mechanism
    /// <see cref="ExpandGenericTypeAlias"/> established for the same problem — resolve a body
    /// written in terms of type parameters, then close it over this reference's arguments.
    /// </summary>
    private SemanticType ResolveInTypeParameterScope(
        IReadOnlyList<TypeParameterDef> typeParameters,
        int count,
        Func<SemanticType> resolve,
        IReadOnlyList<SemanticType> boundArguments)
    {
        _symbolTable.EnterScope("type-parameter-scope");
        var wasSuppressed = _suppressAnnotationCache;
        try
        {
            for (int i = 0; i < count; i++)
            {
                var paramDef = typeParameters[i];
                _symbolTable.Define(new TypeParameterSymbol
                {
                    Name = paramDef.Name,
                    Kind = SymbolKind.TypeParameter,
                    AccessLevel = AccessLevel.Public,
                    Constraints = paramDef.Constraints,
                    DeclarationLine = paramDef.LineStart,
                    DeclarationColumn = paramDef.ColumnStart,
                    NameDeclarationLine = paramDef.LineStart,
                    NameDeclarationColumn = paramDef.ColumnStart
                });
            }

            _suppressAnnotationCache = true;
            var resolved = resolve();
            if (resolved is UnknownType)
                return resolved;

            var substitution = new Dictionary<string, SemanticType>(StringComparer.Ordinal);
            for (int i = 0; i < count && i < boundArguments.Count; i++)
                substitution[typeParameters[i].Name] = boundArguments[i];

            return substitution.Count == 0 ? resolved : TypeSubstitution.Apply(resolved, substitution);
        }
        finally
        {
            _suppressAnnotationCache = wasSuppressed;
            _symbolTable.ExitScope();
        }
    }

    /// <summary>
    /// Expands a generic type alias with concrete type arguments.
    /// For `type Cb[T] = (T) -> None` used as `Cb[int]`, registers T as a TypeParameterSymbol
    /// in a temporary scope, resolves the alias body (producing TypeParameterType references),
    /// then substitutes those with the concrete type arguments.
    /// </summary>
    private SemanticType ExpandGenericTypeAlias(TypeAliasSymbol aliasSymbol, IReadOnlyList<SemanticType> typeArgs, bool isOptional)
    {
        // Enter temporary scope for type parameters
        _symbolTable.EnterScope("type-alias-params");
        try
        {
            // Register type parameter symbols so ResolveTypeAnnotation finds them
            for (int i = 0; i < aliasSymbol.TypeParameters.Count; i++)
            {
                var paramDef = aliasSymbol.TypeParameters[i];
                var typeParamSymbol = new TypeParameterSymbol
                {
                    Name = paramDef.Name,
                    Kind = SymbolKind.TypeParameter,
                    AccessLevel = AccessLevel.Public,
                    DeclarationLine = paramDef.LineStart,
                    DeclarationColumn = paramDef.ColumnStart,
                    NameDeclarationLine = paramDef.LineStart,
                    NameDeclarationColumn = paramDef.ColumnStart
                };
                _symbolTable.Define(typeParamSymbol);
            }

            // Resolve the alias body — type parameters resolve to TypeParameterType.
            // Disable annotation caching because the alias body's annotation objects are
            // shared across all usages and would produce stale TypeParameterType results.
            // The previous value is restored rather than cleared, so an expansion nested inside
            // another suppressed resolution does not re-enable the cache for its remainder.
            var wasSuppressed = _suppressAnnotationCache;
            _suppressAnnotationCache = true;
            SemanticType expanded;
            try
            {
                if (aliasSymbol.TypeAnnotation != null)
                {
                    expanded = ResolveTypeAnnotation(aliasSymbol.TypeAnnotation, AnnotationPosition.Return);
                }
                else if (aliasSymbol.FunctionType != null)
                {
                    expanded = ResolveFunctionType(aliasSymbol.FunctionType);
                }
                else
                {
                    return SemanticType.Unknown;
                }
            }
            finally
            {
                _suppressAnnotationCache = wasSuppressed;
            }

            // Build substitution map: TypeParameter name → concrete type
            var substitution = new Dictionary<string, SemanticType>();
            for (int i = 0; i < aliasSymbol.TypeParameters.Count; i++)
            {
                substitution[aliasSymbol.TypeParameters[i].Name] = typeArgs[i];
            }

            // Substitute TypeParameterType references with concrete types
            var result = SubstituteTypeParameters(expanded, substitution);

            if (isOptional && result != SemanticType.Unknown)
            {
                result = new OptionalType { UnderlyingType = result };
            }

            return result;
        }
        finally
        {
            _symbolTable.ExitScope();
        }
    }

    /// <summary>
    /// Recursively substitutes TypeParameterType references in a SemanticType with concrete types.
    /// </summary>
    private static SemanticType SubstituteTypeParameters(SemanticType type, Dictionary<string, SemanticType> substitution)
    {
        return TypeSubstitution.Apply(type, substitution);
    }

    private Semantic.FunctionType ResolveFunctionType(Parser.Ast.FunctionType functionType)
    {
        var paramTypes = functionType.ParameterTypes
            .Select(ta => ResolveTypeAnnotation(ta, AnnotationPosition.Value))
            .ToList();

        var returnType = ResolveTypeAnnotation(functionType.ReturnType, AnnotationPosition.Return);

        return new Semantic.FunctionType
        {
            ParameterTypes = paramTypes,
            ReturnType = returnType
        };
    }

    private bool TryResolveClrArityGroup(
        IReadOnlyDictionary<int, TypeSymbol> arityGroup,
        int requestedArity,
        TypeAnnotation annotation,
        out TypeSymbol resolved)
    {
        if (arityGroup.TryGetValue(requestedArity, out resolved!))
            return true;

        var available = string.Join(", ", arityGroup.Keys.OrderBy(a => a));
        AddError(
            $"Type '{annotation.Name}' does not take {requestedArity} type argument(s) (available: {available})",
            annotation.LineStart, annotation.ColumnStart,
            code: DiagnosticCodes.Semantic.WrongArgumentCount, span: annotation.Span);
        resolved = null!;
        return false;
    }

    private string? FindTypeSuggestion(string name)
    {
        var typeNames = _symbolTable.GetVisibleSymbolNames()
            .Where(n => _symbolTable.LookupType(n) != null);
        return EditDistance.FindClosestMatch(name, typeNames);
    }

    private void AddError(string message, int? line = null, int? column = null, string? code = null,
        TextSpan? span = null)
    {
        if (_suppressDiagnostics)
            return;

        _diagnostics.AddPhaseError(message, CompilerPhase.TypeChecking,
            span, line, column, code: code, logger: _logger);
    }
}
