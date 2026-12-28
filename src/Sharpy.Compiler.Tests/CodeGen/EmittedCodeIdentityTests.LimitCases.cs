using System.Diagnostics;
using FluentAssertions;
using Xunit;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>The always-on cases of the time limit: a loop is ended, and each pair of answers means what it should.</summary>
public partial class EmittedCodeIdentityTests
{
    private static Input Compiling(Func<Outcome> compile) => new("given", "g", MustEmit: false, Configuration.Default, (_, _) => compile());

    [Fact]
    public void AnInputThatDoesNotFinish_HasNoAnswer_AndItsThreadEnds()
    {
        using var workspace = new Workspace();
        using var ended = new ManualResetEventSlim();
        var rounds = 0L;
        var spins = Compiling(() =>
        {
            try
            {
                while (true)
                {
                    try
                    {
                        rounds += Environment.TickCount & 1;
                    }
                    catch (Exception)
                    {
                        // The compiler catches everything in places; the abort goes through all the same.
                    }
                }
            }
            finally
            {
                ended.Set();
            }
        });

        var clock = Stopwatch.StartNew();
        var recorded = RunInput(spins, workspace, TimeSpan.FromSeconds(1)).Recorded;

        recorded.Unanswered.Should().BeTrue();
        recorded.Failures.Should().BeEmpty("the record says so in one place");
        ended.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue("the thread is aborted, not left behind");
        clock.Elapsed.Should().BeGreaterThan(TimeSpan.FromMilliseconds(900)).And.BeLessThan(TimeSpan.FromSeconds(60));
    }

    [Fact]
    public void AnInputThatFinishes_IsRecordedAsWithoutALimit()
    {
        using var workspace = new Workspace();
        var outcome = new Outcome([], new Dictionary<string, string>(), [], null);
        RunWithin(DefaultLimit, Compiling(() => outcome), Configuration.Default, workspace).Should().BeSameAs(outcome);
        RunWithin(DefaultLimit, Compiling(() => throw new InvalidOperationException("boom")), Configuration.Default, workspace)!
            .Exception.Should().Be("System.InvalidOperationException: boom");
        RunWithin(DefaultLimit, Compiling(() => throw new OperationCanceledException("boom")), Configuration.Default, workspace)!
            .Exception.Should().Be("System.OperationCanceledException: boom");
        RunInput(Compiling(() => outcome), workspace).Recorded.Unanswered.Should().BeFalse();
    }

    [Fact]
    public void TheLimit_IsLongerForALargeProject_AndShortForAStatedHang_WhichRunsLast()
    {
        var plain = Compiling(() => throw new NotSupportedException());
        LimitOf(plain, null).Should().Be(DefaultLimit);
        LimitOf(plain, TimeSpan.FromSeconds(7)).Should().Be(TimeSpan.FromSeconds(7));
        LimitOf(plain with { IsLarge = true }, null).Should().Be(DefaultLimit * 3);
        LimitOf(plain with { NeverFinishes = true }, TimeSpan.FromSeconds(700)).Should().Be(DeclaredLimit);

        var (sideBySide, alone) = InRunOrder([plain with { Id = "hangs", NeverFinishes = true }, plain, plain with { Id = "large", IsLarge = true }]);
        sideBySide.Select(i => i.Id).Should().Equal("large", "given");
        alone.Select(i => i.Id).Should().Equal("hangs");
    }

    /// <summary>Who answered, and whether the base was stated not to, decide what a pair of records says of an input.</summary>
    [Theory]
    [InlineData(true, true, false, "")]
    [InlineData(true, false, false, "differs x; problem new: x: no answer within the limit, and the base answered")]
    [InlineData(false, false, true, "unanswered x")]
    [InlineData(false, true, true, "unanswered x, and the new compiler answers Error SPY0001 m")]
    [InlineData(false, false, false, "problem base: x: no answer within the limit; unanswered x")]
    [InlineData(false, true, false, "problem base: x: no answer within the limit; unanswered x, and the new compiler answers Error SPY0001 m")]
    [InlineData(true, true, true, "problem base: x: it answered, and it is stated never to finish")]
    [InlineData(true, false, true, "problem base: x: it answered, and it is stated never to finish; "
        + "problem new: x: no answer within the limit, and the base answered; differs x")]
    public void Compare_WhereAnInputHasNoAnswer(bool baseAnswers, bool newAnswers, bool isStated, string expected)
    {
        using var workspace = new Workspace();
        EmitRecord Side(string name, bool answers) => Synthetic(workspace, name, name, t => t["x"] = "input x\ndiagnostics of a\n  Error SPY0001 m\n",
            r =>
            {
                r.Inputs["x"] = r.Inputs["x"] with { Unanswered = !answers, NeverFinishes = isStated };
                r.WriteManifest();
                return EmitRecord.Load(r.Directory);
            });

        var comparison = Compare(Side("1", baseAnswers), Side("2", newAnswers), sameCompiler: false);

        var said = comparison.FullReport().Split('\n').Where(l => l.Split(' ')[0] is "problem" or "missing" or "unanswered" or "differs")
            .Select(l => l.Replace(" []", "", StringComparison.Ordinal));
        said.Should().BeEquivalentTo(expected.Split("; ", StringSplitOptions.RemoveEmptyEntries));
        comparison.IsIdentical.Should().Be(baseAnswers == newAnswers && baseAnswers != isStated || (!baseAnswers && isStated));
        comparison.Summary.Should().EndWith($" unanswered={(newAnswers ? 0 : 1)}");
        comparison.Summary.Contains("differing=0 missing=0 problems=0", StringComparison.Ordinal).Should().Be(comparison.IsIdentical);
    }
}
