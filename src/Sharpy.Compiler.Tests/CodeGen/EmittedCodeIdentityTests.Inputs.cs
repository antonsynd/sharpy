using System.Text.RegularExpressions;
using Sharpy.Compiler.Project;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Shared;
using Sharpy.TestInfrastructure;
using Sharpy.TestInfrastructure.Integration;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>The input set: which program is compiled, in which configuration, by which route.</summary>
public partial class EmittedCodeIdentityTests
{
    private static readonly string[] AllLegs = ["a", "b", "c", "d", "probes", "wrong", "limits", "warm", "edited", "lsp", "registry", "crowded", "variants", "shapes", "echo"];

    /// <summary>The groups a full record must hold at least one emitting input of.</summary>
    private static readonly string[] RequiredGroups =
    [
        "a: single-file fixtures", "a: directory fixtures", "a: stdlib-tests fixtures", "a: stdlib.spyproj", "a: tests.spyproj",
        "b: single-file fixtures", "b: directory fixtures", "b: stdlib-tests fixtures",
        "c: @test fixtures", "c: probes", "d: t1 programs",
        "warm: directory fixtures", "warm: single-file fixtures", "edited: directory fixtures", "variants: of a single file", "variants: of a file of a project",
        "shapes: cold", "shapes: unchanged", "shapes: edited", "echo: of a single file",
    ];

    /// <summary>The groups that hold programs which are refused: a full record must hold an error in each.</summary>
    private static readonly string[] RefusedGroups =
        ["a: single-file fixtures", "wrong: probes", "limits: single-file fixtures", "limits: directory fixtures",
            "lsp: single-file fixtures", "lsp: directory fixtures", "variants: of a single file", "variants: of a file of a project",
            "shapes: cold", "shapes: edited", "shapes: limited", "echo: of a single file"];

    private static readonly string[] AllGroups = RequiredGroups.Union(RefusedGroups, StringComparer.Ordinal).ToArray();

    private static readonly string CoreReference = SharpyCoreReference.Location;
    private static readonly string StdlibReference = Path.Combine(Path.GetDirectoryName(CoreReference)!, "Sharpy.Stdlib.dll");

    private static string ProbeDirectory =>
        Path.Combine(FixtureRoots.RepositoryRoot, "src", "Sharpy.Compiler.Tests", "CodeGen", "EmitIdentityProbes");

    /// <summary>
    /// The configuration an input asks for. <paramref name="NamespaceWhenAlone"/> is the root namespace when the
    /// compilation turns out to hold one file only, where that differs (an entry file without local imports).
    /// </summary>
    private sealed record Configuration(
        bool Host, bool Lines, string Output, string Namespace, IReadOnlyList<string> Features, string? NamespaceWhenAlone = null)
    {
        /// <summary>The emitter's logger answers that no level is enabled.</summary>
        public bool Quiet { get; init; }

        /// <summary><c>--max-errors</c>; 0 for none.</summary>
        public int MaxErrors { get; init; }

        /// <summary><c>--warn-as-error</c></summary>
        public bool WarningsAsErrors { get; init; }

        public static readonly Configuration Default = new(Host: false, Lines: true, "exe", "", []);

        public bool IsExecutable => Output == "exe";

        public FeatureFlags FeatureFlags => FeatureFlags.None.Enable(Features);

        public Configuration WithBothSwitchesOff() => this with { Host = false, Lines = false };

        public override string ToString() =>
            $"host={OnOff(Host)} lines={OnOff(Lines)} output={Output} namespace={Namespace} features={string.Join(',', Features)}{(Quiet ? " quiet" : "")}"
            + (MaxErrors > 0 ? $" max-errors={MaxErrors}" : "") + (WarningsAsErrors ? " warn-as-error" : "");
    }

    /// <summary>
    /// One recorded compilation. <see cref="Compile"/> receives the configuration to pass to the compiler; what the
    /// emitter then saw is held against <see cref="Asked"/>.
    /// </summary>
    private sealed record Input(string Id, string Group, bool MustEmit, Configuration Asked, Func<Configuration, Workspace, Outcome> Compile)
    {
        public string? Probe { get; init; }
        public bool IsLarge { get; init; }

        /// <summary>What the input's text says of its origin.</summary>
        public string? Note { get; init; }

        /// <summary>
        /// A broken program may crash the base compiler. The crash is then part of its text, and no failure: a record of
        /// the base would otherwise never be green.
        /// </summary>
        public bool MayFail { get; init; }

        /// <summary>Units may come from the cache of an earlier build, so the emitter may see fewer than come out.</summary>
        public bool MayReuse { get; init; }

