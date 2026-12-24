using System.Text;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>Two records held against each other.</summary>
public partial class EmittedCodeIdentityTests
{
    private sealed record Comparison(
        EmitRecord Base, EmitRecord New, IReadOnlyList<string> Problems, IReadOnlyList<string> Missing, IReadOnlyList<string> Differing)
    {
        public bool IsIdentical => Problems.Count + Missing.Count + Differing.Count == 0;

        public string Summary => EmittedCodeIdentityTests.Summary(
            New, Differing.Count.ToString(), Missing.Count.ToString(), Problems.Count.ToString());

        public IReadOnlyList<string> Sides => [Base.Identity("base"), New.Identity("new ")];

        public string FullReport() => string.Join('\n',
            [
                Summary, .. Sides,
                .. Problems.Select(p => $"problem {p}"), .. Missing.Select(m => $"missing {m}"), .. Differing.Select(d => $"differs {d}"), "",
            ]);

        /// <summary>What a person needs first: the names, and where the first few inputs part.</summary>
        public string ShortReport(string fullReportPath)
        {
            var report = new StringBuilder().AppendLine(Summary).AppendJoin('\n', Sides).AppendLine();
            foreach (var line in Problems.Take(20).Concat(Missing.Take(20).Select(m => $"missing {m}")).Concat(Differing.Take(40).Select(d => $"differs {d}")))
                report.AppendLine(line);
            foreach (var id in Differing.Take(4))
                report.AppendLine().Append(UnifiedDiff(id, Base.TextOf(id), New.TextOf(id)));
            return report.AppendLine().Append("the whole list: ").Append(fullReportPath).ToString();
        }
    }

    /// <param name="baseline">The record of the compiler before the change.</param>
    /// <param name="current">The record of the compiler after it.</param>
    /// <param name="sameCompiler">An A/A comparison: the two records must come from one source, and otherwise must not.</param>
    private static Comparison Compare(EmitRecord baseline, EmitRecord current, bool sameCompiler)
    {
        var problems = baseline.Problems("base", requireFull: true).Concat(current.Problems("new", requireFull: true))
            .Concat(CompilerProblems(baseline, current, sameCompiler))
            .Concat(baseline.Surface.Except(current.Surface, StringComparer.Ordinal).Select(m => $"public surface: lost {m}"))
            .Concat(current.Surface.Except(baseline.Surface, StringComparer.Ordinal).Select(m => $"public surface: gained {m}")).ToList();
        var missing = baseline.Inputs.Keys.Except(current.Inputs.Keys, StringComparer.Ordinal).Select(i => $"in new: {i}")
            .Concat(current.Inputs.Keys.Except(baseline.Inputs.Keys, StringComparer.Ordinal).Select(i => $"in base: {i}")).ToList();
        var differing = baseline.Inputs.Where(i => current.Inputs.TryGetValue(i.Key, out var other) && other.Hash != i.Value.Hash)
            .Select(i => i.Key).ToList();
        return new Comparison(baseline, current, problems, missing, differing);
    }

    private static IEnumerable<string> CompilerProblems(EmitRecord baseline, EmitRecord current, bool sameCompiler)
    {
        var sameSources = baseline.Sources.SequenceEqual(current.Sources);
        if (sameCompiler && !sameSources)
            yield return "an A/A comparison was asked for, and the two compilers were built from different CodeGen/ sources";
        if (!sameCompiler && baseline.Assembly == current.Assembly)
            yield return "both records come from one compiler assembly: the base was compared with itself";
        else if (!sameCompiler && sameSources)
            yield return "both compilers were built from the same CodeGen/ sources: a stale build, or nothing changed";
    }

    /// <summary>The lines that differ, with three lines around them, cut to what a test log can hold.</summary>
    private static string UnifiedDiff(string name, string before, string after)
    {
        var (a, b) = (before.Split('\n'), after.Split('\n'));
        var start = 0;
        while (start < Math.Min(a.Length, b.Length) && a[start] == b[start])
            start++;
        var end = 0;
        while (end < Math.Min(a.Length, b.Length) - start && a[^(end + 1)] == b[^(end + 1)])
            end++;

        var body = LineDiff(a[start..^end], b[start..^end]);
        var lines = NearChanges(a[Math.Max(0, start - 3)..start].Select(l => " " + l).Concat(body)
            .Concat(a[^end..].Take(3).Select(l => " " + l)).ToList());
        var shown = lines.Take(40).Select(l => l.Length > 240 ? l[..240] + "..." : l).ToList();
        if (lines.Count > shown.Count)
            shown.Add($"... {lines.Count - shown.Count} more lines");
        return $"--- base/{name}\n+++ new/{name}\n@@ line {start + 1} @@\n{string.Join('\n', shown)}\n";
    }

    private static List<string> NearChanges(List<string> lines)
    {
        var near = new List<string>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[Math.Max(0, i - 3)..Math.Min(lines.Count, i + 4)].Any(l => l[0] != ' '))
                near.Add(lines[i]);
            else if (near.LastOrDefault() != "@@")
                near.Add("@@");
        }

        return near;
    }

    private static IEnumerable<string> LineDiff(string[] a, string[] b)
    {
        // The table is quadratic; past a few thousand lines a side the two blocks one after the other do.
        if ((long)a.Length * b.Length > 4_000_000)
            return a.Select(l => "-" + l).Concat(b.Select(l => "+" + l));

        var common = new int[a.Length + 1, b.Length + 1];
        for (var i = a.Length - 1; i >= 0; i--)
        {
            for (var j = b.Length - 1; j >= 0; j--)
                common[i, j] = a[i] == b[j] ? common[i + 1, j + 1] + 1 : Math.Max(common[i + 1, j], common[i, j + 1]);
        }

        var lines = new List<string>();
        var (x, y) = (0, 0);
        while (x < a.Length || y < b.Length)
        {
            if (x < a.Length && y < b.Length && a[x] == b[y])
            {
                lines.Add(" " + a[x++]);
                y++;
            }
            else if (y == b.Length || (x < a.Length && common[x + 1, y] >= common[x, y + 1]))
            {
                lines.Add("-" + a[x++]);
            }
            else
            {
                lines.Add("+" + b[y++]);
            }
        }

        return lines;
    }
}
