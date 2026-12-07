using System.Text.RegularExpressions;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Tests.Properties.Differential;
using Sharpy.TestInfrastructure;
using Sharpy.TestInfrastructure.Oracles;
using Xunit;

namespace Sharpy.Compiler.Tests.Conformance;

/// <summary>
/// The verdict classifier's positive controls (D2, D8 M9): each outcome class is reached by a real program or a literal
/// of the recorded shape, because a class the sweep can leave at a count of 0 is otherwise an absence assertion.
/// </summary>
public partial class NameResolutionDifferentialTests
{
    private static SharpyRun Literal(params string[] codes) => new(
        Success: codes.Length == 0,
        ExitCode: codes.Length == 0 ? 0 : null,
        ThrewInHarness: false,
        TimedOut: false,
        Stdout: "",
        Stderr: "",
        ErrorCodes: codes,
        AllCodes: codes,
        CsCode: null);

    private sealed class RecordingOutput : Xunit.Abstractions.ITestOutputHelper
    {
        public List<string> Lines { get; } = new();

        public void WriteLine(string message) => Lines.Add(message);

        public void WriteLine(string format, params object[] args) => Lines.Add(string.Format(format, args));
    }

    /// <summary>A whole-solution gate read Test Run Failed with 0 failed tests @ b3bac05af: the sweep's buffered
    /// compile output exhausted the testhost's heap when vstest serialized it. The harness mutes the compile path, so
    /// <c>RunSharpy</c> buffers nothing. The same compile with the mute lifted does, which shows the recorder sees a
    /// write.</summary>
    [Fact]
    public void RunSharpy_BuffersNothingInTheTestResult()
    {
        const string Program = "def main() -> None:\n    print(1)\n";
        var recorded = new RecordingOutput();
        var harness = new NameResolutionDifferentialTests(recorded);

        var run = harness.RunSharpy(Program);

        Assert.Equal("1", Normalize(run.Stdout));
        Assert.Empty(recorded.Lines);

        harness.MuteCompilePath = false;
        harness.CompileAndExecute(Program, "name_resolution.spy");

        Assert.Contains(recorded.Lines, line => line.Contains("Generated C#", StringComparison.Ordinal));
    }

    /// <summary>D2.9's order of work: the imported outer's compile path is proved through THIS harness before a cell rides it. The
    /// verify round read SPY0300 from code and a 2026-10-22 measurement. The same source without the flag is the control: the
    /// reference is what makes it compile, and the Core-only cells keep Core only.</summary>
    [Fact]
    public void ImportedOuter_CompilesInProcess()
    {
        const string Program = "from string import digits\ndef main() -> None:\n    print(len(digits))\n";

        var withStdlib = RunSharpy(Program, needsStdlib: true);
        Assert.Equal(SharpyKind.Ran, ClassifySharpy(withStdlib));
        Assert.Equal("10", Normalize(withStdlib.Stdout));

        var coreOnly = RunSharpy(Program);
        Assert.Equal(SharpyKind.Refused, ClassifySharpy(coreOnly));
        Assert.Contains("SPY0300", coreOnly.ErrorCodes);
    }

    /// <summary>Deferred row 7, for D3.1's <c>ImportedName</c> round trip: <c>CompilerApi</c>'s bare ctor resolves no modules, so the
    /// round trip needs the two references the import reads through. The bare ctor is the control.</summary>
    [Fact]
    public void ImportedName_LooksUpThroughACompilerApiWithCoreAndStdlib()
    {
        const string Program = "from string import digits\ndef main() -> None:\n    print(len(digits))\n";

        var withReferences = ImportResolvingCompilerApi().Analyze(Program);
        Assert.Empty(withReferences.Diagnostics.Where(d => d.Severity == CompilerDiagnosticSeverity.Error).Select(d => d.Code));
        Assert.NotNull(withReferences.SymbolTable);
        Assert.NotNull(withReferences.SymbolTable!.Lookup("digits"));

        var bare = new CompilerApi().Analyze(Program);
        Assert.Contains(bare.Diagnostics, d => d.Code == "SPY0300");
    }

    private static CompilerApi ImportResolvingCompilerApi()
        => new(null, new[] { SharpyCoreReference.Location, SharpyStdlibReference.Location });

    /// <summary>M9: a program that throws at run time is a child process's non-zero exit with no diagnostic, read
    /// positively from <c>ExitCode</c>. It is a third outcome, never "refused" and never "ran".</summary>
    [Fact]
    public void Classifier_AThrowingProgram_IsRuntimeThrow()
    {
        var run = RunSharpy("def main() -> None:\n    print(1)\n    raise ValueError(\"x\")\n");

        Assert.Equal(SharpyKind.RuntimeThrow, ClassifySharpy(run));
        Assert.NotEqual(0, run.ExitCode);
        Assert.Empty(run.ErrorCodes);
        Assert.Equal(VerdictClass.RuntimeThrow, Judge(CellTagged(SharpyTag.MustRun, "1"), SharpyKind.RuntimeThrow, run.Stdout));
        // The compile path is muted, so this text is all a red has to say why: a throw has no code to name.
        Assert.Contains("ValueError", Describe(new CellResult(CellTagged(SharpyTag.MustRun, "1"), run, SharpyKind.RuntimeThrow, PyOutcome.Ran("1"), VerdictClass.RuntimeThrow, null)), StringComparison.Ordinal);
    }

    /// <summary>The positive control of "never SPY0908": a C#-compile failure reaches the classifier through the mapped
    /// diagnostics as Ice, and the same program is never read as a refusal. The specimen is #1925's alias constructor read in a
    /// module initializer (CS0103), the pool's cell <c>read/ModuleTypeAlias/ModuleInitializer/Earlier/Bare/outer=None</c>. It was
    /// #2420's stored lambda until plan-775c50 T1 made that program run, then seed C36's store from a type body (#2151) until
    /// plan-074752 made that store SPY0621 (N6) and its declared twin run (D5).</summary>
    [Fact]
    public void Classifier_AGeneratedCSharpFailure_IsIce()
    {
        // #1925's alias arm: when its fix makes this program run, swap the specimen again for one still SPY0908.
        var run = RunSharpy("class Tgt:\n    v: int = 14\ntype x = Tgt\nr: int = x().v\ndef main() -> None:\n    print(r)\n");

        Assert.Contains("SPY0908", run.AllCodes);
        Assert.Equal(SharpyKind.Ice, ClassifySharpy(run));
    }

    /// <summary>The Harness arm's positive control: a timed-out program is not a verdict on either arm.</summary>
    [Fact]
    public void Classifier_ATimedOutProgram_IsHarness()
    {
        var run = RunSharpy("def main() -> None:\n    while True:\n        pass\n", executionTimeoutMs: 500);

        Assert.Equal(SharpyKind.TimedOut, ClassifySharpy(run));
        Assert.Equal(VerdictClass.Harness, Judge(CellTagged(SharpyTag.MustRun, "1"), SharpyKind.TimedOut, ""));
    }

    /// <summary>D4.3: a run that times out once and runs at twice the timeout is that run's verdict.</summary>
    [Fact]
    public void Retry_ATimeoutThatRunsAtTwiceTheTimeout_IsRan()
    {
        var timeouts = new List<int>();

        var run = RetryingATimeout(ms =>
        {
            timeouts.Add(ms);
            return timeouts.Count == 1 ? Literal() with { TimedOut = true } : Literal();
        }, 12_000, out var retried);

        Assert.Equal(new[] { 12_000, 24_000 }, timeouts);
        Assert.True(retried);
        Assert.Equal(SharpyKind.Ran, ClassifySharpy(run));
    }

