using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpy.Compiler.Project;
using Sharpy.TestInfrastructure.Integration;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The leg <c>shapes</c>: programs whose symbols do not come from compiled source. A file that the incremental cache
/// serves is restored, not compiled: a .NET base is bound again by its simple name (#2114), and a cached type is split
/// wrongly where the project's path holds a separator of the type codec (#2123). A module outside the project's sources
/// is refused at its import and still read, and a referenced assembly has shapes no Sharpy source can write.
/// </summary>
/// <remarks>
/// The programs are a table here and not files under <c>ReportProbes/</c>: Windows cannot check out some of the
/// directory names. Those that the leg <c>wrong</c> compiles as well are read from there (<see cref="ProbeShapes"/>).
/// </remarks>
public partial class EmittedCodeIdentityTests
{
    /// <summary>One project: <c>lib.spy</c> where there is one, <c>main.spy</c>, further sources and what lies beside the sources.</summary>
    private sealed record Shape(string Id, string? Lib, string Main)
    {
        /// <summary><c>main.spy</c> as the first build sees it. Null: the program itself, which then gets a comment.</summary>
        public string? Before { get; init; }

        /// <summary>The project directory's own name.</summary>
        public string Directory { get; init; } = "plain";

        /// <summary>Modules that are no sources of the project, by their path from its directory.</summary>
        public IReadOnlyDictionary<string, string> Outside { get; init; } = new Dictionary<string, string>();

        /// <summary>Further sources of the project, by their path from its directory. Where one starts with <c>../</c>, that directory is the pinned source root.</summary>
        public IReadOnlyDictionary<string, string> Beside { get; init; } = new Dictionary<string, string>();

        /// <summary>Folders that modules are imported from, by their path from the project's directory; those of <see cref="Outside"/> besides.</summary>
        public string[] ModulePaths { get; init; } = [];

        /// <summary>Edits of one source each: a phase of its own per edit, behind <see cref="Phases"/>.</summary>
        public Edit[] Edits { get; init; } = [];

        public string[] Phases { get; init; } = [Cold, Edited];

        /// <summary>The phases that never finish at the base (<see cref="Input.NeverFinishes"/>).</summary>
        public string[] Hangs { get; init; } = [];

        public IEnumerable<string> Texts => Outside.Values.Append(Lib ?? "").Append(Main).Concat(Beside.Values);
    }

    /// <summary>
    /// The second build finds one source changed. <paramref name="Before"/> is what the first build saw of it, null for the
    /// program's own text, which then gets a comment; <paramref name="Served"/> names the files that come from the cache.
    /// </summary>
    private sealed record Edit(string File, string? Before, params string[] Served)
    {
        public string Phase => "edited-" + Path.ChangeExtension(File, null).Replace("../", "", StringComparison.Ordinal).Replace('/', '-');
    }

    /// <summary>One clean build.</summary>
    private const string Cold = "cold";

    /// <summary>The program built twice: the second build reads both files from the cache.</summary>
    private const string Untouched = "unchanged";

    /// <summary><c>main.spy</c> is edited between two builds: the second reads <c>lib.spy</c>, and it alone, from the cache.</summary>
    private const string Edited = "edited";

    /// <summary>As <see cref="Edited"/>, with two errors allowed and warnings made errors in the second build.</summary>
    private const string Limited = "limited";

    private const string NothingYet = "def main():\n    print(1)\n";

    private static IEnumerable<Input> ShapeInputs() =>
        from shape in Shapes()
        where IsLegalHere(shape.Directory)
        from phase in shape.Phases.Concat(shape.Edits.Select(e => e.Phase))
        let id = $"shapes/{shape.Id}/{phase}"
        let asked = Configuration.Default with { Namespace = "Shaped", MaxErrors = phase == Limited ? 2 : 0, WarningsAsErrors = phase == Limited }
        select new Input(id, $"shapes: {(phase.StartsWith(Edited, StringComparison.Ordinal) ? Edited : phase)}", MustEmit: false, asked, (passed, ws) =>
        {
            try
            {
                return CompileShape(id, shape, phase, passed, ws);
            }
            catch (Exception ex)
            {
                // The compiler reports its own failures. What is thrown out of here is a shape that was not made.
                return new Outcome([], new Dictionary<string, string>(), [], null) { Setup = [$"threw {ex.GetType().FullName}: {ex.Message}"] };
            }
        })
        {
            MayFail = true,
            MayReuse = true,
            NeverFinishes = shape.Hangs.Contains(phase, StringComparer.Ordinal),
            Note = $"in {shape.Directory}",
        };

