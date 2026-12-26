using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Project;
using Sharpy.Compiler.Services;
using Sharpy.TestInfrastructure.Integration;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The legs <c>warm</c> and <c>edited</c>: a second <c>--incremental</c> build of a fixture. The first build writes its
/// symbols and diagnostics to the cache on disk, the second reads them in place of the analysis, so a fact that the
/// cache keeps is seen here even where the first build's own output does not show it. The recorded outcome is the
/// second build's; what the cache held and what the whole-build replay says of it stand with its facts.
/// </summary>
public partial class EmittedCodeIdentityTests
{
    /// <summary>Every fixture directory that compiles, and of the single files a sixth.</summary>
    private static IEnumerable<Input> WarmInputs(IReadOnlyList<TestFixtureInfo> fixtures, bool isEdited) => fixtures
        .Where(f => f.ErrorFile is null && (f.IsMultiFile || (!isEdited && ProgramVariants.Fnv(f.TestName) % 6 == 0)))
        .Select(f => FixtureInput(isEdited ? "edited" : "warm", f, Configuration.Default with { Features = f.Features, Namespace = "Sharpy.Test" },
            (passed, ws) => BuildAgain(f, passed, isEdited, ws),
            isEdited ? "edited: directory fixtures" : f.IsMultiFile ? "warm: directory fixtures" : "warm: single-file fixtures") with
        // At the base, nine of the edited projects are refused: a module read from the cache lacks some inherited or
        // overloaded members. That refusal is recorded like any other outcome.
        { MayReuse = true, MustEmit = !isEdited });

    private static Outcome BuildAgain(TestFixtureInfo fixture, Configuration passed, bool isEdited, Workspace workspace)
    {
        var copy = Path.Combine(workspace.Sources, isEdited ? "edited" : "warm", fixture.TestName);
        var root = fixture.IsMultiFile ? fixture.SpyFilePath : Path.GetDirectoryName(fixture.SpyFilePath)!;
        foreach (var file in fixture.IsMultiFile ? SourceGlob.EnumerateSourceFiles(root, "*.spy", SearchOption.AllDirectories) : [fixture.SpyFilePath])
        {
            var target = Path.Combine(copy, Path.GetRelativePath(root, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        var entry = fixture.IsMultiFile ? EntryOf(fixture) : Path.GetFileName(fixture.SpyFilePath);
        var references = ReferencesOf(fixture);
        var options = ProjectCompilerOptions.Default with { Features = passed.FeatureFlags, Incremental = true };
        ProjectConfig Config() => ProjectOf(copy, entry,
            SourceGlob.EnumerateSourceFiles(copy, "*.spy", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList(), passed, workspace);

        var first = new ProjectCompiler(NullLogger.Instance, workspace.NewRegistry(references), options).Compile(Config(), CancellationToken.None);
        if (!first.Success)
            return new Outcome(first.Diagnostics.GetAll().ToList(), new Dictionary<string, string>(), [], null) { Exception = "the first build failed" };

        var kept = new StringBuilder("== replay\n");
        var replay = ProjectCompiler.TryReplayUpToDateBuild(Config(), options, NullLogger.Instance);
        AppendDiagnostics(kept, "kept", replay?.Diagnostics.GetAll() ?? [], workspace.Normalize);
        foreach (var (unit, code) in replay?.GeneratedCSharpFiles.OrderBy(u => u.Key, StringComparer.Ordinal) ?? Enumerable.Empty<KeyValuePair<string, string>>())
            kept.Append(workspace.Normalize(unit)).Append(" = ").Append(Escaped(workspace.Normalize(code))).Append('\n');
        kept.Append("== cache\n");
        foreach (var cache in Directory.EnumerateFiles(copy, ".sharpy-symbols", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            kept.AppendJoin('\n', JsonNode.Parse(File.ReadAllText(cache))!.ToJsonString(Indented).Split('\n').Select(workspace.Normalize)).Append('\n');

        if (isEdited)
            File.AppendAllText(Path.Combine(copy, entry), "\n# edited\n");
        var second = CompileProject(Config(), options, references, workspace);
        return second with { Detail = second.Detail! with { Text = second.Detail.Text + kept } };
    }

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
