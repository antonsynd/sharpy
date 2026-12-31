using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Services;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Utilities;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// ImportResolver partial class: small visibility/predicate helpers, public lookup helpers,
/// and error-recovery symbol/module factories.
/// </summary>
internal partial class ImportResolver
{
    /// <summary>
    /// Whether a module member can be from-imported: every member but a PRIVATE one. The level is
    /// the one the declaration has for other modules (<see cref="AccessLevelConventions.OfModuleMember"/>,
    /// escape included, #2033) — the level qualified access <c>lib.name</c> reads — not the raw
    /// spelling: a <c>StartsWith("__")</c> test refused <c>from lib import `__f`</c> for a public
    /// <c>`__f`</c> that <c>lib.`__f`()</c> reached, and the dunder <c>__f__</c> likewise.
    /// </summary>
    private static bool IsDirectlyImportable(Symbol symbol)
        => AccessLevelConventions.OfModuleMember(symbol) != AccessLevel.Private;

    /// <summary>
    /// Check if a symbol name is exported by 'import *' (public symbols only)
    /// </summary>
    private static bool IsExportedByImportAll(string symbolName)
    {
        return !symbolName.StartsWith("_");
    }

    /// <summary>
    /// Filter symbols for 'import *' - only includes public symbols
    /// </summary>
    public Dictionary<string, Symbol> GetImportAllSymbols(ModuleInfo moduleInfo)
    {
        return moduleInfo.ExportedSymbols
            .Where(kvp => IsExportedByImportAll(kvp.Key))
            .ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
    }

    /// <summary>
    /// Search all loaded modules in the cache for a TypeSymbol with the given name.
    /// Used to discover transitive base types that were parsed but not explicitly imported.
    /// </summary>
    public TypeSymbol? FindTypeInLoadedModules(string typeName)
    {
        return _moduleLoader.FindTypeInLoadedModules(typeName);
    }

    /// <summary>
    /// What an import of a Python module that Sharpy has as native syntax is told: for the module, and for a name of it.
    /// </summary>
    private static (string ModuleMessage, Func<string, string> MessageFor, string Code)? NativeSyntaxRedirect(string moduleName)
        => moduleName switch
        {
            "typing" => (TypingEquivalences.GenericModuleMessage, TypingEquivalences.GetMessage,
                DiagnosticCodes.Semantic.TypingModuleRedirect),
            "dataclasses" => (DataclassesEquivalences.GenericModuleMessage, DataclassesEquivalences.GetMessage,
                DiagnosticCodes.Semantic.DataclassesModuleRedirect),
            _ => null
        };

    /// <summary>
    /// Creates an error recovery symbol for a failed import.
    /// Error recovery symbols are placeholders that prevent cascading "undefined identifier"
    /// errors in the TypeChecker when the root cause (import failure) has already been reported.
    /// </summary>
    /// <param name="name">The name of the imported symbol that couldn't be resolved</param>
    /// <param name="moduleName">The module name that failed to resolve</param>
    /// <param name="line">Declaration line for diagnostics</param>
    /// <param name="column">Declaration column for diagnostics</param>
    /// <returns>A VariableSymbol marked as error recovery with UnknownType</returns>
    private static Symbol CreateErrorRecoverySymbol(string name, string moduleName, int? line, int? column)
    {
        // Use VariableSymbol with UnknownType as a safe placeholder
        // This allows the symbol to be found in the symbol table without crashing
        // the TypeChecker, while IsErrorRecovery suppresses cascading error messages
        return new VariableSymbol
        {
            Name = name,
            Kind = SymbolKind.Variable,
            Type = SemanticType.Unknown,
            IsErrorRecovery = true,
            OriginalModule = moduleName,
            DeclarationLine = line,
            DeclarationColumn = column,
            NameDeclarationLine = null,
            NameDeclarationColumn = null
        };
    }

    /// <summary>
    /// The module that an import answers with when it does not resolve or is refused. <see cref="ModuleInfo.IsErrorRecovery"/>
    /// is the caller's: a refused from-import (typing, dataclasses, namedtuple, __future__) leaves it false.
    /// </summary>
    private static ModuleInfo ErrorRecoveryModule(string moduleName, bool isErrorRecovery) => new()
    {
        Path = $"<error-recovery:{moduleName}>",
        IsErrorRecovery = isErrorRecovery
    };

    /// <summary>
    /// <see cref="ErrorRecoveryModule(string, bool)"/> for a from-import: it exports a placeholder under each TARGET
    /// name (the alias if present: ProjectCompiler Phase 4 falls back to the alias when the module exports nothing
    /// under the imported name), and marks that name as a root cause, so that later "undefined identifier" errors
    /// are suppressed. A star import names nothing.
    /// </summary>
    private ModuleInfo ErrorRecoveryModule(FromImportStatement fromImport, bool isErrorRecovery = false)
    {
        var module = ErrorRecoveryModule(fromImport.Module, isErrorRecovery);
        foreach (var importAlias in fromImport.Names)
        {
            var targetName = importAlias.AsName ?? importAlias.Name;
            module.ExportedSymbols.Add(targetName, CreateErrorRecoverySymbol(
                targetName, fromImport.Module, importAlias.LineStart, importAlias.ColumnStart));
            _diagnostics.MarkAsRootCause(targetName);
        }
        return module;
    }
}
