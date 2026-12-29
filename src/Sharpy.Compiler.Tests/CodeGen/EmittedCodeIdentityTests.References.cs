using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The references that cannot be loaded, or are found by another spelling than their path: part of the leg <c>registry</c>.
/// Only the route through <see cref="CompilerApi"/> reports what the registry says of them.
/// </summary>
public partial class EmittedCodeIdentityTests
{
    private const string ReadsShapes = "from Shapes.Aa import Raw\n\ndef main():\n    print(Raw(1).`monday`)\n";

    /// <summary>The references of each input, and whether the directory of the shape assembly is a module path.</summary>
    private static readonly (string Slug, bool HasModulePath, Func<Workspace, string, string[]> References)[] ReferenceCases =
    [
        ("rooted", false, (ws, _) => [ws.ShapeAssembly]),
        ("absent-rooted", false, (_, directory) => [Path.Combine(directory, "nowhere.dll")]),
        ("absent-relative", true, (_, _) => ["nowhere/nothing.dll", "nothing"]),
        ("by-module-path", true, (_, _) => [ShapesAssembly + ".dll"]),
        ("by-module-path-without-extension", true, (_, _) => [ShapesAssembly]),
        ("by-working-directory", false, (ws, _) => [ws.ShapeAssembly, "Sharpy.Stdlib.dll"]),
        ("twice", true, (ws, _) => [ws.ShapeAssembly, ShapesAssembly, ws.ShapeAssembly]),
        ("no-assembly", false, (_, directory) => [WriteBytes(directory, "text.dll", "no assembly"u8.ToArray())]),
        ("empty", false, (_, directory) => [WriteBytes(directory, "empty.dll", [])]),
        ("cut-off", false, (ws, directory) => [WriteBytes(directory, "cut.dll", File.ReadAllBytes(ws.ShapeAssembly)[..200])]),
        ("directory", false, (_, directory) => [directory]),
        ("two-broken", false, (_, directory) => [WriteBytes(directory, "text.dll", "no assembly"u8.ToArray()), Path.Combine(directory, "nowhere.dll")]),
    ];

    private static string WriteBytes(string directory, string name, byte[] content)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    /// <summary>
    /// Each case twice: with its program in a file, and from memory. Only the second searches the module paths, as the
    /// first loads the references before it knows them.
    /// </summary>
    private static IEnumerable<Input> ReferenceInputs() =>
        from @case in ReferenceCases
        from inMemory in new[] { false, true }
        let slug = @case.Slug + (inMemory ? "-in-memory" : "")
        select new Input("registry/reference-" + slug, "registry: references", MustEmit: false, Configuration.Default, (_, ws) =>
        {
            var directory = Directory.CreateDirectory(Path.Combine(ws.Sources, "registry", slug)).FullName;
            var path = Path.Combine(directory, "main.spy");
            File.WriteAllText(path, ReadsShapes);
            var factory = new CapturingFactory(ws, quiet: false);
            var options = CompilerOptionsFactory.ForCli(outputType: "exe", features: FeatureFlags.None);
            string[] absent = [Path.Combine(directory, "no-such-directory")];
            options.ModulePaths = @case.HasModulePath ? [Path.GetDirectoryName(ws.ShapeAssembly)!, .. absent] : absent;
            string[] references = [CoreReference, StdlibReference, .. @case.References(ws, directory)];
            var api = new CompilerApi(NullLogger.Instance, references, factory);
            var result = inMemory ? api.Compile(ReadsShapes, options) : api.CompileFile(path, options);
            return new Outcome(result.Diagnostics.ToList(), result.GeneratedCSharpFiles, factory.Calls, inMemory ? null : path);
        })
        { MayFail = true };
}