    /// <summary>Whether this system can make a directory of the name.</summary>
    private static bool IsLegalHere(string directory) =>
        !OperatingSystem.IsWindows() || directory.IndexOfAny(['|', '<', '>', ':', '"', '?', '*']) < 0;

    private static Outcome CompileShape(string id, Shape shape, string phase, Configuration passed, Workspace workspace)
    {
        var parent = Path.Combine(workspace.Sources, id);
        if (CodecSeparator.IsMatch(parent))
            throw new InvalidOperationException($"{parent} holds a separator of the type codec: choose another TMPDIR");
        var directory = Path.Combine(parent, shape.Directory);
        string Write(string name, string text)
        {
            var path = Path.GetFullPath(Path.Combine(directory, name));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
            return path;
        }

        foreach (var (name, text) in shape.Outside)
            Write(name, text);
        var programs = new Dictionary<string, string>(shape.Beside) { ["main.spy"] = shape.Main };
        if (shape.Lib is { } lib)
            programs["lib.spy"] = lib;
        var everyFile = programs.Keys.ToArray();
        var edit = shape.Edits.SingleOrDefault(e => e.Phase == phase)
            ?? (phase is Edited or Limited ? new Edit("main.spy", shape.Before, [.. everyFile.Where(f => f != "main.spy")]) : null);
        var sources = programs.Select(p => Write(p.Key, p.Key == edit?.File ? edit.Before ?? p.Value : p.Value)).Order(StringComparer.Ordinal).ToList();
        string[] Names(string[] files) => [.. files.Select(f => Path.GetFileName(f))];
        string[] built = shape.Texts.Any(t => t.Contains("from Shapes.", StringComparison.Ordinal)) ? [workspace.ShapeAssembly] : [];
        ProjectConfig Config()
        {
            var config = ProjectOf(directory, "main.spy", [.. sources], passed, workspace,
                everyFile.Any(f => f.StartsWith("../", StringComparison.Ordinal)) ? directory : null);
            config.References.AddRange(built);
            config.ModulePaths.AddRange(shape.ModulePaths.Select(d => Path.GetFullPath(Path.Combine(directory, d))));
            config.ModulePaths.AddRange(shape.Outside.Keys.Select(Path.GetDirectoryName).OfType<string>().Where(d => d.Length > 0)
                .Select(d => Path.Combine(directory, d)).Distinct(StringComparer.Ordinal));
            return config;
        }

        string[] references = [CoreReference, StdlibReference, .. built];
        return phase switch
        {
            Cold => CompileProject(Config(), passed, references, workspace),
            Untouched => BuildAgain(Config, references, passed, workspace, edit: null, served: Names(everyFile)),
            _ => BuildAgain(Config, references, passed, workspace,
                edit: () => Write(edit!.File, programs[edit.File] + (edit.Before is null ? "\n# edited\n" : "")), served: Names(edit!.Served)),
        };
    }

    /// <summary>What splits a cached type: <c>TypeCodecRegistry</c> of the compiler's <c>SymbolSerializer</c>.</summary>
    private static readonly Regex CodecSeparator = new(@"[,\[\]()|!@]|->|:(?![\\/])", RegexOptions.Compiled);

    private const string ShapesAssembly = "Sharpy.EmitShapes";

    /// <summary>
    /// The assembly of <see cref="ShapeSource"/>. None of its types and members speaks of an assembly that is missing: with
    /// a base class from there the whole reference is refused (<c>ReflectionTypeLoadException</c>), with a member from
    /// there every program that names the type ends in SPY0909, and neither shows anything of the type checker.
    /// </summary>
    private static byte[] BuildShapeAssembly()
    {
        MetadataReference[] references =
            [.. IntegrationTestBase.GetSharedReferences(), MetadataReference.CreateFromFile(typeof(DynamicAttribute).Assembly.Location)];
        using var image = new MemoryStream();
        var emitted = CSharpCompilation.Create(ShapesAssembly, [CSharpSyntaxTree.ParseText(ShapeSource)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable)).Emit(image);
        return emitted.Success ? image.ToArray() : throw new InvalidOperationException(string.Join("\n", emitted.Diagnostics));
    }
}
