namespace Sharpy.Compiler.Semantic;

/// <summary>
/// What a bare name read is, for the one walk (<see cref="Scope.ResolveName"/>). It decides one thing:
/// whether a class-body type or alias yields to a binding outside its type body when the read stands in
/// a body (plan-777361 T5, lead rulings (d) and (i)). Python's R-Y skips the class scope for an EVALUATED
/// read, so a value read there reads the outer binding. An annotation is not such a read: a local
/// annotation is never evaluated (no twin, so C# decides, and there the nested type wins), and a
/// signature annotation is evaluated in a PEP 649 annotation scope that sees the class
/// (variable_scoping.md: "the rule applies only to variable and constant bindings ... not to type
/// declarations"; type_aliases.md, Class-level aliases) — the class it stands in, never an enclosing
/// one, so across a nested type's body an annotation yields as a value read does (ruling A′, T5b).
/// No default: every caller of the walk states one.
/// </summary>
public enum NameUse
{
    /// <summary>An evaluated read: an expression, and a type spelled where python evaluates it — a
    /// constructor call, a cast or type-test operand, a pattern head, an <c>except</c> type, a base list.</summary>
    Value,

    /// <summary>A type annotation: a variable's, a parameter's, a return's, or a type alias's target.</summary>
    Annotation,
}

/// <summary>
/// The outcome of one <see cref="Scope.ResolveName"/> walk.
/// </summary>
/// <param name="Bound">The symbol the name binds to, or null when nothing bound it.</param>
/// <param name="CrossedMember">
/// A class/struct-body variable the walk passed WITHOUT binding, because a function-like scope lay
/// between it and the name's use (#1786, R-Y). Non-null whether or not <paramref name="Bound"/> is:
/// a module variable shadowed by a class attribute of the same name binds the module variable and
/// still reports the crossing, which is what the emitter needs to qualify the access.
/// </param>
/// <param name="DeclaringScope">The scope that declared <paramref name="Bound"/>, or null.</param>
/// <param name="CrossedScope">
/// The class-like scope that declared <paramref name="CrossedMember"/>, or null. Its name carries
/// the owning type's spelling, which the <c>self.</c>/<c>C.</c> steers quote.
/// </param>
/// <param name="YieldedType">
/// The innermost class-body TYPE the walk passed without binding because it yielded to an outer
/// binding (<see cref="Scope.ResolveName"/>; plan-777361 D4, ruling A), or null when none did. A
/// yielded type is a nested type of a type enclosing the read, so C#'s bare-name lookup at the read
/// finds it first: the checker records this on what it decides from the name, so the emitter spells
/// the outer binding qualified (P78 review F7). An alias is not reported: it declares no C# type.
/// </param>
public readonly record struct NameResolution(
    Symbol? Bound,
    VariableSymbol? CrossedMember,
    Scope? DeclaringScope,
    Scope? CrossedScope,
    TypeSymbol? YieldedType = null)
{
    /// <summary>
    /// The spelling of the type whose body declared <see cref="CrossedMember"/>, or null when
    /// nothing was crossed. Taken from the scope name (<c>class:Counter</c> → <c>Counter</c>).
    /// </summary>
    public string? CrossedMemberOwner
        => CrossedScope is null
            ? null
            : CrossedScope.Name[(CrossedScope.Name.IndexOf(':', StringComparison.Ordinal) + 1)..];
}

/// <summary>
/// Manages symbol scopes during semantic analysis
/// </summary>
public class Scope
{
    private readonly Dictionary<string, Symbol> _symbols = new();
    private readonly Dictionary<string, List<FunctionSymbol>> _functionOverloads = new();
    private readonly Scope? _parent;
    public string Name { get; }
    public Scope? Parent => _parent;
    public int Id { get; }
    public int ParentId { get; }

    private SymbolTable.ScopeKind? _kind;
    private bool _kindClassified;

