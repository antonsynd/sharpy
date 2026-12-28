using System.IO.Compression;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sharpy.Compiler.CodeGen;
using Sharpy.Compiler.Project;
using Sharpy.TestInfrastructure.Integration;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>A record on disk, and the identity of the compiler that made it.</summary>
public partial class EmittedCodeIdentityTests
{
    private const string FullScope = "full";
    private const string UnfinishedScope = "unfinished";
    private const string ManifestFile = "manifest.json";
    private const string InputsDirectory = "inputs";
    private const string CompareFile = "compare.txt";
    private const string SummaryFile = "summary.txt";
    private const string TimesFile = "times.txt";
    private const string FactsDirectory = "facts";
    private const string ClrSymbolsFile = "clr-symbols.txt";
    private const string CodeGenPrefix = "CodeGen/";

    /// <summary>The directories whose sources a record states and whose public surface it lists.</summary>
    private static readonly string[] CoveredPrefixes = [CodeGenPrefix, "Lowering/", "Semantic/"];

    private static readonly JsonSerializerOptions ManifestFormat = new() { WriteIndented = true };

    /// <summary>
    /// One input of a record; its text is the file <c>inputs/&lt;id&gt;.txt</c>, and <paramref name="Facts"/> the digest
    /// that names its facts, a file they share with every input that left the same. <paramref name="Unanswered"/>: it had
    /// no outcome within its limit; <paramref name="NeverFinishes"/>: which was stated beforehand.
    /// </summary>
    private sealed record Recorded(string Group, string? Probe, int Units, string Hash, IReadOnlyList<string> Failures, string? Facts = null, int Errors = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Unanswered = false,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool NeverFinishes = false);

