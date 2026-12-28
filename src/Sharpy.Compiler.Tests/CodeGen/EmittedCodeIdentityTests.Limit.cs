using System.Diagnostics;
using System.Runtime;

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
    private static readonly TimeSpan DeclaredLimit = TimeSpan.FromSeconds(20);

    private static TimeSpan LimitOf(Input input, TimeSpan? stated) =>
        input.NeverFinishes ? DeclaredLimit : (stated ?? DefaultLimit) * (input.IsLarge ? 3 : 1);

    /// <summary>
    /// The outcome of an input on a thread of its own, or null when it has none within the limit. The compiler asks its
    /// cancellation token between phases, files and statements only, and a walk round a ring of base classes asks nobody,
    /// so a late thread is aborted. One that cannot be aborted is left behind and ends with the process.
    /// </summary>
    private static Outcome? RunWithin(TimeSpan limit, Input input, Configuration passed, Workspace workspace)
    {
        Outcome? outcome = null;
        var late = new CancellationTokenSource(); // never disposed: a thread left behind may still use it
        var thread = new Thread(() =>
        {
            try
            {
#pragma warning disable SYSLIB0046 // the only way to end a loop that asks no token; every such input runs behind all others
                ControlledExecution.Run(() => outcome = Run(input, passed, workspace), late.Token);
#pragma warning restore SYSLIB0046
            }
            catch (OperationCanceledException)
            {
                // Late: the caller has gone on without an outcome.
            }
        })
        { IsBackground = true, Name = "one input" };
        thread.Start();
        if (thread.Join(limit))
            return outcome;
        late.CancelAsync();
        thread.Join(TimeSpan.FromSeconds(10));
        return null;
    }

    /// <summary>
    /// Large projects first, as a slow one must not be the last to start. The inputs that are not expected to finish run
    /// behind all others and one at a time: an abort may leave a static table half written, and nothing that counts may
    /// follow it.
    /// </summary>
    private static (List<Input> SideBySide, List<Input> Alone) InRunOrder(IEnumerable<Input> inputs)
    {
        var alone = inputs.ToLookup(i => i.NeverFinishes);
        return (alone[false].OrderByDescending(i => i.IsLarge).ToList(), alone[true].ToList());
    }

    /// <summary>How long each input took, the slowest first. It stands beside the record and no comparison reads it.</summary>
    private static void WriteTimes(string directory, IEnumerable<(string Id, TimeSpan Time)> times)
    {
        var slowest = times.OrderByDescending(t => t.Time).ThenBy(t => t.Id, StringComparer.Ordinal).Select(t => $"{t.Time.TotalMilliseconds,9:F0} ms {t.Id}").ToList();
        File.WriteAllLines(Path.Combine(directory, TimesFile), slowest);
        Console.WriteLine("the slowest inputs:\n" + string.Join('\n', slowest.Take(10)));
    }
}
