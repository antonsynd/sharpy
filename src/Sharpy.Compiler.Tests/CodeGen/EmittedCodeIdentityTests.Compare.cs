using System.Text;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>Two records held against each other.</summary>
public partial class EmittedCodeIdentityTests
{
    private sealed record Comparison(
        EmitRecord Base, EmitRecord New, IReadOnlyList<string> Problems, IReadOnlyList<string> Missing, IReadOnlyList<string> Differing,
        IReadOnlyList<string> Unanswered)
    {
        public bool IsIdentical => Problems.Count + Missing.Count + Differing.Count == 0;

        public string Summary => EmittedCodeIdentityTests.Summary(
            New, Differing.Count.ToString(), Missing.Count.ToString(), Problems.Count.ToString());

        public IReadOnlyList<string> Sides => [Base.Identity("base"), New.Identity("new ")];

        /// <summary>The channels each differing input differs in, in the order of <see cref="Differing"/>.</summary>
        private readonly Lazy<IReadOnlyList<IReadOnlyList<string>>> _channels = new(() =>
            Differing.AsParallel().AsOrdered().Select(id => (IReadOnlyList<string>)DifferingChannels(Base, New, id).ToList()).ToList());

        public string FullReport() => string.Join('\n',
            [
                Summary, .. Sides, .. ChannelCounts(),
                .. Problems.Select(p => $"problem {p}"), .. Missing.Select(m => $"missing {m}"), .. Unanswered.Select(u => $"unanswered {u}"),
                .. Differing.Zip(_channels.Value, (id, channels) => $"differs {id} [{string.Join("; ", channels)}]"), "",
                .. Differing.Take(40).Select(Difference),
            ]);

        /// <summary>For every channel the inputs that differ there, and those that differ nowhere else.</summary>
        private IEnumerable<string> ChannelCounts() => _channels.Value.SelectMany(c => c).GroupBy(c => c, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => $"channel {g.Key}: {g.Count()} inputs, {_channels.Value.Count(c => c is [var only] && only == g.Key)} of them nowhere else");

        private string Difference(string id) => DifferenceOf(Base, New, id);

        /// <summary>What a person needs first: the names, and where the first few inputs part.</summary>
        public string ShortReport(string fullReportPath)
        {
            var report = new StringBuilder().AppendLine(Summary).AppendJoin('\n', Sides).AppendLine();
            foreach (var line in Problems.Take(20).Concat(Missing.Take(20).Select(m => $"missing {m}")).Concat(Differing.Take(40).Select(d => $"differs {d}")))
                report.AppendLine(line);
            foreach (var id in Differing.Take(4))
                report.AppendLine().Append(Difference(id));
            return report.AppendLine().Append("the whole list: ").Append(fullReportPath).ToString();
        }
    }

    /// <param name="baseline">The record of the compiler before the change.</param>
    /// <param name="current">The record of the compiler after it.</param>
    /// <param name="sameCompiler">An A/A comparison: the two records must come from one source, and otherwise must not.</param>
    /// <param name="partial">Two partial records of one scope may be compared; that proves nothing about the rest.</param>
    private static Comparison Compare(EmitRecord baseline, EmitRecord current, bool sameCompiler, bool partial = false)
    {
        var problems = baseline.Problems("base", requireFull: !partial).Concat(current.Problems("new", requireFull: !partial))
            .Concat(baseline.Scope == current.Scope || !partial ? [] : [$"the base is {baseline.Scope} and the new record {current.Scope}"])
            .Concat(baseline.AnswerProblems("base"))
            .Concat(CompilerProblems(baseline, current, sameCompiler))
            .Concat(baseline.Surface.Except(current.Surface, StringComparer.Ordinal).Select(m => $"public surface: lost {m}"))
            .Concat(current.Surface.Except(baseline.Surface, StringComparer.Ordinal).Select(m => $"public surface: gained {m}")).ToList();
        var missing = baseline.Inputs.Keys.Except(current.Inputs.Keys, StringComparer.Ordinal).Select(i => $"in new: {i}")
            .Concat(current.Inputs.Keys.Except(baseline.Inputs.Keys, StringComparer.Ordinal).Select(i => $"in base: {i}")).ToList();
        var both = baseline.Inputs.Where(i => current.Inputs.ContainsKey(i.Key)).ToList();
        var differing = both.Where(i => !i.Value.Unanswered && current.Inputs[i.Key] is var other && (other.Unanswered || other.Hash != i.Value.Hash))
            .Select(i => i.Key).ToList();
        problems.AddRange(differing.Where(id => current.Inputs[id].Unanswered).Select(id => $"new: {id}: no answer within the limit, and the base answered"));
        // Outside the contract: what the new compiler makes of a program on which the base never finishes is listed only.
        var unanswered = both.Where(i => i.Value.Unanswered)
            .Select(i => i.Key + (current.Inputs[i.Key].Unanswered ? "" : ", and the new compiler answers " + FirstReport(current.TextOf(i.Key)))).ToList();
        return new Comparison(baseline, current, problems, missing, differing, unanswered);
    }

    private static string FirstReport(string text) =>
        text.Split('\n').FirstOrDefault(l => l.StartsWith("  ", StringComparison.Ordinal))?.Trim() ?? "without a report";

