using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Tests.Conformance;
using Sharpy.Compiler.Tests.Conformance.LetEmissionInvarianceTests;
using Sharpy.Compiler.Tests.Helpers;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Integration;

/// <summary>
/// The keyword-binding matrix (P21b's stage-0 generator, verification contract §11): <c>var</c>, an immutable
/// <c>let</c>, the keyword walrus, definite assignment per binding (#2144), a module-level redeclaration (#2125) and a call
/// by name over a shadowed module binding (#2150). The programs and the law behind each expectation are
/// <see cref="KeywordBindingCells"/>'; every one is compiled and, when the law says it runs, executed.
/// </summary>
/// <remarks>
/// <para><b>Ratchet.</b> <c>Integration/keyword-binding-matrix-allowlist.txt</c> holds one row per CLASS of known-red cells:
/// cell-id patterns joined by <c>|</c> (a segment is a literal, <c>*</c>, <c>{a,b}</c>, or a final <c>**</c>), the outcome every
/// one of its cells has today, and an open issue. A cell under a row must be red with exactly that outcome: one that passes, or fails another way, fails the
/// test until the row is narrowed or deleted. A pattern that matches no cell, and a cell under two patterns, fail too.</para>
/// <para>A form that does not parse yet is stated like any other cell, by what it must mean: its row records the parser's
/// refusal as the outcome, and the cell's expectation starts to judge the day the form parses.</para>
/// </remarks>
public class KeywordBindingMatrixTests : IntegrationTestBase
{
    private const string AllowlistFileName = "keyword-binding-matrix-allowlist.txt";

    private const string Pass = "pass";

    public KeywordBindingMatrixTests(ITestOutputHelper output) : base(output)
    {
    }

    /// <summary>One pattern of an allowlist row.</summary>
    private sealed record Row(string Pattern, string Outcome, Regex Matcher);

    private static readonly Lazy<Dictionary<string, KeywordBindingCells.Cell>> Cells = new(() =>
        KeywordBindingCells.Families.SelectMany(KeywordBindingCells.Of).ToDictionary(c => c.Id, StringComparer.Ordinal));

    private static string Text(KeywordBindingCells.Cell cell)
        => string.Concat((cell.Files ?? Array.Empty<(string Path, string Text)>()).Select(f => $"--- {f.Path}\n{f.Text}\n")) + cell.Source;

    private static readonly Lazy<List<Row>> Rows = new(LoadRows);

    public static TheoryData<string> CellIds()
    {
        var data = new TheoryData<string>();
        foreach (var id in Cells.Value.Keys)
            data.Add(id);
        return data;
    }

    [Theory]
    [MemberData(nameof(CellIds))]
    public void Cell_HasTheLawsOutcome(string id)
    {
        var cell = Cells.Value[id];
        var outcome = Judge(cell, out var detail);
        var row = Rows.Value.FirstOrDefault(r => r.Matcher.IsMatch(id));

        if (row == null)
        {
            Assert.True(outcome == Pass, $"[{id}] {outcome}: {detail}\n{Text(cell)}");
            return;
        }

        Assert.True(outcome != Pass, $"[{id}] now passes: narrow or delete the row '{row.Pattern}' of Integration/{AllowlistFileName}.");
        Assert.True(outcome == row.Outcome, $"[{id}] is red as {outcome}, and its row '{row.Pattern}' says {row.Outcome}: {detail}\n{Text(cell)}");
    }