        /// <summary>
        /// The base compiler never finishes on this program, which puts it outside the contract: it is listed and not
        /// compared. An answer of the base makes the statement a problem.
        /// </summary>
        public bool NeverFinishes { get; init; }
    }

    private static List<Input> SelectInputs(Settings settings)
    {
        var legs = settings.Legs ?? AllLegs;
        var fixtures = FixtureDiscoveryHelper.DiscoverFixturesFrom(FixtureRoots.All.ToArray()).ToList();
        var probes = ReadProbes(ProbeDirectory);
        var unknown = (settings.Probes ?? []).Except(probes.Select(p => p.Name), StringComparer.Ordinal).ToList();
        if (unknown.Count > 0)
            throw new InvalidOperationException($"no probe is named {string.Join(", ", unknown)}");

        // Naming probes and no leg asks for those probes alone.
        var corpora = settings.Probes is null || settings.Legs is not null;
        return legs.SelectMany(leg => InputsOf(leg, fixtures, probes))
            .Where(i => i.Probe is null ? corpora : settings.Probes?.Contains(i.Probe, StringComparer.Ordinal) ?? true)
            .Where(i => settings.Filter?.IsMatch(i.Id) ?? true)
            .ToList();
    }

    private static IEnumerable<Input> InputsOf(string leg, IReadOnlyList<TestFixtureInfo> fixtures, IReadOnlyList<Probe> probes) => leg switch
    {
        "a" => fixtures.Select(SuiteInput).Append(SpyProjectInput("Sharpy.Stdlib", "spy", "stdlib.spyproj"))
            .Append(SpyProjectInput("Sharpy.Stdlib.Tests", "Spy", "tests.spyproj")),
        "b" => fixtures.Select(CliInput),
        "c" => fixtures.Where(IsSingleFileWithTests).Select(ReplInput)
            .Concat(probes.Where(p => !p.IsProject).Select(p => ProbeInput(p, "c/probes", "c: probes", p.Asked.WithBothSwitchesOff()))),
        "d" => probes.Where(IsOwnProbe).Select(p => ProbeInput(p, "d", "d: t1 programs", p.Asked)),
        "wrong" => ReadProbes(WrongProbeDirectory).Select(p => ProbeInput(p, "wrong", "wrong: probes", p.Asked) with { MustEmit = false, MayFail = true, Probe = null }),
        "limits" => fixtures.Where(f => f.ErrorFile is not null || f.WarningFile is not null).Select(LimitedInput)
            .Concat(ReadProbes(WrongProbeDirectory).Select(p => ProbeInput(p, "limits/probes", "limits: probes", p.Asked with { MaxErrors = 2, WarningsAsErrors = true })
                with
            { MustEmit = false, MayFail = true, Probe = null })),
        "warm" or "edited" => WarmInputs(fixtures, leg == "edited"),
        "lsp" => LspInputs(fixtures),
        "registry" => [new Input("registry/builtins", "registry: builtins", MustEmit: false, Configuration.Default, (_, ws) =>
        {
            var (text, symbols) = SemanticFacts.OfBuiltins(new BuiltinRegistry(), ws.Normalize);
            return new Outcome([], new Dictionary<string, string>(), [], null) { Detail = new Detail(text, symbols, []) };
        }), .. ReferenceInputs()],
        "crowded" => CrowdedInputs(),
        "variants" => VariantInputs(fixtures),
        "echo" => EchoInputs(fixtures),
        "shapes" => ShapeInputs(),
        "probes" => probes.Where(p => !IsOwnProbe(p)).Select(p => ProbeInput(p, "probes", "probes", p.Asked)),
        _ => throw new ArgumentOutOfRangeException(nameof(leg), leg, "not a leg"),
    };

    /// <summary>The file-based suites: a single file runs in the test host, a directory is a project without one.</summary>
    private static Input SuiteInput(TestFixtureInfo fixture)
    {
        var asked = Configuration.Default with { Host = !fixture.IsMultiFile, Features = fixture.Features };
        return fixture.IsMultiFile
            ? FixtureInput("a", fixture, asked with { Namespace = "Sharpy.Test" },
                (passed, ws) => CompileDirectory(fixture.SpyFilePath, EntryOf(fixture), passed, ReferencesOf(fixture), ws))
            : FixtureInput("a", fixture, asked,
                (passed, ws) => CompileSingleFile("a/" + fixture.TestName, fixture.SpyFilePath, passed, ReferencesOf(fixture), ws));
    }