    private static IEnumerable<string> CompilerProblems(EmitRecord baseline, EmitRecord current, bool sameCompiler)
    {
        var sameSources = baseline.Sources.SequenceEqual(current.Sources);
        if (sameCompiler && !sameSources)
            yield return "an A/A comparison was asked for, and the two compilers were built from different CodeGen/ sources, or different Lowering/ or Semantic/ ones";
        if (!sameCompiler && baseline.Assembly == current.Assembly)
            yield return "both records come from one compiler assembly: the base was compared with itself";
        else if (!sameCompiler && sameSources)
            yield return "both compilers were built from the same CodeGen/ sources, and the same Lowering/ and Semantic/ ones: a stale build, or nothing changed";
    }

    /// <summary>
    /// An input's lines by the channel they belong to: the diagnostics of the result, the diagnostics as reported, the
    /// units, the emitter's calls, and of the facts each store by its name, the symbols, the lowered nodes, the types,
    /// the log and the files' own diagnostics.
    /// </summary>
    private static Dictionary<string, List<string>> ChannelsOf(string text, string facts)
    {
        var channels = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string> To(string name) => channels.TryGetValue(name, out var lines) ? lines : channels[name] = [];

        var current = To("diagnostics");
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("=== facts ", StringComparison.Ordinal))
                continue;
            if (line.StartsWith("=== ", StringComparison.Ordinal))
                current = To(line.StartsWith("=== unit ", StringComparison.Ordinal) ? "units" : line.StartsWith("=== emitter", StringComparison.Ordinal) ? "emitter calls" : line[4..]);
            current.Add(line);
        }

        var section = "";
        foreach (var line in facts.Split('\n'))
        {
            if (line.StartsWith("== ", StringComparison.Ordinal))
            {
                section = line[3..];
                current = To(section switch
                {
                    "types" or "log" or "replay" or "cache" => section,
                    _ when section.StartsWith("lsp ", StringComparison.Ordinal) || section.StartsWith("door ", StringComparison.Ordinal) => section,
                    _ when section.EndsWith(" bag", StringComparison.Ordinal) => "diagnostics of the files",
                    _ => "stores",
                });
                current.Add(line);
            }
            else if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                current = To("store " + line.Split(' ')[1]);
                current.Add($"{line} in {section}");
            }
            else if (line.StartsWith("symbol ", StringComparison.Ordinal) || line.StartsWith("ir ", StringComparison.Ordinal))
            {
                To(line[..line.IndexOf(' ')] == "ir" ? "lowered nodes" : "symbols").Add(line);
            }
            else
            {
                current.Add(line);
            }
        }

        return channels;
    }

    private static IEnumerable<string> DifferingChannels(EmitRecord baseline, EmitRecord current, string id)
    {
        var (before, after) = (ChannelsOf(baseline.TextOf(id), baseline.FactsOf(id)), ChannelsOf(current.TextOf(id), current.FactsOf(id)));
        return before.Keys.Union(after.Keys, StringComparer.Ordinal)
            .Where(c => !before.GetValueOrDefault(c, []).SequenceEqual(after.GetValueOrDefault(c, []), StringComparer.Ordinal)).Order(StringComparer.Ordinal);
    }

    /// <summary>The input's own text as a diff, then each channel of its facts: the key and both values.</summary>
    private static string DifferenceOf(EmitRecord baseline, EmitRecord current, string id)
    {
        static string WithoutFacts(string text) => string.Join('\n', text.Split('\n').Where(l => !l.StartsWith("=== facts ", StringComparison.Ordinal)));
        var report = new StringBuilder();
        var (oldText, newText) = (WithoutFacts(baseline.TextOf(id)), WithoutFacts(current.TextOf(id)));
        if (oldText != newText)
            report.Append(UnifiedDiff(id, oldText, newText));

        var (before, after) = (ChannelsOf("", baseline.FactsOf(id)), ChannelsOf("", current.FactsOf(id)));
        foreach (var channel in before.Keys.Union(after.Keys, StringComparer.Ordinal))
        {
            var (a, b) = (before.GetValueOrDefault(channel, []).ToArray(), after.GetValueOrDefault(channel, []).ToArray());
            if (a.SequenceEqual(b, StringComparer.Ordinal))
                continue;
            report.Append($"--- base/{id} {channel}\n+++ new/{id} {channel}\n");
            var lines = LineDiff(a, b).Where(l => l[0] != ' ').ToList();
            var added = lines.Where(l => l[0] == '+').Select(l => l[1..]).ToList();
            foreach (var line in lines.Take(12))
            {
                var key = KeyOf(line[1..]);
                var other = line[0] == '-' ? added.FirstOrDefault(l => KeyOf(l) == key) : lines.FirstOrDefault(l => l[0] == '-' && KeyOf(l[1..]) == key)?[1..];
                report.Append(line[0]).Append(AroundTheDifference(line[1..], other)).Append('\n');
            }

            if (lines.Count > 12)
                report.Append($"... {lines.Count - 12} more lines\n");
        }

        return report.ToString();
    }

    private static string KeyOf(string line) => line.IndexOf(" = ", StringComparison.Ordinal) is > 0 and var at ? line[..at] : line;

    /// <summary>A line cut to its key and to where it parts from its counterpart.</summary>
    private static string AroundTheDifference(string line, string? other)
    {
        var shown = 200;
        if (line.Length <= 2 * shown)
            return line;
        var from = 0;
        while (other is not null && from < Math.Min(line.Length, other.Length) && line[from] == other[from])
            from++;
        from = Math.Max(0, from - 60);
        var key = KeyOf(line);
        return (from > key.Length ? key + " = ..." : "") + line[(from > key.Length ? from : 0)..Math.Min(line.Length, from + 2 * shown)] + "...";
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