    /// <summary>D4.3: one retry and no more, so a real hang stays red.</summary>
    [Fact]
    public void Retry_ASecondTimeout_IsNotRetriedAgain_AndStaysHarness()
    {
        var timeouts = new List<int>();

        var run = RetryingATimeout(ms =>
        {
            timeouts.Add(ms);
            return Literal() with { TimedOut = true };
        }, 12_000, out var retried);

        Assert.Equal(new[] { 12_000, 24_000 }, timeouts);
        Assert.True(retried);
        Assert.Equal(SharpyKind.TimedOut, ClassifySharpy(run));
    }

    /// <summary>D4.3: only a timeout is retried. A refusal or a throw is a verdict the first time.</summary>
    [Fact]
    public void Retry_ARunThatFinished_IsNotRetried()
    {
        var calls = 0;

        var run = RetryingATimeout(_ =>
        {
            calls++;
            return Literal("SPY0200");
        }, 12_000, out var retried);

        Assert.Equal(1, calls);
        Assert.False(retried);
        Assert.Equal(SharpyKind.Refused, ClassifySharpy(run));
    }

    /// <summary>D4.3 through the helper the sweep's loop calls (<see cref="TheSweepsLoop_ReachesSharpyOnlyThroughTheRetryingHelper"/>
    /// holds that it does), with a stub in the runner's place: the retry keeps the source and the stdlib flag, and its
    /// verdict is the run's.</summary>
    [Fact]
    public void Retry_TheSweepsHelper_RunsATimedOutProgramAgainAtTwiceTheTimeout()
    {
        var calls = new List<(string Source, int TimeoutMs, bool NeedsStdlib)>();
        _sharpyRunnerForAFact = (source, timeoutMs, needsStdlib) =>
        {
            calls.Add((source, timeoutMs, needsStdlib));
            return calls.Count == 1 ? Literal() with { TimedOut = true } : Literal();
        };

        var run = RunSharpyRetryingATimeout("program", 12_000, needsStdlib: true, out var retried);

        Assert.Equal(new[] { ("program", 12_000, true), ("program", 24_000, true) }, calls);
        Assert.True(retried);
        Assert.Equal(SharpyKind.Ran, ClassifySharpy(run));
    }

    /// <summary>D4.3 through the same helper and the real compile path: a program that never ends is run twice, at the
    /// timeout and at twice it, and only then is Harness.</summary>
    [Fact]
    public void Retry_ARealHang_StaysHarness()
    {
        var timeouts = new List<int>();
        _sharpyRunnerForAFact = (source, timeoutMs, needsStdlib) =>
        {
            timeouts.Add(timeoutMs);
            return RunSharpy(source, timeoutMs, needsStdlib);
        };

        var run = RunSharpyRetryingATimeout("def main() -> None:\n    while True:\n        pass\n", 500, needsStdlib: false, out var retried);

        Assert.Equal(new[] { 500, 1000 }, timeouts);
        Assert.True(retried);
        var kind = ClassifySharpy(run);
        Assert.Equal(SharpyKind.TimedOut, kind);
        Assert.Equal(VerdictClass.Harness, Judge(CellTagged(SharpyTag.MustRun, "1"), kind, run.Stdout));
    }

    /// <summary>The reductions are red under CI and a banner elsewhere, and the sweep's own run under CI is neither.</summary>
    [Fact]
    public void ReducedRun_FailsUnderCi_AndStaysABannerOnADevMachine()
    {
        var both = ReducedRunFailures("true", partial: true, limit: 10, cachePath: "c.json").ToList();
        Assert.Equal(2, both.Count);
        Assert.Contains(both, f => f.StartsWith(StrideEnv + "=10", StringComparison.Ordinal));
        Assert.Contains(both, f => f.StartsWith(CacheEnv + "=c.json", StringComparison.Ordinal));
        Assert.Single(ReducedRunFailures("1", partial: true, limit: 10, cachePath: null));
        Assert.Single(ReducedRunFailures("true", partial: false, limit: 0, cachePath: "c.json"));

        Assert.Empty(ReducedRunFailures("true", partial: false, limit: 0, cachePath: null));
        Assert.Empty(ReducedRunFailures(null, partial: true, limit: 10, cachePath: "c.json"));
        Assert.Empty(ReducedRunFailures("", partial: true, limit: 10, cachePath: "c.json"));
    }

    [Fact]
    public void Classifier_CodeSets_ClassifyByCode()
    {
        Assert.Equal(SharpyKind.Ice, ClassifySharpy(Literal("SPY0200", "SPY0909")));
        Assert.Equal(SharpyKind.Harness, ClassifySharpy(Literal("SPY0910")));
        Assert.Equal(SharpyKind.Refused, ClassifySharpy(Literal("SPY0200", "SPY0905")));
        Assert.Equal(SharpyKind.Harness, ClassifySharpy(Literal("SPY0905")));
        Assert.Equal(SharpyKind.Ran, ClassifySharpy(Literal()));
        Assert.Equal(SharpyKind.Harness, ClassifySharpy(Literal() with { Success = false, ExitCode = null }));
    }

    /// <summary>The classifier's order: an internal failure beats everything else that came back with it, and a summary code
    /// beside a clean run changes nothing. No generated cell reaches these today, so each is a literal.</summary>
    [Fact]
    public void Classifier_InternalFailures_WinOverWhateverElseCameBack()
    {
        Assert.Equal(SharpyKind.Ice, ClassifySharpy(Literal() with { ThrewInHarness = true }));
        Assert.Equal(SharpyKind.Ice, ClassifySharpy(Literal("SPY0902", "SPY0908")));
        Assert.Equal(SharpyKind.Harness, ClassifySharpy(Literal("SPY0200", "SPY0902")));
        var ranWithASummaryCode = Literal() with { ErrorCodes = new[] { "SPY0900" }, AllCodes = new[] { "SPY0900" } };
        Assert.Equal(SharpyKind.Ran, ClassifySharpy(ranWithASummaryCode));
    }

    /// <summary>The python parse is prefix-anchored on the LAST stderr line: python 3.12 appends a suggestion to it.</summary>
    [Theory]
    [InlineData("NameError: name 'f' is not defined. Did you mean: 'self.f'?", PyKind.NameError, "f")]
    [InlineData("NameError: name 'Later' is not defined. Did you mean: 'iter'?", PyKind.NameError, "Later")]
    [InlineData("NameError: name 'ab' is not defined", PyKind.NameError, "ab")]
    [InlineData("NameError: cannot access free variable 'n' where it is not associated with a value in enclosing scope", PyKind.NameError, "n")]
    [InlineData("UnboundLocalError: cannot access local variable 'q' where it is not associated with a value", PyKind.UnboundLocalError, "q")]
    [InlineData("TypeError: 'int' object is not callable", PyKind.OtherError, "TypeError")]
    [InlineData("ValueError: x", PyKind.OtherError, "ValueError")]
    // D2.12: axis 12's predicted refusals, python 3.12.13's exact lines. The value is the whole line, which is what the control compares.
    [InlineData("SyntaxError: name 'x' is used prior to global declaration", PyKind.SyntaxError, "SyntaxError: name 'x' is used prior to global declaration")]
    [InlineData("SyntaxError: name 'x' is used prior to nonlocal declaration", PyKind.SyntaxError, "SyntaxError: name 'x' is used prior to nonlocal declaration")]
    [InlineData("SyntaxError: annotated name 'x' can't be global", PyKind.SyntaxError, "SyntaxError: annotated name 'x' can't be global")]
    [InlineData("SyntaxError: no binding for nonlocal 'q' found", PyKind.SyntaxError, "SyntaxError: no binding for nonlocal 'q' found")]
    public void Classifier_PythonLastLine_ParsesKindAndName(string lastLine, PyKind kind, string value)
    {
        var observed = ClassifyPython(new PyResult(false, "", $"Traceback (most recent call last):\n  File \"<string>\", line 1\n{lastLine}\n", false, kind == PyKind.SyntaxError));

        Assert.Equal(new PyOutcome(kind, value), observed);
    }

