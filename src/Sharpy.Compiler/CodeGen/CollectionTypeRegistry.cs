using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.CodeGen;

/// <summary>
/// Metadata about a Sharpy collection type for code generation.
/// </summary>
internal sealed record CollectionTypeInfo(
    string AddMethodName,
    string SpreadMethodName);

/// <summary>
/// Registry of collection types, replacing hard-coded string comparisons
/// in the emitter with structured lookups.
/// </summary>
internal static class CollectionTypeRegistry
{
    private static readonly Dictionary<string, CollectionTypeInfo> _entries = new()
    {
        [BuiltinNames.List] = new CollectionTypeInfo(
            AddMethodName: "Add",
            SpreadMethodName: "Extend"),

        [BuiltinNames.Dict] = new CollectionTypeInfo(
            AddMethodName: "Add",
            SpreadMethodName: "Update"),

        [BuiltinNames.Set] = new CollectionTypeInfo(
            AddMethodName: "Add",
            SpreadMethodName: "UnionWith"),
    };

    /// <summary>
    /// Tries to get collection metadata for the given Sharpy type name.
    /// </summary>
    public static bool TryGet(string name, out CollectionTypeInfo info) =>
        _entries.TryGetValue(name, out info!);
}
