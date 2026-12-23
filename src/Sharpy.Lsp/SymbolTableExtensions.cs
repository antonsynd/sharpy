using Sharpy.Compiler.Semantic;

namespace Sharpy.Lsp;

/// <summary>
/// Lookups that fall back from the global (or current) scope to every module scope.
/// </summary>
internal static class SymbolTableExtensions
{
    /// <summary>All symbols: the global scope's, then each module scope's.</summary>
    public static IEnumerable<Symbol> AllSymbols(this SymbolTable table)
        => table.GlobalScope.GetAllSymbols().Concat(table.GetAllModuleScopeSymbols());

    /// <summary>The symbol the current scope sees by that name, else the first in a module scope.</summary>
    public static Symbol? LookupAnyScope(this SymbolTable table, string name)
        => table.Lookup(name) ?? table.LookupInModuleScopes(name);

    /// <summary>
    /// The first type in <see cref="AllSymbols"/> order with a method of that name declared on
    /// <paramref name="line"/>, and the method.
    /// </summary>
    public static (TypeSymbol Owner, FunctionSymbol Method)? FindMethodAt(
        this SymbolTable table, string name, int? line)
    {
        foreach (var type in table.AllSymbols().OfType<TypeSymbol>())
        {
            var method = type.Methods.Find(m =>
                string.Equals(m.Name, name, StringComparison.Ordinal)
                && m.DeclarationLine == line);
            if (method != null)
                return (type, method);
        }

        return null;
    }
}