    /// <summary><c>sharpyc run</c> and <c>emit csharp</c> on the fixture's entry file.</summary>
    private static Input CliInput(TestFixtureInfo fixture)
    {
        var asked = Configuration.Default with { Features = fixture.Features, Quiet = true };
        return fixture.IsMultiFile
            ? FixtureInput("b", fixture, asked with { Namespace = SyntheticProject.DefaultMultiFileRootNamespace, NamespaceWhenAlone = "" },
                (passed, ws) => CompileEntryFile(Path.Combine(fixture.SpyFilePath, EntryOf(fixture)), passed, ReferencesOf(fixture), ws, throughApi: true))
            : FixtureInput("b", fixture, asked,
                (passed, ws) => CompileSingleFile("b/" + fixture.TestName, fixture.SpyFilePath, passed, ReferencesOf(fixture), ws, throughApi: true));
    }

    /// <summary>
    /// A program with something to report, as the CLI compiles it with two errors allowed and warnings made errors: one
    /// report more, or one out of order, then takes the place of another.
    /// </summary>
    private static Input LimitedInput(TestFixtureInfo fixture)
    {
        var asked = Configuration.Default with { Features = fixture.Features, MaxErrors = 2, WarningsAsErrors = true };
        return (fixture.IsMultiFile
            ? FixtureInput("limits", fixture, asked with { Namespace = "Sharpy.Test" },
                (passed, ws) => CompileDirectory(fixture.SpyFilePath, EntryOf(fixture), passed, ReferencesOf(fixture), ws), "limits: directory fixtures")
            : FixtureInput("limits", fixture, asked,
                (passed, ws) => CompileSingleFile("limits/" + fixture.TestName, fixture.SpyFilePath, passed, ReferencesOf(fixture), ws), "limits: single-file fixtures"))
            with
        { MustEmit = false };
    }

    private static Input ReplInput(TestFixtureInfo fixture) =>
        FixtureInput("c", fixture, Configuration.Default.WithBothSwitchesOff() with { Features = fixture.Features },
            (passed, ws) => CompileSingleFile("c/" + fixture.TestName, fixture.SpyFilePath, passed, ReferencesOf(fixture), ws),
            "c: @test fixtures");

    private static Input FixtureInput(
        string leg, TestFixtureInfo fixture, Configuration asked, Func<Configuration, Workspace, Outcome> compile, string? group = null)
    {
        group ??= fixture.RootLabel == FixtureRoots.StdlibTests.Label ? $"{leg}: stdlib-tests fixtures"
            : fixture.IsMultiFile ? $"{leg}: directory fixtures" : $"{leg}: single-file fixtures";
        return new Input($"{leg}/{fixture.TestName}", group, MustEmit: fixture.ErrorFile is null, asked, compile);
    }

    private static bool IsSingleFileWithTests(TestFixtureInfo fixture) =>
        !fixture.IsMultiFile && File.ReadAllText(fixture.SpyFilePath).Contains("@test", StringComparison.Ordinal);

    private static string EntryOf(TestFixtureInfo fixture) => FileBasedIntegrationTestsBase.FindEntryPoint(fixture.SpyFilePath);

    private static string[] ReferencesOf(TestFixtureInfo fixture) =>
        fixture.RootLabel == FixtureRoots.StdlibTests.Label ? [CoreReference, StdlibReference] : [CoreReference];

    private static Input SpyProjectInput(params string[] path)
    {
        var file = Path.Combine([FixtureRoots.RepositoryRoot, "src", .. path]);
        var config = ProjectFileParser.Load(file, "Debug");
        var asked = new Configuration(config.TestHost, config.EmitLineDirectives, config.OutputType, config.RootNamespace, config.Features);
        return new Input($"a/projects/{path[^1]}", $"a: {path[^1]}", MustEmit: true, asked,
            (_, ws) => CompileSpyProject(config, [CoreReference, StdlibReference], ws))
        { IsLarge = true };
    }

    /// <summary>A program under <see cref="ProbeDirectory"/> and the configuration it states.</summary>
    private sealed record Probe(string Name, string Path, bool IsProject, Configuration Asked);

