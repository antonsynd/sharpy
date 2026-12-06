using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// N6's store half (plan-074752 D3; R-KD, R-RK; #2424): the ONE bare-store seam. Every bare store
/// form — <c>=</c>, an augmented operator, <c>??=</c>, a walrus, a tuple or star element
/// (<see cref="BareStoreForm"/>) — and an <c>out x</c> / <c>ref x</c> argument over an existing
/// variable asks <see cref="TryRefuseStore"/> before the target is otherwise resolved. A store
/// binds in its own function, or crosses a function boundary only under the function's
/// <c>global</c> / <c>nonlocal</c> declaration (<see cref="N6Declaration"/>); an undeclared store
/// that would cross is SPY0621. A comprehension is no function (R-QS): its stores are its
/// function's. A lambda is one, and cannot declare. A type body's initializer or default is no
/// function either: its store to a module binding is SPY0621 with the type-body steer (R-SY,
/// plan-4f7aad D4), since nothing there can declare <c>global</c>.
/// </summary>
internal partial class TypeChecker
{
    /// <summary>Where a bare store's name reaches from the current position (<see cref="ClassifyStoreReach"/>).</summary>
    private enum StoreReach
    {
        /// <summary>Module-level code, or a type body's store to no module binding: no function, N6 does not apply.</summary>
        NoFunction,

        /// <summary>
        /// A type body's initializer — a field or <c>@static</c> field initializer, a comprehension in one, a property
        /// default — stores to a module variable, property or import (R-SY, plan-4f7aad D4): no function hosts the store,
        /// so none can declare <c>global</c>. SPY0621 with the type-body steer.
        /// </summary>
        TypeBodyToModule,

        /// <summary>No binding, or one N6 leaves alone (a builtin, a class member): the store declares or is refused elsewhere.</summary>
        Unbound,

        /// <summary>The function or a block of it binds the name: the store is unchanged.</summary>
        SameFunction,

        /// <summary>The function declares the name: the store writes the declared binding.</summary>
        Declared,

        /// <summary>Undeclared, the name binds a module variable, property or import: SPY0621, steer <c>global</c>.</summary>
        CrossesToModule,

        /// <summary>Undeclared, the name binds an enclosing function's variable or parameter: SPY0621, steer <c>nonlocal</c>.</summary>
        CrossesToEnclosingFunction,

        /// <summary>The name binds, outside the function, something that is no variable — a def, a type, an alias or a
        /// module name (D4, R-KY): SPY0622.</summary>
        NonVariable,
    }