    /// <summary>
    /// The matrix is total over its axes: each family's count is the product of its axes' sizes, written out (a count derived from
    /// the enumeration would be vacuous). introduce = 16 kinds x 10 spellings x 8 predecessors less the function body's 3 x 10;
    /// shadow = 16 kinds x (const x 18 + 3 x 2) + 2 parameter cells; store = (2 introducers x 23 forms + 10 x 1) x 4 positions less 2
    /// inline-out x nested-def; header = (57 reads x 2 keywords + 1 `var` read) x 2 outers; parentheses = 2 keywords x 11 positions;
    /// outside = 2 x (13 hosts x 4 forms less 2 properties x 2 + 5 iterables); definite = 26 conditions x (11 bare + 10 let reads); binding = 16 binders x 3
    /// + 2 x 2; argument = 4 modes x 7 hosts + 12 cells of the call's own; unassigned = 66 properties + 2 second forms; declare = 11 var + 3 module let; module-store = 3 keywords x
    /// (6 name routes x 8 stores + 4 member routes x 12) less `var` through the 2 re-exports; warm = 3 x 8 routes less the same 2; redeclare = 4 x 4 x 2; callable = 10 binders x 7
    /// shadowed x 2 hosts; target = 3 stores x (5 nodes x 3 positions + 1).
    /// </summary>
    [Fact]
    public void Matrix_IsTotalOverItsAxes()
    {
        var counts = KeywordBindingCells.Families.ToDictionary(f => f, f => KeywordBindingCells.Of(f).Count());
        Assert.Equal(new Dictionary<string, int>
        {
            ["introduce"] = 16 * 10 * 8 - 3 * 10,
            ["shadow"] = 16 * (18 + 3 * 2) + 2,
            ["store"] = (2 * 23 + 10) * 4 - 2,
            ["header"] = (57 * 2 + 1) * 2,
            ["parentheses"] = 2 * 11,
            ["outside"] = 2 * (13 * 4 - 2 * 2 + 5),
            ["definite"] = 26 * 21,
            ["binding"] = 16 * 3 + 2 * 2,
            ["argument"] = 4 * 7 + 12,
            ["unassigned"] = 66 + 2,
            ["declare"] = 11 + 3,
            ["module-store"] = 3 * (6 * 8 + 4 * 12) - (8 + 12),
            ["warm"] = 3 * 8 - 2,
            ["redeclare"] = 4 * 4 * 2,
            ["callable"] = 10 * 7 * 2,
            ["target"] = 3 * (5 * 3 + 1),
        }, counts);
        Assert.All(Cells.Value.Values, c => Assert.True(
            (c.Output != null ? 1 : 0) + (c.Twin != null ? 1 : 0) + (c.Refusals.Count > 0 ? 1 : 0) == 1, $"[{c.Id}] must have exactly one expectation."));
    }

    /// <summary>
    /// Each axis that the compiler enumerates is that enumeration, so a new member is red here until it has cells: the syntax nodes that
    /// hold statements, clauses or arms (header); every property that holds an expression (unassigned); the comprehension nodes (target); the import forms (module-store); and the construct
    /// targets, which the name-resolution differential takes from the checker's binder sites (binding). The operators and the argument
    /// modes are switches over their enums, which throw.
    /// </summary>
    [Fact]
    public void Axes_AreTheCompilersRosters()
    {
        var nodes = typeof(Node).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(Node).Namespace && t is { IsClass: true, IsAbstract: false }).ToList();
        static IEnumerable<Type> ElementTypes(Type node) => node.GetProperties()
            .Where(p => p.PropertyType is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(ImmutableArray<>))
            .Select(p => p.PropertyType.GetGenericArguments()[0]);
        var bodies = nodes.Where(t => ElementTypes(t).Any(e => e == typeof(Statement) || e == typeof(ComprehensionClause) || e == typeof(MatchCase) || e == typeof(MatchArm))
            || t == typeof(MatchArm) || t == typeof(LambdaExpression));
        Assert.Equal(Names(bodies), Names(KeywordBindingCells.HeaderHosts.Keys));
        Assert.All(KeywordBindingCells.HeaderHosts, h => Assert.True((h.Value.Out is null) == h.Value.Constructs.Any(), h.Key.Name));
        Assert.Equal(
            KeywordBindingCells.HeaderHosts.Values.SelectMany(h => h.Constructs).Append("statement").Distinct().Order(StringComparer.Ordinal),
            KeywordBindingCells.HeaderReads.Select(r => r.Construct).Distinct().Order(StringComparer.Ordinal));

        Assert.Equal(Names(nodes.Where(t => ElementTypes(t).Contains(typeof(ComprehensionClause)))), Names(KeywordBindingCells.ComprehensionNodes.Keys));