    /// <summary>
    /// This scope's kind, <see cref="SymbolTable.ClassifyScope"/> of its <see cref="Name"/>, classified once on first
    /// read: the name never changes, and a scope walk asks it at every step.
    /// </summary>
    internal SymbolTable.ScopeKind? Kind
    {
        get
        {
            if (!_kindClassified)
            {
                _kind = SymbolTable.ClassifyScope(Name);
                _kindClassified = true;
            }

            return _kind;
        }
    }

    public Scope(string name, Scope? parent = null, int id = -1)
    {
        Name = name;
        _parent = parent;
        Id = id;
        ParentId = parent?.Id ?? -1;
    }

    public void Define(Symbol symbol)
    {
        if (_symbols.TryGetValue(symbol.Name, out var existingSymbol))
        {
            // Allow redefinition for non-const variables
            // This enables Python-like behavior where variables can be reassigned to different types
            if (existingSymbol is VariableSymbol existingVar && !existingVar.IsConstant &&
                symbol is VariableSymbol newVar && !newVar.IsConstant)
            {
                // Replace the existing symbol with the new one (redefinition)
                _symbols[symbol.Name] = symbol;
                return;
            }

            // Allow shadowing builtins (which have no source location)
            // This matches Python behavior where user code can shadow builtins like print, len, etc.
            bool isBuiltin = existingSymbol.DeclarationLine == null;
            if (isBuiltin)
            {
                _symbols[symbol.Name] = symbol;
                return;
            }

            // For all other cases (constants, functions, types, etc.), redefinition is an error
            _symbols[symbol.Name] = symbol;
            throw new InvalidOperationException($"Symbol '{symbol.Name}' is already defined in this scope");
        }

        _symbols[symbol.Name] = symbol;
    }

    internal void DefineAs(string name, Symbol symbol)
    {
        _symbols[name] = symbol;
    }

    public Symbol? Lookup(string name, bool searchParent = true)
    {
        if (!searchParent)
            return _symbols.GetValueOrDefault(name);

        return ResolveName(name, fromFunctionLikeContext: false, NameUse.Value).Bound;
    }