    /// <summary>D2's table cell by cell. Several arms have no generated cell that reaches them today, so a sweep alone leaves
    /// them free to change: `MustRefuse` × a throw read as agreement stays green over 6000 cells.</summary>
    [Theory]
    [InlineData(SharpyTag.MustRun, SharpyKind.Ran, "1\n2", VerdictClass.Match)]
    [InlineData(SharpyTag.MustRun, SharpyKind.Ran, "1\n3", VerdictClass.SilentWrong)]
    [InlineData(SharpyTag.MustRun, SharpyKind.Refused, "", VerdictClass.FalseRefusal)]
    [InlineData(SharpyTag.MustRun, SharpyKind.RuntimeThrow, "", VerdictClass.RuntimeThrow)]
    [InlineData(SharpyTag.MustRun, SharpyKind.Ice, "", VerdictClass.Ice)]
    [InlineData(SharpyTag.MustRefuse, SharpyKind.Refused, "", VerdictClass.Match)]
    [InlineData(SharpyTag.MustRefuse, SharpyKind.Ran, "1\n2", VerdictClass.SilentWrong)]
    [InlineData(SharpyTag.MustRefuse, SharpyKind.RuntimeThrow, "", VerdictClass.RuntimeThrow)]
    [InlineData(SharpyTag.MustRefuse, SharpyKind.Ice, "", VerdictClass.Ice)]
    [InlineData(SharpyTag.MustRefuseOrThrow, SharpyKind.Refused, "", VerdictClass.Match)]
    [InlineData(SharpyTag.MustRefuseOrThrow, SharpyKind.RuntimeThrow, "", VerdictClass.Match)]
    [InlineData(SharpyTag.MustRefuseOrThrow, SharpyKind.Ran, "1\n2", VerdictClass.SilentWrong)]
    [InlineData(SharpyTag.MustRefuseOrThrow, SharpyKind.Ice, "", VerdictClass.Ice)]
    [InlineData(SharpyTag.MayRefuse, SharpyKind.Refused, "", VerdictClass.RefuseOk)]
    [InlineData(SharpyTag.MayRefuse, SharpyKind.Ran, "1\n2", VerdictClass.Match)]
    [InlineData(SharpyTag.MayRefuse, SharpyKind.Ran, "1\n3", VerdictClass.SilentWrong)]
    [InlineData(SharpyTag.MayRefuse, SharpyKind.RuntimeThrow, "", VerdictClass.RuntimeThrow)]
    [InlineData(SharpyTag.Unruled, SharpyKind.Ran, "1\n3", VerdictClass.Unruled)]
    [InlineData(SharpyTag.Unruled, SharpyKind.Refused, "", VerdictClass.Unruled)]
    [InlineData(SharpyTag.Unruled, SharpyKind.RuntimeThrow, "", VerdictClass.RuntimeThrow)]
    [InlineData(SharpyTag.Unruled, SharpyKind.Ice, "", VerdictClass.Ice)]
    [InlineData(SharpyTag.Unruled, SharpyKind.TimedOut, "", VerdictClass.Harness)]
    [InlineData(SharpyTag.MustRefuse, SharpyKind.Harness, "", VerdictClass.Harness)]
    internal void Classifier_JudgeTable_ReadsEachArm(SharpyTag tag, SharpyKind kind, string stdout, VerdictClass expected)
        => Assert.Equal(expected, Judge(CellTagged(tag, "1\n2"), kind, stdout));

    /// <summary>D2's code sets, one literal per code: neither a Roslyn failure nor an infrastructure failure is ever a refusal.</summary>
    [Theory]
    [InlineData("SPY0510", SharpyKind.Ice)]
    [InlineData("SPY0904", SharpyKind.Ice)]
    [InlineData("SPY0906", SharpyKind.Ice)]
    [InlineData("SPY0907", SharpyKind.Ice)]
    [InlineData("SPY0908", SharpyKind.Ice)]
    [InlineData("SPY0909", SharpyKind.Ice)]
    [InlineData("SPY0902", SharpyKind.Harness)]
    [InlineData("SPY0903", SharpyKind.Harness)]
    [InlineData("SPY0910", SharpyKind.Harness)]
    [InlineData("SPY0911", SharpyKind.Harness)]
    [InlineData("SPY0913", SharpyKind.Harness)]
    internal void Classifier_EachInternalCode_IsNeverARefusal(string code, SharpyKind expected)
        => Assert.Equal(expected, ClassifySharpy(Literal("SPY0200", code)));

    /// <summary>D4's route: the row cites the issue whose fix turns the cell green.</summary>
    [Theory]
    [InlineData(Family.Read, BindingKind.ModuleTypeAlias, BindingKind.None, "read/ModuleTypeAlias/LambdaStored/Later/Bare/outer=None", VerdictClass.Ice, "CS0103", "#1925")]
    [InlineData(Family.Store, BindingKind.ModuleTypeAlias, BindingKind.ModuleTypeAlias, "store/Assign/outer=ModuleTypeAlias", VerdictClass.Ice, "CS0103", "#1925")]
    [InlineData(Family.TypeMember, BindingKind.None, BindingKind.None, "typemember/class/constructor/alias/bare/after", VerdictClass.Ice, "CS0103", "#1925")]
    // A store ICE has no route since plan-074752 (N6 refuses or the emitter qualifies every crossing store): it is red until triaged.
    [InlineData(Family.Store, BindingKind.ModuleVar, BindingKind.ModuleVar, "store/Assign/outer=ModuleVar", VerdictClass.Ice, "CS0103", "UNROUTED(CS0103)")]
    [InlineData(Family.Store, BindingKind.ImportedName, BindingKind.ImportedName, "store/Assign/outer=ImportedName/FunctionBody", VerdictClass.Ice, "CS0103", "UNROUTED(CS0103)")]
    [InlineData(Family.Read, BindingKind.StaticField, BindingKind.ImportedName, "read/StaticField/MethodBody/Earlier/Bare/outer=ImportedName/digits", VerdictClass.Ice, "CS0117", "#2423")]
    [InlineData(Family.Read, BindingKind.StaticField, BindingKind.ModuleVar, "read/StaticField/field-init", VerdictClass.SilentWrong, null, "#2423")]
    [InlineData(Family.Read, BindingKind.StaticField, BindingKind.None, "read/StaticField/StaticInitializer", VerdictClass.SilentWrong, null, "#2422")]
    internal void Cite_RoutesToTheDrainingIssue(Family family, BindingKind target, BindingKind outer, string id, VerdictClass verdict, string? cs, string expected)
    {
        var cell = CellTagged(SharpyTag.MustRun, "1") with { Id = id, Family = family, Target = target, Outer = outer };
        var run = Literal() with { CsCode = cs };

        Assert.StartsWith(expected + " ", ProposedCite(cell, verdict, run), StringComparison.Ordinal);
    }

