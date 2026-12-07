using System.Collections.Immutable;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// TypeChecker partial class: rule N6's declarations (docs/design/name-resolution.md; plan-074752 D2, R-RK).
/// </summary>
/// <remarks>
/// Before a function body is checked, its statements are walked once — blocks in, nested defs,
/// types and lambdas out — and each name a <c>global</c> / <c>nonlocal</c> statement declares gets
/// ONE status for the whole function (<see cref="N6Declaration"/>), held on the function's scope
/// (<see cref="Scope.LookupN6Declaration"/>). Every use of the name asks that map: the read arm
/// (<see cref="DeclarationGoverning"/>, through <c>LookupBySpelling</c>), the store predecessor
/// (<c>StatementStorePredecessor</c>) and the bare-store seam (<c>TryRefuseStore</c>), so a nearer
/// binding of the name never answers for a declared one. <c>global</c> names the module scope's
/// own binding or one an import binds (Q3); <c>nonlocal</c> names the nearest enclosing function
/// scope that binds the name, past one that does not. Every refusal of the declaration itself is
/// SPY0623 — or SPY0225 over a <c>const</c> or a <c>let</c>, as any write to them is ("Refuse now").
/// </remarks>
internal partial class TypeChecker
{
    /// <summary>
    /// The bindings a <c>let</c> declared (#1974): a store from a nested function never writes one,
    /// declared or not (SPY0225, plan-074752 D2). A chain member of one is a <c>let</c> too
    /// (<see cref="IsLetBinding"/> asks the root).
    /// </summary>
    private readonly HashSet<VariableSymbol> _letBindings = new(ReferenceEqualityComparer.Instance);

    private void RecordLetBinding(VariableSymbol symbol) => _letBindings.Add(symbol);

    /// <summary>
    /// Each function-like scope's own body, recorded at its entry (<see cref="DeclareN6Names"/>): R-SZ's later binding
    /// (<see cref="FindNonlocalBinding"/>) is read from the statements of an enclosing function the checker has not finished.
    /// </summary>
    private readonly Dictionary<Scope, ImmutableArray<Statement>> _n6FunctionBodies = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether <see cref="DeclareN6Names"/> has recorded any declaration in this module.</summary>
    private bool _anyN6Declarations;

    /// <summary>Whether D1's pre-pass found any <c>nonlocal</c> in the module (gates <see cref="N6NonlocalTargetsOf"/>).</summary>
    private bool _anyN6Nonlocal;