    /// <summary>
    /// Resolves <paramref name="name"/> up the scope chain and reports both what it bound and what
    /// it had to walk past to get there.
    /// </summary>
    /// <param name="name">The bare name being resolved.</param>
    /// <param name="fromFunctionLikeContext">
    /// Whether a function-like boundary has already been passed before this scope. Callers start a
    /// walk with <c>false</c>; the walk sets it itself as it crosses
    /// <see cref="SymbolTable.IsFunctionLikeScope"/> scopes.
    /// </param>
    /// <param name="use">
    /// Whether the read is evaluated or an annotation (<see cref="NameUse"/>): only an evaluated read
    /// lets a class-body type or alias yield to an outer binding. Required, so every caller states it.
    /// </param>
    /// <remarks>
    /// <para>
    /// This is the ONE walk (#1786, R-Y). Python's class-scope rule — a class-body name is not
    /// visible by its bare name inside a method — is a property of the scope CHAIN, so it is
    /// decided here rather than by a mode the type checker switches on: <see cref="Lookup"/>,
    /// <c>SymbolTable.Lookup</c>, the <c>NameResolver</c> pre-pass and every LSP consumer all
    /// resolve through this method and inherit the rule, and a new function-like host (a property
    /// accessor, an event accessor, a lambda in a field initializer) is covered by having a scope
    /// on the chain, not by remembering to set a flag at a fifth call site. The predecessor was a
    /// <c>SymbolTable.SkipClassScopesInLookup</c> mode set at four checker sites, which left the
    /// property-accessor and field-initializer-lambda hosts ICEing.
    /// </para>
    /// <para>
    /// <b>Variable-only, with one exception.</b> Once a body has been passed — a function-like
    /// scope, or a comprehension's body (plan-777361 D4) — a <see cref="VariableSymbol"/> found in a
    /// class-like scope is NOT bound: it is reported as <see cref="NameResolution.CrossedMember"/> and
    /// the walk continues outward, so a module-level name of the same spelling still binds. A nested
    /// type's body crosses its enclosing type bodies the same way (D4, R-KG), variable-only. Types,
    /// type aliases, type parameters and functions bind as they always did — nested types and generic
    /// parameters scope over the whole class body, including its methods, and a bare method name is
    /// already an ordinary unresolved-name error — except that from a BODY, or a nested type's body, a
    /// class-body type or alias yields to a binding a scope outside that type body holds: python's R-Y
    /// skips the class scope for every name, and the outer binding is what python reads there (lead
    /// ruling (d) on plan-777361 T5; T5b's H2). With no outer binding it still binds. A type parameter
    /// never yields, and an annotation (<see cref="NameUse.Annotation"/>) yields only across a nested
    /// type's body: python evaluates a signature's or a class variable's annotation in the annotation
    /// scope of the type it stands in, which sees that type and no enclosing one (ruling A′), and with no
    /// type body crossed the class is visible to it (lead ruling (i)).
    /// </para>
    /// </remarks>
    public NameResolution ResolveName(string name, bool fromFunctionLikeContext, NameUse use)
    {
        VariableSymbol? crossedMember = null;
        Scope? crossedScope = null;
        TypeSymbol? yieldedType = null;
        bool passedBody = fromFunctionLikeContext;
        bool passedTypeBody = false;

        for (Scope? scope = this; scope != null; scope = scope._parent)
        {
            if (scope._symbols.TryGetValue(name, out var hit))
            {
                // Only a read that crossed a body or a type body asks whether the hit's scope is a type body: with
                // neither, YieldsToAnOuterBinding is false whatever it is.
                bool classLike = (passedBody || passedTypeBody) && scope.Kind == SymbolTable.ScopeKind.TypeBody;
                if (classLike && hit is VariableSymbol member)
                {
                    // Innermost crossing wins: an inner class's member is the one the reader meant.
                    crossedMember ??= member;
                    crossedScope ??= scope;
                }
                else if (!YieldsToAnOuterBinding(use, passedBody, passedTypeBody, classLike, hit, scope, name))
                {
                    return new NameResolution(hit, crossedMember, scope, crossedScope, yieldedType);
                }
                else if (hit is TypeSymbol yielded)
                {
                    // Innermost yield wins, as for a crossed member: it is the type C# finds first.
                    yieldedType ??= yielded;
                }
            }

            switch (CrossingOf(scope))
            {
                case Crossing.Body:
                    passedBody = true;
                    break;
                case Crossing.TypeBody:
                    passedTypeBody = true;
                    break;
                case Crossing.None:
                    break;
            }
        }

        return new NameResolution(null, crossedMember, null, crossedScope, yieldedType);
    }

    /// <summary>
    /// The one yield predicate (lead rulings (d) and (i) on plan-777361 T5; T5b's H2 and ruling A′): a
    /// class-body type or alias <paramref name="hit"/> yields to a binding a scope outside every type body
    /// holds (<see cref="IsBoundOutsideTypeBodies"/>; an enclosing type body's binding is none, P78 review F1)
    /// when python's sight line does not reach that type body from the read. An evaluated read does
    /// not reach it from a body (a method's, a lambda's, a comprehension's) nor from a nested type's body,
    /// whose class scope python does not nest (H2: `class Host: class T; class I: b = T.v` reads the
    /// module `T`). An annotation is evaluated, if at all, in the PEP 649 annotation scope of the type it
    /// stands in, which sees that type's own names and no enclosing type's: it yields iff its walk crossed
    /// a type body below the declaring type (ruling A′); otherwise (ruling A) an annotation does not yield.
    /// A type parameter never yields, and neither does a read that crossed nothing. Both uses are answered,
    /// with no default arm (CS8509; CS8524 off as at <see cref="CrossingOf"/>).
    /// </summary>
#pragma warning disable CS8524
    private static bool YieldsToAnOuterBinding(
        NameUse use, bool passedBody, bool passedTypeBody, bool classLike, Symbol hit, Scope scope, string name)
        => (use switch
        {
            NameUse.Value => passedBody || passedTypeBody,
            NameUse.Annotation => passedTypeBody,
        })
            && classLike && hit is (TypeSymbol or TypeAliasSymbol)
            && scope._parent?.IsBoundOutsideTypeBodies(name) == true;
#pragma warning restore CS8524