    /// <summary>P79b's consumer route (the owner's F2 answer, #2424 comment 7424075320): a measured red is #2424's, but a reader that declares nothing (the
    /// undeclared half, or SiblingRead's sibling) of its holder's <c>in</c>, <c>ref</c> or <c>out</c> parameter (W5) is #2025's by-ref host class (#2025
    /// comment 7421452489). A red whose verdict and code were not measured is UNROUTED (the review's R1), never another class's cite through the code
    /// switch: the store refusal with SPY0600 is not #2144's, the lambda operand's CS0266 not #2423's, the throw not #2422's.</summary>
    [Theory]
    [InlineData(N6Consumer.Read, N6Nearer.InParameter, "no-decl", VerdictClass.Ice, "CS1628", "", "#2025")]
    [InlineData(N6Consumer.Read, N6Nearer.InParameter, "no-decl", VerdictClass.SilentWrong, null, "", "#2025")]
    // T9 deleted the last measured consumer refusal (SPY0343, ConsumerRefusalCodes): a wrong-reason refusal of a consumer cell is UNROUTED, #2025's cite included.
    [InlineData(N6Consumer.Call, N6Nearer.InParameter, "no-decl", VerdictClass.FalseRefusal, null, "SPY0343", "UNROUTED(SPY0343)")]
    [InlineData(N6Consumer.SiblingRead, N6Nearer.InParameter, "global", VerdictClass.FalseRefusal, null, "SPY0343", "UNROUTED(SPY0343)")]
    [InlineData(N6Consumer.SiblingRead, N6Nearer.InParameter, "global", VerdictClass.Ice, "CS1628", "", "#2025")]
    [InlineData(N6Consumer.Read, N6Nearer.InParameter, "global", VerdictClass.Ice, "CS1628", "", "#2424")]
    [InlineData(N6Consumer.Store, N6Nearer.InParameter, "global", VerdictClass.FalseRefusal, null, "SPY0343", "UNROUTED(SPY0343)")]
    [InlineData(N6Consumer.Read, N6Nearer.RefParameter, "no-decl", VerdictClass.Ice, "CS1628", "", "#2025")]
    [InlineData(N6Consumer.SiblingRead, N6Nearer.OutParameter, "global", VerdictClass.Ice, "CS1628", "", "#2025")]
    [InlineData(N6Consumer.Call, N6Nearer.RefParameter, "global", VerdictClass.Ice, "CS1628", "", "#2424")]
    [InlineData(N6Consumer.Read, N6Nearer.UnassignedLocal, "global", VerdictClass.Ice, "CS1628", "", "#2424")]
    [InlineData(N6Consumer.Read, N6Nearer.UnassignedLocal, "global", VerdictClass.Ice, "CS0165", "", "UNROUTED(CS0165)")]
    [InlineData(N6Consumer.Read, N6Nearer.UnassignedLocal, "global", VerdictClass.FalseRefusal, null, "SPY0600", "UNROUTED(SPY0600)")]
    [InlineData(N6Consumer.SiblingRead, N6Nearer.Local, "global", VerdictClass.SilentWrong, null, "", "#2424")]
    [InlineData(N6Consumer.Read, N6Nearer.Local, "no-decl", VerdictClass.Ice, "CS0103", "", "UNROUTED(CS0103)")]
    [InlineData(N6Consumer.Call, N6Nearer.Local, "global", VerdictClass.Ice, "CS9999", "", "UNROUTED(CS9999)")]
    [InlineData(N6Consumer.Store, N6Nearer.Local, "global", VerdictClass.FalseRefusal, null, "SPY0343,SPY0999", "UNROUTED(SPY0343,SPY0999)")]
    [InlineData(N6Consumer.Read, N6Nearer.Local, "global", VerdictClass.RuntimeThrow, null, "", "UNROUTED(RuntimeThrow)")]
    [InlineData(N6Consumer.Store, N6Nearer.Local, "global", VerdictClass.FalseRefusal, null, "SPY0343,SPY0600,SPY0999", "UNROUTED(SPY0343,SPY0600,SPY0999)")]
    [InlineData(N6Consumer.LambdaBodyOperand, N6Nearer.Local, "global", VerdictClass.Ice, "CS0266", "", "UNROUTED(CS0266)")]
    internal void Cite_ConsumerRoute_RoutesOnlyTheMeasuredRedsAndSendsAnUndeclaredReaderOfAnInParameterTo2025(
        N6Consumer consumer, N6Nearer nearer, string mark, VerdictClass verdict, string? cs, string codes, string expected)
    {
        var key = CellId("store", "consumer", consumer, "outer=ModuleVar", nearer, ReadPosition.FunctionBody, mark);
        var cell = CellTagged(SharpyTag.MustRun, "1") with { Id = key.Text, Key = key, Family = Family.Store, Target = BindingKind.ModuleVar, Outer = BindingKind.ModuleVar };
        var run = Literal(codes.Length == 0 ? Array.Empty<string>() : codes.Split(',')) with { CsCode = cs };

        Assert.StartsWith(expected + " ", ProposedCite(cell, verdict, run), StringComparison.Ordinal);
    }

    /// <summary>A must-run consumer cell admits no refusal, so a code its rule admits on a must-refuse cell (N6's SPY0621) is still the red: SPY0621 beside
    /// SPY0343 is UNROUTED. The must-refuse cell's wrong reason SPY0343 alone was #2424's until T9 cured it (ConsumerRefusalCodes is empty): UNROUTED too, the
    /// cite naming every error code as the unrouted cite does.</summary>
    [Theory]
    [InlineData(SharpyTag.MustRun, "UNROUTED(SPY0621,SPY0343)")]
    [InlineData(SharpyTag.MustRefuse, "UNROUTED(SPY0621,SPY0343)")]
    internal void Cite_ConsumerRoute_NeverStripsAdmittedCodesOffAMustRunCell(SharpyTag tag, string expected)
    {
        var key = CellId("store", "consumer", N6Consumer.Call, "outer=ModuleVar", N6Nearer.Local, ReadPosition.FunctionBody, "global");
        var cell = CellTagged(tag, "1") with { Id = key.Text, Key = key, Family = Family.Store, Rule = "N6", Target = BindingKind.ModuleVar, Outer = BindingKind.ModuleVar };

        Assert.StartsWith(expected + " ", ProposedCite(cell, VerdictClass.FalseRefusal, Literal("SPY0621", "SPY0343")), StringComparison.Ordinal);
    }

    /// <summary>The consumer lists' ratchet on literals: a listed code no consumer red was routed on is red; a code routed on is not.</summary>
    [Fact]
    public void ConsumerCodes_ACodeNoCellWasRoutedOn_IsRed()
    {
        var key = CellId("store", "consumer", N6Consumer.Call, "outer=ModuleVar", N6Nearer.Local, ReadPosition.FunctionBody, "global");
        var cell = CellTagged(SharpyTag.MustRun, "1") with { Id = key.Text, Key = key, Family = Family.Store, Target = BindingKind.ModuleVar, Outer = BindingKind.ModuleVar };
        var routedOn = ConsumerCodesRoutedOn(cell, VerdictClass.FalseRefusal, Literal("SPY0343"))
            .Concat(ConsumerCodesRoutedOn(cell, VerdictClass.Ice, Literal() with { CsCode = "CS1628" }))
            .Concat(ConsumerCodesRoutedOn(cell, VerdictClass.FalseRefusal, Literal("SPY0222", "SPY0999")))
            .ToHashSet(StringComparer.Ordinal);

        // T9: no refusal code is listed any more (ConsumerRefusalCodes is empty), so a FalseRefusal routes on nothing; the ratchet's two directions hold on CS1628.
        Assert.Equal(new[] { "CS1628" }, routedOn.OrderBy(c => c, StringComparer.Ordinal));
        Assert.Empty(ConsumerCodeFailures("L", new HashSet<string> { "CS1628" }, routedOn));
        Assert.Contains("SPY0343", Assert.Single(ConsumerCodeFailures("L", new HashSet<string> { "CS1628", "SPY0343" }, routedOn)), StringComparison.Ordinal);
    }