    /// <summary>
    /// Classifies a bare store of <paramref name="name"/> at the current position. The function's own
    /// declaration answers first; else the ONE name walk (<see cref="SymbolTable.Resolve"/>) gives the
    /// binding and the scope that holds it, and the scope's place relative to the innermost function
    /// decides. A binding held by the function or a block nested in it (a comprehension's included)
    /// is the same function's; one held further out is a crossing. With no function, a store whose innermost host is a type
    /// body (an initializer, a comprehension in one, a property default) and whose binding is the module's is R-SY's
    /// (<see cref="StoreReach.TypeBodyToModule"/>); a lambda in an initializer is a function, and its store is N6's.
    /// </summary>
    private (StoreReach Reach, Symbol? Bound, N6Declaration? Declaration) ClassifyStoreReach(string name)
    {
        var function = InnermostFunctionScope();
        if (function == null)
        {
            if (!IsTypeBodyHostedStore())
                return (StoreReach.NoFunction, null, null);
        }
        else if (function.LookupN6Declaration(name) is { } declaration)
        {
            return (StoreReach.Declared, declaration.Target, declaration);
        }
        else if (DeclarationGoverning(name) is { Target: { } governed } intermediate)
        {
            // D7 (plan-4f7aad): an enclosing function that declares the name, with no scope between binding it, governs
            // what this function's undeclared store would write — python's free name resolves through its declaration —
            // so the store crosses to the binding that declaration names, and the steer is ITS keyword: under an
            // intermediate `global x`, the module's `x` and 'global x', never the farther function's local.
            if (IsNonVariableStoreTarget(governed))
                return (StoreReach.NonVariable, governed, null);
            if (governed is VariableSymbol governedVariable)
            {
                return intermediate.Kind == N6DeclarationKind.Global
                    ? (StoreReach.CrossesToModule, governedVariable, null)
                    : (StoreReach.CrossesToEnclosingFunction, governedVariable, null);
            }
        }

        var resolution = _symbolTable.Resolve(name);
        if (resolution.Bound is not { } bound || resolution.DeclaringScope is not { } holder)
            return (function == null ? StoreReach.NoFunction : StoreReach.Unbound, null, null);

        // R-SY (plan-4f7aad D4): a type body's store reaches the module binding it names, or no binding N6 owns (a class
        // field is the class-scope rule's; a name the initializer itself binds is its own).
        if (function == null)
        {
            return bound is VariableSymbol { DeclarationLine: not null } moduleVariable && IsModuleBinding(moduleVariable, holder)
                ? (StoreReach.TypeBodyToModule, moduleVariable, null)
                : (StoreReach.NoFunction, null, null);
        }

        for (var scope = _symbolTable.CurrentScope; scope != null; scope = scope.Parent)
        {
            if (ReferenceEquals(scope, holder))
                return (StoreReach.SameFunction, bound, null);
            if (ReferenceEquals(scope, function))
                break;
        }

        // A def, type, alias or module name is no storage (D4, SPY0622). A builtin is no declaration of this
        // program: its name is a fresh local's to take.
        if (IsNonVariableStoreTarget(bound))
            return (StoreReach.NonVariable, bound, null);
        if (bound is not VariableSymbol { DeclarationLine: not null } variable)
            return (StoreReach.Unbound, bound, null);

        return IsModuleBinding(variable, holder)
            ? (StoreReach.CrossesToModule, variable, null)
            : (StoreReach.CrossesToEnclosingFunction, variable, null);
    }

