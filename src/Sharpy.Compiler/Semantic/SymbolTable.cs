using Sharpy.Compiler.Semantic.Registry;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// Manages all scopes and symbols during semantic analysis
/// </summary>
// TODO(#610): SymbolTable uses non-concurrent Dictionary and Stack, making it
// unsuitable for concurrent access. The parallel compilation design
// (docs/design/parallel-compilation.md) creates per-file instances during name
// resolution, then merges into a read-only GlobalSymbolTable for parallel type
// checking.
public class SymbolTable : IGlobalSymbolTable
{
    private readonly Stack<Scope> _scopeStack = new();
    private readonly Scope _globalScope;
    private readonly BuiltinRegistry _builtins;
    private readonly Dictionary<string, Scope> _moduleScopes = new();
    private int _nextScopeId;
    private int _nextBindingSequence;
    private readonly Dictionary<int, Scope> _scopesById = new();

    // One ledger per function-like scope, created structurally in EnterScope so no owner kind can
    // be forgotten (#1560 C1: methods, constructors, accessors, lambdas, nested defs, pre-passes all
    // arrive through the same call). The owner stack restores _currentFunctionScopeId on exit, so a
    // binding after a lambda or nested def lands in the ENCLOSING function's ledger again.
    private readonly Dictionary<int, LocalBindingLedger> _functionLedgers = new();
    private readonly Stack<int> _functionOwnerStack = new();
    private int _currentFunctionScopeId = -1;