    /// <summary>R-TA's narrowing reads throw at run time: the consumer route's one measured RuntimeThrow is the Narrowing consumer's.</summary>
    [Fact]
    public void Cite_ConsumerRoute_ANarrowingThrowIs2424()
    {
        var key = CellId("store", "consumer", N6Consumer.Narrowing, "outer=ModuleVar", N6Narrowing.IsNotNone, N6DeclaringPosition.DeclaredBefore,
            ReadPosition.FunctionBody, "global");
        var cell = CellTagged(SharpyTag.MustRun, "None") with { Id = key.Text, Key = key, Family = Family.Store, Rule = "R-TA" };

        Assert.StartsWith("#2424 ", ProposedCite(cell, VerdictClass.RuntimeThrow, Literal()), StringComparison.Ordinal);
    }

    /// <summary>R-SY's route: the measured crashes and the argument store that runs are #2151's; an unmeasured crash falls through to UNROUTED.</summary>
    [Theory]
    [InlineData(VerdictClass.Ice, "CS0103", "", "#2151")]
    [InlineData(VerdictClass.Ice, null, "SPY0909", "#2151")]
    [InlineData(VerdictClass.SilentWrong, null, "", "#2151")]
    [InlineData(VerdictClass.Ice, "CS9999", "", "UNROUTED(CS9999)")]
    [InlineData(VerdictClass.FalseRefusal, null, "SPY0999", "UNROUTED(SPY0999)")]
    [InlineData(VerdictClass.FalseRefusal, null, "SPY0600", "UNROUTED(SPY0600)")]
    internal void Cite_TypeBodyStoreRoute_RoutesOnlyTheMeasuredReds(VerdictClass verdict, string? cs, string codes, string expected)
    {
        var key = CellId("store", "type-body-store", ReadPosition.StaticInitializer, "outer=ModuleVar");
        var cell = CellTagged(SharpyTag.MustRefuse, null) with
        {
            Id = key.Text,
            Key = key,
            Family = Family.Store,
            Rule = "R-SY",
            Target = BindingKind.ModuleVar,
            Outer = BindingKind.ModuleVar,
            Position = ReadPosition.StaticInitializer,
            Form = StoreForm.Walrus,
        };
        var run = Literal(codes.Length == 0 ? Array.Empty<string>() : codes.Split(',')) with { CsCode = cs };

        Assert.StartsWith(expected + " ", ProposedCite(cell, verdict, run), StringComparison.Ordinal);
    }

    /// <summary>P79b's routes judge a must-refuse cell refused for a reason its rule does not admit as FalseRefusal, a red the allowlist carries; another route
    /// keeps the verdict Match, and the sweep's RefusalReason check fails it.</summary>
    [Theory]
    [InlineData("consumer", "SPY0230", VerdictClass.FalseRefusal)]
    [InlineData("consumer", "SPY0623", VerdictClass.Match)]
    [InlineData("type-body-store", "SPY0230", VerdictClass.FalseRefusal)]
    [InlineData("declaration-position", "SPY0230", VerdictClass.FalseRefusal)]
    [InlineData("Assign", "SPY0230", VerdictClass.Match)]
    internal void Judge_AWrongReasonRefusal_IsAVerdictOnP79bsRoutesOnly(string route, string code, VerdictClass expected)
    {
        var key = CellId("store", route, N6Consumer.Call, "outer=ModuleClass", N6Nearer.Local, ReadPosition.FunctionBody, "global");
        var cell = CellTagged(SharpyTag.MustRefuse, null) with { Id = key.Text, Key = key, Family = Family.Store, Rule = "N6-declaration" };

        Assert.Equal(expected, JudgeWithReason(cell, SharpyKind.Refused, Literal(code)));
    }

    /// <summary>A scoped admission holds at its measured cells only (the review's R2): R-SY's SPY0401 at a constant-only position, its SPY0704 for a walrus in a
    /// comprehension's iterable, SPY0389's SPY0401 at a constant-only type-body position. The same code anywhere else under the rule is red.</summary>
    [Theory]
    [InlineData("R-SY", ReadPosition.ParameterDefault, null, "SPY0401", true)]
    [InlineData("R-SY", ReadPosition.ParameterDefault, null, "SPY0704", false)]
    [InlineData("R-SY", ReadPosition.StaticInitializer, null, "SPY0401", false)]
    [InlineData("R-SY", ReadPosition.StaticInitializer, Nesting.ComprehensionIterable, "SPY0704", true)]
    [InlineData("R-SY", ReadPosition.StaticInitializer, Nesting.ComprehensionElement, "SPY0704", false)]
    [InlineData("kind:SPY0389", ReadPosition.DataclassFieldInitializer, null, "SPY0389,SPY0401", true)]
    [InlineData("kind:SPY0389", ReadPosition.StaticInitializer, null, "SPY0389,SPY0401", false)]
    [InlineData("kind:SPY0389", ReadPosition.StaticInitializer, null, "SPY0389,SPY0390", false)]
    internal void RefusalReason_AScopedCodeIsAdmittedAtItsCellsOnly(string rule, ReadPosition host, Nesting? nesting, string codes, bool admitted)
    {
        var key = CellId("store", "type-body-store", host, nesting, "outer=ModuleVar");
        var cell = CellTagged(SharpyTag.MustRefuse, null) with
        {
            Id = key.Text,
            Key = key,
            Family = Family.Store,
            Rule = rule,
            Position = host,
            Form = StoreForm.Walrus,
        };

        Assert.Equal(admitted, RefusalReasonFailure(cell, Literal(codes.Split(','))) == null);
    }

    /// <summary>The same SPY0401 on a consumer cell of SPY0389 (no type-body position) is red: the scope is the position, not the rule.</summary>
    [Fact]
    public void RefusalReason_AScopedCodeOffItsPositionIsRed()
    {
        var key = CellId("store", "consumer", N6Consumer.RefArgument, "outer=ModuleProperty", N6Nearer.None, ReadPosition.FunctionBody, "global");
        var cell = CellTagged(SharpyTag.MustRefuse, null) with { Id = key.Text, Key = key, Family = Family.Store, Rule = "kind:SPY0389", Position = ReadPosition.FunctionBody };

        Assert.Null(RefusalReasonFailure(cell, Literal("SPY0389")));
        Assert.NotNull(RefusalReasonFailure(cell, Literal("SPY0389", "SPY0401")));
    }

