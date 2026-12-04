namespace Sharpy.Compiler.Semantic;

/// <summary>Which outer binding a function's declaration names (N6, plan-074752 D2).</summary>
internal enum N6DeclarationKind
{
    /// <summary><c>global x</c>: the module's own variable or property, or one an import binds (Q3).</summary>
    Global,

    /// <summary><c>nonlocal x</c>: the nearest enclosing function scope that binds the name.</summary>
    Nonlocal,
}

/// <summary>
/// One name's N6 status in one function (R-RK: within one function a name is <c>global</c>,
/// <c>nonlocal</c> or neither for the whole function). Held on the function's <see cref="Scope"/>
/// (<see cref="Scope.LookupN6Declaration"/>) and asked by every use of the name in that function:
/// the read arm and the bare-store seam.
/// </summary>
/// <param name="Kind">The keyword that declared the name.</param>
/// <param name="Name">The declared name.</param>
/// <param name="Target">
/// The binding the declaration names: a module variable or property, an imported variable, an
/// enclosing function's variable or plain parameter — or, for a name that is no variable (a def, a
/// type, an alias, a module), that symbol, which every store refuses (D4). Null when the declaration
/// names nothing (refused with SPY0623).
/// </param>
/// <param name="Refused">
/// True when the declaration itself was refused (SPY0623, or SPY0225 over a <c>const</c> or a
/// <c>let</c>): the refusal is the one diagnostic, so a use of the name in the function reports
/// nothing further.
/// </param>
/// <param name="Line">The declaring statement's line.</param>
/// <param name="Column">The declaring statement's column.</param>
internal sealed record N6Declaration(
    N6DeclarationKind Kind, string Name, Symbol? Target, bool Refused, int Line, int Column)
{
    /// <summary>The keyword as written.</summary>
    public string Keyword => Kind == N6DeclarationKind.Global ? "global" : "nonlocal";
}
