using System.Collections.Concurrent;
using System.Diagnostics;
using FluentAssertions;
using Sharpy.Compiler.CodeGen;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The recorder for behaviour-preserving changes to <c>CodeGen/</c>: it writes down what the emitter produced for
/// every input the suites have, and compares two such records input by input.
///
/// <para><b>Inputs and configurations (legs).</b> <c>a</c>: every fixture and the two <c>.spyproj</c> corpora, each
/// compiled the way its suite does; <c>b</c>: every fixture as the CLI compiles it (no test host, <c>#line</c> on);
/// <c>c</c>: the <c>@test</c> fixtures and the single-file probes as the REPL does (no test host, no <c>#line</c>);
/// <c>d</c>: the <c>t1_</c> probes, whose configurations no fixture has; <c>probes</c>: every other program under
/// <c>EmitIdentityProbes/</c> in the configuration it states. Every compilation stops after emission.</para>
///
/// <para><b>Totality.</b> Every settable property of <see cref="CodeGenContext"/> is mapped to values or to a reason
/// why not (always on), and a full record must have seen every mapped value.</para>
///
/// <para><b>Running it.</b> The environment turns recording on; without it the recording tests do nothing and the rest
/// of the class still runs. <c>SHARPY_EMIT_IDENTITY_OUT</c>: record there. <c>_LEGS</c>, <c>_PROBES</c>: a partial
/// record, for coverage or a new probe. <c>_BASE</c>: compare the new record with that one. <c>_COMPARE</c>
/// (<c>base|new</c>): compare two existing records. <c>_AA</c>: the two records come from one compiler on purpose.
/// <c>_JOBS</c>: parallelism.</para>
/// </summary>
public partial class EmittedCodeIdentityTests
{
    private readonly ITestOutputHelper _output;

    public EmittedCodeIdentityTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void Record_WhenAskedTo_AndCompareWithTheBase()
    {
        var settings = Settings.FromEnvironment();
        if (settings.Out is not { } directory)
            return;

        var stale = StaleSources(CompilerSourcesInPdb(), CompilerSourcesOnDisk());
        stale.Should().BeEmpty("the compiler under test must be built from the sources on disk: build, then record");

        var record = RecordTo(directory, settings);
        var problems = record.Problems("record", requireFull: false);
        if (settings.Base is { } baseline)
            Report(Compare(EmitRecord.Load(baseline), record, settings.SameCompiler), directory);
        else
            Summarize(Summary(record, "n/a", "n/a", problems.Count.ToString()), directory);

        problems.Should().BeEmpty("no input of a record may crash the compiler, go silent or miss its configuration");
    }

    [Fact]
    public void Compare_TwoExistingRecords_WhenAskedTo()
    {
        var settings = Settings.FromEnvironment();
        if (settings.Compare is not { } pair)
            return;

        Report(Compare(EmitRecord.Load(pair.Base), EmitRecord.Load(pair.New), settings.SameCompiler), pair.New);
    }

    private EmitRecord RecordTo(string directory, Settings settings)
    {
        var clock = Stopwatch.StartNew();
        var writer = new RecordWriter(directory);
        using var workspace = new Workspace(directory);
        var inputs = SelectInputs(settings);

        // One slow project must not be the last to start, so the projects lead and nothing is chunked.
        Parallel.ForEach(
            Partitioner.Create(
                inputs.OrderByDescending(i => i.IsLarge), EnumerablePartitionerOptions.NoBuffering),
            new ParallelOptions { MaxDegreeOfParallelism = settings.Jobs },
            input => writer.Add(input.Id, RunInput(input, workspace)));

        var record = writer.Complete(settings.Scope);
        Console.WriteLine($"recorded {record.Inputs.Count} inputs in {clock.Elapsed.TotalSeconds:F1} s with {settings.Jobs} jobs");
        return record;
    }

    private void Report(Comparison comparison, string directory)
    {
        File.WriteAllText(Path.Combine(directory, CompareFile), comparison.FullReport());
        Summarize(comparison.Summary, directory);
        if (!comparison.IsIdentical)
            Assert.Fail(comparison.ShortReport(Path.Combine(directory, CompareFile)));
    }

    /// <summary>The summary goes where a script finds it: the run's console, the test's output and the record.</summary>
    private void Summarize(string summary, string directory)
    {
        File.WriteAllText(Path.Combine(directory, SummaryFile), summary + "\n");
        _output.WriteLine(summary);
        Console.WriteLine(summary);
    }