    /// <summary>
    /// A record: a directory with this manifest and one text file per input, so that <c>diff -r</c> reads two of them.
    /// </summary>
    private sealed record EmitRecord(
        string Scope, string Assembly, SortedDictionary<string, string> Sources, IReadOnlyList<string> Surface, IReadOnlyList<string> Seen,
        SortedDictionary<string, Recorded> Inputs)
    {
        [JsonIgnore]
        public string Directory { get; init; } = "";

        [JsonIgnore]
        public int ProbeCount => Inputs.Values.Select(i => i.Probe).OfType<string>().Distinct(StringComparer.Ordinal).Count();

        /// <summary>Which record this is: where it lies, and digests of its compiler and of that one's covered sources.</summary>
        public string Identity(string side) =>
            $"{side} {Directory} assembly={HashPrefix(Assembly)} sources={HashPrefix(HashOf(string.Join('\n', Sources)))}";

        private static string HashPrefix(string hash) => hash.Length > 16 ? hash[..16] : hash;

        /// <summary>Makes a record that is about to be replaced, or whose replacement is refused, useless as one.</summary>
        public static void MarkUnfinished(string directory)
        {
            if (!File.Exists(Path.Combine(directory, ManifestFile)))
                return;
            DeleteReports(directory);
            new EmitRecord(UnfinishedScope, "", [], [], [], []) { Directory = directory }.WriteManifest();
        }

        public static void DeleteReports(string directory)
        {
            if (!File.Exists(Path.Combine(directory, ManifestFile)))
                return;
            File.Delete(Path.Combine(directory, CompareFile));
            File.Delete(Path.Combine(directory, SummaryFile));
        }

        public void WriteManifest() =>
            File.WriteAllText(Path.Combine(Directory, ManifestFile), JsonSerializer.Serialize(this, ManifestFormat) + "\n");

        /// <summary>The facts of an input, or "" for a route that hands none out.</summary>
        public string FactsOf(string id) => Inputs[id].Facts is { } digest ? ReadFacts(FactsPathOf(Directory, digest)) : "";

        public static string FactsPathOf(string directory, string digest) => Path.Combine(directory, FactsDirectory, digest[..2], digest + ".gz");

        private static string ReadFacts(string path)
        {
            using var reader = new StreamReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress));
            return reader.ReadToEnd();
        }

        public static void WriteFacts(string path, string text)
        {
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var writer = new StreamWriter(new GZipStream(File.Create(path), CompressionLevel.Fastest));
            writer.Write(text);
        }

        /// <summary>The symbols of assemblies by the digest that the facts name them with.</summary>
        public IReadOnlyDictionary<string, string> ClrSymbols() =>
            File.Exists(Path.Combine(Directory, ClrSymbolsFile))
                ? File.ReadLines(Path.Combine(Directory, ClrSymbolsFile)).ToDictionary(l => l[..l.IndexOf(' ')], StringComparer.Ordinal)
                : new Dictionary<string, string>();

        public string TextOf(string id) => File.ReadAllText(PathOf(Directory, id));

        public static string PathOf(string directory, string id) => Path.Combine(directory, InputsDirectory, id + ".txt");

        public static EmitRecord Load(string directory)
        {
            var manifest = Path.Combine(directory, ManifestFile);
            if (!File.Exists(manifest))
                throw new InvalidOperationException($"{directory} is not a record: no {ManifestFile}");
            var record = JsonSerializer.Deserialize<EmitRecord>(File.ReadAllText(manifest), ManifestFormat)!;
            return record with
            {
                Directory = directory,
                Sources = new SortedDictionary<string, string>(record.Sources, StringComparer.Ordinal),
                Inputs = new SortedDictionary<string, Recorded>(record.Inputs, StringComparer.Ordinal),
            };
        }

        /// <summary>What disqualifies this record by itself, before it is held against another.</summary>
        public List<string> Problems(string side, bool requireFull)
        {
            var problems = Inputs.SelectMany(i => i.Value.Failures.Select(f => $"{side}: {i.Key}: {f}")).ToList();
            problems.AddRange(DamagedFiles().Select(f => $"{side}: {f}"));
            if (Inputs.Count == 0)
                problems.Add($"{side}: the record holds no input");
            if (Scope == FullScope)
                problems.AddRange(MissingFromFullRecord().Select(m => $"{side}: {m}"));
            else if (requireFull || Scope == UnfinishedScope)
                problems.Add($"{side}: the record is {Scope}, and only a full one can be compared");
            return problems;
        }

        /// <summary>
        /// What disqualifies this record as a base: an input without an answer must be stated to have none, lest a slow
        /// machine take it out of the contract, and the statement must be true.
        /// </summary>
        public IEnumerable<string> AnswerProblems(string side) => Inputs.Where(i => i.Value.Unanswered != i.Value.NeverFinishes)
            .Select(i => $"{side}: {i.Key}: " + (i.Value.Unanswered ? "no answer within the limit" : "it answered, and it is stated never to finish"));

        /// <summary>One source of each covered directory: a list without it was not read from the compiler.</summary>
        public static readonly string[] SourceControls =
            [CodeGenPrefix + "RoslynEmitter.cs", "Lowering/LoweringPass.cs", "Semantic/SemanticInfo.cs", "Semantic/Validation/ValidationPipeline.cs"];

        private IEnumerable<string> MissingFromFullRecord()
        {
            var emitting = Inputs.Values.Where(i => i.Units > 0).Select(i => i.Group).ToHashSet(StringComparer.Ordinal);
            return RequiredSeen.Except(Seen, StringComparer.Ordinal).Select(s => $"no input was emitted with {s}")
                .Concat(RequiredGroups.Except(emitting, StringComparer.Ordinal).Select(g => $"no input of '{g}' emitted a unit"))
                .Concat(RefusedGroups.Except(Inputs.Values.Where(i => i.Errors > 0).Select(i => i.Group), StringComparer.Ordinal).Select(g => $"no input of '{g}' was refused"))
                .Concat(MissingSurfaceControls(Surface).Select(c => $"the public surface lacks its control {c}"))
                .Concat(SourceControls.Where(s => !Sources.ContainsKey(s)).Select(s => $"the source checksums lack {s}"));
        }

        /// <summary>The files are the ones the manifest was written for: none edited, lost or left over.</summary>
        private IEnumerable<string> DamagedFiles()
        {
            var root = Path.Combine(Directory, InputsDirectory);
            var present = System.IO.Directory.EnumerateFiles(root, "*.txt", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/')[..^".txt".Length]).ToHashSet(StringComparer.Ordinal);
            return present.Except(Inputs.Keys, StringComparer.Ordinal).Select(id => $"{id}: a file the manifest does not name")
                .Concat(Inputs.AsParallel().AsOrdered().Where(i => !present.Contains(i.Key) || HashOf(TextOf(i.Key)) != i.Value.Hash)
                    .Select(i => $"{i.Key}: its file is not the one recorded"))
                .Concat(Inputs.Values.Select(i => i.Facts).OfType<string>().Distinct(StringComparer.Ordinal).AsParallel().AsOrdered()
                    .Where(f => !File.Exists(FactsPathOf(Directory, f)) || HashOf(ReadFacts(FactsPathOf(Directory, f))) != f)
                    .Select(f => $"facts {f}: the file is not the one recorded"));
        }
    }

    /// <summary>Writes a record as its inputs arrive; until <see cref="Complete"/> the manifest says it is unfinished.</summary>
    private sealed class RecordWriter
    {
        private readonly string _directory;
        private readonly SortedDictionary<string, Recorded> _inputs = new(StringComparer.Ordinal);
        private readonly SortedSet<string> _seen = new(StringComparer.Ordinal);
        private readonly HashSet<string> _facts = new(StringComparer.Ordinal);
        private readonly SortedDictionary<string, string> _clrSymbols = new(StringComparer.Ordinal);

        public RecordWriter(string directory)
        {
            _directory = directory;
            var inputs = Path.Combine(directory, InputsDirectory);
            if (Directory.Exists(inputs))
            {
                if (!File.Exists(Path.Combine(directory, ManifestFile)))
                    throw new InvalidOperationException($"{inputs} exists and no record made it: choose another directory");
                Directory.Delete(inputs, recursive: true);
                if (Directory.Exists(Path.Combine(directory, FactsDirectory)))
                    Directory.Delete(Path.Combine(directory, FactsDirectory), recursive: true);
                File.Delete(Path.Combine(directory, ClrSymbolsFile));
            }

            Directory.CreateDirectory(inputs);
            Snapshot(UnfinishedScope, "", [], []).WriteManifest();
            EmitRecord.DeleteReports(directory);
        }

        public void Add(string id, Result result)
        {
            var path = EmitRecord.PathOf(_directory, id);
            var isNew = false;
            lock (_inputs)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                _inputs.Add(id, result.Recorded);
                _seen.UnionWith(result.Seen);
                foreach (var (digest, symbol) in result.Detail?.ClrSymbols ?? new Dictionary<string, string>())
                    _clrSymbols.TryAdd(digest, symbol);
                isNew = result.Recorded.Facts is { } facts && _facts.Add(facts);
            }

            File.WriteAllText(path, result.Text);
            if (isNew)
                EmitRecord.WriteFacts(EmitRecord.FactsPathOf(_directory, result.Recorded.Facts!), result.Detail!.Text);
        }

        public EmitRecord Complete(string scope)
        {
            var assembly = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(CompilerAssembly.Location)));
            var sources = CompilerSourcesInPdb().Where(s => CoveredPrefixes.Any(p => s.Key.StartsWith(p, StringComparison.Ordinal)));
            var record = Snapshot(scope, assembly, new SortedDictionary<string, string>(sources.ToDictionary(), StringComparer.Ordinal),
                PublicSurface(CompilerAssembly));
            if (_clrSymbols.Count > 0)
                File.WriteAllLines(Path.Combine(_directory, ClrSymbolsFile), _clrSymbols.Select(s => $"{s.Key} {Escaped(s.Value)}"));
            record.WriteManifest();
            return EmitRecord.Load(_directory);
        }

        private EmitRecord Snapshot(string scope, string assembly, SortedDictionary<string, string> sources, IReadOnlyList<string> surface) =>
            new(scope, assembly, sources, surface, _seen.ToList(), _inputs) { Directory = _directory };
    }

    private static Assembly CompilerAssembly => typeof(RoslynEmitter).Assembly;

    /// <summary>
    /// The compiler's sources and their SHA-256 as its PDB states them, relative to the project. Two builds of one
    /// source hash differently as assemblies and equally here.
    /// </summary>
    private static Dictionary<string, string> CompilerSourcesInPdb()
    {
        using var assembly = new PEReader(File.OpenRead(CompilerAssembly.Location));
        using var pdb = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.ChangeExtension(CompilerAssembly.Location, ".pdb")));
        var reader = pdb.GetMetadataReader();

        var codeView = assembly.ReadDebugDirectory().Single(e => e.Type == DebugDirectoryEntryType.CodeView);
        var expected = new BlobContentId(assembly.ReadCodeViewDebugDirectoryData(codeView).Guid, codeView.Stamp);
        if (new BlobContentId(reader.DebugMetadataHeader!.Id) != expected)
            throw new InvalidOperationException("the compiler's PDB is not the one its assembly was built with");

        var sha256 = new Guid("8829d00f-11b8-4213-878b-770e8597ac16");
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var document in reader.Documents.Select(reader.GetDocument))
        {
            if (RelativeToCompiler(reader.GetString(document.Name)) is not { } name)
                continue;
            if (reader.GetGuid(document.HashAlgorithm) != sha256)
                throw new InvalidOperationException($"the PDB states no SHA-256 for {name}");
            sources.Add(name, Convert.ToHexString(reader.GetBlobBytes(document.Hash)));
        }

        return sources;
    }

    private static Dictionary<string, string> CompilerSourcesOnDisk() =>
        SourceGlob.EnumerateSourceFiles(Path.Combine(FixtureRoots.RepositoryRoot, "src", "Sharpy.Compiler"), "*.cs", SearchOption.AllDirectories)
            .Select(path => (Name: RelativeToCompiler(path), Path: path)).Where(f => f.Name is not null)
            .ToDictionary(f => f.Name!, f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f.Path))), StringComparer.Ordinal);

    /// <summary>A path below <c>src/Sharpy.Compiler/</c> that holds a source; null for build output and anything else.</summary>
    private static string? RelativeToCompiler(string path)
    {
        const string project = "/src/Sharpy.Compiler/";
        path = path.Replace('\\', '/');
        var at = path.LastIndexOf(project, StringComparison.Ordinal);
        var name = at < 0 ? null : path[(at + project.Length)..];
        return name is null || name.StartsWith("obj/", StringComparison.Ordinal) || name.StartsWith("bin/", StringComparison.Ordinal) ? null : name;
    }

    /// <summary>Every source whose build is not the file on disk: edited, added or deleted since.</summary>
    private static List<string> StaleSources(IReadOnlyDictionary<string, string> built, IReadOnlyDictionary<string, string> onDisk) =>
        built.Keys.Union(onDisk.Keys, StringComparer.Ordinal)
            .Where(name => built.GetValueOrDefault(name) != onDisk.GetValueOrDefault(name))
            .OrderBy(name => name, StringComparer.Ordinal).ToList();
}