    /// <summary>
    /// Names bound by a <c>from M import *</c> that displace a builtin, mapped to the module they
    /// came from. Recorded here rather than reported at the import, because the collision is an
    /// error only where the name is actually USED — C#'s CS0104 rule (#1324).
    /// </summary>
    /// <remarks>
    /// Deliberately not populated for an explicit <c>from M import sum</c>: naming the symbol is
    /// the statement of intent that makes the rebinding unambiguous, exactly as a C# <c>using
    /// Foo = A.B;</c> alias resolves what two bare <c>using</c>s could not. Both star-import
    /// binding paths write here — the single-file resolver and the project compiler — because a
    /// library and its consumer are two files and only the second path runs for them.
    /// </remarks>
    public Dictionary<string, string> AmbiguousGlobImports { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Tracks variables that were declared inside a now-exited block scope but are
    /// no longer visible in any active outer scope. Populated by <see cref="ExitScope"/>
    /// for block-like scopes (if, for, while, try, with, except, match, comprehension).
    /// Used to enhance SPY0200 "Undefined identifier" diagnostics with a hint that the
    /// variable was block-scoped (unlike Python, where for-loop and except variables
    /// leak into the enclosing function).
    ///
    /// Cleared when entering a new function-like scope so that exited variables from
    /// one function aren't surfaced as suggestions in a sibling/nested function.
    /// </summary>
    private readonly Dictionary<string, (string BlockType, int Line)> _exitedVariables = new();

    internal SymbolTable(BuiltinRegistry builtins)
    {
        _builtins = builtins;
        _globalScope = new Scope("global", null, _nextScopeId++);
        _scopeStack.Push(_globalScope);

        // Populate global scope with builtins
        PopulateBuiltins();
    }

    private void PopulateBuiltins()
    {
        // Add builtin types. When the registry deduplicates CLR-type aliases (e.g. int32 → int),
        // the alias entry's TypeSymbol.Name differs from its key. Define uses symbol.Name,
        // so aliases need DefineAs to register under their own spelling.
        var typeNames = new HashSet<string>();
        foreach (var (name, typeSymbol) in _builtins.GetAllTypes())
        {
            if (typeSymbol.Name == name)
                _globalScope.Define(typeSymbol);
            else
                _globalScope.DefineAs(name, typeSymbol);
            typeNames.Add(name);
        }

        // Add builtin functions (only add one symbol per function name, overload resolution happens later)
        // For functions with multiple overloads, only the first overload is added to the global scope.
        // The TypeChecker uses BuiltinRegistry.GetFunctionOverloads() for proper overload resolution.
        // Skip functions that have the same name as types (e.g., int(), str(), bool()) - these are
        // handled by TypeChecker which routes primitive type "constructor" calls to builtin function overloads.
        var addedFunctions = new HashSet<string>();
        foreach (var (name, funcSymbol) in _builtins.GetAllFunctions())
        {
            if (!addedFunctions.Contains(name) && !typeNames.Contains(name))
            {
                _globalScope.Define(funcSymbol);
                addedFunctions.Add(name);
            }
        }
    }

    public void EnterScope(string name)
    {
        if (OwnsLedger(name))
        {
            _exitedVariables.Clear();
        }

        var scopeId = _nextScopeId++;
        var newScope = new Scope(name, CurrentScope, scopeId);
        _scopesById[scopeId] = newScope;
        _scopeStack.Push(newScope);

        if (OwnsLedger(name))
        {
            _functionLedgers[scopeId] = new LocalBindingLedger(scopeId, name, _currentFunctionScopeId);
            _functionOwnerStack.Push(scopeId);
            _currentFunctionScopeId = scopeId;
        }
    }

    /// <summary>
    /// Enter (or re-enter) a per-module scope that is a direct child of the global scope.
    /// Module scopes isolate per-file declarations so that same-named types in different
    /// modules don't collide. The scope is lazily created on first call and reused on
    /// subsequent calls for the same module name.
    /// </summary>
    public void EnterModuleScope(string moduleName)
    {
        if (CurrentScope != _globalScope)
        {
            throw new InvalidOperationException(
                $"EnterModuleScope must be called from the global scope, but current scope is '{CurrentScope.Name}'");
        }

        if (!_moduleScopes.TryGetValue(moduleName, out var moduleScope))
        {
            moduleScope = new Scope($"module:{moduleName}", _globalScope, _nextScopeId++);
            _moduleScopes[moduleName] = moduleScope;
            _scopesById[moduleScope.Id] = moduleScope;
        }

        // Exited-variable tracking is per-function within a module — clear when
        // crossing a module boundary so hints don't leak between modules.
        _exitedVariables.Clear();

        _scopeStack.Push(moduleScope);
    }

    /// <summary>
    /// Returns the module scope for the given module name, or null if it hasn't been created yet.
    /// </summary>
    public Scope? GetModuleScope(string moduleName)
    {
        return _moduleScopes.GetValueOrDefault(moduleName);
    }

    /// <summary>
    /// The names of every module scope created so far, so a whole-program pass can visit each
    /// module's declarations WITH that scope entered — a name written in a module resolves only
    /// from inside it (#1717: the closure gate skipped every instantiation naming a user type
    /// while it looked them up from the global scope).
    /// </summary>
    public IReadOnlyList<string> GetModuleScopeNames() => _moduleScopes.Keys.ToList();

    public void ExitScope()
    {
        if (_scopeStack.Count <= 1)
        {
            throw new InvalidOperationException("Cannot exit global scope");
        }

        // Before popping, record any block-scoped variables that are about to go
        // out of view. This powers enhanced SPY0200 diagnostics that explain to
        // Python developers why a `for` / `if` / `with` / comprehension variable
        // is unreachable outside its block in Sharpy.
        var scope = _scopeStack.Peek();
        var blockType = GetBlockTypeFromScopeName(scope.Name);
        if (blockType != null)
        {
            var parent = scope.Parent;
            foreach (var symbol in scope.GetAllSymbols())
            {
                if (symbol is not VariableSymbol variable)
                    continue;
                if (variable.DeclarationLine is not int declLine)
                    continue;

                // Skip if a same-named symbol is still visible in an outer active
                // scope — in that case the identifier resolves successfully and
                // the hint would be misleading (false positive for shadowing).
                if (parent != null && parent.Lookup(symbol.Name) != null)
                    continue;

                // Last writer wins: the most recently exited block is the most
                // useful suggestion in the common single-block case.
                _exitedVariables[symbol.Name] = (blockType, declLine);
            }
        }

        _scopeStack.Pop();

        // Leaving a ledger-owning scope hands the ledger back to the enclosing owner. Without
        // this, every binding after a lambda or nested def went into the NESTED ledger, which
        // no allocation ever walked, and the emitter spelled those locals from nothing (#1560 C1).
        if (OwnsLedger(scope.Name))
        {
            _functionOwnerStack.Pop();
            _currentFunctionScopeId = _functionOwnerStack.Count > 0 ? _functionOwnerStack.Peek() : -1;
        }
    }

    /// <summary>
    /// Looks up a variable that was previously declared inside a now-exited
    /// block scope (if/for/while/try/with/except/match/comprehension) within
    /// the current function body. Used by <c>TypeChecker</c> to enhance the
    /// SPY0200 "Undefined identifier" diagnostic with an explanation of
    /// Sharpy's block-scoping rules for Python developers.
    /// </summary>
    public bool TryGetExitedVariable(string name, out string blockType, out int line)
    {
        if (_exitedVariables.TryGetValue(name, out var info))
        {
            blockType = info.BlockType;
            line = info.Line;
            return true;
        }

        blockType = string.Empty;
        line = 0;
        return false;
    }

    /// <summary>
    /// Maps internal scope names (used as <c>EnterScope</c> tags throughout the
    /// semantic pipeline) to the user-facing block-type label that appears in
    /// SPY0200 diagnostics. Returns <c>null</c> for non-block scopes (functions,
    /// classes, modules, etc.) which should not contribute to exited-variable tracking.
    /// </summary>
    private static string? GetBlockTypeFromScopeName(string scopeName)
    {
        return scopeName switch
        {
            HeaderScope => HeaderScope,
            "if-then" or "elif" or "if-else" => "if",
            "while-body" => "while",
            "for-body" => "for",
            "try" or "try-else" or "finally" => "try",
            "except" => "except",
            "with" => "with",
            "match-case" or "match-arm" => "match",
            "list-comprehension" or "set-comprehension"
                or "dict-comprehension" or "dict-spread-comprehension"
                or "generator-expression" => "comprehension",
            _ => null,
        };
    }

    /// <summary>
    /// What a scope name means to the walk. Every <c>EnterScope</c> literal in the semantic
    /// pipeline classifies into exactly one of these; <c>ScopeKindRosterTests</c> scans the
    /// literals and fails when one is unclassified, so a new scope family cannot silently pick up
    /// the behaviour of whichever arm happens not to match it.
    /// </summary>
    internal enum ScopeKind
    {
        /// <summary>A body that emits its own C# method body: it owns a
        /// <see cref="LocalBindingLedger"/>, and names outside it are read across a function
        /// boundary (#1786, R-Y).</summary>
        FunctionLike,

        /// <summary>A type declaration's body. Its variable members are invisible by bare name
        /// from inside a function-like scope nested in it.</summary>
        TypeBody,

        /// <summary>A statement block or comprehension: transparent to both rules, but its
        /// declarations go out of view when it exits.</summary>
        Block,

        /// <summary>The global scope or a per-file module scope.</summary>
        Module,

        /// <summary>A scope pushed only to hold type parameters for one resolution step
        /// (generic-type resolution, alias parameters, constraint resolution). It declares no
        /// variables and no C# body, so it is transparent to both rules.</summary>
        Transparent,

        /// <summary>
        /// A field, <c>@static</c> field or module-variable initializer's own expression-evaluation
        /// boundary. Owns a <see cref="LocalBindingLedger"/> like <see cref="FunctionLike"/> — a
        /// comprehension, generator, lambda or walrus inside the initializer needs somewhere to
        /// claim its locals (#1685) — but unlike <see cref="FunctionLike"/> it is TRANSPARENT to the
        /// R-Y bare-name-crossing rule: the initializer conceptually executes as part of its
        /// declaring type/module body's own top-level evaluation (Python: <c>class C: a = 1; b = a +
        /// 1</c> runs directly in the class namespace, not in a nested function), so a sibling
        /// class-body or module-level name stays reachable by bare name from inside it. A REAL
        /// function-like scope nested further in (a <c>lambda</c> written inside the initializer)
        /// still crosses normally — this scope only excuses its own boundary, not scopes nested past
        /// it. See <see cref="OwnsLedger"/>.
        /// </summary>
        InitializerHost,
    }

    /// <summary>
    /// Classifies a scope name, or returns null when the name belongs to no known family.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The single roster behind <see cref="IsFunctionLikeScope"/> and
    /// <see cref="IsClassLikeScope"/>. Unclassified returns null rather than falling into a
    /// default arm: production then treats the scope as neither function-like nor a type body
    /// (the pre-#1786 behaviour of an unrecognised name), and the roster guard — not a user's
    /// program — is what goes red.
    /// </para>
    /// <para>
    /// <b><c>interface-method:</c> is function-like.</b> An interface default method emits a C#
    /// method body with its own locals, which is the stated membership rule for this predicate
    /// (#1560 C1), so it owns a ledger like every other body. For R-Y itself the answer is inert
    /// today — an interface body declares no variables for a nested body to cross — which is why
    /// the plan recorded either answer as safe; the ledger contract decides it.
    /// </para>
    /// <para>
    /// <b><c>union:</c>, <c>interface:</c> and <c>delegate:</c> are type bodies</b> alongside
    /// <c>class:</c>/<c>struct:</c>. Only <c>class:</c>/<c>struct:</c> declare member variables
    /// today, so the other three are R-Y-inert; classifying them by what they are keeps the answer
    /// right if a union or interface ever gains a <c>const</c>, rather than silently binding it.
    /// </para>
    /// <para>
    /// <b><c>initializer:</c> is its own kind, not function-like.</b> A class field, <c>@static</c>
    /// field or module-variable initializer is checked directly in its declaring scope — a
    /// <c>TypeBody</c> or <c>Module</c> scope, neither of which owns a
    /// <see cref="LocalBindingLedger"/> — so a comprehension, generator, lambda or walrus inside
    /// the initializer expression had no owning scope to claim its locals, and the emitter crashed
    /// with SPY0909 (#1685). <see cref="TypeChecker"/> pushes an <c>initializer:{name}</c> scope
    /// around the initializer expression only when <see cref="IsInsideLedgerOwningScope"/> is false
    /// (an ordinary local variable's own initializer, even nested a few blocks into a function body,
    /// already has an owning ledger from the enclosing function and needs no extra scope). Classifying
    /// it <see cref="ScopeKind.FunctionLike"/> instead of <see cref="ScopeKind.InitializerHost"/>
    /// was tried first and broke sibling class-body/module const bare-name resolution
    /// (<c>class C: A: int = 1; B: int = A</c>) — <c>ResolveName</c> treated the initializer as a
    /// crossed function boundary and reported <c>A</c> undefined, matching the "not visible by bare
    /// name inside methods" diagnostic even though initializers are not methods; see
    /// <see cref="ScopeKind.InitializerHost"/> for the correct split. The pushed scope's
    /// <see cref="LocalBindingLedger"/> has no enclosing function
    /// (<see cref="LocalBindingLedger.ParentOwnerScopeId"/> is -1), so its locals are named as
    /// their own top-level "method" exactly like a module-level function's — the shape the
    /// emitter's hoist sink (a per-instance IIFE or flushed prologue) expects.
    /// </para>
    /// </remarks>
    internal static ScopeKind? ClassifyScope(string scopeName)
    {
        if (scopeName == "lambda"
            || scopeName.StartsWith("function:", StringComparison.Ordinal)
            || scopeName.StartsWith("pre-pass:", StringComparison.Ordinal)
            || scopeName.StartsWith("property:", StringComparison.Ordinal)
            || scopeName.StartsWith("event:", StringComparison.Ordinal)
            || scopeName.StartsWith("observer:", StringComparison.Ordinal)
            || scopeName.StartsWith("interface-method:", StringComparison.Ordinal))
        {
            return ScopeKind.FunctionLike;
        }

        if (scopeName.StartsWith("initializer:", StringComparison.Ordinal))
            return ScopeKind.InitializerHost;

        if (scopeName.StartsWith("class:", StringComparison.Ordinal)
            || scopeName.StartsWith("struct:", StringComparison.Ordinal)
            || scopeName.StartsWith("union:", StringComparison.Ordinal)
            || scopeName.StartsWith("interface:", StringComparison.Ordinal)
            || scopeName.StartsWith("delegate:", StringComparison.Ordinal))
        {
            return ScopeKind.TypeBody;
        }

        if (scopeName == "global" || scopeName.StartsWith("module:", StringComparison.Ordinal))
            return ScopeKind.Module;

        if (scopeName is "type-parameter-scope" or "type-alias-params" or "constraint-resolution")
            return ScopeKind.Transparent;

        return scopeName switch
        {
            HeaderScope or "if-then" or "elif" or "if-else"
                or "while-body" or "while-else"
                or "for-body" or "for-else"
                or "try" or "except" or "try-else" or "finally"
                or "with" or "defer"
                or "match-case" or "match-arm"
                or "list-comprehension" or "set-comprehension"
                or "dict-comprehension" or "dict-spread-comprehension"
                or "generator-expression" => ScopeKind.Block,
            _ => null,
        };
    }

    /// <summary>
    /// Returns true if the scope name represents a function-like boundary — a function or method
    /// body, a lambda, a property/event accessor, a property observer, an interface default
    /// method, or the type-checker's signature pre-pass. Crossing such a boundary invalidates
    /// exited-variable tracking from the prior function, makes class-body names invisible by bare
    /// name (#1786, R-Y), and every such scope owns a <see cref="LocalBindingLedger"/>. This is
    /// the ONE predicate that decides all three FOR A REAL FUNCTION BODY; a new scope-name family
    /// that emits its own C# method body is added to <see cref="ClassifyScope"/>, nowhere else.
    /// <see cref="ScopeKind.InitializerHost"/> deliberately does NOT answer true here — it owns a
    /// ledger (see <see cref="OwnsLedger"/>) without being an R-Y crossing, since an initializer is
    /// not a method.
    /// </summary>
    internal static bool IsFunctionLikeScope(string scopeName)
        => ClassifyScope(scopeName) == ScopeKind.FunctionLike;

    /// <summary>
    /// Returns true if the scope name owns a <see cref="LocalBindingLedger"/> — a
    /// <see cref="ScopeKind.FunctionLike"/> scope (which is ALSO an R-Y crossing, see
    /// <see cref="IsFunctionLikeScope"/>) or a <see cref="ScopeKind.InitializerHost"/> scope (which
    /// is not). <see cref="EnterScope"/>, <see cref="ExitScope"/> and <see cref="Define"/> use this
    /// — not <see cref="IsFunctionLikeScope"/> — to decide ledger creation/attribution, so an
    /// initializer's comprehension/lambda/walrus locals get a home without the initializer itself
    /// becoming opaque to its own declaring type/module body's bare names (#1685).
    /// </summary>
    internal static bool OwnsLedger(string scopeName)
        => ClassifyScope(scopeName) is ScopeKind.FunctionLike or ScopeKind.InitializerHost;

    /// <summary>
    /// Returns true if the scope name represents a type declaration's body — the kind of scope
    /// whose member variables are invisible by bare name inside function bodies (Python's
    /// class-scope rule: methods cannot see class-body names without <c>self.</c> or
    /// <c>ClassName.</c>).
    /// </summary>
    internal static bool IsClassLikeScope(string scopeName)
        => ClassifyScope(scopeName) == ScopeKind.TypeBody;

    /// <summary>
    /// True for the function-like scope names whose C# body has the implicit <c>value</c>
    /// parameter in scope: property <c>set</c>/<c>init</c> accessors, event <c>add</c>/<c>remove</c>
    /// accessors, and property observers (emitted inside the setter). Getters are excluded: a
    /// C# getter declares no <c>value</c>.
    /// </summary>
    internal static bool ScopeReservesImplicitValue(string scopeName)
    {
        if (scopeName.StartsWith("event:", StringComparison.Ordinal)
            || scopeName.StartsWith("observer:", StringComparison.Ordinal))
            return true;

        return scopeName.StartsWith("property:", StringComparison.Ordinal)
            && (scopeName.EndsWith(":Set", StringComparison.Ordinal)
                || scopeName.EndsWith(":Init", StringComparison.Ordinal));
    }

    /// <summary>
    /// True when the current position already has an owning <see cref="LocalBindingLedger"/> —
    /// not merely when <see cref="CurrentScope"/> itself is function-like, but when any ENCLOSING
    /// scope is (a nested <c>if</c>/<c>for</c>/<c>while</c> block inside a function body still
    /// counts, since <see cref="Define"/> attributes to <c>_currentFunctionScopeId</c> regardless
    /// of how many transparent block scopes sit between it and <see cref="CurrentScope"/>).
    /// <see cref="TypeChecker.CheckVariableDeclaration"/> reads this to decide whether a class
    /// field, <c>@static</c> field or module-variable initializer needs its own
    /// <c>initializer:</c> scope (#1685): such a declaration is checked directly in a
    /// <see cref="ScopeKind.TypeBody"/> or <see cref="ScopeKind.Module"/> scope, neither of which
    /// owns a ledger, so a comprehension/generator/lambda/walrus local in the initializer
    /// expression had nowhere to be named. An ordinary local variable's own initializer already
    /// has one — from the enclosing function — and needs no extra scope.
    /// </summary>
    internal bool IsInsideLedgerOwningScope => _currentFunctionScopeId >= 0;

    /// <summary>
    /// The scope around a whole statement or match expression whose header holds a keyword walrus: the name lives in
    /// that construct (R-UC, #1974). No other binding the header makes belongs to it (<see cref="DefineInBlock"/>).
    /// </summary>
    internal const string HeaderScope = "header";

    public void Define(Symbol symbol) => Define(symbol, CurrentScope);

    /// <summary>
    /// Defines a name that a bare walrus or an inline <c>out</c> binds: in the enclosing block, past every open
    /// <see cref="HeaderScope"/>, except one that holds the name already, where this is its next version.
    /// </summary>
    internal void DefineInBlock(Symbol symbol)
    {
        var scope = CurrentScope;
        while (scope.Name == HeaderScope && !scope.Contains(symbol.Name))
            scope = scope.Parent!;
        Define(symbol, scope);
    }

    /// <summary>What the names mean now in each scope that <see cref="DefineInBlock"/> may define in.</summary>
    internal IReadOnlyList<(Scope Scope, IReadOnlyDictionary<string, Symbol> Names)> NamesOfBlock()
    {
        var names = new List<(Scope, IReadOnlyDictionary<string, Symbol>)>();
        var scope = CurrentScope;
        names.Add((scope, scope.CopyOfNames()));
        while (scope.Name == HeaderScope)
        {
            scope = scope.Parent!;
            names.Add((scope, scope.CopyOfNames()));
        }

        return names;
    }

    /// <summary>
    /// Runs <paramref name="check"/> with every name meaning what it did when <paramref name="before"/> was taken
    /// (<see cref="NamesOfBlock"/>), then brings back what was defined since. A name that meant nothing then, or that the check
    /// stores (<paramref name="stored"/>), stays in view unless <paramref name="introduced"/> by a keyword: two bare stores
    /// make one variable. Nothing is a new binding.
    /// </summary>
    internal T AsOf<T>(IReadOnlyList<(Scope Scope, IReadOnlyDictionary<string, Symbol> Names)> before,
        IEnumerable<string> introduced, IEnumerable<(string Name, bool IsEscaped)> stored, Func<T> check)
    {
        var since = before.SelectMany(static block => block.Scope.CopyOfNames()
                .Select(now => (block.Scope, Name: now.Key, Was: block.Names.GetValueOrDefault(now.Key), Now: now.Value)))
            .Where(static name => !ReferenceEquals(name.Was, name.Now)).ToList();
        foreach (var (scope, name, was, _) in since)
        {
            if (was == null)
                scope.Remove(name);
            else
                scope.DefineAs(name, was);
        }

        foreach (var (scope, name, was, now) in since)
        {
            // A store of the same spelling is one of what the container made, unless it is one of what was there.
            var isEscaped = (now as VariableSymbol)?.IsNameBacktickEscaped ?? false;
            var shared = stored.Contains((name, isEscaped)) && (was as VariableSymbol)?.IsNameBacktickEscaped != isEscaped;
            if (!introduced.Contains(name) && (shared || (was == null && Lookup(name) == null)))
                scope.DefineAs(name, now);
        }

        var result = check();
        foreach (var (scope, name, was, now) in since)
        {
            // An escaped name and a bare one are two variables in one place, which the one that was checked last keeps.
            if (scope.Lookup(name, searchParent: false) is VariableSymbol checkedLast && !ReferenceEquals(checkedLast, was)
                && now is VariableSymbol variable && variable.IsNameBacktickEscaped != checkedLast.IsNameBacktickEscaped)
                continue;
            scope.DefineAs(name, now);
        }

        return result;
    }

    private void Define(Symbol symbol, Scope scope)
    {
        scope.Define(symbol);
        RecordAliasDeclaringScope(symbol);

        if (_currentFunctionScopeId >= 0
            && _functionLedgers.TryGetValue(_currentFunctionScopeId, out var ledger))
        {
            ledger.Append(symbol, scope.Id, _nextBindingSequence++);
        }
    }

    /// <summary>
    /// Define a symbol only if it doesn't already exist in the current scope.
    /// Returns true if the symbol was defined, false if it already exists.
    /// </summary>
    public bool TryDefine(Symbol symbol)
    {
        if (CurrentScope.Contains(symbol.Name))
            return false;
        CurrentScope.Define(symbol);
        RecordAliasDeclaringScope(symbol);
        return true;
    }

    /// <summary>
    /// The scope each type alias was first defined in: where it is declared (D10, plan-777361). A later
    /// definition of the same symbol elsewhere — an import binding it into an importer's scope — is not
    /// its declaration and does not move it.
    /// </summary>
    private readonly Dictionary<TypeAliasSymbol, Scope> _aliasDeclaringScopes = new(ReferenceEqualityComparer.Instance);

    private void RecordAliasDeclaringScope(Symbol symbol)
    {
        if (symbol is TypeAliasSymbol alias)
            _aliasDeclaringScopes.TryAdd(alias, CurrentScope);
    }

    /// <summary>
    /// The scope <paramref name="alias"/> is declared in, or null for an alias this table never
    /// defined (one restored from a cache, or another table's).
    /// </summary>
    internal Scope? DeclaringScopeOf(TypeAliasSymbol alias)
        => _aliasDeclaringScopes.TryGetValue(alias, out var scope) ? scope : null;

    public Symbol? Lookup(string name, bool searchParents = true)
    {
        return searchParents
            ? Resolve(name).Bound
            : CurrentScope.Lookup(name, searchParent: false);
    }

    /// <summary>
    /// Resolves a bare name from the current scope through the ONE walk
    /// (<see cref="Scope.ResolveName"/>), reporting both the binding and any class-body member the
    /// walk passed without binding (#1786, R-Y). <see cref="Lookup"/> returns the binding half, so
    /// every existing caller inherits the rule; the diagnostic arms read the crossing half. Both are
    /// the EVALUATED read (<see cref="NameUse.Value"/>); an annotation resolves through
    /// <see cref="LookupAs"/> with <see cref="NameUse.Annotation"/>.
    /// </summary>
    public NameResolution Resolve(string name)
        => CurrentScope.ResolveName(name, fromFunctionLikeContext: false, NameUse.Value);

    /// <summary>
    /// The binding of a bare name read as <paramref name="use"/> states (<see cref="NameUse"/>): the
    /// type resolver's entry, which resolves an annotation and an evaluated type spelling alike
    /// (lead ruling (i) on plan-777361 T5).
    /// </summary>
    internal Symbol? LookupAs(string name, NameUse use)
        => CurrentScope.ResolveName(name, fromFunctionLikeContext: false, use).Bound;

    /// <summary>
    /// Resolves the enclosing SIGNATURE's expressions — a parameter default — in the scope that
    /// declares the function, exactly as C# does: <c>class C { const int K = 1; void M(int x = K) }</c>
    /// binds <c>K</c> in the class body while <c>M</c>'s body cannot see it bare (#1786, R-Y; the
    /// signature-position axis plan-4e3055 added, which plan-202526's <c>ClassConstRef</c> cell
    /// consumes). Expressed by resolving in the declaring scope rather than by a lookup mode, so the
    /// walk stays a pure function of the chain and a name in a default is subject to exactly the
    /// rules of the place C# evaluates it: an earlier parameter is NOT in scope there (Python agrees
    /// — defaults evaluate in the enclosing scope), and a class member IS.
    /// </summary>
    /// <param name="enabled">
    /// When false the call is a no-op, so a caller with a per-case answer — a LATE-bound parameter
    /// default is evaluated in the body, not in the signature — stays one expression rather than
    /// two branches around the same block.
    /// </param>
    internal ScopeSuspension ResolveInDeclaringScope(bool enabled = true) => new(this, enabled);

    /// <summary>
    /// The token returned by <see cref="ResolveInDeclaringScope"/>. Restores the suspended scope on
    /// dispose. Never suspends the last scope — the global scope has no enclosing scope to fall
    /// back to.
    /// </summary>
    internal readonly struct ScopeSuspension : IDisposable
    {
        private readonly SymbolTable? _table;
        private readonly Scope? _suspended;

        internal ScopeSuspension(SymbolTable table, bool enabled)
        {
            if (!enabled || table._scopeStack.Count <= 1)
            {
                _table = null;
                _suspended = null;
                return;
            }

            _table = table;
            _suspended = table._scopeStack.Pop();
        }

        public void Dispose()
        {
            if (_table != null && _suspended != null)
                _table._scopeStack.Push(_suspended);
        }
    }

    /// <summary>
    /// Makes <paramref name="declaringScope"/> — a module scope — the current scope with nothing
    /// pushed above it and no enclosing function ledger, as it is when the module's own statements
    /// are checked, until the token is disposed, which restores the stack, the ledger owner and the
    /// exited-variable hints exactly (plan-777361 D2). The checker infers a module-level or
    /// type-level value at its first read in its own declaration's scope state, wherever the read
    /// stands.
    /// </summary>
    internal DeclarationScope EnterDeclarationScope(Scope declaringScope) => new(this, declaringScope);

    /// <summary>The token <see cref="EnterDeclarationScope"/> returns.</summary>
    internal readonly struct DeclarationScope : IDisposable
    {
        private readonly SymbolTable _table;
        private readonly Scope[] _stack;
        private readonly int[] _owners;
        private readonly int _currentOwner;
        private readonly KeyValuePair<string, (string BlockType, int Line)>[] _exited;

        internal DeclarationScope(SymbolTable table, Scope declaringScope)
        {
            _table = table;
            _stack = table._scopeStack.ToArray();
            _owners = table._functionOwnerStack.ToArray();
            _currentOwner = table._currentFunctionScopeId;
            _exited = table._exitedVariables.ToArray();

            var chain = new Stack<Scope>();
            for (var scope = declaringScope; scope != null; scope = scope.Parent)
                chain.Push(scope);
            table._scopeStack.Clear();
            foreach (var scope in chain)
                table._scopeStack.Push(scope);
            table._functionOwnerStack.Clear();
            table._currentFunctionScopeId = -1;
            table._exitedVariables.Clear();
        }

        public void Dispose()
        {
            // Stack.ToArray lists the top first, so the restore pushes from the bottom.
            _table._scopeStack.Clear();
            for (int i = _stack.Length - 1; i >= 0; i--)
                _table._scopeStack.Push(_stack[i]);
            _table._functionOwnerStack.Clear();
            for (int i = _owners.Length - 1; i >= 0; i--)
                _table._functionOwnerStack.Push(_owners[i]);
            _table._currentFunctionScopeId = _currentOwner;
            _table._exitedVariables.Clear();
            foreach (var (name, info) in _exited)
                _table._exitedVariables[name] = info;
        }
    }

    /// <summary>
    /// Makes <paramref name="scope"/> — one already exited, its symbols and parent chain intact —
    /// the current scope until the token is disposed, so a name is resolved where it was written
    /// once everything that scope declares exists (D10: an alias's target is judged in the scope the
    /// alias is declared in, after its later siblings are declared). Owns no ledger and records no
    /// exited variable: nothing is defined in it.
    /// </summary>
    internal ScopeReentry ReenterScope(Scope scope) => new(this, scope);

    /// <summary>The token returned by <see cref="ReenterScope"/>: pops the re-entered scope on dispose.</summary>
    internal readonly struct ScopeReentry : IDisposable
    {
        private readonly SymbolTable _table;
        private readonly Scope _scope;

        internal ScopeReentry(SymbolTable table, Scope scope)
        {
            _table = table;
            _scope = scope;
            table._scopeStack.Push(scope);
        }

        public void Dispose()
        {
            if (!ReferenceEquals(_table._scopeStack.Peek(), _scope))
                throw new InvalidOperationException($"The re-entered scope '{_scope.Name}' is not the current scope");
            _table._scopeStack.Pop();
        }
    }

    public TypeSymbol? LookupType(string name)
    {
        return Lookup(name) as TypeSymbol;
    }

    public FunctionSymbol? LookupFunction(string name)
    {
        return Lookup(name) as FunctionSymbol;
    }

    public VariableSymbol? LookupVariable(string name)
    {
        return Lookup(name) as VariableSymbol;
    }

    public TypeAliasSymbol? LookupTypeAlias(string name)
    {
        return Lookup(name) as TypeAliasSymbol;
    }

    /// <summary>
    /// Case-insensitive symbol lookup, used for Python-style names that don't match
    /// CLR PascalCase conventions (e.g., "defaultdict" → "DefaultDict").
    /// </summary>
    public Symbol? LookupCaseInsensitive(string name)
    {
        foreach (var symbol in _globalScope.GetAllSymbols())
        {
            if (string.Equals(symbol.Name, name, StringComparison.OrdinalIgnoreCase))
                return symbol;
        }
        return null;
    }

    /// <summary>
    /// Defines function overloads for a given name in the current scope.
    /// Used when from-importing overloaded functions (e.g., from os.path import join).
    /// </summary>
    public void DefineFunctionOverloads(string name, List<FunctionSymbol> overloads)
    {
        CurrentScope.DefineFunctionOverloads(name, overloads);
    }

    /// <summary>
    /// Looks up function overloads by name, walking the scope chain.
    /// Returns null if no overloads are registered for the given name.
    /// </summary>
    public List<FunctionSymbol>? LookupFunctionOverloads(string name)
    {
        return CurrentScope.LookupFunctionOverloads(name);
    }

    public Scope CurrentScope => _scopeStack.Peek();

    /// <summary>
    /// Marks the current scope — a comprehension's, its first iterable just checked — as reading its body
    /// from here on: a class body's names are not visible by bare name there (plan-777361 D4, N1;
    /// <see cref="Scope.BeginComprehensionBody"/>).
    /// </summary>
    internal void BeginComprehensionBody()
    {
        System.Diagnostics.Debug.Assert(
            GetBlockTypeFromScopeName(CurrentScope.Name) == "comprehension",
            "only a comprehension's scope has a body that begins after its first iterable");
        CurrentScope.BeginComprehensionBody();
    }

    public Scope GlobalScope => _globalScope;
    public int ScopeDepth => _scopeStack.Count;
    internal BuiltinRegistry BuiltinRegistry => _builtins;

    /// <summary>
    /// Looks up a symbol by name, searching all module scopes (and their parents).
    /// Used when the current scope is the global scope but symbols may be in module scopes.
    /// Returns the first match found, or null if not found in any module scope.
    /// </summary>
    public Symbol? LookupInModuleScopes(string name)
    {
        foreach (var (_, scope) in _moduleScopes)
        {
            var symbol = scope.Lookup(name, searchParent: false);
            if (symbol != null)
                return symbol;
        }
        return null;
    }

    /// <summary>
    /// Returns all symbols from all module scopes (excluding the global scope).
    /// Used by LSP handlers and metrics that need to see all project symbols
    /// regardless of which module scope they're in.
    /// </summary>
    public IEnumerable<Symbol> GetAllModuleScopeSymbols()
    {
        foreach (var (_, scope) in _moduleScopes)
        {
            foreach (var symbol in scope.GetAllSymbols())
            {
                yield return symbol;
            }
        }
    }

    /// <summary>
    /// Collects all visible symbol names by walking the scope chain from the current scope
    /// up through all parent scopes. Used for "did you mean?" suggestions.
    /// </summary>
    public IEnumerable<string> GetVisibleSymbolNames() => GetVisibleSymbols().Select(s => s.Name).ToList();

    /// <summary>
    /// Collects all visible symbols by walking the scope chain from the current scope
    /// up through all parent scopes. Later definitions shadow earlier ones.
    /// Used for LSP completion and workspace symbol queries.
    /// </summary>
    public IEnumerable<Symbol> GetVisibleSymbols()
    {
        var seen = new HashSet<string>();
        var scope = CurrentScope;
        while (scope != null)
        {
            foreach (var symbol in scope.GetAllSymbols())
            {
                if (seen.Add(symbol.Name))
                    yield return symbol;
            }
            scope = scope.Parent;
        }
    }

    /// <summary>
    /// Returns all visible symbols filtered by type. Walks the scope chain
    /// from the current scope up through all parent scopes.
    /// Used for LSP completion with kind filtering.
    /// </summary>
    public IEnumerable<T> GetVisibleSymbolsOfKind<T>() where T : Symbol
    {
        foreach (var symbol in GetVisibleSymbols())
        {
            if (symbol is T typed)
                yield return typed;
        }
    }

    /// <summary>
    /// Removes a symbol from the scope chain.
    /// </summary>
    public bool Remove(string name)
    {
        return CurrentScope.Remove(name);
    }

    /// <summary>The ledger owned by the function-like scope with this id, or null.</summary>
    internal LocalBindingLedger? GetLedger(int functionScopeId)
        => _functionLedgers.GetValueOrDefault(functionScopeId);

    /// <summary>
    /// Every ledger of this table, keyed by owner scope id. The <see cref="LocalNameAllocator"/>
    /// walks all of them at <c>CodeGenInfoComputer.ComputeForModule</c>; there is no per-owner
    /// registration to forget.
    /// </summary>
    internal IReadOnlyDictionary<int, LocalBindingLedger> AllLedgers => _functionLedgers;

    /// <summary>The scope with this id, whether or not it is still on the stack.</summary>
    internal Scope? GetScope(int scopeId)
        => _scopesById.GetValueOrDefault(scopeId);

    /// <summary>
    /// Merges per-file symbol tables into a single unified table.
    /// Transfers symbol references (not copies) to preserve reference equality.
    /// </summary>
    /// <param name="perFileTables">Per-file tables with their module paths.</param>
    /// <param name="builtins">Builtin registry for the merged table.</param>
    /// <param name="diagnostics">Bag to report duplicate symbol errors.</param>
    /// <returns>A merged SymbolTable with all per-file symbols in their module scopes.</returns>
    internal static SymbolTable MergeFrom(
        IReadOnlyList<(string ModulePath, SymbolTable FileTable)> perFileTables,
        BuiltinRegistry builtins,
        Diagnostics.DiagnosticBag? diagnostics = null)
    {
        var merged = new SymbolTable(builtins);

        foreach (var (modulePath, fileTable) in perFileTables)
        {
            var fileModuleScope = fileTable.GetModuleScope(modulePath);
            if (fileModuleScope == null)
                continue;

            merged.EnterModuleScope(modulePath);
            try
            {
                foreach (var symbol in fileModuleScope.GetAllSymbols())
                {
                    if (!merged.TryDefine(symbol))
                    {
                        diagnostics?.AddError(
                            $"Duplicate definition '{symbol.Name}' across files",
                            symbol.DeclarationLine, symbol.DeclarationColumn,
                            code: Diagnostics.DiagnosticCodes.Semantic.DuplicateDefinition);
                    }
                }

                foreach (var (name, overloads) in fileModuleScope.GetAllFunctionOverloads())
                {
                    merged.DefineFunctionOverloads(name, overloads);
                }
            }
            finally
            {
                merged.ExitScope();
            }
        }

        return merged;
    }
}
