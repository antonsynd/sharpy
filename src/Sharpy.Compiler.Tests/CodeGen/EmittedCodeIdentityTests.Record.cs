using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
    private const string CodeGenPrefix = "CodeGen/";

    private static readonly JsonSerializerOptions ManifestFormat = new() { WriteIndented = true };

    /// <summary>One input of a record; its text is the file <c>inputs/&lt;id&gt;.txt</c>.</summary>
    private sealed record Recorded(string Group, string? Probe, int Units, string Hash, IReadOnlyList<string> Failures);

    /// <summary>
    /// A record: a directory with this manifest and one text file per input, so that <c>diff -r</c> reads two of them.
    /// </summary>
    private sealed record EmitRecord(
        string Scope, string Assembly, SortedDictionary<string, string> Sources, IReadOnlyList<string> Surface, IReadOnlyList<string> Seen,
        SortedDictionary<string, Recorded> Inputs)
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public string Directory { get; init; } = "";

        [System.Text.Json.Serialization.JsonIgnore]
        public int ProbeCount => Inputs.Values.Select(i => i.Probe).OfType<string>().Distinct(StringComparer.Ordinal).Count();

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
            else if (requireFull)
                problems.Add($"{side}: the record is {Scope}, and only a full one can be compared");
            return problems;
        }

        private IEnumerable<string> MissingFromFullRecord()
        {
            var emitting = Inputs.Values.Where(i => i.Units > 0).Select(i => i.Group).ToHashSet(StringComparer.Ordinal);
            return RequiredSeen.Except(Seen, StringComparer.Ordinal).Select(s => $"no input was emitted with {s}")
                .Concat(RequiredGroups.Except(emitting, StringComparer.Ordinal).Select(g => $"no input of '{g}' emitted a unit"))
                .Concat(MissingSurfaceControls(Surface).Select(c => $"the public surface lacks its control {c}"))
                .Concat(Sources.ContainsKey(CodeGenPrefix + "RoslynEmitter.cs") ? [] : ["the source checksums lack the emitter"]);
        }

        /// <summary>The files are the ones the manifest was written for: none edited, lost or left over.</summary>
        private IEnumerable<string> DamagedFiles()
        {
            var root = Path.Combine(Directory, InputsDirectory);
            var present = System.IO.Directory.EnumerateFiles(root, "*.txt", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/')[..^".txt".Length]).ToHashSet(StringComparer.Ordinal);
            return present.Except(Inputs.Keys, StringComparer.Ordinal).Select(id => $"{id}: a file the manifest does not name")
                .Concat(Inputs.Where(i => !present.Contains(i.Key) || HashOf(TextOf(i.Key)) != i.Value.Hash)
                    .Select(i => $"{i.Key}: its file is not the one recorded"));
        }
    }

    /// <summary>Writes a record as its inputs arrive; until <see cref="Complete"/> the manifest says it is unfinished.</summary>
    private sealed class RecordWriter
    {
        private readonly string _directory;
        private readonly SortedDictionary<string, Recorded> _inputs = new(StringComparer.Ordinal);
        private readonly SortedSet<string> _seen = new(StringComparer.Ordinal);

        public RecordWriter(string directory)
        {
            _directory = directory;
            var inputs = Path.Combine(directory, InputsDirectory);
            if (Directory.Exists(inputs))
            {
                if (!File.Exists(Path.Combine(directory, ManifestFile)))
                    throw new InvalidOperationException($"{inputs} exists and no record made it: choose another directory");
                Directory.Delete(inputs, recursive: true);
            }

            Directory.CreateDirectory(inputs);
            File.Delete(Path.Combine(directory, CompareFile));
            File.Delete(Path.Combine(directory, SummaryFile));
            WriteManifest(Snapshot(UnfinishedScope, "", [], []));
        }

        public void Add(string id, Result result)
        {
            var path = EmitRecord.PathOf(_directory, id);
            lock (_inputs)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                _inputs.Add(id, result.Recorded);
                _seen.UnionWith(result.Seen);
            }

            File.WriteAllText(path, result.Text);
        }

        public EmitRecord Complete(string scope)
        {
            var assembly = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(CompilerAssembly.Location)));
            var sources = CompilerSourcesInPdb().Where(s => s.Key.StartsWith(CodeGenPrefix, StringComparison.Ordinal));
            var record = Snapshot(scope, assembly, new SortedDictionary<string, string>(sources.ToDictionary(), StringComparer.Ordinal),
                PublicSurface(CompilerAssembly));
            WriteManifest(record);
            return EmitRecord.Load(_directory);
        }

        private EmitRecord Snapshot(string scope, string assembly, SortedDictionary<string, string> sources, IReadOnlyList<string> surface) =>
            new(scope, assembly, sources, surface, _seen.ToList(), _inputs) { Directory = _directory };

        private void WriteManifest(EmitRecord record) =>
            File.WriteAllText(Path.Combine(_directory, ManifestFile), JsonSerializer.Serialize(record, ManifestFormat) + "\n");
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

    /// <summary>Members the surface is known to hold: a list without them was not read from the compiler.</summary>
    private static IEnumerable<string> MissingSurfaceControls(IReadOnlyList<string> surface) =>
        new[] { ("ICodeEmitter", "GenerateCompilationUnit"), ("EmittedTreePrecedence", "Violations") }
            .Where(c => !surface.Any(l => l.StartsWith($"Sharpy.Compiler.CodeGen.{c.Item1}: public", StringComparison.Ordinal)
                && l.Contains($" {c.Item2}(", StringComparison.Ordinal)))
            .Select(c => $"{c.Item1}.{c.Item2}");

    /// <summary>
    /// The exported types of the emitter's namespace with their base types, and the public and protected members each
    /// declares, with signatures and constant values.
    /// </summary>
    private static List<string> PublicSurface(Assembly assembly) =>
        assembly.GetExportedTypes().Where(t => (t.Namespace + ".").StartsWith("Sharpy.Compiler.CodeGen.", StringComparison.Ordinal))
            .SelectMany(t => MembersOf(t).Prepend(Describe(t))).OrderBy(l => l, StringComparer.Ordinal).ToList();

    private static string Describe(Type type)
    {
        var kind = type.IsInterface ? "interface" : type.IsEnum ? "enum" : type.IsValueType ? "struct" : "class";
        var modifiers = (kind, type.IsAbstract, type.IsSealed) switch
        {
            ("class", true, true) => "static ",
            ("class", true, false) => "abstract ",
            ("class", false, true) => "sealed ",
            _ => "",
        };
        var bases = type.GetInterfaces().Select(i => i.ToString()).OrderBy(i => i, StringComparer.Ordinal).ToList();
        if (type.BaseType is { } baseType)
            bases.Insert(0, baseType.ToString());
        return $"{modifiers}{kind} {type}" + (bases.Count == 0 ? "" : " : " + string.Join(", ", bases));
    }

    private static IEnumerable<string> MembersOf(Type type)
    {
        const BindingFlags declared = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static bool IsVisible(MethodBase m) => m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly;
        static string Access(bool isPublic, bool isStatic) => (isPublic ? "public" : "protected") + (isStatic ? " static" : "");
        static string Parameters(MethodBase m) => string.Join(", ", m.GetParameters().Select(p =>
            $"{(p.IsOut ? "out " : "")}{p.ParameterType} {p.Name}{(p.HasDefaultValue ? $" = {p.RawDefaultValue ?? "null"}" : "")}"));

        foreach (var method in type.GetMethods(declared).Where(IsVisible))
        {
            var dispatch = method.IsAbstract ? " abstract" : method.IsVirtual && !method.IsFinal ? " virtual" : "";
            var generics = method.IsGenericMethodDefinition ? $"<{string.Join(", ", method.GetGenericArguments().Select(a => a.Name))}>" : "";
            yield return $"{type}: {Access(method.IsPublic, method.IsStatic)}{dispatch} {method.ReturnType} {method.Name}{generics}({Parameters(method)})";
        }

        foreach (var constructor in type.GetConstructors(declared).Where(c => IsVisible(c) && !c.IsStatic))
            yield return $"{type}: {Access(constructor.IsPublic, false)} .ctor({Parameters(constructor)})";
        foreach (var field in type.GetFields(declared).Where(f => f.IsPublic || f.IsFamily || f.IsFamilyOrAssembly))
        {
            yield return $"{type}: {Access(field.IsPublic, field.IsStatic)}{(field.IsInitOnly ? " readonly" : "")} {field.FieldType} {field.Name}"
                + (field.IsLiteral ? $" = {field.GetRawConstantValue() ?? "null"}" : "");
        }
    }
}
