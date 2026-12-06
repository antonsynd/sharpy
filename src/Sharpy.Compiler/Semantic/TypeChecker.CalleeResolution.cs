using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// What a bare callee, or a bare reference to a function, denotes: the symbol the scope walk bound,
/// and the declarations a call of it chooses among (plan-777361 D5).
/// </summary>
/// <param name="Bound">The symbol the bare read's walk bound, or null when nothing in scope binds the name.</param>
/// <param name="Overloads">
/// The declarations a call chooses among: the builtin registry's set when the name denotes the
/// builtin, the overload list the bound user function belongs to, or null (a single user function,
/// a variable, a type the user declared, a module).
/// </param>
/// <param name="DenotesBuiltin">
/// Whether the name denotes the builtin: nothing bound it, or what bound it is the registry's own
/// symbol (a builtin function, or a builtin type whose conversions <see cref="Overloads"/> holds).
/// </param>
/// <param name="IsClassBodyMember">
/// Whether the name is a class-body read of a member its type body declares that the class-body rule (plan-777361 D3)
/// bound: the call is of the member's VALUE, typed by the read, whatever an outer binding of the name is. A property
/// or an event has no symbol of its own, so <see cref="Bound"/> is null for one.
/// </param>
internal readonly record struct BareCallee(
    Symbol? Bound, List<FunctionSymbol>? Overloads, bool DenotesBuiltin, bool IsClassBodyMember = false)
{
    /// <summary>The bound symbol as a function, or null.</summary>
    public FunctionSymbol? Function => Bound as FunctionSymbol;

    /// <summary>The builtin registry's set when the name denotes the builtin, else null.</summary>
    public List<FunctionSymbol>? BuiltinOverloads => DenotesBuiltin ? Overloads : null;

    /// <summary>The overload list of the bound user function, else null.</summary>
    public List<FunctionSymbol>? UserOverloads => DenotesBuiltin ? null : Overloads;
}

/// <summary>
/// TypeChecker partial class: the ONE callee resolver (plan-777361 D5; N1, the innermost binding wins).
/// </summary>
/// <remarks>
/// <para>A bare callee resolves by the scope walk a bare read uses and dispatches on the symbol it
/// bound, whatever an outer binding of the name is. Before D5 each call route asked its own question
/// by NAME: <c>SymbolTable.LookupFunctionOverloads</c> walks the chain's overload lists alone, past
/// every inner binding, and <c>BuiltinRegistry.GetFunctionOverloads</c> answers the builtin whatever
/// shadows it. So a local, a parameter or a nested <c>def</c> spelled like an overloaded module
/// function, or a variable spelled like a builtin, was dispatched to the outer declaration.</para>
/// <para>Every TypeChecker route that resolves a bare callee or a bare function reference asks this
/// file. <c>DispatchSiteInventoryTests.BareCalleeLookups_AreTheResolversOwnOrARosteredRemainder</c>
/// pins the direct overload lookups left in the TypeChecker at this file's and a rostered remainder,
/// each with its reason (a declaration's own symbol, a qualified <c>builtins.X</c>, a resolved
/// type's conversions).</para>
/// </remarks>
internal partial class TypeChecker
{
    /// <summary>
    /// The bare callee <paramref name="callee"/> as the bare read bound it: a class-body member the
    /// read bound (<c>TryResolveClassBodySiblingRead</c>, the class-body rule, plan-777361 D3: an
    /// earlier member, or a forward one no outer binding holds), recorded on the identifier with its
    /// sibling-read fact, else the scope walk. Read after <c>CheckExpression</c> has checked the
    /// callee, which records the sibling read. A METHOD is the call's function; any other member (a
    /// field, a property, an event) is a value the call invokes by its type, never the outer binding
    /// of its name the walk would find past a member with no type-body binding of its own.
    /// </summary>
    /// <remarks>
    /// A read from a body — a method's, a lambda's, a comprehension's — records no sibling read
    /// (plan-777361 D4): the walk crossed the type body there, and its binding is the callee's.
    /// </remarks>
    private BareCallee ResolveBareCallee(Identifier callee)
    {
        if (_semanticInfo.GetClassBodySiblingRead(callee) != null)
        {
            if (_semanticInfo.GetIdentifierSymbol(callee) is FunctionSymbol siblingMethod)
                return new BareCallee(siblingMethod, null, DenotesBuiltin: false);

            return new BareCallee(_semanticInfo.GetIdentifierSymbol(callee), null, DenotesBuiltin: false,
                IsClassBodyMember: true);
        }

        return BareCalleeOf(callee.Name, BareBindingOf(callee));
    }