        var expressions = typeof(Node).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(Node).Namespace && t is { IsAbstract: false, IsInterface: false, IsEnum: false })
            .SelectMany(t => t.GetProperties()
                .Where(p => typeof(Expression).IsAssignableFrom(p.PropertyType.IsGenericType ? p.PropertyType.GetGenericArguments()[0] : p.PropertyType))
                .Select(p => $"{t.Name}.{p.Name}"));
        Assert.Equal(
            expressions.Order(StringComparer.Ordinal),
            KeywordBindingCells.UnassignedReads.Select(r => $"{r.Node.Name}.{r.Property}").Distinct()
                .Concat(KeywordBindingCells.NotReadWhereItStands.Keys).Order(StringComparer.Ordinal));

        Assert.Equal(
            Enum.GetValues<ImportBindingForm>(),
            KeywordBindingCells.Routes.Where(r => r.Form != null).Select(r => r.Form!.Value).Distinct().Order());

        Assert.Equal(Enum.GetValues<LocalTarget>(), KeywordBindingCells.LocalTargetBinders.Keys.Order());
        Assert.Subset(KeywordBindingCells.BinderIds.ToHashSet(), KeywordBindingCells.LocalTargetBinders.Values.ToHashSet());

        static IEnumerable<string> Names(IEnumerable<Type> types) => types.Select(t => t.Name).Order(StringComparer.Ordinal);
    }

    /// <summary>Every pattern of every row names at least one cell, and no cell is under two patterns.</summary>
    [Fact]
    public void Rows_NameCells_AndNoCellTwice()
    {
        foreach (var row in Rows.Value)
            Assert.True(Cells.Value.Keys.Any(id => row.Matcher.IsMatch(id)), $"pattern '{row.Pattern}' names no cell: delete it.");
        foreach (var id in Cells.Value.Keys)
        {
            var under = Rows.Value.Where(r => r.Matcher.IsMatch(id)).Select(r => r.Pattern).ToList();
            Assert.False(under.Skip(1).Any(), $"[{id}] is under more than one pattern: {string.Join(" and ", under)}.");
        }
    }

    /// <summary>
    /// <see cref="Pass"/>, or the cell's red outcome: the code of the first error the law does not give (<see cref="Unparsed"/> for any of
    /// the parser's), <c>missing</c> (a refusal of two lines that names one), <c>ran</c> (accepted, against a refusal or with another
    /// value), <c>csharp</c>, or <c>threw</c>. A refusal passes only as the law states it: every error's code at its line, no other, none missing.
    /// </summary>
    private string Judge(KeywordBindingCells.Cell cell, out string detail)
    {
        var result = Execute(cell.Source, cell);
        detail = result.Success ? $"printed '{Printed(result)}'" : result.FailureSummary();
        var errors = Errors(result);

        if (cell.Twin != null)
        {
            var twin = Execute(cell.Twin, cell);
            if (errors.Count > 0 || !result.Success)
                return errors.Count > 0 && Codes(errors).SetEquals(Codes(Errors(twin))) ? Pass : Red(result, errors);
            if (!twin.Success || Printed(twin) != Printed(result))
                return "ran";
            return Instrument.Comparable(twin.GeneratedCSharp!) == Instrument.Comparable(result.GeneratedCSharp!) ? Pass : "csharp";
        }

        if (cell.Refusals.Count > 0)
        {
            detail = $"the law refuses {string.Join(" ", cell.Refusals)}; the errors are {string.Join(" ", errors.Select(At))}. {detail}";
            // An outcome names what is wrong, so the errors the law gives too are not it; with none left over, one is missing.
            var others = errors.Where(e => !cell.Refusals.Contains(At(e))).ToList();
            if (others.Count > 0 || errors.Count == 0)
                return Red(result, others);
            return errors.Select(At).ToHashSet().IsSupersetOf(cell.Refusals) ? Pass : "missing";
        }

        return result.Success && Printed(result) == cell.Output ? Pass : Red(result, errors);
    }

    /// <summary>The outcome of a program in a syntax the parser does not know yet (SPY0100 to SPY0199), whichever way it stumbles.</summary>
    private const string Unparsed = "unparsed";

    private static string Red(ExecutionResult result, IReadOnlyList<CompilerDiagnostic> errors)
        => errors.Count == 0 ? result.Success ? "ran" : "threw"
            : errors[0].Code is { } code && code.StartsWith("SPY01", StringComparison.Ordinal) ? Unparsed : errors[0].Code ?? "?";

    private static string Printed(ExecutionResult result) => result.StandardOutput.Trim().Replace("\r\n", "\n");

    private static string At(CompilerDiagnostic error) => $"{error.Code}@{error.Line}";

    private static HashSet<string?> Codes(IEnumerable<CompilerDiagnostic> errors) => errors.Select(e => e.Code).ToHashSet();

    private static List<CompilerDiagnostic> Errors(ExecutionResult result)
        => result.RawDiagnostics.Where(d => d.IsError).OrderBy(d => d.Line).ThenBy(d => d.Column).ToList();

    private ExecutionResult Execute(string source, KeywordBindingCells.Cell cell)
    {
        var features = cell.Feature is { } feature ? FeatureFlags.None.Enable(feature) : FeatureFlags.None;
        if (cell.Files == null)
            return CompileAndExecute(source, executionTimeoutMs: 20_000, features: features);
        if (cell.Warm)
            return ExecuteWarm(source, cell.Files);

        var directory = Path.Combine(Path.GetTempPath(), $"sharpy_kwbind_{Guid.NewGuid():N}");
        try
        {
            foreach (var (path, text) in cell.Files.Append((Path: "main.spy", Text: source)))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(directory, path))!);
                File.WriteAllText(Path.Combine(directory, path), text);
            }

            return CompileAndExecuteProject(directory, "main.spy", executionTimeoutMs: 20_000, features: features);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// The second build of an incremental project: the first has a <c>main.spy</c> that stores nothing. That every other module came from the
    /// cache is asserted, or the cell would be the cold one again. A first build that fails is the cell's outcome.
    /// </summary>
    private ExecutionResult ExecuteWarm(string source, (string Path, string Text)[] files)
    {
        using var helper = new ProjectCompilationHelper().WithRootNamespace("KeywordBindingWarm").WithOutputType("exe").WithEntryPoint("main.spy").WithIncremental();
        foreach (var (path, text) in files)
            helper.AddSourceFile(path, text);
        helper.AddSourceFile("main.spy", "def main() -> None:\n    print(1)\n", isEntryPoint: true);

        var cold = helper.Compile();
        if (!cold.Success)
            return new ExecutionResult { Success = false, RawDiagnostics = cold.Diagnostics.GetAll().ToList(), CompilationErrors = cold.Diagnostics.GetErrors().Select(e => e.Message).ToList() };

        helper.UpdateSourceFile("main.spy", source);
        var run = helper.CompileAndExecute();
        var warm = helper.LastCompilationResult!;
        helper.AssertWarmBuildSkipped(warm, files.Select(f => Path.GetFileName(f.Path)).ToArray());
        return new ExecutionResult { Success = run.Success, StandardOutput = run.StandardOutput, CompilationErrors = run.CompilationErrors, RawDiagnostics = warm.Diagnostics.GetAll().ToList() };
    }

    // ================================================================
    // The allowlist
    // ================================================================

    private static List<Row> LoadRows()
    {
        var path = Path.Combine(FixtureRoots.RepositoryRoot, "src", "Sharpy.Compiler.Tests", "Integration", AllowlistFileName);
        if (!File.Exists(path))
            return new List<Row>();

        var rows = new List<Row>();
        foreach (var line in File.ReadAllLines(path).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')))
        {
            var match = Regex.Match(line, @"^(\S+)\s+(\S+)\s+#\s*#\d+\b");
            if (!match.Success)
                throw new InvalidOperationException($"{AllowlistFileName}: '{line}' is not '<cell-id pattern>[|<pattern>...] <outcome> # #<issue> <reason>'.");
            rows.AddRange(match.Groups[1].Value.Split('|').Select(pattern => new Row(pattern, match.Groups[2].Value, Matcher(pattern))));
        }

        return rows;
    }

    /// <summary>A pattern's segments match a cell id's: <c>*</c> any one segment, <c>**</c> the rest, <c>{a,b}</c> either literal.</summary>
    private static Regex Matcher(string pattern)
        => new("^" + string.Join("/", pattern.Split('/').Select(segment => segment switch
        {
            "*" => "[^/]+",
            "**" => ".+",
            _ when segment.StartsWith('{') && segment.EndsWith('}') => "(?:" + string.Join("|", segment[1..^1].Split(',').Select(Regex.Escape)) + ")",
            _ => Regex.Escape(segment),
        })) + "$", RegexOptions.CultureInvariant);
}