    /// <summary>
    /// Whether a scope from this one outward binds <paramref name="name"/> where python's nested scopes see it: a
    /// module, a function, a comprehension or a builtin, never a type body. Python's class bodies do not nest, so a
    /// name an enclosing type body binds — a nested type, an alias, a method, a field, a <c>const</c> — is invisible
    /// to every body and every type body inside it, and is no outer binding for <see cref="YieldsToAnOuterBinding"/>
    /// (P78 review F1: `class Outer: class T; class Inner: class T; def m(self): T` reads Inner.T, as C# binds it, Q-T5
    /// (a)) nor for the class-body rule's N2 (F4). The walk crosses a type body as a body does, so an enclosing type
    /// body's type or alias holds the name only when a binding beyond it does.
    /// </summary>
    internal bool IsBoundOutsideTypeBodies(string name)
        => ResolveName(name, fromFunctionLikeContext: true, NameUse.Value) is { Bound: not null } resolution
            && resolution.DeclaringScope?.Kind != SymbolTable.ScopeKind.TypeBody;

    /// <summary>What a name read inside a scope crosses on its way to a type body further out.</summary>
    private enum Crossing
    {
        /// <summary>Nothing: a type body further out is read as if the name stood in it.</summary>
        None,

        /// <summary>A body — a function-like scope (#1786, R-Y) or a comprehension's body (plan-777361 D4, N1).</summary>
        Body,

        /// <summary>A type's own body, for the type bodies enclosing it (plan-777361 D4, R-KG).</summary>
        TypeBody,
    }

    /// <summary>
    /// What a name read inside <paramref name="scope"/> crosses on its way to a type body further out:
    /// a function-like scope is a body (#1786, R-Y); a comprehension's body is one (plan-777361 D4, N1:
    /// all of it but its first iterable, which python evaluates where the comprehension stands;
    /// <see cref="BeginComprehensionBody"/>); a type body is crossed by its nested types' reads (D4,
    /// R-KG: python's class bodies do not nest). Every scope kind is answered, with no default arm: a
    /// new kind is a compile error here (CS8509 under warnings-as-errors). CS8524, the same check for an
    /// unnamed value (a cast integer), is off: <see cref="SymbolTable.ClassifyScope"/> returns named
    /// values alone.
    /// </summary>
#pragma warning disable CS8524
    private static Crossing CrossingOf(Scope scope) => scope.Kind switch
    {
        SymbolTable.ScopeKind.FunctionLike => Crossing.Body,
        SymbolTable.ScopeKind.Block => scope.IsComprehensionBody ? Crossing.Body : Crossing.None,
        SymbolTable.ScopeKind.TypeBody => Crossing.TypeBody,
        SymbolTable.ScopeKind.InitializerHost => Crossing.None,
        SymbolTable.ScopeKind.Transparent => Crossing.None,
        SymbolTable.ScopeKind.Module => Crossing.None,
        null => Crossing.None,
    };
#pragma warning restore CS8524

    /// <summary>
    /// Whether this comprehension scope's body is being checked: everything of it after its first
    /// iterable, which python evaluates in a function scope of its own, so a class body's names are not
    /// visible there by bare name (plan-777361 D4, N1). Set once, by <see cref="BeginComprehensionBody"/>.
    /// </summary>
    internal bool IsComprehensionBody { get; private set; }