    /// <summary>
    /// Whether the current position's innermost host is a type body (R-SY, plan-4f7aad D4): with no function between them,
    /// a field or <c>@static</c> field initializer, a comprehension in one, or a property default (checked in the type
    /// body itself). A module variable's initializer is the module's, and a function-like scope (a lambda in an
    /// initializer) hosts its own store.
    /// </summary>
    private bool IsTypeBodyHostedStore()
    {
        for (var scope = _symbolTable.CurrentScope; scope != null; scope = scope.Parent)
        {
            switch (scope.Kind)
            {
                case SymbolTable.ScopeKind.TypeBody:
                    return true;
                case SymbolTable.ScopeKind.Module:
                case SymbolTable.ScopeKind.FunctionLike:
                    return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a crossing store's binding is the module's: held by the module scope, or a chain member
    /// an enclosing function's declared store left, whose root the module scope holds.
    /// </summary>
    private bool IsModuleBinding(VariableSymbol variable, Scope holder)
    {
        if (holder.Kind == SymbolTable.ScopeKind.Module)
            return true;

        var root = _semanticInfo.GetRootBinding(variable);
        return CurrentModuleScope()?.Lookup(root.Name, searchParent: false) is { } moduleBinding
            && ReferenceEquals(moduleBinding, root);
    }

    /// <summary>The seam for the five bare store forms (<see cref="BareStoreForm"/>).</summary>
    private bool TryRefuseBareStore(
        string name, Node bindingNode, BareStoreForm form, int line, int column, TextSpan? span)
        => TryRefuseStore(name, bindingNode, form, argumentKeyword: null, line, column, span);

    /// <summary>
    /// The seam for an <c>out x</c> / <c>ref x</c> argument over an existing variable (Q2): the callee
    /// writes <c>x</c>, so the argument is a store. A property or const operand is SPY0389 before it
    /// gets here (plan-775c50 D7).
    /// </summary>
    private bool TryRefuseArgumentStore(ModifiedArgument modArg, Identifier id)
        => TryRefuseStore(id.Name, id, form: null, modArg.Modifier.ToString().ToLowerInvariant(),
            id.LineStart, id.ColumnStart, id.Span);

    /// <summary>
    /// The ONE bare-store seam (D3). Reports true when the store is refused (and reported, here or by
    /// the refused declaration it falls under); false when the caller binds it: in its own function
    /// unchanged, or, declared, to the declared binding (<see cref="StatementStorePredecessor"/>
    /// and the walrus candidate ask the declaration), recorded for the emitter on the target's
    /// <see cref="TargetBinding.Writes"/>. A const it reaches is left to the caller's SPY0225 (an
    /// argument's SPY0389), so every route to a const keeps one code.
    /// </summary>
    private bool TryRefuseStore(
        string name, Node bindingNode, BareStoreForm? form, string? argumentKeyword, int line, int column, TextSpan? span)
    {
        var (reach, bound, declaration) = ClassifyStoreReach(name);
        switch (reach)
        {
            case StoreReach.Declared:
                if (declaration!.Refused)
                {
                    // The declaration is refused and reported (SPY0623 / SPY0225): its stores are not
                    // reported again, and none declares a local.
                    _semanticInfo.SetTargetBinding(bindingNode, new TargetBinding(TargetBindingKind.Rebinds));
                    return true;
                }

                if (IsNonVariableStoreTarget(declaration.Target))
                    return RefuseNonVariableStore(name, bindingNode, declaration.Target!, line, column, span);

                // A binder (plain, walrus, tuple and star element) records the written binding itself
                // (StoreTargetBinding); a form that binds no new symbol records it here: its target
                // identifier, read as the declared binding, is the store target.
                if (form is null or BareStoreForm.Augmented or BareStoreForm.CoalesceAssign)
                    _semanticInfo.SetTargetBinding(bindingNode, new TargetBinding(TargetBindingKind.Rebinds, DeclaredRoot(declaration)));
                return false;

            case StoreReach.NonVariable:
                return RefuseNonVariableStore(name, bindingNode, bound!, line, column, span);

            case StoreReach.CrossesToModule:
            case StoreReach.CrossesToEnclosingFunction:
                return TryRefuseCrossingStore(name, bindingNode, (VariableSymbol)bound!,
                    reach == StoreReach.CrossesToModule, form, argumentKeyword, line, column, span);

            case StoreReach.TypeBodyToModule:
                return TryRefuseCrossingStore(name, bindingNode, (VariableSymbol)bound!,
                    toModule: true, form, argumentKeyword, line, column, span, fromTypeBody: true);
        }

        // Same function, no function, or a name N6 does not own: the class-scope rule (#1786, R-Y) is
        // the bare forms' only other refusal.
        return form is { } bareForm && TryRefuseBareClassAttributeStore(name, bindingNode, bareForm, line, column, span);
    }

    /// <summary>
    /// An undeclared store that would cross a function boundary: SPY0621 with the declaration that
    /// writes the binding as its steer, and <c>let</c> for a new local. A const is left to the caller
    /// (SPY0225; an argument's SPY0389), as is a property passed as an argument (SPY0389); a
    /// <c>let</c> binding of another function is SPY0225, as declaring it is. A type body's initializer store
    /// (<paramref name="fromTypeBody"/>, R-SY) gets the same refusal with the type-body steer: no function hosts it to
    /// declare the binding.
    /// </summary>
    private bool TryRefuseCrossingStore(
        string name, Node bindingNode, VariableSymbol bound, bool toModule, BareStoreForm? form, string? argumentKeyword,
        int line, int column, TextSpan? span, bool fromTypeBody = false)
    {
        if (bound.IsConstant)
            return false;
        if (argumentKeyword != null && bound.IsModuleProperty)
            return false;

        _semanticInfo.SetTargetBinding(bindingNode, new TargetBinding(TargetBindingKind.Rebinds));

        var owner = toModule ? "the module's" : "the enclosing function's";
        if (IsLetBinding(bound))
        {
            AddError(
                $"Cannot write '{name}' from this function: it is a 'let' binding of {(toModule ? "the module" : "the enclosing function")}, "
                + $"which no store from another function may write. Bind a new local of another name",
                line, column, code: DiagnosticCodes.Semantic.InvalidAssignmentTarget, span: span);
            return true;
        }

        var store = argumentKeyword != null
            ? $"'{argumentKeyword} {name}'"
            : form switch
            {
                BareStoreForm.Augmented => $"The augmented store to '{name}'",
                BareStoreForm.Walrus => $"The ':=' store to '{name}'",
                BareStoreForm.TupleElement => $"The unpacking store to '{name}'",
                BareStoreForm.CoalesceAssign => $"The '??=' store to '{name}'",
                _ => $"The store to '{name}'",
            };
        if (argumentKeyword != null)
            store = $"The {store} argument";

        var keyword = toModule ? "global" : "nonlocal";
        var what = bound.IsModuleProperty ? "property"
            : bound.IsParameter ? "parameter"
            : toModule && CurrentModuleScope()?.LookupImportBinding(name) != null ? "imported variable"
            : "variable";
        if (fromTypeBody)
        {
            AddError(
                $"{store} would write {owner} {what} '{name}' from a type body (an initializer or a default), where no "
                + $"function hosts the store to declare 'global {name}' (N6, R-SY): write it from a method or function that "
                + $"declares 'global {name}', or bind another name",
                line, column, code: DiagnosticCodes.SemanticOverflow.UndeclaredCrossingStore, span: span);
            return true;
        }

        string steer;
        if (InnermostFunctionScope() is { Name: LambdaScopeName })
        {
            steer = $"a lambda cannot declare it; write it from a def that declares '{keyword} {name}', or bind another name";
        }
        else
        {
            steer = $"declare '{keyword} {name}' in this function to write it, or bind a new local with 'let {name} = ...'";
        }

        AddError(
            $"{store} would write {owner} {what} '{name}', and a bare store stays in its own function (N6): {steer}",
            line, column, code: DiagnosticCodes.SemanticOverflow.UndeclaredCrossingStore, span: span);
        return true;
    }

    /// <summary>
    /// Whether a store's binding is a name that is no variable (D4, R-KY): a def, a class, struct, enum,
    /// union or interface, a type alias, or a module name, of this program or imported — never a builtin's.
    /// </summary>
    private bool IsNonVariableStoreTarget(Symbol? bound)
        => bound is FunctionSymbol or TypeSymbol or TypeAliasSymbol or ModuleSymbol
            && !_symbolTable.BuiltinRegistry.IsBuiltinSymbol(bound);

    /// <summary>
    /// D4 (R-KY): a store, in any form and declared or not, to a name that is no variable is SPY0622. A
    /// definition is not storage a value can replace; <c>let</c> declares the new local the store meant.
    /// </summary>
    private bool RefuseNonVariableStore(string name, Node bindingNode, Symbol bound, int line, int column, TextSpan? span)
    {
        _semanticInfo.SetTargetBinding(bindingNode, new TargetBinding(TargetBindingKind.Rebinds));

        var kind = bound switch
        {
            FunctionSymbol => "a function",
            TypeSymbol type => type.TypeKind switch
            {
                TypeKind.Struct => "a struct",
                TypeKind.Enum => "an enum",
                TypeKind.Union => "a union",
                TypeKind.Interface => "an interface",
                TypeKind.Delegate => "a delegate",
                _ => "a class",
            },
            TypeAliasSymbol => "a type alias",
            ModuleSymbol => "a module",
            _ => "a definition",
        };
        AddError(
            $"Cannot store to '{name}': it is {kind}, not a variable, and a store cannot replace a definition (R-KY). "
            + $"Declare a new local with 'let {name} = ...'",
            line, column, code: DiagnosticCodes.SemanticOverflow.StoreToNonVariableName, span: span);
        return true;
    }

    /// <summary>
    /// The predecessor an inline <c>out x: T</c> / <c>out x: auto</c> may rebind (D8, O2): the calling
    /// function's own binding of the name, never one outside it. Outside a function (a call in a
    /// module-level initializer, #1974's) the lookup is today's.
    /// </summary>
    private Symbol? InlineOutSameFunctionBinding(string name)
    {
        var (reach, bound, _) = ClassifyStoreReach(name);
        return reach switch
        {
            StoreReach.SameFunction => bound,
            StoreReach.NoFunction or StoreReach.TypeBodyToModule => _symbolTable.Lookup(name, searchParents: true),
            _ => null,
        };
    }

    /// <summary>
    /// plan-4f7aad D1's store reader: the binding a store of <paramref name="name"/> at the current
    /// position writes under the current function's own declaration — the ROOT of the declared
    /// target's rebinding chain (<see cref="SemanticInfo.GetRootBinding"/>), the binding the
    /// declaration named, never a chain member a module-level store left after it — or null when the
    /// function does not declare the name, or its declaration is refused (reported once, SPY0623 /
    /// SPY0225). A target that is no variable (a def, a type, an alias, a module) is returned as it
    /// is; every store refuses it (D4, SPY0622). Read from the declaration record (the function's own
    /// <see cref="N6Declaration"/>), never by resolving the spelling on the scope chain, and callable before <c>SetTargetBinding</c>: a store's validation (its type, its
    /// mutability, <c>??=</c>, a walrus, an <c>out</c> / <c>ref</c> argument) asks it first,
    /// identifier and walrus targets alike. The declaration is found as the store seam finds it
    /// (<see cref="ClassifyStoreReach"/>): a nested function or a lambda with no declaration of its
    /// own gets null, its store being its own or N6's crossing store.
    /// </summary>
    private Symbol? DeclaredStoreRoot(string name)
        => ClassifyStoreReach(name) is (StoreReach.Declared, _, { } declaration) ? DeclaredRoot(declaration) : null;

    /// <summary>
    /// plan-4f7aad D2: the binding a bare store's VALIDATION reads — the <c>in</c>-parameter check and
    /// the <c>const</c> check of a plain, augmented or <c>??=</c> store, the <c>??=</c> slot's type and the
    /// walrus's candidate. Under the storing function's own declaration it is the declared binding
    /// (<see cref="DeclaredStoreRoot"/>; null for a refused declaration, whose stores the seam has
    /// already refused), so a nearer binding of the spelling in the holder — an <c>in</c> parameter, a
    /// <c>const</c>, a local of another type — never answers for it (#2424 c4, c5). A store its
    /// function does not declare is its own function's (N1-innermost), and the name walk answers it.
    /// </summary>
    private Symbol? StoreValidationBinding(string name)
        => ClassifyStoreReach(name) is (StoreReach.Declared, _, { } declaration)
            ? DeclaredRoot(declaration)
            : _symbolTable.Lookup(name, searchParents: true);

    /// <summary>
    /// The binding a declaration's stores write (<see cref="DeclaredStoreRoot"/>): the root of its
    /// target's rebinding chain, or the target itself when it is no variable; null for a refused
    /// declaration.
    /// </summary>
    private Symbol? DeclaredRoot(N6Declaration declaration)
        => declaration is { Refused: false, Target: { } target }
            ? target is VariableSymbol variable ? _semanticInfo.GetRootBinding(variable) : target
            : null;

    /// <summary>
    /// The target binding a bare store records: <see cref="TargetBindingKind.Rebinds"/> over a
    /// predecessor, else <see cref="TargetBindingKind.Declares"/>; under the function's declaration,
    /// the declared binding it writes (<see cref="TargetBinding.Writes"/>, the emitter's store target):
    /// the declaration's root, read through <see cref="DeclaredStoreRoot"/> (plan-4f7aad D1), never a
    /// chain member of it.
    /// </summary>
    private TargetBinding StoreTargetBinding(string name, bool rebinds)
    {
        var kind = rebinds ? TargetBindingKind.Rebinds : TargetBindingKind.Declares;
        return rebinds && DeclaredStoreRoot(name) is { } written
            ? new TargetBinding(kind, written)
            : new TargetBinding(kind);
    }
}
