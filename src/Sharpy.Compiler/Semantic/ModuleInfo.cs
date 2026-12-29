using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// Information about a loaded module
/// </summary>
/// <remarks>
/// When <see cref="IsNetModule"/> is true, the <see cref="Module"/> property will be null
/// because .NET assemblies don't have an AST representation. Always check <see cref="IsNetModule"/>
/// before accessing <see cref="Module"/> to avoid null reference errors.
/// </remarks>
internal class ModuleInfo
{
    public string Path { get; init; } = string.Empty;
    public Module Module { get; init; } = null!;
    /// <summary>
    /// The module's exports as loaded, before they become a <see cref="ModuleSymbol"/>. Same
    /// <see cref="ModuleExports"/> unit the symbol layer uses, so the staging layer cannot desync
    /// its two views either and the hand-off is a single copy of both (#1145).
    /// </summary>
    public ModuleExports ExportedSymbols { get; init; } = new();

    public Dictionary<string, List<FunctionSymbol>> FunctionOverloads { get; init; } = new();

    /// <summary>Exports a function, and files it with the overloads of its name.</summary>
    public void AddFunction(FunctionSymbol function)
    {
        if (!ExportedSymbols.ContainsKey(function.Name))
            ExportedSymbols.Add(function.Name, function);
        if (!FunctionOverloads.TryGetValue(function.Name, out var overloads))
            FunctionOverloads[function.Name] = overloads = new List<FunctionSymbol>();
        overloads.Add(function);
    }

    public bool IsNetModule { get; init; } = false;

    /// <summary>
    /// The .NET namespace name for CLR namespace modules (e.g., "System" for "system").
    /// Null for Sharpy stdlib modules loaded via [SharpyModule] and non-.NET modules.
    /// </summary>
    public string? NetNamespaceName { get; init; }

    /// <summary>
    /// The canonical module name (e.g., "mypackage.submodule") derived from the file path.
    /// Used for DefiningModule tracking in re-exported symbols.
    /// </summary>
    public string? CanonicalModuleName { get; init; }

    /// <summary>
    /// The C# namespace of the [SharpyModule] class (e.g., "Sharpy" for stdlib, "MyLib" for third-party).
    /// Used by the emitter to generate fully-qualified using directives for cross-namespace imports.
    /// Null for .spy source modules and CLR namespace modules.
    /// </summary>
    public string? CSharpNamespace { get; init; }

    /// <summary>
    /// The simple C# class name of the [SharpyModule] class backing this module
    /// (e.g., "EmailModule" for "email"). Used by the emitter to alias the module
    /// to its real class instead of guessing a PascalCase name. Null for .spy source
    /// modules and CLR namespace modules.
    /// </summary>
    public string? CSharpClassName { get; init; }

    /// <summary>
    /// Indicates if this is an error recovery module created when the actual module couldn't be found.
    /// Error recovery modules contain placeholder symbols that suppress cascading errors in TypeChecker.
    /// </summary>
    public bool IsErrorRecovery { get; init; } = false;

    /// <summary>
    /// Indicates this is a stub module created during circular import deferral.
    /// Stub modules contain only type declarations, of every kind but an alias — enough for type
    /// annotation resolution but not for runtime usage.
    /// </summary>
    public bool IsStub { get; init; } = false;
}