    /// <summary>The scoped admissions' ratchet: an entry no cell produced is red, as an entry that its rule admits everywhere.</summary>
    [Fact]
    public void ScopedAdmissions_AnEntryNoCellProducesIsRed()
    {
        var none = new HashSet<(string Rule, string Code)>();
        Assert.Equal(ScopedAdmissions.Count, ScopedAdmissionFailures(ScopedAdmissions, none).Count());
        var all = ScopedAdmissions.Select(a => (a.Rule, a.Code)).ToHashSet();
        Assert.Empty(ScopedAdmissionFailures(ScopedAdmissions, all));
        var everywhere = new[] { new ScopedAdmission("kind:SPY0389", "SPY0389", "anywhere", _ => true) };
        Assert.Single(ScopedAdmissionFailures(everywhere, new HashSet<(string Rule, string Code)> { ("kind:SPY0389", "SPY0389") }));
        var unknownRule = new[] { new ScopedAdmission("no-such-rule", "SPY0401", "anywhere", _ => true) };
        Assert.Contains("no AdmittedRefusals entry", Assert.Single(ScopedAdmissionFailures(unknownRule, new HashSet<(string Rule, string Code)> { ("no-such-rule", "SPY0401") })), StringComparison.Ordinal);
    }

    /// <summary>D8's declaration positions are #2424's (its c12–c13) where they were measured red, a use that runs; any other red falls through (R1).</summary>
    [Theory]
    [InlineData(VerdictClass.SilentWrong, "", "#2424")]
    [InlineData(VerdictClass.FalseRefusal, "SPY0999", "UNROUTED(SPY0999)")]
    internal void Cite_DeclarationPositionRoute_Is2424WhereMeasured(VerdictClass verdict, string codes, string expected)
    {
        var key = CellId("store", "declaration-position", N6UseForm.Store, N6UsePosition.BetweenDeclarations, ReadPosition.FunctionBody, "global");
        var cell = CellTagged(SharpyTag.MustRefuse, null) with { Id = key.Text, Key = key, Family = Family.Store, Target = BindingKind.ModuleVar, Outer = BindingKind.ModuleVar };

        Assert.StartsWith(expected + " ", ProposedCite(cell, verdict, Literal(codes.Length == 0 ? Array.Empty<string>() : codes.Split(','))), StringComparison.Ordinal);
    }

    /// <summary>The owner's ruling of 2026-11-16 (#2422 comment 6920337855): a later module variable refused at a module
    /// initializer is a name that is not visible, which is N1's (#2423), and not a value that is not ready (#2422).</summary>
    [Fact]
    public void Cite_ALaterModuleVariableRefusedAtAModuleInitializer_IsTheVisibilityIssue()
    {
        var cell = CellTagged(SharpyTag.MustRun, "5") with
        {
            Id = "read/ModuleVar/ModuleInitializer/Later/Bare/outer=None",
            Family = Family.Read,
            Target = BindingKind.ModuleVar,
            Position = ReadPosition.ModuleInitializer,
            Rule = "N3",
        };

        Assert.Equal("#2423 false-refusal", ProposedCite(cell, VerdictClass.FalseRefusal, Literal("SPY0200")));
    }

    [Theory]
    // N6's own refusal of a must-run store is a regression of the rule (plan-074752 T7): no route.
    [InlineData("SPY0621", "UNROUTED(SPY0621)")]
    [InlineData("SPY0600", "#2144")]
    [InlineData("SPY0999", "UNROUTED(SPY0999)")]
    internal void Cite_AStoreRefusal_RoutesByItsCode(string code, string expected)
    {
        var cell = CellTagged(SharpyTag.MustRun, "1") with { Family = Family.Store, Form = StoreForm.Walrus };

        Assert.StartsWith(expected + " ", ProposedCite(cell, VerdictClass.FalseRefusal, Literal(code)), StringComparison.Ordinal);
    }

    /// <summary>An ICE routes by its C# code. There is no default arm: a code nobody has triaged is red until a route names its cure.</summary>
    [Theory]
    [InlineData("CS1955", BindingKind.ModuleVar, "#2423")]
    [InlineData("CS8917", BindingKind.ModuleVar, "#2423")]
    [InlineData("CS0029", BindingKind.LocalVar, "#2423")]
    [InlineData("CS1501", BindingKind.ModuleVar, "#2423")]
    [InlineData("CS1061", BindingKind.StaticMethod, "#2814")]
    [InlineData("CS0133", BindingKind.ModuleVar, "#2432")]
    [InlineData("CS1736", BindingKind.StaticProperty, "#2432")]
    [InlineData("CS0149", BindingKind.StaticProperty, "#2417")]
    [InlineData("CS0266", BindingKind.StaticProperty, "#2417")]
    [InlineData("CS0149", BindingKind.ModuleClass, "#2423")]
    [InlineData("CS0266", BindingKind.ModuleClass, "#2423")]
    [InlineData("CS1503", BindingKind.ModuleClass, "#2423")]
    [InlineData("CS0019", BindingKind.ModuleVar, "#2423")]
    [InlineData("CS1950", BindingKind.ModuleVar, "#2423")]
    [InlineData("CS1061", BindingKind.NestedType, "#2397")]
    [InlineData("CS0149", BindingKind.NestedType, "#2397")]
    [InlineData("CS0266", BindingKind.NestedType, "#2397")]
    [InlineData("CS9999", BindingKind.ModuleVar, "UNROUTED(CS9999)")]
    [InlineData("CS1061", BindingKind.ModuleVar, "UNROUTED(CS1061)")]
    [InlineData("CS0117", BindingKind.ModuleVar, "UNROUTED(CS0117)")]
    internal void Cite_AnIce_RoutesByItsCode(string cs, BindingKind target, string expected)
    {
        var cell = CellTagged(SharpyTag.MustRun, "1") with { Target = target };

        Assert.StartsWith(expected + " ", ProposedCite(cell, VerdictClass.Ice, Literal("SPY0908") with { CsCode = cs }), StringComparison.Ordinal);
    }

    /// <summary>The owner's ruling 47 (#2423 comment 7208261340): a class that declares no <c>__init__</c>, called with an argument, is
    /// CS1729 whatever it is named, so its cell is #2021's and no name's. The control is the same code under any other rule, which
    /// has no route: a constructor call a name decides is not sent to #2021 with it.</summary>
    [Theory]
    [InlineData("N1-arity", "#2021")]
    [InlineData("N1", "UNROUTED(CS1729)")]
    [InlineData("N1-type-error", "UNROUTED(CS1729)")]
    internal void Cite_AConstructorNobodyWrote_RoutesByItsRule(string rule, string expected)
    {
        var cell = CellTagged(SharpyTag.MustRefuse, null) with { Target = BindingKind.ModuleClass, Outer = BindingKind.Builtin, Rule = rule };

        Assert.StartsWith(expected + " ", ProposedCite(cell, VerdictClass.Ice, Literal("SPY0908") with { CsCode = "CS1729" }), StringComparison.Ordinal);
    }

    /// <summary>A union case reached through an alias refuses at both orders: the alias is the cause, not the order (#1925, not #2249).</summary>
    [Theory]
    [InlineData("typemember/union/constructor/alias/match/before", "#1925")]
    [InlineData("typemember/union/constructor/bare/match/after", "#2249")]
    internal void Cite_ATypeMemberRefusal_RoutesBySpelling(string id, string expected)
    {
        var cell = CellTagged(SharpyTag.MustRun, "1") with { Id = id, Family = Family.TypeMember };

        Assert.StartsWith(expected + " ", ProposedCite(cell, VerdictClass.FalseRefusal, Literal("SPY0203")), StringComparison.Ordinal);
    }