    /// <summary>
    /// Marks this comprehension scope's body as begun: called once its first iterable has been checked,
    /// so the iterable reads the scope the comprehension stands in and the rest of it reads past a type
    /// body as a function body does (<see cref="CrossingOf"/>).
    /// </summary>
    internal void BeginComprehensionBody() => IsComprehensionBody = true;

    public bool Contains(string name)
    {
        return _symbols.ContainsKey(name);
    }

    private Dictionary<string, N6Declaration>? _n6Declarations;

    /// <summary>
    /// Records this function scope's N6 status for one name (plan-074752 D2, R-RK): <c>global</c> or
    /// <c>nonlocal</c>, decided once before the body is checked. Written only by
    /// <c>TypeChecker.DeclareN6Names</c>; a scope that is not function-like holds none.
    /// </summary>
    internal void RecordN6Declaration(N6Declaration declaration)
        => (_n6Declarations ??= new Dictionary<string, N6Declaration>(StringComparer.Ordinal))[declaration.Name] = declaration;

    /// <summary>
    /// This function scope's N6 status of <paramref name="name"/>, or null when the function declares
    /// it neither <c>global</c> nor <c>nonlocal</c>. The ONE map every use of the name in the
    /// function asks (D2's predicate): the read arm and the store seam alike.
    /// </summary>
    internal N6Declaration? LookupN6Declaration(string name)
        => _n6Declarations != null && _n6Declarations.TryGetValue(name, out var declaration) ? declaration : null;

    private Dictionary<string, ImportBinding>? _importBindings;

    /// <summary>
    /// Records that an import bound <paramref name="name"/> in THIS scope (#2359). Written only by
    /// <see cref="ImportResolver.BindImportName"/>; see <see cref="ImportBinding"/>.
    /// </summary>
    internal void RecordImportBinding(string name, ImportBinding binding)
        => (_importBindings ??= new Dictionary<string, ImportBinding>(StringComparer.Ordinal))[name] = binding;

    /// <summary>The import that bound <paramref name="name"/> in THIS scope, or null when no import did.</summary>
    internal ImportBinding? LookupImportBinding(string name)
        => _importBindings != null && _importBindings.TryGetValue(name, out var binding) ? binding : null;

    private Dictionary<string, ImportBinding>? _takenOverStarBindings;

    /// <summary>
    /// Records the first star import that exported <paramref name="name"/> while a module variable of
    /// this file held it (plan-777361 D1): the variable keeps the name, and the star binds nothing, as
    /// a takeover of a star-bound name left it before module variables were declared ahead of imports.
    /// A later explicit import of the name is judged against this record, as it was against the star's
    /// binding. Written only by <see cref="ImportResolver.BindImportName"/>.
    /// </summary>
    internal void RecordTakenOverStarBinding(string name, ImportBinding binding)
        => (_takenOverStarBindings ??= new Dictionary<string, ImportBinding>(StringComparer.Ordinal))
            .TryAdd(name, binding);

    /// <summary>The star import a module variable of this file took <paramref name="name"/> over from, or null.</summary>
    internal ImportBinding? LookupTakenOverStarBinding(string name)
        => _takenOverStarBindings != null && _takenOverStarBindings.TryGetValue(name, out var binding) ? binding : null;

    private Dictionary<string, ImportBinding>? _refusedImportBindings;

    /// <summary>
    /// Records an explicit import of <paramref name="name"/> that THIS scope refused because the name was already bound
    /// (SPY0204 at the import). A module-level declaration that holds the name is then a redeclaration of an import
    /// (R-LJ; plan-777361 D6): a load-time read of the name is answered by that refusal alone. Written only by
    /// <see cref="ImportResolver.BindImportName"/>.
    /// </summary>
    internal void RecordRefusedImportBinding(string name, ImportBinding binding)
        => (_refusedImportBindings ??= new Dictionary<string, ImportBinding>(StringComparer.Ordinal)).TryAdd(name, binding);