    /// <summary>
    /// The binding a bare name denotes for a consumer that holds its identifier (N6, plan-4f7aad D1 /
    /// D2): the symbol the identifier's read recorded (<c>SetIdentifierSymbol</c>, through
    /// <c>LookupBySpelling</c>) — under a function's <c>global</c> / <c>nonlocal</c> declaration the
    /// declared binding, never a nearer one of the spelling; else the read's own innermost binding
    /// (N1). A consumer that runs before the identifier is checked (<paramref name="beforeRead"/>:
    /// lambda-body pre-inference, whose body a later pass may check again in another context) gets the
    /// read's answer the same way: the governing declaration's binding, else the walk's. The callee,
    /// the lambda body's callee and operand, a delegate callee and <c>functools.partial</c>'s target
    /// all ask here, so none resolves the spelling past the declaration.
    /// </summary>
    /// <remarks>
    /// A registry symbol the read recorded for a bare spelling of an escape-declared user symbol
    /// (<c>LookupBySpelling</c>'s escape rule, #1281) is not taken: each consumer keeps its own escape
    /// handling over the walk's binding, as before (the escaped identity is plan-4f7aad T9's). A name
    /// whose declaration was refused for naming no binding answers nothing (plan-4f7aad T9): the refusal
    /// is the one diagnostic, and no consumer infers from the walk's binding of the spelling.
    /// </remarks>
    private Symbol? BareBindingOf(Identifier id, bool beforeRead = false)
    {
        if (!beforeRead && _semanticInfo.GetIdentifierSymbol(id) is { } recorded
            && !_symbolTable.BuiltinRegistry.IsBuiltinSymbol(recorded))
            return recorded;

        return DeclarationGoverning(id.Name) switch
        {
            { Refused: true, Target: null } => null,
            { Target: { } declared } => declared,
            _ => _symbolTable.Lookup(id.Name),
        };
    }

    /// <summary>
    /// The bare name <paramref name="name"/> resolved from the current scope by the bare read's walk,
    /// for a site that holds only the spelling (a generic reference's callee name, <c>range</c>).
    /// </summary>
    private BareCallee ResolveBareCallee(string name)
        => BareCalleeOf(name, _symbolTable.Lookup(name));

    /// <summary>
    /// What <paramref name="name"/> denotes given <paramref name="bound"/>, the symbol the walk bound
    /// for it. The one place in the TypeChecker that reads a bare name's overload list or the builtin
    /// registry's function set for it.
    /// </summary>
    private BareCallee BareCalleeOf(string name, Symbol? bound)
    {
        var registry = _symbolTable.BuiltinRegistry;
        if (bound == null || registry.IsBuiltinSymbol(bound))
            return new BareCallee(bound, registry.GetFunctionOverloads(name), DenotesBuiltin: true);

        return bound is FunctionSymbol function
            ? new BareCallee(bound, OverloadListOf(name, function), DenotesBuiltin: false)
            : new BareCallee(bound, null, DenotesBuiltin: false);
    }

    /// <summary>
    /// The overload list <paramref name="function"/> belongs to, read up the current scope chain, or
    /// null for a single declaration. Membership is identity through the import clone chain
    /// (<see cref="Symbol.DeclarationRoot"/>), so an outer scope's list of the same spelling, the one
    /// an inner <c>def</c> or binding shadows, is never the answer.
    /// </summary>
    private List<FunctionSymbol>? OverloadListOf(string name, FunctionSymbol function)
    {
        var root = function.DeclarationRoot();
        for (var scope = _symbolTable.CurrentScope; scope != null; scope = scope.Parent)
        {
            if (scope.LookupFunctionOverloads(name, searchParent: false) is { } overloads
                && ContainsDeclaration(overloads, function, root))
            {
                return overloads;
            }
        }

        return null;
    }

    /// <summary>Whether <paramref name="overloads"/> holds <paramref name="function"/>, or a symbol whose declaration
    /// root is <paramref name="root"/> (the function's).</summary>
    private static bool ContainsDeclaration(List<FunctionSymbol> overloads, FunctionSymbol function, Symbol root)
    {
        for (var i = 0; i < overloads.Count; i++)
        {
            var overload = overloads[i];
            if (ReferenceEquals(overload, function) || ReferenceEquals(overload.DeclarationRoot(), root))
                return true;
        }

        return false;
    }
}