    /// <summary>The refusal has to be the rule's own. A foreign code is the program refused for an unrelated reason, which would
    /// otherwise read Match and hide the cell.</summary>
    [Theory]
    [InlineData("N1-methods", "SPY0200", true)]
    [InlineData("N1-methods", "SPY0202", false)]
    [InlineData("N6", "SPY0621", true)]
    [InlineData("N6", "SPY0621,SPY0202", false)]
    [InlineData("kind:SPY0290", "SPY0290,SPY0401", true)]
    [InlineData("no-such-rule", "SPY0200", false)]
    internal void RefusalReason_ReadsEveryErrorCode(string rule, string codes, bool admitted)
    {
        var cell = CellTagged(SharpyTag.MustRefuse, null) with { Rule = rule };

        Assert.Equal(admitted, RefusalReasonFailure(cell, Literal(codes.Split(','))) == null);
    }

    [Fact]
    public void RefusalReason_ASeedReadsItsOwnCodes_AndTheSummaryCodeIsIgnored()
    {
        var cell = CellTagged(SharpyTag.MustRefuse, null) with { Rule = "seed", SeedRefusalCodes = new HashSet<string> { "SPY0204" } };

        Assert.Null(RefusalReasonFailure(cell, Literal("SPY0204", "SPY0905")));
        Assert.NotNull(RefusalReasonFailure(cell, Literal("SPY0200")));
    }

    /// <summary>A seed's verdict in the table's normal form, as the outcome the python control compares.</summary>
    [Theory]
    [InlineData("10 / 10", PyKind.Ran, "10\n10")]
    [InlineData("2", PyKind.Ran, "2")]
    [InlineData("EXC NameError: name 'a' is not defined", PyKind.NameError, "a")]
    [InlineData("EXC UnboundLocalError: cannot access local variable 'q' where it is not associated with a value", PyKind.UnboundLocalError, "q")]
    [InlineData("EXC TypeError: 'int' object is not callable", PyKind.OtherError, "TypeError")]
    public void Seed_AVerdict_ParsesToAPythonOutcome(string verdict, PyKind kind, string value)
        => Assert.Equal(new PyOutcome(kind, value), ParseSeedVerdict(verdict));

    /// <summary>D2: a must-run program runs in python or fails only on declaration order. The positive control is the order-only NameError.</summary>
    [Fact]
    public void PythonControl_AMustRunThatPythonRefuses_IsAGeneratorBug()
    {
        var unbound = CellTagged(SharpyTag.MustRun, "5") with { Python = PyOutcome.Unbound("x") };
        Assert.Contains("must-run", PythonControlFailure(unbound, PyOutcome.Unbound("x")));

        var typeError = CellTagged(SharpyTag.MustRun, "5") with { Python = PyOutcome.Other("TypeError") };
        Assert.Contains("must-run", PythonControlFailure(typeError, PyOutcome.Other("TypeError")));

        var orderOnly = CellTagged(SharpyTag.MustRun, "5") with { Python = PyOutcome.Name("x") };
        Assert.Null(PythonControlFailure(orderOnly, PyOutcome.Name("x")));
    }

    /// <summary>A seed cell answers to python like a generated one, and to its deviation list. The table it reads is hand-kept, so
    /// a seed tagged must-run over python's different output would otherwise read Match.</summary>
    [Fact]
    public void PythonControl_ASeedCell_AnswersToItsVerdict()
    {
        var seed = CellTagged(SharpyTag.MustRun, "5") with { Id = "seed/B02", Family = Family.Seed, Python = ParseSeedVerdict("1"), SeedPythonVerdict = "1" };

        Assert.Contains("no deviation", PythonControlFailure(seed, seed.Python));
        Assert.Null(PythonControlFailure(seed with { Model = "1" }, seed.Python));

        var raised = seed with { Python = ParseSeedVerdict("EXC TypeError: x"), SeedPythonVerdict = "EXC TypeError: x" };
        Assert.Contains("must-run", PythonControlFailure(raised, raised.Python));
    }

    /// <summary>A may-refuse model answers to python like a must-run's. An unruled cell's prediction answers too: nothing about a
    /// question being open excuses predicting python wrongly, and a SyntaxError on its twin is a generator bug like any other.</summary>
    [Fact]
    public void PythonControl_MayRefuseAndUnruledCells_AnswerToTheirPrediction()
    {
        var mayRefuse = CellTagged(SharpyTag.MayRefuse, "12") with { Python = PyOutcome.Ran("7") };
        Assert.Contains("no deviation", PythonControlFailure(mayRefuse, PyOutcome.Ran("7")));

        var unruled = CellTagged(SharpyTag.Unruled, null) with { Python = PyOutcome.Ran("15") };
        Assert.Null(PythonControlFailure(unruled, PyOutcome.Ran("15")));
        Assert.Contains("predicted", PythonControlFailure(unruled, PyOutcome.Ran("999")));
        Assert.Contains("predicted", PythonControlFailure(unruled, new PyOutcome(PyKind.SyntaxError, "x")));
    }

    /// <summary>D2's deviation row: naming a ledger row is not enough, the cell has to be on that row's axes.</summary>
    [Theory]
    [InlineData("block-scoping-for-loop-variable", Family.Local, LocalTarget.For, BindingKind.None, "local/For/after-block/outer=None/FunctionBody", true)]
    [InlineData("block-scoping-for-loop-variable", Family.Local, LocalTarget.For, BindingKind.ModuleVar, "local/For/after-block/outer=ModuleVar/FunctionBody", false)]
    [InlineData("block-scoping-with", Family.Local, LocalTarget.For, BindingKind.None, "local/For/after-block/outer=None/FunctionBody", false)]
    [InlineData("loop-variable-fresh-per-iteration", Family.Store, LocalTarget.For, BindingKind.None, "store/Assign/outer=None/FunctionBody", false)]
    [InlineData("no-such-row", Family.Local, LocalTarget.For, BindingKind.None, "local/For/after-block/outer=None/FunctionBody", false)]
    internal void Deviation_ARowOffItsAxes_IsRed(string row, Family family, LocalTarget construct, BindingKind outer, string id, bool holds)
    {
        var cell = CellTagged(SharpyTag.MustRun, "1") with { Id = id, Family = family, Construct = construct, Outer = outer, Deviation = row };

        Assert.Equal(holds, DeviationAxesHold(cell));
    }

    [Fact]
    public void Deviation_ASeedOffItsList_IsRed()
    {
        var cell = CellTagged(SharpyTag.MustRun, "1") with { Id = "seed/B02", Family = Family.Seed, Deviation = "block-scoping-if" };

        Assert.False(DeviationAxesHold(cell));
        Assert.True(DeviationAxesHold(cell with { Id = "seed/D15" }));
    }

    /// <summary>The admitted-code ratchet on literals: opening an entry is red, a waiting entry says so with its cite, and a waiting entry that outlives its reason is red.</summary>
    [Fact]
    public void AdmittedCodes_AnEntryNoCellProduces_IsRedUnlessItWaitsOnACure()
    {
        var admitted = new Dictionary<string, string[]> { ["R"] = new[] { "SPY0200", "SPY0999" }, ["Q"] = Array.Empty<string>() };
        var observed = new HashSet<(string, string)> { ("R", "SPY0200") };
        var waiting = new Dictionary<(string, string), string> { [("R", "SPY0999")] = "#1" };
        var none = new Dictionary<(string, string), string>();

        Assert.Empty(AdmittedCodeFailures(admitted, waiting, observed));
        Assert.Contains("R admits SPY0999", Assert.Single(AdmittedCodeFailures(admitted, none, observed)), StringComparison.Ordinal);
        Assert.Contains("Q admits SPY0999", Assert.Single(AdmittedCodeFailures(new Dictionary<string, string[]> { ["Q"] = new[] { "SPY0999" } }, none, observed)), StringComparison.Ordinal);
        Assert.Contains("cites no issue", Assert.Single(AdmittedCodeFailures(admitted, new Dictionary<(string, string), string> { [("R", "SPY0999")] = "soon" }, observed)), StringComparison.Ordinal);
        Assert.Contains("delete the waiting entry", Assert.Single(AdmittedCodeFailures(admitted, waiting, new HashSet<(string, string)> { ("R", "SPY0200"), ("R", "SPY0999") })), StringComparison.Ordinal);
        Assert.Contains("the rule does not admit it", Assert.Single(AdmittedCodeFailures(new Dictionary<string, string[]> { ["R"] = new[] { "SPY0200" } }, waiting, observed)), StringComparison.Ordinal);

        // The real table: a measured literal, and each entry waits on a code its rule admits.
        Assert.Equal(new[] { ("kind:SPY0606", "SPY0606") }, AdmittedWaitingOnACure.Keys);
        Assert.Empty(AdmittedWaitingOnACure.Where(e => !AdmittedRefusals[e.Key.Rule].Contains(e.Key.Code) || !IssueCite.IsMatch(e.Value)).Select(e => e.Key.ToString()));
    }

