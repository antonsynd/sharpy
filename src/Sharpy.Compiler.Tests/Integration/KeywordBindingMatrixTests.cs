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

    // A failure prints its program and what is wrong with it; the compile path's log of every cell is not left in the result (#2438).
    public KeywordBindingMatrixTests(ITestOutputHelper output) : base(output) => MuteCompilePath = true;

    /// <summary>One pattern of an allowlist row.</summary>
    private sealed record Row(string Pattern, string Outcome, Regex Matcher);

    private static readonly Lazy<Dictionary<string, KeywordBindingCells.Cell>> Cells = new(() =>
        KeywordBindingCells.All().ToDictionary(c => c.Id, StringComparer.Ordinal));

    private static string Text(KeywordBindingCells.Cell cell)
        => string.Concat((cell.Files ?? Array.Empty<(string Path, string Text)>()).Select(f => $"--- {f.Path}\n{f.Text}\n")) + cell.Source;

    private static readonly Lazy<List<Row>> Rows = new(LoadRows);

    public static TheoryData<string> CellIds() => new(Cells.Value.Keys);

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
    /// the enumeration would be vacuous).
    /// </summary>
    [Fact]
    public void Matrix_IsTotalOverItsAxes()
    {
        var counts = Cells.Value.Keys.GroupBy(id => id[..id.IndexOf('/')]).ToDictionary(family => family.Key, family => family.Count());
        Assert.Equal(new Dictionary<string, int>
        {
            ["introduce"] = 16 * 10 * 8 - 3 * 10, // kinds x spellings x predecessors, less the function body's
            ["shadow"] = 16 * (18 + 3 * 2) + 2, // kinds x (over a const, over the three others), and a parameter's
            ["store"] = (2 * 23 + 10) * 4 - 2 // (two introducers over every form, ten over one) x positions, less inline-out x nested-def
                + 2 * 2 * (23 * 4 - 1) // keywords x mixed spellings x the same
                + 2 * 4 * 3, // in a module-level value: keywords x stores x spellings
            ["header"] = (80 * 2 + 2 + 9 * 2) * 2, // (reads x keywords, the `var` reads, and stores x keywords) x outers
            ["parentheses"] = 2 * 11 * 2, // keywords x positions x (without its own parentheses, with them)
            ["outside"] = 2 * (14 * 4 - 2 * 2 + 5), // keywords x (hosts x forms, less two of the two properties', and the iterables)
            ["definite"] = (2 + 2 * 4 * 2 + 2 * 2 * 6 * 2) * (11 + 10), // conditions x (bare reads, `let` reads)
            ["binding"] = 16 * 3 + 2 * 2, // binders x reads, and the uninitialized ones
            ["argument"] = 4 * 7 + 13 + 3 + 5 + 2 * 4, // modes x hosts, the cells of the call's own, the calls that assign, and the operands that may not run
            ["unassigned"] = 67 + 2, // properties, and second forms
            ["declare"] = 11 + 3, // `var`, and the module's `let`
            ["module-store"] = (3 + 2) * (6 * 8 + 4 * 12) - (8 + 12), // (keywords, and mixed spellings of `let`) x (name routes x stores, member routes x stores), less `var` through the re-exports
            ["warm"] = (3 + 2) * 8 - 2 - 2, // the same x routes, less the same two, and an escaped `let` through them
            ["redeclare"] = 4 * 4 * 2, // first x second x type
            ["callable"] = 10 * 7 * 2, // binders x shadowed x hosts
            ["target"] = 3 * (5 * 3 + 1), // stores x (nodes x positions, and the lazy source)
        }, counts);
        Assert.All(Cells.Value.Values, c => Assert.True(
            (c.Output != null ? 1 : 0) + (c.Twin != null ? 1 : 0) + (c.Refusals.Count > 0 ? 1 : 0) == 1, $"[{c.Id}] must have exactly one expectation."));
    }

    /// <summary>
    /// Each axis that the compiler enumerates is that enumeration, so a new member is red here until it has cells: the syntax nodes that
    /// hold statements, clauses or arms (header); every property that holds an expression (unassigned), and the ones outside a function
    /// body (outside); the comprehension nodes (target); the import forms, and the positions and nodes with a target (module-store); and
    /// the construct targets, which the name-resolution differential takes from the checker's binder sites (binding). The operators and
    /// the argument modes are switches over their enums, which throw.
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
        Assert.Equal(Names(bodies), Names(KeywordBindingCells.HeaderHosts.Keys.Concat(KeywordBindingCells.NotHeaderHosts.Keys)));
        Assert.Equal(
            KeywordBindingCells.HeaderHosts.Values.Append("statement").Distinct().Order(StringComparer.Ordinal),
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

        var outside = KeywordBindingCells.NotReadWhereItStands
            .Where(p => p.Value is KeywordBindingCells.AConstant or KeywordBindingCells.OutsideAFunction).Select(p => p.Key)
            .Append($"{nameof(VariableDeclaration)}.{nameof(VariableDeclaration.InitialValue)}");
        Assert.Equal(
            outside.Order(StringComparer.Ordinal),
            KeywordBindingCells.OutsideHosts.Select(h => h.Property).Distinct().Concat(KeywordBindingCells.NotOutsideHosts.Keys).Order(StringComparer.Ordinal));

        var positions = typeof(TypeChecker).GetNestedType("UnpackingPosition", System.Reflection.BindingFlags.NonPublic)!;
        Assert.Equal(Enum.GetNames(positions).Order(StringComparer.Ordinal), KeywordBindingCells.ModuleStoreTargets.Select(t => t.Position).Order(StringComparer.Ordinal));
        Assert.Equal(
            Names(typeof(Node).Assembly.GetTypes().Where(t => t.Namespace == typeof(Node).Namespace && t.GetProperty("Target")?.PropertyType == typeof(Expression))),
            Names(KeywordBindingCells.ModuleStoreTargets.Select(t => t.Node)));
        Assert.Equal(
            KeywordBindingCells.ModuleStores.Select(s => s.Id).Order(StringComparer.Ordinal),
            KeywordBindingCells.ModuleStoreTargets.SelectMany(t => t.Stores).Concat(KeywordBindingCells.ModuleStoresWithoutTarget).Order(StringComparer.Ordinal));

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
    /// the parser's), <c>missing</c> (a refusal the law gives is not given: of the program, or of one read in it), <c>ran</c> (with another
    /// value than the law's), <c>csharp</c>, <c>threw</c> or <c>timeout</c>. A refusal passes only as the law states it: every error's code at
    /// its line, one for each mark, no other, none missing.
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
                return errors.Count > 0 && errors.Select(At).SequenceEqual(Errors(twin).Select(At)) ? Pass : Red(result, errors);
            if (!twin.Success || Printed(twin) != Printed(result))
                return "ran";
            var (expected, actual) = (Instrument.Comparable(twin.GeneratedCSharp!), Instrument.Comparable(result.GeneratedCSharp!));
            if (expected == actual)
                return Pass;
            detail = Instrument.FirstDifference(expected, actual);
            return "csharp";
        }

        if (cell.Refusals.Count > 0)
        {
            detail = $"the law refuses {string.Join(" ", cell.Refusals)}; the errors are {string.Join(" ", errors.Select(At))}. {detail}";
            // An outcome names what is wrong, so the errors the law gives too are not it; with none left over, one is missing. Each mark is
            // one error: a second error of its line and code is another one, and stands at a column of its own.
            var marks = cell.Refusals.ToList();
            var places = new HashSet<(string?, int?, int?)>();
            var others = errors.Where(e => !places.Add((e.Code, e.Line, e.Column)) || !marks.Remove(At(e))).ToList();
            if (others.Count > 0 || (errors.Count == 0 && !result.Success))
                return Red(result, others);
            return marks.Count == 0 ? Pass : "missing";
        }

        return result.Success && Printed(result) == cell.Output + "\n" ? Pass : Red(result, errors);
    }

    /// <summary>The outcome of a program in a syntax the parser does not know yet (SPY0100 to SPY0199), whichever way it stumbles.</summary>
    private const string Unparsed = "unparsed";

    private static string Red(ExecutionResult result, IReadOnlyList<CompilerDiagnostic> errors)
        => errors.Count == 0 ? result.Success ? "ran" : result.TimedOut ? "timeout" : "threw"
            : errors[0].Code is { } code && code.StartsWith("SPY01", StringComparison.Ordinal) ? Unparsed : errors[0].Code ?? "?";

    private static string Printed(ExecutionResult result) => result.StandardOutput.Replace("\r\n", "\n");

    /// <summary>An error as a mark gives it, which stands in the cell's own source: an error of another module has that module's name too.</summary>
    private static string At(CompilerDiagnostic error)
        => Path.GetFileName(error.FilePath) is { Length: > 0 } file and not ("main.spy" or "test.spy") ? $"{file}:{error.Code}@{error.Line}" : $"{error.Code}@{error.Line}";

    private static List<CompilerDiagnostic> Errors(ExecutionResult result)
        => result.RawDiagnostics.Where(d => d.IsError).OrderBy(d => d.Line).ThenBy(d => d.Column).ToList();

    private ExecutionResult Execute(string source, KeywordBindingCells.Cell cell)
    {
        if (cell.Files == null)
            return CompileAndExecute(source, executionTimeoutMs: 20_000, features: cell.Features);
        if (cell.Warm)
            return ExecuteWarm(source, cell.Files);

        using var project = new ProjectCompilationHelper();
        project.AddSourceFiles(cell.Files.Append((Path: "main.spy", Text: source)).ToDictionary(f => f.Path, f => f.Text));
        return CompileAndExecuteProject(project.SourceDirectory, "main.spy", executionTimeoutMs: 20_000, features: cell.Features);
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
