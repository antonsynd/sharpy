using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.RegularExpressions;
using FluentAssertions;
using Sharpy.Compiler.CodeGen;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The recorder for behaviour-preserving changes to <c>CodeGen/</c>, <c>Lowering/</c> and <c>Semantic/</c>: it writes down
/// what the compiler produced and found out for the inputs below, and compares two such records input by input. It does
/// not read <c>Sharpy.Cli.Tests/E2E/TestFrameworkFeatures/tests.spyproj</c> nor the <c>NameResolutionSeed</c> programs.
///
/// <para><b>Inputs and configurations (legs).</b> <c>a</c>: every fixture and the two <c>.spyproj</c> corpora, each
/// compiled the way its suite does; <c>b</c>: every fixture as the CLI compiles it (no test host, <c>#line</c> on, and
/// a logger that answers "not enabled");
/// <c>c</c>: the <c>@test</c> fixtures and the single-file probes as the REPL does (no test host, no <c>#line</c>);
/// <c>d</c>: the <c>t1_</c> probes, whose configurations no fixture has; <c>probes</c>: every other program under
/// <c>EmitIdentityProbes/</c> in the configuration it states; <c>wrong</c>: the programs under <c>ReportProbes/</c>,
/// written for the reports and branches of <c>Semantic/Validation/</c> and of the type checker that no fixture draws, and
/// for the ways its rules can go wrong; <c>limits</c>: the refused fixtures,
/// those with warnings and the wrong programs, with an error limit of two and warnings as errors; <c>warm</c> and
/// <c>edited</c>: a second <c>--incremental</c> build; <c>lsp</c>: the language server's answers, and the analysis
/// entry points no other leg uses; <c>registry</c>: the builtins themselves; <c>variants</c>: valid fixtures broken by one
/// edit (<see cref="ProgramVariants"/>); <c>crowded</c>: drawn programs that break several rules at one place
/// (<see cref="CrowdedPrograms"/>), for the order of the reports; <c>shapes</c>: programs whose symbols are not compiled
/// from the project's sources but restored from the incremental cache, read from a module outside the project or from a
/// referenced assembly (<see cref="Shape"/>); <c>echo</c>: valid fixtures with one more read of a name that a statement
/// narrows or binds, as the checker's narrowings and scopes are fields that no store holds.
/// Every recorded compilation stops after emission. An input whose
/// package <c>__init__</c> imports its own submodule while the importer does not import the package has no stable text
/// (#2752) and must not be a probe.</para>
///
/// <para><b>What is recorded.</b> The emitted C# and the emitter calls; every diagnostic, both as reported and as kept,
/// with all its fields and in order; every field of <c>SemanticInfo</c>, <c>SemanticBinding</c> and <c>CodeGenInfo</c>,
/// every symbol and the lowered IR, all found by reflection (<see cref="SemanticFacts"/>), also of a program that is
/// refused; the lines the compiler logs at debug level, without their timings and stack frames; the public surface of
/// the namespaces. A comparison names each of these as a channel. What <c>Lowering/</c> hands over is read through its
/// public properties and through the questions it answers about a node, not through the fields behind them.</para>
///
/// <para><b>What is not recorded because the base is not stable.</b> Which of several valid orders sibling modules are
/// built in: one is pinned (#2914). The order among neighbouring SPY0450, which follows a hash set of blocks: they are
/// written by position, their place among all other reports is kept, and the log names the functions in the order the
/// validator took them, so that only the order of these reports among themselves is not seen. The order
/// of the server's references, highlights, rename edits and incoming calls, and all of the answer where the server picks
/// one of several symbols by its hash: a placeholder stands there. The merged content of a table whose merge stopped at a
/// conflict, which goes by hash too. The names of crash bundles and the numbers of token
/// answers. No recorded compilation builds an assembly, so what the C# compiler says of the emitted code (SPY0908, whose
/// order the base does not keep either) is no channel; the emitted text it speaks of is.</para>
///
/// <para><b>What no comparison shows.</b> Whatever only a Release build does: a Debug build stops at an assertion where
/// a Release build goes on, as with an empty name in backticks (#2916). The order of two reports of one validator that
/// no input draws together, and anything a statement does that no input runs.</para>
///
/// <para><b>Totality.</b> Every settable property of <see cref="CodeGenContext"/> is mapped to values or to a reason
/// why not (always on), and a full record must have seen every mapped value. A field of a store that the reader cannot
/// read, and a request of the server that has neither a question nor a reason, fail a test.</para>
///
/// <para><b>Running it.</b> The environment turns recording on; without it the recording tests do nothing and the rest
/// of the class still runs. <c>SHARPY_EMIT_IDENTITY_OUT</c>: record there. <c>_LEGS</c>, <c>_PROBES</c>, <c>_FILTER</c>
/// (a regular expression over input names): a partial record, for coverage or a new probe. <c>_BASE</c>: compare the new
/// record with that one. <c>_COMPARE</c> (<c>base|new</c>): compare two existing records. <c>_AA</c>: the two records
/// come from one compiler on purpose. <c>_PARTIAL</c>: two partial records of one scope may be compared, which proves
/// nothing. <c>_JOBS</c>: parallelism. <c>_SECONDS</c>: the time limit of an input (300; three times that for the
/// <c>.spyproj</c> corpora). An input without an answer by then is red, unless it is stated never to finish at the base
/// (<see cref="Input.NeverFinishes"/>): that one is listed as <c>unanswered</c> and not compared. Where the base answers
/// and the new compiler does not, the input differs and is a problem besides. <c>times.txt</c> beside the summary holds
/// what each input took.</para>
/// </summary>
public partial class EmittedCodeIdentityTests
{
    private readonly ITestOutputHelper _output;