    /// <summary>R-LB's other direction: the axes that give a cell a row require it on both arms. A must-refuse cell's row is read by nothing else, because a refusal never compares a stdout.</summary>
    [Fact]
    public void Deviation_TheAxesRequireTheirRow_OnBothArms()
    {
        var pool = GeneratedCells();
        Assert.Empty(RequiredDeviationFailures(pool));

        // Measured literals, seeds included: a generator that stopped generating a row's axes would otherwise pass an emptier check.
        var required = pool.Where(c => RequiredDeviation(c) != null).GroupBy(c => RequiredDeviation(c)!, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => (g.Key, g.Count(c => c.Tag == SharpyTag.MustRefuse), g.Count(c => c.Tag == SharpyTag.MustRun))).ToList();
        Assert.Equal(
            new[]
            {
                ("block-scoping-for", 14, 14),
                ("block-scoping-for-loop-variable", 3, 0),
                ("block-scoping-if", 21, 34),
                ("block-scoping-match", 7, 7),
                ("block-scoping-try-except", 28, 28),
                ("block-scoping-while", 14, 14),
                ("block-scoping-with", 10, 7),
                // plan-074752 D6: axis 13's declared stores over the import, seven forms from eleven bodies.
                ("global-import-writes-source", 0, 77),
                ("loop-variable-fresh-per-iteration", 0, 80),
                ("walrus-in-comprehension-scope", 50, 0),
            },
            required);

        // The control: each shape of the axes, its row taken away, on the must-refuse arm and the must-run one.
        foreach (var id in new[]
        {
            "local/let-in/try-else/LocalDef/outer=None/FunctionBody",
            "local/let-in/if-then/outer=ModuleVar/FunctionBody",
            "local/For/after-block/outer=None/MethodBody",
            "local/closure-in-loop/FunctionBody",
            "store/walrus-in-comprehension/outer=None/FunctionBody",
            "store/Assign/outer=ImportedName/FunctionBody/global",
            "seed/D15",
        })
        {
            var cell = pool.Single(c => c.Id == id);
            Assert.Empty(RequiredDeviationFailures(new[] { cell }));
            Assert.Contains("carries no row", Assert.Single(RequiredDeviationFailures(new[] { cell with { Deviation = null } })), StringComparison.Ordinal);
        }
    }

    /// <summary>The generator's output is pinned, compiler-independent: a dropped axis or a retagged arm moves a count here even when
    /// no allowlist row notices. A drain plan never touches this table, because a verdict moving changes no tag.</summary>
    [Fact]
    public void Census_TheGeneratedPool_IsPinned()
        => Assert.Empty(CensusFailures(GeneratedCells()));

    /// <summary>A deviation names a ledger row, and the row exists (Acceptance 3). The named cells are the positive control.</summary>
    [Fact]
    public void Deviation_EveryCitedRow_IsInTheLedger()
    {
        var path = PythonInterpreter.FindRepoFile("docs", "deviations.yaml")
            ?? throw new InvalidOperationException("docs/deviations.yaml is missing");
        var ledger = File.ReadAllLines(path)
            .Select(l => Regex.Match(l, @"^\s*- id:\s*(\S+)"))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

        var cited = GeneratedCells().Where(c => c.Deviation != null).ToList();

        Assert.NotEmpty(cited);
        Assert.Empty(cited.Where(c => !ledger.Contains(c.Deviation!)).Select(c => $"{c.Id}: {c.Deviation}"));
    }

    /// <summary>M3's other half: the python control fails a must-run model that disagrees with python and names no deviation.</summary>
    [Fact]
    public void PythonControl_AModelThatDisagreesWithPython_NeedsADeviation()
    {
        var cell = CellTagged(SharpyTag.MustRun, "12") with { Python = PyOutcome.Ran("7") };

        Assert.Contains("no deviation", PythonControlFailure(cell, PyOutcome.Ran("7")));
        Assert.Null(PythonControlFailure(cell with { Deviation = "row" }, PyOutcome.Ran("7")));
        Assert.Null(PythonControlFailure(cell with { Model = "7" }, PyOutcome.Ran("7")));
    }

    /// <summary>The unruled tag's closed set reads the cell's axes, not its label: a listed shape on the wrong axes is red.</summary>
    [Theory]
    // R-RK closed `global-creates-binding`: the label is no longer a listed shape, on its old axes or any other.
    [InlineData("global-creates-binding", Family.Store, BindingKind.None, BindingKind.None, "store/declaration/global-creates-binding/Assign/FunctionBody")]
    [InlineData("same-block-redeclaration-after-closure", Family.Read, BindingKind.None, BindingKind.None, "seed/B36")]
    [InlineData("same-block-redeclaration-after-closure", Family.Seed, BindingKind.None, BindingKind.None, "seed/B35")]
    [InlineData("seed:A12", Family.Seed, BindingKind.None, BindingKind.None, "seed/A12")]
    internal void ClosedSet_AListedShapeOnTheWrongAxes_IsRed(string shape, Family family, BindingKind target, BindingKind outer, string id)
    {
        var cell = CellTagged(SharpyTag.Unruled, null) with { Id = id, Family = family, Target = target, Outer = outer, Shape = shape };

        Assert.False(UnruledAxesHold(cell));
    }

    /// <summary>The closed set's own positive control: the theory above only reads false, so this reads the real cells true, and pins
    /// the set to the one question left open: R-RK (2026-11-24) answered `global-creates-binding`, the other of D6's two.</summary>
    [Fact]
    public void ClosedSet_TheOneOpenQuestion_IsTheOnlyUnruledCell()
    {
        var unruled = GeneratedCells().Where(c => c.Tag == SharpyTag.Unruled).ToList();

        Assert.Equal(new[] { "same-block-redeclaration-after-closure" }, UnruledShapeCounts.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal(new[] { "same-block-redeclaration-after-closure" }, unruled.Select(c => c.Shape!).Distinct().OrderBy(k => k, StringComparer.Ordinal));
        Assert.All(unruled, c => Assert.True(UnruledAxesHold(c), $"{c.Id} is labelled '{c.Shape}' and its axes are not that question's"));
    }

    private static NameCell CellTagged(SharpyTag tag, string? model) => new()
    {
        Id = "unit",
        Family = Family.Read,
        Source = "",
        Tag = tag,
        Model = model,
        Python = PyOutcome.Ran(""),
        Rule = "unit",
    };
}
