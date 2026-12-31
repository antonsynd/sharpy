using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Sharpy.Compiler.Tests.Conformance.LetEmissionInvarianceTests;
using Sharpy.Compiler.Shared;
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
            Assert.True(outcome == Pass, $"[{id}] {outcome}: {detail}\n{cell.Lib}\n{cell.Source}");
            return;
        }

        Assert.True(outcome != Pass, $"[{id}] now passes: narrow or delete the row '{row.Pattern}' of Integration/{AllowlistFileName}.");
        Assert.True(outcome == row.Outcome, $"[{id}] is red as {outcome}, and its row '{row.Pattern}' says {row.Outcome}: {detail}\n{cell.Lib}\n{cell.Source}");
    }

    /// <summary>
    /// The matrix is total over its axes, anchored to literal counts per family (a count derived from the enumeration would be
    /// vacuous). The products: introduce = 16 kinds x 6 spellings x 8 predecessors less the function body's 3 x 6; store =
    /// (2 introducers x 23 forms + 9 x 1) x 4 positions less 2 inline-out x nested-def; header = 27 reads x 2 keywords x 2 outers;
    /// definite = 26 conditions x (11 bare + 10 let reads); binding = 12 binders x 3 + 2 x 2; argument = 2 modes x 7 hosts;
    /// declare = 11 var + 3 module let; module-store = 2 keywords x 4 routes x 4 stores; redeclare = 4 x 4 x 2; callable =
    /// 10 binders x 7 shadowed x 2 hosts; target = 3 stores x 4 collections x 3 positions.
    /// </summary>
    [Fact]
    public void Matrix_IsTotalOverItsAxes()
    {
        var counts = KeywordBindingCells.Families.ToDictionary(f => f, f => KeywordBindingCells.Of(f).Count());
        Assert.Equal(new Dictionary<string, int>
        {
            ["introduce"] = 16 * 6 * 8 - 3 * 6,
            ["store"] = (2 * 23 + 9) * 4 - 2,
            ["header"] = 27 * 2 * 2,
            ["definite"] = 26 * 21,
            ["binding"] = 12 * 3 + 4,
            ["argument"] = 14,
            ["declare"] = 14,
            ["module-store"] = 32,
            ["redeclare"] = 32,
            ["callable"] = 140,
            ["target"] = 36,
        }, counts);
        Assert.Equal(15, Enum.GetValues<Sharpy.Compiler.Parser.Ast.AssignmentOperator>().Length);
        Assert.All(Cells.Value.Values, c => Assert.Equal(1, new[] { c.Output, c.Code, c.Twin }.Count(e => e != null)));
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
            Assert.True(under.Count <= 1, $"[{id}] is under more than one pattern: {string.Join(" and ", under)}.");
        }
    }

    /// <summary><see cref="Pass"/>, or the cell's red outcome: the first error's code, <c>ran</c> (accepted, against a refusal or with another value), <c>csharp</c>, or <c>threw</c>.</summary>
    private string Judge(KeywordBindingCells.Cell cell, out string detail)
    {
        var result = Execute(cell.Source, cell);
        detail = result.Success ? $"printed '{Printed(result)}'" : result.FailureSummary();
        var codes = ErrorCodes(result);

        if (cell.Twin != null)
        {
            var twin = Execute(cell.Twin, cell);
            if (codes.Count > 0 || !result.Success)
                return codes.Count > 0 && codes.ToHashSet().SetEquals(ErrorCodes(twin)) ? Pass : Red(result, codes);
            if (!twin.Success || Printed(twin) != Printed(result))
                return "ran";
            return Instrument.Comparable(twin.GeneratedCSharp!) == Instrument.Comparable(result.GeneratedCSharp!) ? Pass : "csharp";
        }

        if (cell.Code != null)
            return codes.Count > 0 && cell.Code.Split('|') is var allowed && codes.All(c => allowed.Contains(c)) ? Pass : Red(result, codes);
        return result.Success && Printed(result) == cell.Output ? Pass : Red(result, codes);
    }

    private static string Red(ExecutionResult result, List<string> codes)
        => codes.Count > 0 ? codes[0] : result.Success ? "ran" : "threw";

    private static string Printed(ExecutionResult result) => result.StandardOutput.Trim().Replace("\r\n", "\n");

    private static List<string> ErrorCodes(ExecutionResult result)
        => result.RawDiagnostics.Where(d => d.IsError).OrderBy(d => d.Line).ThenBy(d => d.Column).Select(d => d.Code ?? "?").ToList();

    private ExecutionResult Execute(string source, KeywordBindingCells.Cell cell)
    {
        var features = cell.Feature is { } feature ? FeatureFlags.None.Enable(feature) : FeatureFlags.None;
        if (cell.Lib == null)
            return CompileAndExecute(source, executionTimeoutMs: 20_000, features: features);

        var directory = Path.Combine(Path.GetTempPath(), $"sharpy_kwbind_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "main.spy"), source);
            File.WriteAllText(Path.Combine(directory, "lib.spy"), cell.Lib);
            return CompileAndExecuteProject(directory, "main.spy", executionTimeoutMs: 20_000, features: features);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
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