    /// <summary>The explicit import of <paramref name="name"/> this scope refused, or null when none was refused.</summary>
    internal ImportBinding? LookupRefusedImportBinding(string name)
        => _refusedImportBindings != null && _refusedImportBindings.TryGetValue(name, out var binding) ? binding : null;

    /// <summary>
    /// Replaces the binding that <paramref name="previous"/> occupies, in this scope or a parent
    /// scope, with <paramref name="updated"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>No production caller since #1491.</b> The type checker used to replace a function's
    /// binding here when it wrote the checked return type; it now mutates the symbol in place
    /// (<c>TypeChecker.Definitions.UpdateFunctionSymbol</c>), because a replacement is a SECOND
    /// representation of one declaration and every other scope holding the pre-update reference —
    /// an importing module's, above all — went on reading the old one. The method and its guard
    /// (<c>ScopeUpdateShadowingTests</c>) stay because the hazard below belongs to any future
    /// attempt to reintroduce a replacement, and that is exactly when it would be rediscovered.
    /// </para>
    /// <para>
    /// The walk stops at the first scope holding the name, so it used to overwrite whatever
    /// binding that was. Return types are resolved with the function's OWN scope pushed and its
    /// parameters already registered, so <c>def month(month: int)</c> found the PARAMETER
    /// <c>month</c> and replaced it with the function symbol: every later read of <c>month</c> in
    /// the body typed as <c>(int) -&gt; None</c>, and a correct program was refused
    /// (SPY0220/SPY0222, #1393). The same overwrite reached one scope further out for a method —
    /// <c>class C: def month(self, month: int)</c> — where it could replace a module-level
    /// <c>month</c> with the method's symbol.
    /// </para>
    /// <para>
    /// So the replacement happens only where <paramref name="previous"/> ITSELF is bound —
    /// reference identity, which <see cref="Symbol"/> overrides record equality to provide. Matching
    /// on the name plus <see cref="Symbol.Kind"/> instead is not enough, and the difference is
    /// measurable: a method's symbol comes from <c>TypeSymbol.Methods</c> and is in no scope at all,
    /// so a kind match sends <c>class C: def month(...)</c> past its own parameter and into the
    /// module scope, where it replaces a module-level <c>def month</c> with the method — the same
    /// overwrite, one scope further out.
    /// </para>
    /// </remarks>
    public bool Update(Symbol previous, Symbol updated)
    {
        if (_symbols.TryGetValue(updated.Name, out var occupant)
            && ReferenceEquals(occupant, previous))
        {
            _symbols[updated.Name] = updated;
            return true;
        }

        if (_parent != null)
        {
            return _parent.Update(previous, updated);
        }

        return false;
    }

    public void DefineFunctionOverloads(string name, List<FunctionSymbol> overloads)
    {
        _functionOverloads[name] = overloads;
    }

    public List<FunctionSymbol>? LookupFunctionOverloads(string name, bool searchParent = true)
    {
        if (_functionOverloads.TryGetValue(name, out var overloads))
            return overloads;

        if (searchParent && _parent != null)
            return _parent.LookupFunctionOverloads(name, searchParent);

        return null;
    }

    public IEnumerable<Symbol> GetAllSymbols()
    {
        return _symbols.Values;
    }

    public IEnumerable<(string Name, List<FunctionSymbol> Overloads)> GetAllFunctionOverloads()
    {
        foreach (var (name, overloads) in _functionOverloads)
        {
            yield return (name, overloads);
        }
    }

    /// <summary>
    /// Removes a symbol from this scope or a parent scope.
    /// Used during incremental compilation to invalidate stale cached symbols.
    /// </summary>
    public bool Remove(string name)
    {
        if (_symbols.ContainsKey(name))
        {
            _symbols.Remove(name);
            _importBindings?.Remove(name);
            return true;
        }

        if (_parent != null)
        {
            return _parent.Remove(name);
        }

        return false;
    }
}