    public EmittedCodeIdentityTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void Record_WhenAskedTo_AndCompareWithTheBase()
    {
        var settings = BeginRecording(Settings.Environment(), () => StaleSources(CompilerSourcesInPdb(), CompilerSourcesOnDisk()));
        if (settings?.Out is not { } directory)
            return;

        var record = RecordTo(directory, settings);
        var problems = record.Problems("record", requireFull: false);
        if (settings.Base is null)
            problems.AddRange(record.AnswerProblems("record")); // with a base, the comparison says what an answer means
        if (settings.Base is { } baseline)
            Report(Compare(EmitRecord.Load(baseline), record, settings.SameCompiler, settings.AllowsPartial), directory);
        else
            Summarize(Summary(record, "n/a", "n/a", problems.Count.ToString()), [record.Identity("new ")], directory);

        problems.Should().BeEmpty("no input of a record may crash the compiler, go silent or miss its configuration");
    }

    [Fact]
    public void Compare_TwoExistingRecords_WhenAskedTo()
    {
        var settings = Settings.Parse(Settings.Environment());
        if (settings.Compare is not { } pair)
            return;

        EmitRecord.DeleteReports(pair.New);
        Report(Compare(EmitRecord.Load(pair.Base), EmitRecord.Load(pair.New), settings.SameCompiler, settings.AllowsPartial), pair.New);
    }

    /// <summary>
    /// The settings of a recording, or null when none is asked for. Whatever refuses the run, the record that OUT held
    /// before is marked unfinished first: an old green one must not be there to read afterwards.
    /// </summary>
    private static Settings? BeginRecording(IReadOnlyDictionary<string, string> variables, Func<List<string>> staleSources)
    {
        if (Settings.DirectoryToInvalidate(variables) is { } old)
            EmitRecord.MarkUnfinished(old);

        var settings = Settings.Parse(variables);
        if (settings.Out is null)
            return null;
        staleSources().Should().BeEmpty("the compiler under test must be built from the sources on disk: build, then record");
        return settings;
    }