    private static string Summary(EmitRecord record, string differing, string missing, string problems) =>
        $"EMIT-IDENTITY inputs={record.Inputs.Count} units={record.Inputs.Values.Sum(i => i.Units)} "
        + $"probes={record.ProbeCount} differing={differing} missing={missing} problems={problems}";

    /// <summary>What the environment asks for. A variable that would be ignored is an error, not a silent no-op.</summary>
    private sealed record Settings
    {
        private const string Prefix = "SHARPY_EMIT_IDENTITY_";
        private static readonly string[] Names = ["OUT", "LEGS", "PROBES", "BASE", "COMPARE", "AA", "JOBS"];

        public string? Out { get; private init; }
        public string? Base { get; private init; }
        public (string Base, string New)? Compare { get; private init; }
        public bool SameCompiler { get; private init; }
        public IReadOnlyList<string>? Legs { get; private init; }
        public IReadOnlyList<string>? Probes { get; private init; }
        public int Jobs { get; private init; }

        public string Scope => IsPartial(Legs, Probes)
            ? $"partial legs={string.Join(',', Legs ?? [])} probes={string.Join(',', Probes ?? [])}"
            : FullScope;

        public static Settings FromEnvironment() => Parse(
            Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
                .Where(e => ((string)e.Key).StartsWith(Prefix, StringComparison.Ordinal))
                .ToDictionary(e => ((string)e.Key)[Prefix.Length..], e => (string?)e.Value ?? "", StringComparer.Ordinal));

        public static Settings Parse(IReadOnlyDictionary<string, string> variables)
        {
            string? Value(string name) => variables.TryGetValue(name, out var v) && v.Trim().Length > 0 ? v.Trim() : null;
            void Refuse(bool condition, string why)
            {
                if (condition)
                    throw new InvalidOperationException(Prefix + why);
            }

            var unknown = variables.Keys.Except(Names, StringComparer.Ordinal).ToList();
            Refuse(unknown.Count > 0, $"{string.Join(", ", unknown)} is not a variable the recorder reads");
            var blank = variables.Where(v => string.IsNullOrWhiteSpace(v.Value)).Select(v => v.Key).ToList();
            Refuse(blank.Count > 0, $"{string.Join(", ", blank)} is set and empty: unset it, or say what it should be");

            var (output, baseline, compare) = (Value("OUT"), Value("BASE"), Value("COMPARE"));
            var (legs, probes) = (List(Value("LEGS")), List(Value("PROBES")));
            Refuse(output is null && (baseline ?? Value("LEGS") ?? Value("PROBES") ?? Value("JOBS")) is not null,
                "BASE, _LEGS, _PROBES and _JOBS need _OUT: without it nothing is recorded");
            Refuse(output is not null && compare is not null, "OUT and _COMPARE are two runs");
            Refuse(Value("AA") is not (null or "0" or "1"), "AA is 1 or unset");
            Refuse(Value("AA") == "1" && baseline is null && compare is null, "AA has nothing to compare: set _BASE or _COMPARE");
            Refuse(output is not null && !Path.IsPathRooted(output), "OUT must be an absolute path");
            Refuse(output is not null && baseline is not null && Path.GetFullPath(output) == Path.GetFullPath(baseline),
                "OUT and _BASE are the same directory");
            Refuse(baseline is not null && IsPartial(legs, probes), "BASE needs a full record: drop _LEGS and _PROBES");
            var unknownLegs = (legs ?? []).Except(AllLegs, StringComparer.Ordinal).ToList();
            Refuse(unknownLegs.Count > 0, $"LEGS names no leg {string.Join(", ", unknownLegs)}: the legs are {string.Join(",", AllLegs)}");
            var pair = compare?.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            Refuse(pair is not null && pair is not [_, _], "COMPARE is <base>|<new>");
            var jobs = Environment.ProcessorCount;
            Refuse(Value("JOBS") is { } j && !(int.TryParse(j, out jobs) && jobs > 0), "JOBS is a positive number");

            return new Settings
            {
                Out = output is null ? null : Path.GetFullPath(output),
                Base = baseline,
                Compare = pair is [var b, var n] ? (b, n) : null,
                SameCompiler = Value("AA") == "1",
                Legs = legs,
                Probes = probes,
                Jobs = jobs,
            };
        }

        private static bool IsPartial(IReadOnlyList<string>? legs, IReadOnlyList<string>? probes) =>
            probes is not null || (legs is not null && AllLegs.Except(legs, StringComparer.Ordinal).Any());

        private static IReadOnlyList<string>? List(string? value) =>
            value?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToList();
    }
}
