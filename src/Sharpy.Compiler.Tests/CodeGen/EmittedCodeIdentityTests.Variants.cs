using Sharpy.Compiler.Project;
using System.Text.RegularExpressions;
using Sharpy.TestInfrastructure.Integration;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The legs <c>variants</c>, valid programs with one edit each, and <c>echo</c>, valid programs with one more read of a
/// name that a statement narrows or binds (<see cref="ProgramVariants"/>).
/// </summary>
public partial class EmittedCodeIdentityTests
{
    /// <summary>How many programs show each cell. The number bounds the record's size, and coverage grows slowly past it.</summary>
    private static readonly (int Single, int Project) VariantsPerCell = (2, 1);

    /// <summary>The cells worth a compilation of several files: those that touch what one module sees of another.</summary>
    private static readonly Regex CrossesModules =
        new(@"[Ii]mport|^dropped (Class|Function|Struct|Interface|Enum|Variable|Type|Union)|Module\.Body|^renamed for good|named .* everywhere|^no main", RegexOptions.Compiled);

    private sealed record Seed(TestFixtureInfo Fixture, string File, string Source, string Name);

    private static IEnumerable<Input> VariantInputs(IReadOnlyList<TestFixtureInfo> fixtures) =>
        Chosen(fixtures.Where(f => f.ErrorFile is null), seed =>
                ProgramVariants.Of(seed.Source, seed.Name).Where(v => !seed.Fixture.IsMultiFile || CrossesModules.IsMatch(v.Cell)))
            .Select(v => VariantInput($"variants/{v.Cell / 100:D3}/{v.Cell:D5}-{v.Number}",
                v.Seed.Fixture.IsMultiFile ? "variants: of a file of a project" : "variants: of a single file", v.Seed, v.Variant));

    /// <summary>In ids of their own: a new cell here renames no variant.</summary>
    private static IEnumerable<Input> EchoInputs(IReadOnlyList<TestFixtureInfo> fixtures) =>
        Chosen(fixtures.Where(f => f.ErrorFile is null && !f.IsMultiFile), seed => ProgramVariants.Echoes(seed.Source, seed.Name))
            .Select(v => VariantInput($"echo/{v.Cell / 100:D3}/{v.Cell:D5}-{v.Number}", "echo: of a single file", v.Seed, v.Variant));

    /// <summary>A few variants of every cell, the cells numbered in the order of their names.</summary>
    private static IEnumerable<(int Cell, int Number, Seed Seed, ProgramVariants.Variant Variant)> Chosen(
        IEnumerable<TestFixtureInfo> fixtures, Func<Seed, IEnumerable<ProgramVariants.Variant>> made)
    {
        var seeds = fixtures.SelectMany(SeedsOf).OrderBy(s => s.Name, StringComparer.Ordinal).ToList();
        var chosen = new Dictionary<string, List<(uint Rank, Seed Seed, ProgramVariants.Variant Variant)>>(StringComparer.Ordinal);
        Parallel.ForEach(seeds, seed =>
        {
            var variants = made(seed).ToList();
            lock (chosen)
            {
                foreach (var variant in variants)
                    Keep(seed, variant);
            }
        });
        return chosen.OrderBy(c => c.Key, StringComparer.Ordinal).SelectMany((c, cell) => c.Value.Select((v, n) => (cell, n, v.Seed, v.Variant)));

        // Equal ranks are told apart by name: the order in which the seeds arrive is not the same in every run.
        void Keep(Seed seed, ProgramVariants.Variant variant)
        {
            var isProject = seed.Fixture.IsMultiFile;
            var cell = (isProject ? "project: " : "") + variant.Cell;
            if (!chosen.TryGetValue(cell, out var best))
                chosen[cell] = best = [];
            var at = best.FindIndex(b => (variant.Rank, seed.Name).CompareTo((b.Rank, b.Seed.Name)) < 0);
            best.Insert(at < 0 ? best.Count : at, (variant.Rank, seed, variant));
            if (best.Count > (isProject ? VariantsPerCell.Project : VariantsPerCell.Single))
                best.RemoveAt(best.Count - 1);
        }
    }

    private static IEnumerable<Seed> SeedsOf(TestFixtureInfo fixture) => fixture.IsMultiFile
        ? SourceGlob.EnumerateSourceFiles(fixture.SpyFilePath, "*.spy", SearchOption.AllDirectories)
            .Select(f => new Seed(fixture, f, File.ReadAllText(f), $"{fixture.TestName}/{Path.GetRelativePath(fixture.SpyFilePath, f).Replace('\\', '/')}"))
        : [new Seed(fixture, fixture.SpyFilePath, File.ReadAllText(fixture.SpyFilePath), fixture.TestName)];

    private static IEnumerable<Input> CrowdedInputs() => Enumerable.Range(0, CrowdedPrograms.Count).Select(number =>
    {
        var id = $"crowded/{number / 100:D2}/{number:D4}";
        return new Input(id, "crowded: drawn programs", MustEmit: false, Configuration.Default with { Host = true }, (passed, ws) =>
            CrowdedPrograms.Program(number) is { } source
                ? CompileSource(id, "crowded.spy", source, passed, [CoreReference, StdlibReference], ws)
                : throw new InvalidOperationException("no draw of this number parses"))
        { MayFail = true };
    });

    private static Input VariantInput(string id, string group, Seed seed, ProgramVariants.Variant variant)
    {
        var fixture = seed.Fixture;
        var asked = Configuration.Default with { Host = !fixture.IsMultiFile, Features = fixture.Features, Namespace = fixture.IsMultiFile ? "Sharpy.Test" : "" };
        return new Input(id, group, MustEmit: false, asked, (passed, ws) =>
        {
            var source = variant.Apply(seed.Source);
            if (!fixture.IsMultiFile)
                return CompileSource(id, Path.GetFileName(seed.File), source, passed, ReferencesOf(fixture), ws);
            var copy = Path.Combine(ws.Sources, id);
            foreach (var file in SourceGlob.EnumerateSourceFiles(fixture.SpyFilePath, "*.spy", SearchOption.AllDirectories))
            {
                var target = Path.Combine(copy, Path.GetRelativePath(fixture.SpyFilePath, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllText(target, file == seed.File ? source : File.ReadAllText(file));
            }

            return CompileDirectory(copy, EntryOf(fixture), passed, ReferencesOf(fixture), ws);
        })
        { Note = $"variant [{variant.Cell}] of {seed.Name}, {variant.Describe(seed.Source)}", MayFail = true };
    }
}
