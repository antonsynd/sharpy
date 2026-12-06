using System.Collections.Immutable;
using Sharpy.Compiler.Parser.Ast;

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

    /// <summary>
    /// The escaped identity (#1281; plan-4f7aad T9), decided once at the declaration: whether a BARE use of the name
    /// reaches <see cref="Target"/>. False when the target is backtick-escaped (only an escaped declaration names one):
    /// a bare read under it is the builtin, or nothing, as a bare read of an escaped binding is anywhere. The read
    /// (<c>LookupBySpelling</c>) and the callee read it, never the symbol's own flag.
    /// </summary>
    public bool BareSpellingReaches { get; init; } = true;
}

/// <summary>
/// One name a body's <c>global</c> / <c>nonlocal</c> statement declares, as the pre-pass found it
/// before any body was checked (plan-4f7aad D1).
/// </summary>
/// <param name="Kind">The keyword that declared the name.</param>
/// <param name="Name">The declared name, as written on the declaration line.</param>
/// <param name="ModuleBinding">
/// For <c>global</c>, the module scope's own binding of the spelling when the pre-pass ran — a
/// module variable or property, an import's binding, or a name that is no variable (the declaration
/// refuses it later); null when the module binds none, and always null for <c>nonlocal</c>, which
/// resolves at the declaring body's entry (<c>TypeChecker.DeclareN6Names</c>). The declaration's own
/// verdict (a refusal, its <see cref="N6Declaration.Target"/>) is <see cref="N6Declaration"/>'s.
/// </param>
internal sealed record N6DeclaredSpelling(N6DeclarationKind Kind, DeclaredName Name, Symbol? ModuleBinding);

/// <summary>
/// The names one function or accessor body declares <c>global</c> / <c>nonlocal</c> (plan-4f7aad
/// D1): recorded by <c>TypeChecker.RecordN6BodyDeclarations</c> before any body is checked,
/// node-keyed on the declaring <c>FunctionDef</c>, <c>PropertyDef</c>, <c>EventDef</c> or
/// <c>PropertyObserver</c> (<c>SemanticInfo.GetN6BodyDeclarations</c>). Only a body that declares
/// something has a record.
/// </summary>
/// <param name="Names">Every declared name in source order, a repeat included.</param>
internal sealed record N6BodyDeclarations(ImmutableArray<N6DeclaredSpelling> Names)
{
    /// <summary>
    /// The name's first declaration in the body, which gives it its status for the whole body
    /// (R-RK); null when the body does not declare it.
    /// </summary>
    public N6DeclaredSpelling? Governing(string name)
    {
        foreach (var declared in Names)
        {
            if (string.Equals(declared.Name.Name, name, StringComparison.Ordinal))
                return declared;
        }

        return null;
    }
}