    private static readonly Regex ProbeName = new("^[a-z]+[0-9]+[a-z]?_[a-z0-9]+(_[a-z0-9]+)*$", RegexOptions.Compiled);
    private const string ProbeLine = "# probe:";
    private static readonly Regex NearProbeLine = new(@"^\s*#\s*probes?\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private const string ProbeConfigFile = "probe.cfg";
    private const string ProbeEntryFile = "main.spy";

    /// <summary>
    /// Programs that reach the report sites and branches of the validators and of the type checker, and the tables of the
    /// lowering, that no other input does, or that change where one of the checker's rules is broken. Most have a
    /// diagnostic that no fixture has; some are right. Read like the probes, and named r&lt;number&gt;_&lt;what is reached&gt;.
    /// </summary>
    private static string WrongProbeDirectory => Path.Combine(Path.GetDirectoryName(ProbeDirectory)!, "ReportProbes");

    private static bool IsOwnProbe(Probe probe) => probe.Name.StartsWith("t1_", StringComparison.Ordinal);

    private static Input ProbeInput(Probe probe, string prefix, string group, Configuration asked)
    {
        string[] references = [CoreReference, StdlibReference];
        var id = $"{prefix}/{probe.Name}";
        return new Input(id, group, MustEmit: true, asked, (passed, ws) => probe.IsProject
            ? CompileDirectory(probe.Path, ProbeEntryFile, passed, references, ws)
            : CompileSingleFile(id, probe.Path, passed, references, ws))
        { Probe = probe.Name };
    }

    /// <summary>Every entry of the directory is a well-formed probe or an error: an ignored one would record nothing.</summary>
    private static List<Probe> ReadProbes(string directory) =>
        Directory.EnumerateFileSystemEntries(directory).OrderBy(p => p, StringComparer.Ordinal).Select(ReadProbe).ToList();

    private static Probe ReadProbe(string path)
    {
        var isProject = Directory.Exists(path);
        var name = isProject ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
        InvalidOperationException Malformed(string why) => new($"probe {path}: {why}");

        if (!ProbeName.IsMatch(name) || (!isProject && Path.GetExtension(path) != ".spy"))
            throw Malformed("a probe is <candidate>_<slug>.spy or a directory <candidate>_<slug>/, in lower snake case");

        var sources = isProject ? SourceGlob.EnumerateSourceFiles(path, "*.spy", SearchOption.AllDirectories).ToList() : [path];
        var stated = "";
        if (isProject)
        {
            if (!File.Exists(Path.Combine(path, ProbeConfigFile)))
                throw Malformed($"no {ProbeConfigFile} (an empty one means the defaults)");
            stated = File.ReadAllText(Path.Combine(path, ProbeConfigFile)).Trim();
        }
        else if (File.ReadLines(path).FirstOrDefault() is { } first && first.StartsWith(ProbeLine, StringComparison.Ordinal))
        {
            stated = first[ProbeLine.Length..].Trim();
        }

        var firstPlaceToLook = isProject ? 0 : 1;
        if (sources.Any(s => File.ReadLines(s).Skip(firstPlaceToLook).Any(l => l.TrimStart().StartsWith(ProbeLine, StringComparison.Ordinal))))
            throw Malformed($"'{ProbeLine}' configures nothing except as the first line of a single-file probe");
        if (sources.Select(s => File.ReadLines(s).FirstOrDefault() ?? "").FirstOrDefault(IsNearMiss) is { } miss)
            throw Malformed($"'{miss}' configures nothing: a single-file probe states its configuration as '{ProbeLine} <settings>'");

        Configuration asked;
        try
        {
            asked = ParseProbeConfiguration(stated);
        }
        catch (FormatException ex)
        {
            throw Malformed(ex.Message);
        }

        if (isProject && asked.IsExecutable && !File.Exists(Path.Combine(path, ProbeEntryFile)))
            throw Malformed($"an executable project probe needs {ProbeEntryFile}");
        return new Probe(name, path, isProject, asked);
    }

    private static bool IsNearMiss(string line) => NearProbeLine.IsMatch(line) && !line.StartsWith(ProbeLine, StringComparison.Ordinal);

    private static Configuration ParseProbeConfiguration(string stated)
    {
        var asked = Configuration.Default;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in stated.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var (key, value) = pair.Split('=', 2, StringSplitOptions.TrimEntries) is [var k, var v] ? (k, v) : (pair, "?");
            if (!seen.Add(key))
                throw new FormatException($"'{key}' is stated twice");
            asked = (key, value) switch
            {
                ("host", "on" or "off") => asked with { Host = value == "on" },
                ("lines", "on" or "off") => asked with { Lines = value == "on" },
                ("output", "exe" or "library") => asked with { Output = value },
                ("namespace", _) when Regex.IsMatch(value, @"^(\w+(\.\w+)*)?$") => asked with { Namespace = value },
                ("features", _) => asked with { Features = ParseFeatures(value) },
                _ => throw new FormatException($"'{pair}' is not a setting (host, lines, output, namespace, features)"),
            };
        }

        return asked;
    }

    private static List<string> ParseFeatures(string value)
    {
        var features = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        foreach (var feature in features)
        {
            if (!FeatureFlags.TryValidate(feature, out var error))
                throw new FormatException(error);
        }

        return features;
    }
}
