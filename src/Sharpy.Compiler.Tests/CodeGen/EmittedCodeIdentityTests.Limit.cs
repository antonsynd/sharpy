namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The time an input may take. A program on which the base never finishes is outside the contract and is stated as such
/// (<see cref="Input.NeverFinishes"/>); one on which only the new compiler does not finish is a difference.
/// </summary>
public partial class EmittedCodeIdentityTests
{
    /// <summary>Thousands of times what an input takes on average, so that no slow machine reaches it.</summary>
    private static readonly TimeSpan DefaultLimit = TimeSpan.FromSeconds(300);

    /// <summary>For an input that is known not to finish: it is run to learn whether that is still so.</summary>
    private static readonly TimeSpan DeclaredLimit = TimeSpan.FromSeconds(10);

    private static TimeSpan LimitOf(Input input, TimeSpan? stated) =>
        input.NeverFinishes ? DeclaredLimit : (stated ?? DefaultLimit) * (input.IsLarge ? 3 : 1);

    /// <summary>
    /// The outcome of an input on a thread of its own, or null when it has none within the limit. The compiler asks its
    /// cancellation token between phases, files and statements only, and a walk round a ring of base classes asks nobody.
    /// Such a thread is left behind and ends with the process: an abort (<c>ControlledExecution</c>) stops most of them
    /// and takes the whole process with it now and then ("terminate called after throwing ... PAL_SEHException").
    /// </summary>
    private static Outcome? RunWithin(TimeSpan limit, Input input, Configuration passed, Workspace workspace)
    {
        Outcome? outcome = null;
        var thread = new Thread(() => Volatile.Write(ref outcome, Run(input, passed, workspace))) { IsBackground = true, Name = "one input" };
        thread.Start();
        return thread.Join(limit) ? outcome : null;
    }

    /// <summary>
    /// Large projects first, as a slow one must not be the last to start. The inputs that are not expected to finish run
    /// behind all others, together: each takes a processor for the rest of the run.
    /// </summary>
    private static (List<Input> SideBySide, List<Input> Last) InRunOrder(IEnumerable<Input> inputs)
    {
        var byHang = inputs.ToLookup(i => i.NeverFinishes);
        return (byHang[false].OrderByDescending(i => i.IsLarge).ToList(), byHang[true].ToList());
    }

    /// <summary>How long each input took, the slowest first. It stands beside the record and no comparison reads it.</summary>
    private static void WriteTimes(string directory, IEnumerable<(string Id, TimeSpan Time)> times)
    {
        var slowest = times.OrderByDescending(t => t.Time).ThenBy(t => t.Id, StringComparer.Ordinal).Select(t => $"{t.Time.TotalMilliseconds,9:F0} ms {t.Id}").ToList();
        File.WriteAllLines(Path.Combine(directory, TimesFile), slowest);
        Console.WriteLine("the slowest inputs:\n" + string.Join('\n', slowest.Take(10)));
    }
}