    private EmitRecord RecordTo(string directory, Settings settings)
    {
        var clock = Stopwatch.StartNew();
        var writer = new RecordWriter(directory);
        using var workspace = new Workspace(directory);
        var (sideBySide, last) = InRunOrder(SelectInputs(settings));
        var times = new ConcurrentBag<(string, TimeSpan)>();
        void RunOne(Input input)
        {
            var started = Stopwatch.GetTimestamp();
            writer.Add(input.Id, RunInput(input, workspace, settings.Limit));
            times.Add((input.Id, Stopwatch.GetElapsedTime(started)));
        }

        Parallel.ForEach(
            Partitioner.Create(sideBySide, EnumerablePartitionerOptions.NoBuffering), // nothing is chunked
            new ParallelOptions { MaxDegreeOfParallelism = settings.Jobs }, RunOne);
        Parallel.ForEach(last, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(last.Count, 1) }, RunOne);

        var record = writer.Complete(settings.Scope);
        WriteTimes(directory, times);
        Console.WriteLine($"recorded {record.Inputs.Count} inputs in {clock.Elapsed.TotalSeconds:F1} s with {settings.Jobs} jobs");
        return record;
    }

    private void Report(Comparison comparison, string directory)
    {
        File.WriteAllText(Path.Combine(directory, CompareFile), comparison.FullReport());
        Summarize(comparison.Summary, comparison.Sides, directory);
        if (!comparison.IsIdentical)
            Assert.Fail(comparison.ShortReport(Path.Combine(directory, CompareFile)));
    }

    /// <summary>
    /// The summary and the records it speaks of go where a script finds them: the run's console, the test's output and
    /// the record.
    /// </summary>
    private void Summarize(string summary, IEnumerable<string> sides, string directory)
    {
        var text = string.Join('\n', sides.Prepend(summary));
        File.WriteAllText(Path.Combine(directory, SummaryFile), text + "\n");
        _output.WriteLine(text);
        Console.WriteLine(text);
    }

    private static string Summary(EmitRecord record, string differing, string missing, string problems) =>
        $"EMIT-IDENTITY inputs={record.Inputs.Count} units={record.Inputs.Values.Sum(i => i.Units)} "
        + $"probes={record.ProbeCount} differing={differing} missing={missing} problems={problems} "
        + $"unanswered={record.Inputs.Values.Count(i => i.Unanswered)}";

    /// <summary>What the environment asks for. A variable that would be ignored is an error, not a silent no-op.</summary>
    private sealed record Settings
    {
        private const string Prefix = "SHARPY_EMIT_IDENTITY_";
        private static readonly string[] Names = ["OUT", "LEGS", "PROBES", "FILTER", "BASE", "COMPARE", "AA", "PARTIAL", "JOBS", "SECONDS"];

        public string? Out { get; private init; }
        public string? Base { get; private init; }
        public (string Base, string New)? Compare { get; private init; }
        public bool SameCompiler { get; private init; }

        /// <summary>Two records of one part of the inputs may be compared: a quick look, never a proof.</summary>
        public bool AllowsPartial { get; private init; }

        /// <summary>Only the inputs whose id this matches.</summary>
        public Regex? Filter { get; private init; }
        public IReadOnlyList<string>? Legs { get; private init; }
        public IReadOnlyList<string>? Probes { get; private init; }
        public int Jobs { get; private init; }

        /// <summary>What an input may take instead of <see cref="DefaultLimit"/>.</summary>
        public TimeSpan? Limit { get; private init; }

        public string Scope => IsPartial(Legs, Probes, Filter)
            ? $"partial legs={string.Join(',', Legs ?? [])} probes={string.Join(',', Probes ?? [])}{(Filter is null ? "" : $" filter={Filter}")}"
            : FullScope;

        public static IReadOnlyDictionary<string, string> Environment() =>
            System.Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
                .Where(e => ((string)e.Key).StartsWith(Prefix, StringComparison.Ordinal))
                .ToDictionary(e => ((string)e.Key)[Prefix.Length..], e => (string?)e.Value ?? "", StringComparer.Ordinal);

        /// <summary>OUT as stated, before anything is checked; null if the same variables name it as a record to read.</summary>
        public static string? DirectoryToInvalidate(IReadOnlyDictionary<string, string> variables)
        {
            string Stated(string name) => variables.GetValueOrDefault(name, "").Trim();
            var read = Stated("COMPARE").Split('|', StringSplitOptions.TrimEntries).Append(Stated("BASE")).Where(d => d.Length > 0);
            return Path.IsPathRooted(Stated("OUT")) && !read.Any(d => IsSameDirectory(d, Stated("OUT"))) ? Stated("OUT") : null;
        }

        private static bool IsSameDirectory(string one, string other) => FullPath(one) == FullPath(other);

        private static string FullPath(string directory) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));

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
            Refuse(output is null && (baseline ?? Value("LEGS") ?? Value("PROBES") ?? Value("FILTER") ?? Value("JOBS") ?? Value("SECONDS")) is not null,
                "BASE, _LEGS, _PROBES, _FILTER, _JOBS and _SECONDS need _OUT: without it nothing is recorded");
            Refuse(Value("PARTIAL") is not (null or "0" or "1"), "PARTIAL is 1 or unset");
            var partial = Value("PARTIAL") == "1";
            Refuse(partial && baseline is null && compare is null, "PARTIAL has nothing to compare: set _BASE or _COMPARE");
            var filter = Value("FILTER") is { } pattern ? new Regex(pattern, RegexOptions.CultureInvariant) : null;
            Refuse(output is not null && compare is not null, "OUT and _COMPARE are two runs");
            Refuse(Value("AA") is not (null or "0" or "1"), "AA is 1 or unset");
            Refuse(Value("AA") == "1" && baseline is null && compare is null, "AA has nothing to compare: set _BASE or _COMPARE");
            Refuse(output is not null && !Path.IsPathRooted(output), "OUT must be an absolute path");
            Refuse(output is not null && baseline is not null && IsSameDirectory(output, baseline),
                "OUT and _BASE are the same directory");
            Refuse(baseline is not null && !partial && IsPartial(legs, probes, filter), "BASE needs a full record: drop _LEGS, _PROBES and _FILTER");
            var unknownLegs = (legs ?? []).Except(AllLegs, StringComparer.Ordinal).ToList();
            Refuse(unknownLegs.Count > 0, $"LEGS names no leg {string.Join(", ", unknownLegs)}: the legs are {string.Join(",", AllLegs)}");
            var pair = compare?.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            Refuse(pair is not null && pair is not [_, _], "COMPARE is <base>|<new>");
            Refuse(pair is [var one, var other] && IsSameDirectory(one, other) && Value("AA") != "1",
                "COMPARE names one record twice: only _AA=1 can mean that");
            var jobs = System.Environment.ProcessorCount;
            Refuse(Value("JOBS") is { } j && !(int.TryParse(j, out jobs) && jobs > 0), "JOBS is a positive number");
            var seconds = 0;
            Refuse(Value("SECONDS") is { } s && !(int.TryParse(s, out seconds) && seconds > 0), "SECONDS is a positive number");

            return new Settings
            {
                Out = output is null ? null : FullPath(output),
                Base = baseline,
                Compare = pair is [var b, var n] ? (b, n) : null,
                SameCompiler = Value("AA") == "1",
                AllowsPartial = partial,
                Filter = filter,
                Legs = legs,
                Probes = probes,
                Jobs = jobs,
                Limit = seconds > 0 ? TimeSpan.FromSeconds(seconds) : null,
            };
        }

        private static bool IsPartial(IReadOnlyList<string>? legs, IReadOnlyList<string>? probes, Regex? filter) =>
            probes is not null || filter is not null || (legs is not null && AllLegs.Except(legs, StringComparer.Ordinal).Any());

        private static IReadOnlyList<string>? List(string? value) =>
            value?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToList();
    }
}