    /// <summary>
    /// The reads that stopped on a refused declaration (plan-4f7aad T9): a name whose <c>global</c> / <c>nonlocal</c>
    /// declaration was refused for naming no binding answers every consumer "refused, stop" — the read reports nothing
    /// (<c>CheckIdentifier</c>), the callee and lambda pre-inference bind nothing (<c>LookupBySpelling</c>), and a
    /// consumer that would report what the read could not type asks <see cref="ReadsRefusedN6Name"/> first.
    /// </summary>
    private readonly HashSet<Identifier> _refusedN6Reads = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether <paramref name="node"/> or a node under it is a read that stopped on a refused declaration.</summary>
    private bool ReadsRefusedN6Name(Node node)
    {
        if (_refusedN6Reads.Count == 0)
            return false;

        var stack = new Stack<Node>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current is Identifier id && _refusedN6Reads.Contains(id))
                return true;
            foreach (var child in current.GetChildNodes())
                stack.Push(child);
        }

        return false;
    }

    private bool IsLetBinding(VariableSymbol symbol) => _letBindings.Contains(_semanticInfo.GetRootBinding(symbol));

    /// <summary>
    /// The bindings some function or accessor body declares <c>global</c> / <c>nonlocal</c> (R-TA, plan-4f7aad D3), each
    /// the ROOT of its rebinding chain. A <c>global</c>'s module binding is entered from D1's pre-pass record
    /// (<see cref="RecordN6BodyDeclarations"/>), before the first narrowing flow and before any body is checked, so a
    /// reader spelled before the declaring function sees it; a <c>nonlocal</c>'s binding is entered when the declaring
    /// body's entry resolves it (<see cref="DeclareN6Names"/>), and a narrowed read asks at the read, where its symbol is
    /// known (<see cref="NarrowsBinding"/>).
    /// </summary>
    private readonly HashSet<VariableSymbol> _n6DeclaredBindings = new(ReferenceEqualityComparer.Instance);

    private void RecordN6DeclaredBinding(Symbol? target)
    {
        if (RootOf(target) is VariableSymbol root)
            _n6DeclaredBindings.Add(root);
    }

    /// <summary>The root of a variable's rebinding chain (<see cref="SemanticInfo.GetRootBinding"/>); any other symbol as it is.</summary>
    private Symbol? RootOf(Symbol? symbol) => symbol is VariableSymbol variable ? _semanticInfo.GetRootBinding(variable) : symbol;

    /// <summary>
    /// R-TA (plan-4f7aad D3): whether a narrowing — a statement-level flow fact, an expression route's or a match arm's
    /// context entry, a store under a <c>RemoveNone</c> fact, a store's rebinding read through its payload — may narrow
    /// <paramref name="symbol"/>. A binding any function declares <c>global</c> / <c>nonlocal</c> is never narrowed: a
    /// call can store through the declaration between the test and the read, so a read keeps the declared type. Asked of
    /// the binding the read or the store resolved (its chain root), never of a spelling. A symbol that is no variable, and
    /// a binding no function declares, narrows.
    /// </summary>
    private bool NarrowsBinding(Symbol? symbol)
        => (_n6DeclaredBindings.Count == 0 && _n6NonlocalTargetNames.Count == 0) || NarrowsRoot(RootOf(symbol));

    /// <summary><see cref="NarrowsBinding"/> of a chain root the caller already holds (null: no variable).</summary>
    private bool NarrowsRoot(Symbol? root) => root is not VariableSymbol variable
        || !(_n6DeclaredBindings.Contains(variable) || IsNestedNonlocalTarget(variable));

    /// <summary>
    /// Per function-like scope, the names a def nested in its body declares <c>nonlocal</c> and passes up to it
    /// (<see cref="N6NonlocalTargetsOf"/>), recorded at the body's entry (<see cref="DeclareN6Names"/>), before any
    /// statement of it is checked. A <c>nonlocal</c>'s binding joins <see cref="_n6DeclaredBindings"/> only when its
    /// declaring def is entered, which a reader spelled before that def (a sibling def, a loop body above it) precedes.
    /// </summary>
    private readonly Dictionary<Scope, HashSet<string>> _n6NonlocalTargetNames = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// R-TA for a <c>nonlocal</c> whose declaring def is checked after the reader: whether <paramref name="root"/> is bound
    /// in a function's own scope — the scope, on the reader's chain, its spelling resolves in — and a def nested in that
    /// function declares the name <c>nonlocal</c> (<see cref="_n6NonlocalTargetNames"/>). A binding of a block or a
    /// comprehension inside the function is not the one such a def names (a comprehension target never is; a closed
    /// block's binding is out of the def's view), and a <c>let</c> binding refuses every <c>nonlocal</c> over it.
    /// </summary>
    private bool IsNestedNonlocalTarget(VariableSymbol root)
    {
        if (_n6NonlocalTargetNames.Count == 0)
            return false;
        for (var scope = _symbolTable.CurrentScope; scope != null; scope = scope.Parent)
        {
            if (scope.Lookup(root.Name, searchParent: false) is not { } bound)
                continue;
            return ReferenceEquals(RootOf(bound), root) && scope.Kind == SymbolTable.ScopeKind.FunctionLike
                && !IsLetBinding(root) && _n6NonlocalTargetNames.TryGetValue(scope, out var names) && names.Contains(root.Name);
        }

        return false;
    }

    /// <summary>
    /// The names a def nested in <paramref name="body"/> (through defs only: a type body or a lambda ends the walk, as it
    /// ends <c>nonlocal</c>'s) declares <c>nonlocal</c> and passes up to the body's function — never over the declaring
    /// def's own parameter, which refuses the declaration. An intermediate def that declares the name <c>nonlocal</c>
    /// passes it on (its own declaration put it in the set already); one that binds it where a nested def sees it
    /// (<see cref="N6BindsOwn"/>) or declares it <c>global</c> keeps it. Null when there is none.
    /// </summary>
    private static HashSet<string>? N6NonlocalTargetsOf(ImmutableArray<Statement> body)
    {
        HashSet<string>? names = null;
        foreach (var def in N6OwnNodes(body).OfType<FunctionDef>())
        {
            var own = new Dictionary<string, N6DeclarationKind>(StringComparer.Ordinal);
            foreach (var (kind, declared, _) in N6DeclaredNamesIn(def.Body))
                own.TryAdd(declared.Name, kind);
            foreach (var (name, kind) in own)
            {
                if (kind == N6DeclarationKind.Nonlocal && !def.Parameters.Any(parameter => parameter.Name == name))
                    (names ??= new HashSet<string>(StringComparer.Ordinal)).Add(name);
            }

            if (N6NonlocalTargetsOf(def.Body) is not { } passed)
                continue;
            foreach (var name in passed)
            {
                if (!own.ContainsKey(name) && !N6BindsOwn(def, name))
                    (names ??= new HashSet<string>(StringComparer.Ordinal)).Add(name);
            }
        }

        return names;
    }

    /// <summary>
    /// Whether a def binds <paramref name="name"/> where a def nested in it sees the binding (<see cref="FindNonlocalBinding"/>'s
    /// own-scope lookup): a parameter, or a fresh binder in a top-level statement that holds no block. A binder in a block
    /// (a <c>for</c> / <c>with</c> / <c>except</c> target, a match capture, a declaration in a loop or <c>if</c> body) is
    /// block-scoped, so a <c>nonlocal</c> below it passes on to a farther function.
    /// </summary>
    private static bool N6BindsOwn(FunctionDef def, string name)
    {
        if (def.Parameters.Any(parameter => parameter.Name == name))
            return true;
        var topLevel = def.Body.Where(statement => statement is FunctionDef || !statement.GetChildNodes().OfType<Statement>().Any())
            .ToImmutableArray();
        var binds = false;
        CheckN6DeclaredNameUses(topLevel, (used, _, _, _, binder, inComprehension) =>
            binds |= binder != null && !inComprehension && used == name);
        return binds;
    }

    /// <summary>
    /// The innermost function-like scope of the current position, or null when a type body or the
    /// module is reached first (module-level code, a type body, a field or module initializer).
    /// </summary>
    private Scope? InnermostFunctionScope() => OwningFunctionScope(_symbolTable.CurrentScope);

    /// <summary>The module scope of the current position: the one <c>global</c> names.</summary>
    private Scope? CurrentModuleScope()
    {
        for (var scope = _symbolTable.CurrentScope; scope != null; scope = scope.Parent)
        {
            if (scope.Kind == SymbolTable.ScopeKind.Module)
                return scope;
        }

        return null;
    }

    /// <summary>
    /// The declaration that governs a use of <paramref name="name"/> at the current position: the
    /// N6 status of the nearest function that declares it, when no scope nearer than that function's
    /// own scope binds the name (a chain member an earlier declared store left there IS the declared
    /// binding, and the ordinary lookup answers it). Null when no enclosing function declares the
    /// name. A function nested in the declaring one, or a lambda in it, that does not bind the name
    /// sees the declared binding as python's free variable does.
    /// </summary>
    private N6Declaration? DeclarationGoverning(string name)
    {
        // Most programs declare nothing: the walk below would find no declaration on any scope.
        if (!_anyN6Declarations)
            return null;

        for (var scope = _symbolTable.CurrentScope; scope != null; scope = scope.Parent)
        {
            if (scope.Lookup(name, searchParent: false) != null)
                return null;

            switch (scope.Kind)
            {
                case SymbolTable.ScopeKind.FunctionLike:
                    if (scope.LookupN6Declaration(name) is { } declaration)
                        return declaration;
                    break;
                case SymbolTable.ScopeKind.TypeBody:
                case SymbolTable.ScopeKind.Module:
                    return null;
            }
        }

        return null;
    }

    /// <summary>
    /// plan-4f7aad D1's pre-pass, run before ANY body of the module is checked: records, on each function or accessor
    /// body's declaring node (the bodies <see cref="DeclareN6Names"/> is called on), the names it declares <c>global</c> /
    /// <c>nonlocal</c> and, for <c>global</c>, the module binding, which joins <see cref="_n6DeclaredBindings"/> (R-TA).
    /// Syntactic: <see cref="DeclareN6Names"/> still gives each declaration its verdict, at the body's entry.
    /// </summary>
    private void RecordN6BodyDeclarations(Module module)
    {
        N6BodyDeclarations? Record(ImmutableArray<Statement> body)
        {
            ImmutableArray<N6DeclaredSpelling>.Builder? names = null;
            foreach (var (kind, name, _) in N6DeclaredNamesIn(body))
            {
                var moduleBinding = kind == N6DeclarationKind.Global && GlobalModuleBinding(name.Name) is { } bound
                    && SpellingReaches(name, bound) ? bound : null;
                (names ??= ImmutableArray.CreateBuilder<N6DeclaredSpelling>()).Add(
                    new N6DeclaredSpelling(kind, name, moduleBinding));
            }

            if (names == null)
                return null;
            var record = new N6BodyDeclarations(names.ToImmutable());
            foreach (var declared in record.Names)
            {
                if (declared.Kind == N6DeclarationKind.Global)
                    RecordN6DeclaredBinding(declared.ModuleBinding);
                else
                    _anyN6Nonlocal = true;
            }

            return record;
        }

        // Statements only: an expression or a pattern holds no statement, so no body.
        var stack = new Stack<Node>(module.Body.Reverse());
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            switch (node)
            {
                case FunctionDef def:
                    if (Record(def.Body) is { } defRecord)
                        _semanticInfo.SetN6BodyDeclarations(def, defRecord);
                    break;
                case PropertyDef property:
                    if (Record(property.Body) is { } propertyRecord)
                        _semanticInfo.SetN6BodyDeclarations(property, propertyRecord);
                    foreach (var observer in property.Observers)
                    {
                        if (Record(observer.Body) is { } observerRecord)
                            _semanticInfo.SetN6BodyDeclarations(observer, observerRecord);
                    }
                    break;
                case EventDef eventDef:
                    if (Record(eventDef.Body) is { } eventRecord)
                        _semanticInfo.SetN6BodyDeclarations(eventDef, eventRecord);
                    break;
            }

            if (node is Expression or Pattern)
                continue;
            foreach (var child in node.GetChildNodes())
                stack.Push(child);
        }
    }

    /// <summary>
    /// Each name a body's own <c>global</c> / <c>nonlocal</c> statements declare (<see cref="N6OwnNodes"/>), in source
    /// order, with its keyword and statement.
    /// </summary>
    private static IEnumerable<(N6DeclarationKind Kind, DeclaredName Name, Statement Statement)> N6DeclaredNamesIn(
        ImmutableArray<Statement> body)
    {
        foreach (var node in N6OwnNodes(body))
        {
            switch (node)
            {
                case GlobalStatement global:
                    foreach (var declared in global.Names)
                        yield return (N6DeclarationKind.Global, declared, global);
                    break;
                case NonlocalStatement nonlocal:
                    foreach (var declared in nonlocal.Names)
                        yield return (N6DeclarationKind.Nonlocal, declared, nonlocal);
                    break;
            }
        }
    }

    /// <summary>
    /// D2: walks a function body once, before it is checked, and records each declared name's
    /// status on the current scope — the function-like scope the caller has just entered and
    /// registered the parameters in. Reports SPY0623 (SPY0225 over a <c>const</c> or a <c>let</c>)
    /// for every declaration N6 refuses, and for every use of a declared name the declaration
    /// forbids: a use before it, or a fresh binding of the name anywhere in the function.
    /// </summary>
    private void DeclareN6Names(ImmutableArray<Statement> body)
    {
        // R-SZ: a `nonlocal` in a def nested here asks whether this body binds the name after that def.
        _n6FunctionBodies[_symbolTable.CurrentScope] = body;
        // R-TA: a binding of this function that a nested def declares `nonlocal` is never narrowed, before that def is reached.
        if (_anyN6Nonlocal && N6NonlocalTargetsOf(body) is { } targeted)
            _n6NonlocalTargetNames[_symbolTable.CurrentScope] = targeted;

        var statements = N6DeclaredNamesIn(body).ToList();
        if (statements.Count == 0)
            return;
        _anyN6Declarations = true;

        var function = _symbolTable.CurrentScope;
        var declarations = new Dictionary<string, N6Declaration>(StringComparer.Ordinal);
        foreach (var (kind, declared, statement) in statements)
        {
            if (declarations.TryGetValue(declared.Name, out var earlier))
            {
                // The same keyword again restates the status; the other keyword contradicts it (python's
                // "name 'x' is nonlocal and global").
                if (earlier.Kind != kind && !earlier.Refused)
                {
                    AddError(
                        $"name '{declared.Name}' is nonlocal and global: a name has one status for the whole function "
                        + "(R-RK); keep one of the two declarations",
                        declared.LineStart, declared.ColumnStart,
                        code: DiagnosticCodes.SemanticOverflow.InvalidN6Declaration, span: declared.Span);
                    declarations[declared.Name] = earlier with { Target = null, Refused = true };
                }

                continue;
            }

            declarations[declared.Name] = ResolveN6Declaration(kind, declared, statement, function);
        }

        foreach (var declaration in declarations.Values)
        {
            function.RecordN6Declaration(declaration);
            // R-TA: the binding a `nonlocal` names is decided here, at the declaring body's entry; a read of it asks at
            // the read (NarrowsBinding). A `global`'s binding came from D1's pre-pass record.
            if (declaration is { Kind: N6DeclarationKind.Nonlocal, Refused: false })
                RecordN6DeclaredBinding(declaration.Target);
        }

        // A8: each declared name, the declaration line's spelling of the outer binding, is an
        // occurrence of that binding for hover, go-to-definition, references and rename.
        foreach (var (_, declared, _) in statements)
        {
            if (declarations[declared.Name].Target is { } target)
                _semanticInfo.SetDeclaredNameSymbol(declared, target);
        }

        // D8 (plan-4f7aad; #2424 c12–c13, CPython 3.15.2's table): a use is "prior" to EVERY declaration of its name, a
        // repeat's included — python refuses a use between two declarations of the name as it refuses one above the first.
        // The status (and the record's line) stays the first declaration's; only the position check reads the last.
        var lastDeclared = new Dictionary<string, (int Line, int Column)>(StringComparer.Ordinal);
        foreach (var (_, declared, statement) in statements)
            lastDeclared[declared.Name] = (statement.LineStart, statement.ColumnStart);

        CheckN6DeclaredNameUses(body, (name, line, column, span, binder, inComprehension)
            => RefuseN6DeclaredNameUse(declarations, lastDeclared, name, line, column, span, binder, inComprehension));
    }

    /// <summary>
    /// The binding one declaration names, or its refusal. <c>global</c>: the module scope's own
    /// binding of the name, a module variable, property, or a binding an import made (Q3).
    /// <c>nonlocal</c>: the nearest enclosing function scope that binds it
    /// (<see cref="FindNonlocalBinding"/>). Neither creates a binding (R-RK).
    /// </summary>
    private N6Declaration ResolveN6Declaration(
        N6DeclarationKind kind, DeclaredName declared, Statement statement, Scope function)
    {
        var name = declared.Name;
        // A message spells the name as the declaration wrote it (an escaped one keeps its backticks).
        var spelled = declared.IsNameBacktickEscaped ? $"`{name}`" : name;
        var keyword = kind == N6DeclarationKind.Global ? "global" : "nonlocal";

        N6Declaration Refuse(string message, Symbol? target = null, string code = DiagnosticCodes.SemanticOverflow.InvalidN6Declaration)
        {
            AddError(message, declared.LineStart, declared.ColumnStart, code: code, span: declared.Span);
            return new N6Declaration(kind, name, target, Refused: true, statement.LineStart, statement.ColumnStart);
        }

        // The escaped identity (#1281; plan-4f7aad T9): a bare spelling never names a backtick-escaped binding — a bare
        // read of it is the builtin, or nothing — so a bare declaration names no binding there, as a bare read names none.
        N6Declaration RefuseBareSpellingOfEscapedBinding(string owner)
            => Refuse(
                $"'{keyword} {name}' names no binding: {owner} '{name}' is declared escaped (`{name}`), and a bare spelling "
                + $"never names an escaped binding (the bare '{name}' is the builtin's, or nothing). Declare it as "
                + $"'{keyword} `{name}`', and spell each use '`{name}`'");

        if (function.Lookup(name, searchParent: false) is VariableSymbol { IsParameter: true })
        {
            return Refuse(
                $"name '{spelled}' is parameter and {keyword}: a parameter is the function's own binding, so "
                + $"'{keyword} {spelled}' cannot name another one; rename the parameter");
        }

        Symbol? target;
        if (kind == N6DeclarationKind.Global)
        {
            target = GlobalModuleBinding(name);
            if (target != null && !SpellingReaches(declared, target))
                return RefuseBareSpellingOfEscapedBinding("the module's");
            if (target == null)
            {
                return Refuse(
                    $"'global {spelled}' names no module binding: the module declares no '{spelled}', and 'global' never "
                    + $"creates one (R-RK). Declare it at module level ('{spelled}: <type> = ...'), or use a local with "
                    + $"'let {spelled} = ...'");
            }
        }
        else
        {
            var (found, enclosed, later) = FindNonlocalBinding(name, function, statement.LineStart, statement.ColumnStart);
            if (later is var (laterScope, laterLine))
            {
                var holder = laterScope.Name.StartsWith("function:", StringComparison.Ordinal)
                    ? $"'{laterScope.Name["function:".Length..]}'"
                    : "the enclosing function";
                return Refuse(
                    $"'nonlocal {spelled}' names a binding made after this def: {holder} binds '{spelled}' at line {laterLine}, below "
                    + $"the def, and a nonlocal names an enclosing binding made above it, never one of a farther function "
                    + $"(R-SZ). Bind '{spelled}' in {holder} above the def, or give one of them another name");
            }

            if (found != null && !SpellingReaches(declared, found))
                return RefuseBareSpellingOfEscapedBinding("the enclosing function's");

            if (found == null)
            {
                return Refuse(enclosed
                    ? $"no binding for nonlocal '{spelled}' found: no enclosing function binds '{spelled}' before this "
                      + $"function. Bind it in the enclosing function first, or use 'global {spelled}' for a module variable"
                    : $"'nonlocal {spelled}' outside a nested function: no enclosing function binds '{spelled}'. Use "
                      + $"'global {spelled}' for a module variable");
            }

            target = found;
        }

        switch (target)
        {
            case VariableSymbol { IsConstant: true }:
                return Refuse(
                    $"Cannot declare '{keyword} {spelled}': '{spelled}' is a constant, which no store may write",
                    target, DiagnosticCodes.Semantic.InvalidAssignmentTarget);
            case VariableSymbol variable when IsLetBinding(variable):
                return Refuse(
                    $"Cannot declare '{keyword} {spelled}': '{spelled}' is a 'let' binding of "
                    + (kind == N6DeclarationKind.Global ? "the module" : "the enclosing function")
                    + ", which no store from another function may write",
                    target, DiagnosticCodes.Semantic.InvalidAssignmentTarget);
            // The ROOT of the binding: an `out` parameter the enclosing function assigned before the nested def is
            // found as the assignment's rebinding, and is still the parameter (CS1628 otherwise).
            case VariableSymbol variable when _semanticInfo.GetRootBinding(variable) is
            { IsParameter: true, ParameterModifier: not ParameterModifier.None } parameter:
                var modifier = parameter.ParameterModifier.ToString().ToLowerInvariant();
                return Refuse(
                    $"'nonlocal {spelled}' names the enclosing function's '{modifier}' parameter, which a nested function "
                    + $"cannot capture; copy it into a variable of the enclosing function and declare that");
            // The owner (#2424 comment 7430743614, 2026-12-05): "Refuse, as the spec says": `global` names a module variable or
            // property, so over the module's own def, class or struct the declaration is SPY0623 (variable_scoping.md). The record
            // stays unrefused and keeps its target: a read or a call under it reads the def or type and reports nothing more, and a
            // store under it is still D4's SPY0622, as every store to no variable is.
            case FunctionSymbol or TypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct }
                when kind == N6DeclarationKind.Global && IsModulesOwnDefOrType(name):
                AddError(
                    $"'global {spelled}' names the module's {(target is FunctionSymbol ? "def" : target is TypeSymbol { TypeKind: TypeKind.Struct } ? "struct" : "class")} "
                    + $"'{spelled}', not a variable: 'global' names a module variable or module property (N6). Use '{spelled}' "
                    + "without the declaration, which reads it, or declare a module variable of another name to write",
                    declared.LineStart, declared.ColumnStart,
                    code: DiagnosticCodes.SemanticOverflow.InvalidN6Declaration, span: declared.Span);
                // The escaped identity holds here as in the default arm: a bare use under it reaches an escape-declared def never.
                return new N6Declaration(kind, name, target, Refused: false, statement.LineStart, statement.ColumnStart)
                {
                    BareSpellingReaches = !target.IsNameBacktickEscaped,
                };
            default:
                // A variable, a property, an import's variable — or a name that is no variable (a def, a type, an
                // alias, a module), which every store under the declaration refuses (D4). The escaped identity: a bare
                // use reaches the binding only when the binding is not escape-declared (#1281); the record carries it.
                return new N6Declaration(kind, name, target, Refused: false, statement.LineStart, statement.ColumnStart)
                {
                    BareSpellingReaches = !target!.IsNameBacktickEscaped,
                };
        }
    }

    /// <summary>
    /// Whether the module binds <paramref name="name"/> by its own <c>def</c>, <c>class</c> or <c>struct</c>, not by an
    /// import (7430743614 names the module's own; an imported def or type stays D4's store refusal alone).
    /// </summary>
    private bool IsModulesOwnDefOrType(string name)
        => CurrentModuleScope() is { } module && module.LookupImportBinding(name) == null;

    /// <summary>
    /// <c>global</c>'s binding of a spelling: the module scope's own — a variable, a property, a
    /// binding an import made (Q3), or a name that is no variable, which every store refuses (D4) —
    /// or null when the module binds none. The one module lookup the declaration
    /// (<see cref="ResolveN6Declaration"/>) and plan-4f7aad D1's pre-pass
    /// (<see cref="RecordN6BodyDeclarations"/>) share.
    /// </summary>
    private Symbol? GlobalModuleBinding(string name) => CurrentModuleScope()?.Lookup(name, searchParent: false);

    /// <summary>
    /// The escaped identity (#1281; plan-4f7aad T9): whether a declaration's spelling names <paramref name="binding"/>. A
    /// bare spelling never names an escape-declared binding (a bare read of it is the builtin's, or nothing), so D1's
    /// record holds no module binding for it and the declaration is refused; an escaped spelling names the binding however
    /// it was declared (quoting).
    /// </summary>
    private static bool SpellingReaches(DeclaredName declared, Symbol binding)
        => declared.IsNameBacktickEscaped || !binding.IsNameBacktickEscaped;

    /// <summary>
    /// <c>nonlocal</c>'s binding: the nearest enclosing function scope — its own scope or a block of
    /// it the nested def stands in — that binds <paramref name="name"/>, past a function that does
    /// not (python's rule). A function that declares the name <c>global</c> binds none of its own
    /// (python: "no binding for nonlocal"); one that declares it <c>nonlocal</c> passes its own
    /// target on. The walk stops at a type body or the module. <c>Enclosed</c> says whether any
    /// enclosing function was passed at all. R-SZ (plan-4f7aad D6): a function that binds the name
    /// only after the nested def — below the declaration at <paramref name="line"/>:<paramref name="column"/>,
    /// as every binding of its own outside the def is — stops the walk: python's <c>nonlocal</c> names
    /// that binding, which is not made when the def is, so <c>Later</c> names the function and the
    /// line and the declaration is refused, never captured from a farther function.
    /// </summary>
    private (Symbol? Found, bool Enclosed, (Scope Function, int Line)? Later) FindNonlocalBinding(
        string name, Scope function, int line, int column)
    {
        if (function.Parent is not { } parent || OwningFunctionScope(parent) == null)
            return (null, false, null);

        for (var scope = function.Parent; scope != null; scope = scope.Parent)
        {
            if (scope.Kind is SymbolTable.ScopeKind.TypeBody or SymbolTable.ScopeKind.Module)
                break;

            var owner = OwningFunctionScope(scope);
            if (owner?.LookupN6Declaration(name) is { } declaration)
            {
                return declaration.Kind == N6DeclarationKind.Nonlocal && !declaration.Refused
                    ? (declaration.Target, true, null)
                    : (null, true, null);
            }

            if (scope.Lookup(name, searchParent: false) is { } bound)
                return (bound, true, null);

            // Every scope of this function the def stands in is passed: a binding the function makes below it is R-SZ's.
            if (scope.Kind == SymbolTable.ScopeKind.FunctionLike && _n6FunctionBodies.TryGetValue(scope, out var body)
                && FirstN6BinderAfter(body, name, line, column) is { } laterLine)
            {
                return (null, true, (scope, laterLine));
            }
        }

        return (null, true, null);
    }

    /// <summary>
    /// The line of the first fresh binder of <paramref name="name"/> in a function's own statements that stands below
    /// <paramref name="line"/>:<paramref name="column"/> (<see cref="CheckN6DeclaredNameUses"/>' binders: a declaration, a
    /// nested def, a construct target, a capture, an inline <c>out</c>), or null. A comprehension's target binds in its own
    /// scope, not the function's.
    /// </summary>
    private static int? FirstN6BinderAfter(ImmutableArray<Statement> body, string name, int line, int column)
    {
        int? first = null;
        CheckN6DeclaredNameUses(body, (used, usedLine, usedColumn, _, binder, inComprehension) =>
        {
            if (first == null && binder != null && !inComprehension && used == name
                && (usedLine > line || (usedLine == line && usedColumn > column)))
            {
                first = usedLine;
            }
        });
        return first;
    }

    /// <summary>The function-like scope a scope belongs to: itself, or the nearest one enclosing a block.</summary>
    private static Scope? OwningFunctionScope(Scope scope)
    {
        for (var current = scope; current != null; current = current.Parent)
        {
            switch (current.Kind)
            {
                case SymbolTable.ScopeKind.FunctionLike:
                    return current;
                case SymbolTable.ScopeKind.TypeBody:
                case SymbolTable.ScopeKind.Module:
                    return null;
            }
        }

        return null;
    }

    /// <summary>
    /// The statements of a function body that are the function's own, in every block — never a nested
    /// def's or type's body, which is a scope of its own (the def itself is yielded, its body is not).
    /// An expression or a pattern is yielded but not entered: neither holds a statement, so neither
    /// holds a declaration.
    /// </summary>
    private static IEnumerable<Node> N6OwnNodes(IEnumerable<Node> roots)
    {
        var stack = new Stack<Node>(roots.Reverse());
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            yield return node;
            if (!N6DescendsInto(node))
                continue;
            foreach (var child in node.GetChildNodes().Reverse())
                stack.Push(child);
        }
    }

    /// <summary>Whether a node's children may hold the enclosing function's own declarations (see <see cref="N6OwnNodes"/>).</summary>
    private static bool N6DescendsInto(Node node) => node is not (FunctionDef or Expression or Pattern) && !IsScopeOfItsOwn(node);

    /// <summary>A node whose body is a scope of its own, not the enclosing function's (a nested <c>def</c> aside).</summary>
    private static bool IsScopeOfItsOwn(Node node) => node is LambdaExpression or ClassDef or StructDef or InterfaceDef
        or EnumDef or UnionDef or PropertyDef or EventDef or DelegateDef;

    /// <summary>
    /// One use of a spelling in a function's own statements, as <see cref="CheckN6DeclaredNameUses"/> walks them:
    /// <paramref name="binder"/> names the fresh binder that binds it (null for a read or a store), and
    /// <paramref name="inComprehension"/> says the use stands in a comprehension's own scope.
    /// </summary>
    private delegate void N6UseSink(string name, int line, int column, TextSpan? span, string? binder, bool inComprehension);

    /// <summary>
    /// D2's use check: a use of a declared name before its declaration (python's "used prior to
    /// global declaration"), and every fresh binder of a declared name anywhere in the function —
    /// a <c>let</c> or annotated declaration (R-KX), a <c>for</c> / <c>with</c> / <c>except</c> target,
    /// a match capture, an inline <c>out</c> declaration, a comprehension's target (O1), a nested
    /// def, a local <c>const</c> or <c>type</c> (Q4) — is SPY0623, the construct targets with the
    /// steer to assign inside the construct (R-MI, R-LS). A store (<c>=</c>, an augmented operator,
    /// a walrus, a tuple element) is no binder: under the declaration it writes the declared binding.
    /// A read inside a comprehension or a lambda is a scope of its own in python and is not "prior", except in
    /// a comprehension's outermost iterator, which python evaluates in the enclosing scope.
    /// </summary>
    private void RefuseN6DeclaredNameUse(
        IReadOnlyDictionary<string, N6Declaration> declared, IReadOnlyDictionary<string, (int Line, int Column)> lastDeclared,
        string name, int line, int column, TextSpan? span, string? binder, bool inComprehension)
    {
        if (!declared.TryGetValue(name, out var declaration))
            return;

        // D8: prior to the LAST declaration of the name (a use between two declarations is prior to the second).
        var (lastLine, lastColumn) = lastDeclared[name];
        bool prior = line < lastLine || (line == lastLine && column < lastColumn);
        if (prior && (binder != null || !inComprehension))
        {
            bool belowFirst = line > declaration.Line || (line == declaration.Line && column > declaration.Column);
            AddError(
                $"name '{name}' is used prior to {declaration.Keyword} declaration: the declaration gives "
                + $"'{name}' one meaning for the whole function (R-RK); "
                + (belowFirst
                    ? $"a repeat of '{declaration.Keyword} {name}' below this use makes the use prior to it (D8); delete "
                      + "the repeat, or move it above the use"
                    : $"move '{declaration.Keyword} {name}' above its first use"),
                line, column, code: DiagnosticCodes.SemanticOverflow.InvalidN6Declaration, span: span);
            return;
        }

        if (binder == null || prior)
            return;

        var outer = declaration.Kind == N6DeclarationKind.Global ? "the module's" : "the enclosing function's";
        var message = binder switch
        {
            "let" or "annotated" =>
                $"'{name}' is declared '{declaration.Keyword} {name}' in this function, so {(binder == "let" ? "a 'let'" : "an annotated")} "
                + $"declaration of it after the declaration is refused (R-KX): '{name}' is {outer} binding for the whole "
                + $"function. Assign it with '{name} = ...', or declare a local of another name",
            "def" or "const" or "type" =>
                $"'{name}' is declared '{declaration.Keyword} {name}' in this function, so a local "
                + $"'{binder} {name}' cannot bind it again; give the local another name",
            _ =>
                $"'{name}' is declared '{declaration.Keyword} {name}' in this function, so it cannot be the target of "
                + $"{binder} (R-MI): '{name}' is {outer} binding, and the construct binds a fresh name. Bind another "
                + $"name and assign it inside, as in 'for t in ...: {name} = t'",
        };
        AddError(message, line, column, code: DiagnosticCodes.SemanticOverflow.InvalidN6Declaration, span: span);
    }

    /// <summary>
    /// The walk of a function's own statements that reports every use of a spelling to <paramref name="sink"/>, in source
    /// order: a read, a store, and each fresh binder with the binder's kind (see <see cref="RefuseN6DeclaredNameUse"/>, the
    /// declaration's use check, and <see cref="FirstN6BinderAfter"/>, R-SZ's later binding). A nested def's name is a binder and
    /// its body is not walked; a type body or a lambda is not walked at all.
    /// </summary>
    private static void CheckN6DeclaredNameUses(ImmutableArray<Statement> body, N6UseSink sink)
    {
        void Use(string name, int line, int column, TextSpan? span, string? binder, bool inComprehension)
            => sink(name, line, column, span, binder, inComprehension);

        void Visit(Node node, bool inComprehension)
        {
            switch (node)
            {
                case GlobalStatement or NonlocalStatement:
                    return;

                case var own when IsScopeOfItsOwn(own):
                    return;

                case FunctionDef def:
                    Use(def.Name, def.NameLineStart, def.NameColumnStart, def.NameLineStart > 0 ? null : def.Span, "def", inComprehension);
                    return;

                case TypeAlias alias:
                    Use(alias.Name, alias.NameLineStart, alias.NameColumnStart, alias.Span, "type", inComprehension);
                    return;

                case VariableDeclaration declaration:
                    Use(declaration.Name, declaration.NameLineStart, declaration.NameColumnStart, declaration.Span,
                        declaration.IsConst ? "const" : declaration.IsLet ? "let" : "annotated", inComprehension);
                    if (declaration.InitialValue != null)
                        Visit(declaration.InitialValue, inComprehension);
                    return;

                case Assignment { IsLet: true } letAssignment:
                    foreach (var target in TargetIdentifiers(letAssignment.Target))
                        Use(target.Name, target.LineStart, target.ColumnStart, target.Span, "let", inComprehension);
                    Visit(letAssignment.Value, inComprehension);
                    return;

                case ForStatement forStatement:
                    foreach (var target in TargetIdentifiers(forStatement.Target))
                        Use(target.Name, target.LineStart, target.ColumnStart, target.Span, "a 'for' loop", inComprehension);
                    VisitTargetReceivers(forStatement.Target, inComprehension);
                    Visit(forStatement.Iterator, inComprehension);
                    VisitAll(forStatement.Body, inComprehension);
                    VisitAll(forStatement.ElseBody, inComprehension);
                    return;

                case WithStatement withStatement:
                    foreach (var item in withStatement.Items)
                    {
                        Visit(item.ContextExpression, inComprehension);
                        if (item.Target != null)
                        {
                            foreach (var target in TargetIdentifiers(item.Target))
                                Use(target.Name, target.LineStart, target.ColumnStart, target.Span, "'with ... as'", inComprehension);
                            VisitTargetReceivers(item.Target, inComprehension);
                        }
                    }
                    VisitAll(withStatement.Body, inComprehension);
                    return;

                case TryStatement tryStatement:
                    VisitAll(tryStatement.Body, inComprehension);
                    foreach (var handler in tryStatement.Handlers)
                    {
                        if (handler.Name != null)
                        {
                            Use(handler.Name, handler.NameLineStart > 0 ? handler.NameLineStart : handler.LineStart,
                                handler.NameColumnStart > 0 ? handler.NameColumnStart : handler.ColumnStart,
                                handler.NameLineStart > 0 ? null : handler.Span,
                                "'except ... as'", inComprehension);
                        }
                        if (handler.Filter != null)
                            Visit(handler.Filter, inComprehension);
                        VisitAll(handler.Body, inComprehension);
                    }
                    VisitAll(tryStatement.ElseBody, inComprehension);
                    VisitAll(tryStatement.FinallyBody, inComprehension);
                    return;

                case BindingPattern binding:
                    Use(binding.Name.Name, binding.Name.LineStart, binding.Name.ColumnStart, binding.Name.Span,
                        "a match capture", inComprehension);
                    return;

                case AsPattern asPattern:
                    Visit(asPattern.Inner, inComprehension);
                    Use(asPattern.Name.Name, asPattern.Name.LineStart, asPattern.Name.ColumnStart, asPattern.Name.Span,
                        "a match capture", inComprehension);
                    return;

                case ForClause clause:
                    foreach (var target in TargetIdentifiers(clause.Target))
                        Use(target.Name, target.LineStart, target.ColumnStart, target.Span, "a comprehension's 'for'", true);
                    VisitTargetReceivers(clause.Target, true);
                    Visit(clause.Iterator, true);
                    return;

                case ListComprehension or SetComprehension or DictComprehension or DictSpreadComprehension or GeneratorExpression:
                    // The outermost iterator runs in the enclosing scope (python evaluates it before the
                    // comprehension's own scope exists), so a read there before the declaration is prior.
                    var outermost = node.GetChildNodes().OfType<ForClause>().FirstOrDefault();
                    foreach (var child in node.GetChildNodes())
                    {
                        if (ReferenceEquals(child, outermost))
                        {
                            foreach (var target in TargetIdentifiers(outermost.Target))
                                Use(target.Name, target.LineStart, target.ColumnStart, target.Span, "a comprehension's 'for'", true);
                            VisitTargetReceivers(outermost.Target, true);
                            Visit(outermost.Iterator, inComprehension);
                        }
                        else
                        {
                            Visit(child, true);
                        }
                    }
                    return;

                case ModifiedArgument { InlineName: not null } inlineOut:
                    Use(inlineOut.InlineName, inlineOut.Argument.LineStart, inlineOut.Argument.ColumnStart, inlineOut.Span,
                        "an inline 'out' declaration", inComprehension);
                    return;

                case WalrusExpression walrus:
                    Use(walrus.Target, walrus.LineStart, walrus.ColumnStart, walrus.Span, null, inComprehension: false);
                    Visit(walrus.Value, inComprehension);
                    return;

                case Identifier identifier:
                    Use(identifier.Name, identifier.LineStart, identifier.ColumnStart, identifier.Span, null, inComprehension);
                    return;
            }

            foreach (var child in node.GetChildNodes())
                Visit(child, inComprehension);
        }

        // A construct target that is no name — `for x[0] in ...`, `with ... as x.attr`, one element of a tuple target —
        // binds nothing, and reads its receiver: python's "used prior to global declaration" (D8, #2424 c12). A name
        // target is the binder above; every other part of the target is walked as the expression it is.
        void VisitTargetReceivers(Expression target, bool inComprehension)
        {
            switch (target)
            {
                case Identifier:
                    return;
                case TupleLiteral tuple:
                    foreach (var element in tuple.Elements)
                        VisitTargetReceivers(element, inComprehension);
                    return;
                case ListLiteral list:
                    foreach (var element in list.Elements)
                        VisitTargetReceivers(element, inComprehension);
                    return;
                case Parenthesized parenthesized:
                    VisitTargetReceivers(parenthesized.Expression, inComprehension);
                    return;
                case StarExpression star:
                    VisitTargetReceivers(star.Operand, inComprehension);
                    return;
                default:
                    Visit(target, inComprehension);
                    return;
            }
        }

        void VisitAll(ImmutableArray<Statement> statements, bool inComprehension)
        {
            foreach (var statement in statements)
                Visit(statement, inComprehension);
        }

        VisitAll(body, inComprehension: false);
    }

    /// <summary>The identifiers a binder's target names: a name, or each name of a tuple, list, star or parenthesized target.</summary>
    private static IEnumerable<Identifier> TargetIdentifiers(Expression target)
    {
        switch (target)
        {
            case Identifier id:
                yield return id;
                break;
            case TupleLiteral tuple:
                foreach (var element in tuple.Elements)
                    foreach (var id in TargetIdentifiers(element))
                        yield return id;
                break;
            case ListLiteral list:
                foreach (var element in list.Elements)
                    foreach (var id in TargetIdentifiers(element))
                        yield return id;
                break;
            case Parenthesized parenthesized:
                foreach (var id in TargetIdentifiers(parenthesized.Expression))
                    yield return id;
                break;
            case StarExpression star:
                foreach (var id in TargetIdentifiers(star.Operand))
                    yield return id;
                break;
        }
    }

    /// <summary>
    /// A <c>global</c> / <c>nonlocal</c> statement outside a function body (D2; the owner's answer of
    /// 2026-12-02, "Refuse it"): at module level it has nothing to declare, and in a type body the
    /// status it would give belongs to a function (R-RK). SPY0623 at each name.
    /// </summary>
    private void RefuseN6DeclarationOutsideAFunction(string keyword, ImmutableArray<DeclaredName> names)
    {
        if (InnermostFunctionScope() != null)
            return;

        var where = _currentClass != null ? "in a type body" : "at module level";
        foreach (var declared in names)
        {
            AddError(
                $"'{keyword} {declared.Name}' {where} is refused: a declaration gives a name its status in a function "
                + $"body (N6), and {(_currentClass != null ? "a type body is none; write the module variable from a method under 'global " + declared.Name + "'" : "module-level code binds the module's names already")}",
                declared.LineStart, declared.ColumnStart,
                code: DiagnosticCodes.SemanticOverflow.InvalidN6Declaration, span: declared.Span);
        }
    }
}
