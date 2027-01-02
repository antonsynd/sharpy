using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Services;
using Sharpy.Compiler.Shared;
using Xunit;

namespace Sharpy.Compiler.Tests.Services;

/// <summary>
/// Unit tests for <see cref="ReplSession"/> covering the core REPL contract:
/// bare expression auto-print, cumulative definitions, error reporting, and
/// recovery semantics.
/// </summary>
[Collection("ConsoleCapture")]
public class ReplSessionTests
{
    // -------------------------------------------------------------------------
    // Expression evaluation
    // -------------------------------------------------------------------------

    [Fact]
    public async Task EvaluateAsync_BareIntegerExpression_PrintsValue()
    {
        var session = new ReplSession();

        var result = await session.EvaluateAsync("1 + 2");

        Assert.True(result.Success, FormatDiagnostics(result));
        Assert.Equal("3" + Environment.NewLine, result.Output);
        Assert.Equal(1, session.EvaluationCount);
    }

    [Fact]
    public async Task EvaluateAsync_BareStringExpression_PrintsValue()
    {
        var session = new ReplSession();

        var result = await session.EvaluateAsync("\"hello\" + \" \" + \"world\"");

        Assert.True(result.Success, FormatDiagnostics(result));
        Assert.Equal("hello world" + Environment.NewLine, result.Output);
    }

    [Fact]
    public async Task EvaluateAsync_BooleanExpression_PrintsValue()
    {
        var session = new ReplSession();

        var result = await session.EvaluateAsync("1 < 2");

        Assert.True(result.Success, FormatDiagnostics(result));
        Assert.Equal("True" + Environment.NewLine, result.Output);
    }

    [Fact]
    public async Task EvaluateAsync_ExplicitPrintCall_NotDoubleWrapped()
    {
        var session = new ReplSession();

        var result = await session.EvaluateAsync("print(\"hello\")");

        Assert.True(result.Success, FormatDiagnostics(result));
        Assert.Equal("hello" + Environment.NewLine, result.Output);
    }

    // -------------------------------------------------------------------------
    // Variables and cumulative state
    // -------------------------------------------------------------------------

    [Fact]
    public async Task EvaluateAsync_PriorTypedVariable_RemainsVisible()
    {
        var session = new ReplSession();

        var defResult = await session.EvaluateAsync("x: int = 42");
        Assert.True(defResult.Success, FormatDiagnostics(defResult));
        // Pure typed-variable declaration produces no new output.
        Assert.Equal(string.Empty, defResult.Output);

        var useResult = await session.EvaluateAsync("x");
        Assert.True(useResult.Success, FormatDiagnostics(useResult));
        Assert.Equal("42" + Environment.NewLine, useResult.Output);
    }

    [Fact]
    public async Task EvaluateAsync_MultipleEvaluations_AccumulatesHistory()
    {
        var session = new ReplSession();

        await session.EvaluateAsync("a: int = 1");
        await session.EvaluateAsync("b: int = 2");
        var sumResult = await session.EvaluateAsync("a + b");

        Assert.True(sumResult.Success, FormatDiagnostics(sumResult));
        Assert.Equal("3" + Environment.NewLine, sumResult.Output);
        Assert.Equal(3, session.EvaluationCount);
    }

    // -------------------------------------------------------------------------
    // Function definitions
    // -------------------------------------------------------------------------

    [Fact]
    public async Task EvaluateAsync_FunctionDefinitionThenCall_Works()
    {
        var session = new ReplSession();

        var defResult = await session.EvaluateAsync(
            "def add(a: int, b: int) -> int:\n    return a + b\n");
        Assert.True(defResult.Success, FormatDiagnostics(defResult));
        // Defining a function emits no runtime output.
        Assert.Equal(string.Empty, defResult.Output);

        var callResult = await session.EvaluateAsync("add(2, 3)");
        Assert.True(callResult.Success, FormatDiagnostics(callResult));
        Assert.Equal("5" + Environment.NewLine, callResult.Output);
    }

    [Fact]
    public async Task EvaluateAsync_RecursiveFunction_Works()
    {
        var session = new ReplSession();

        var defResult = await session.EvaluateAsync(
            "def fact(n: int) -> int:\n" +
            "    if n <= 1:\n" +
            "        return 1\n" +
            "    return n * fact(n - 1)\n");
        Assert.True(defResult.Success, FormatDiagnostics(defResult));

        var callResult = await session.EvaluateAsync("fact(5)");
        Assert.True(callResult.Success, FormatDiagnostics(callResult));
        Assert.Equal("120" + Environment.NewLine, callResult.Output);
    }

    // -------------------------------------------------------------------------
    // Class definitions
    // -------------------------------------------------------------------------

    [Fact]
    public async Task EvaluateAsync_ClassDefinitionThenInstantiation_Works()
    {
        var session = new ReplSession();

        var classResult = await session.EvaluateAsync(
            "class Point:\n" +
            "    x: int\n" +
            "    y: int\n" +
            "\n" +
            "    def __init__(self, x: int, y: int):\n" +
            "        self.x = x\n" +
            "        self.y = y\n" +
            "\n" +
            "    def sum(self) -> int:\n" +
            "        return self.x + self.y\n");
        Assert.True(classResult.Success, FormatDiagnostics(classResult));

        var useResult = await session.EvaluateAsync("Point(3, 4).sum()");
        Assert.True(useResult.Success, FormatDiagnostics(useResult));
        Assert.Equal("7" + Environment.NewLine, useResult.Output);
    }

    // -------------------------------------------------------------------------
    // Imports
    // -------------------------------------------------------------------------

    [Fact]
    public async Task EvaluateAsync_FromImport_ExposesSymbol()
    {
        var session = new ReplSession();

        var importResult = await session.EvaluateAsync("from math import sqrt");
        Assert.True(importResult.Success, FormatDiagnostics(importResult));

        var useResult = await session.EvaluateAsync("sqrt(16.0)");
        Assert.True(useResult.Success, FormatDiagnostics(useResult));
        Assert.Equal("4.0" + Environment.NewLine, useResult.Output);
    }

    // -------------------------------------------------------------------------
    // Decorated-import classification (#1151): a statement-scoped @suppress wraps
    // its target in a DecoratedStatement; IsModuleLevelStatement must classify by
    // the inner statement so a decorated import joins module scope like its plain twin.
    // -------------------------------------------------------------------------

    [Fact]
    public async Task EvaluateAsync_SuppressDecoratedImport_ClassifiedModuleLevel()
    {
        var session = new ReplSession();

        // `@suppress("SPY0452")` on `import math` wraps it in a DecoratedStatement. Before #1151
        // IsModuleLevelStatement returned false for the wrapper, hoisting the import into main();
        // now it unwraps and classifies as module-level, exactly like an undecorated import.
        var importResult = await session.EvaluateAsync("@suppress(\"SPY0452\")\nimport math");
        Assert.True(importResult.Success, FormatDiagnostics(importResult));

        // Registered at module level: the import sits BEFORE the synthesized main(), not indented
        // inside it.
        var src = session.GetAccumulatedSource();
        int importIdx = src.IndexOf("import math", StringComparison.Ordinal);
        int mainIdx = src.IndexOf("def main", StringComparison.Ordinal);
        Assert.True(importIdx >= 0 && mainIdx >= 0 && importIdx < mainIdx,
            $"decorated import must sit at module level before main():\n{src}");

        // And the module is genuinely usable at module scope afterward.
        var useResult = await session.EvaluateAsync("math.sqrt(16.0)");
        Assert.True(useResult.Success, FormatDiagnostics(useResult));
        Assert.Equal("4.0" + Environment.NewLine, useResult.Output);
    }

    [Fact]
    public async Task EvaluateAsync_DecoratedImportMixedWithExpression_ImportAtModuleLevelPrintInMain()
    {
        var session = new ReplSession();

        // A submission mixing a decorated import with an executable statement is split (P21e route
        // cell of R-CS, #2063): the import is registered at module level — where the user wrote it —
        // and the executable statement is hoisted into main(). Hoisting the import into main() too
        // would put it at a function position, which is SPY0708.
        var result = await session.EvaluateAsync("@suppress(\"SPY0452\")\nimport math\nprint(\"hi\")");
        Assert.True(result.Success, FormatDiagnostics(result));
        Assert.Equal("hi" + Environment.NewLine, result.Output);

        var src = session.GetAccumulatedSource();
        int suppressIdx = src.IndexOf("@suppress(\"SPY0452\")", StringComparison.Ordinal);
        int importIdx = src.IndexOf("import math", StringComparison.Ordinal);
        int mainIdx = src.IndexOf("def main", StringComparison.Ordinal);
        int printIdx = src.IndexOf("    print(\"hi\")", StringComparison.Ordinal);
        Assert.True(suppressIdx >= 0 && suppressIdx < importIdx && importIdx < mainIdx,
            $"the decorated import (decorator included) must sit at module level before main():\n{src}");
        Assert.True(printIdx > mainIdx,
            $"the executable statement must be hoisted into main():\n{src}");
    }

    // -------------------------------------------------------------------------
    // Mixed-submission split (P21e route cell of R-CS, #2063): a mixed submission's imports and
    // type definitions are registered at module level; everything else stays in main(); the two
    // halves commit together, only on success.
    // -------------------------------------------------------------------------

    [Fact]
    public async Task EvaluateAsync_MixedImportAndUse_ImportIsUsableInTheSameSubmission()
    {
        var session = new ReplSession();

        // Base: the import was hoisted into main(), bound nothing, and the use was SPY0200.
        var result = await session.EvaluateAsync("import math\nprint(math.sqrt(16.0))");
        Assert.True(result.Success, FormatDiagnostics(result));
        Assert.Equal("4.0" + Environment.NewLine, result.Output);
    }

    [Fact]
    public async Task EvaluateAsync_MixedClassAndUse_ClassIsDeclaredAtModuleLevel()
    {
        var session = new ReplSession();

        // Base: the class was hoisted into main(), owned no symbol, and was SPY0202.
        var result = await session.EvaluateAsync("class A:\n    x: int = 1\nprint(A().x)");
        Assert.True(result.Success, FormatDiagnostics(result));
        Assert.Equal("1" + Environment.NewLine, result.Output);
    }

    [Fact]
    public async Task EvaluateAsync_FailedMixedSubmission_RegistersNeitherHalf()
    {
        var session = new ReplSession();

        var failed = await session.EvaluateAsync("import math\nprint(undefined_name)");
        Assert.False(failed.Success, "the submission uses an undefined name and must fail");

        // The module-level half rolled back with the failed main() half.
        Assert.DoesNotContain("import math", session.GetAccumulatedSource(), StringComparison.Ordinal);
        Assert.Equal(0, session.EvaluationCount);

        var use = await session.EvaluateAsync("math.sqrt(16.0)");
        Assert.False(use.Success, "math was never imported, so its use must be refused");
        Assert.Contains(use.Diagnostics, d => d.Code == "SPY0200");
    }

    [Fact]
    public async Task EvaluateAsync_MixedDefCapturingAMainLocal_StaysInMain()
    {
        var session = new ReplSession();

        // The split is narrow: a def stays in main() (as do aliases and executable statements), so
        // it may capture main's locals exactly as before.
        var result = await session.EvaluateAsync("x = 5\ndef f() -> int:\n    return x\nprint(f())");
        Assert.True(result.Success, FormatDiagnostics(result));
        Assert.Equal("5" + Environment.NewLine, result.Output);

        var src = session.GetAccumulatedSource();
        Assert.True(src.IndexOf("    def f() -> int:", StringComparison.Ordinal) > src.IndexOf("def main", StringComparison.Ordinal),
            $"the def must stay inside main():\n{src}");
    }

    [Fact]
    public async Task EvaluateAsync_DecoratedExecutableStatement_ClassifiedExecutable()
    {
        var session = new ReplSession();

        // A decorated *executable* statement unwraps to an ExpressionStatement, which is not
        // module-level, so it is still hoisted into main() — classification unchanged (#1151).
        var result = await session.EvaluateAsync("@suppress(\"SPY0452\")\nprint(\"c\")");
        Assert.True(result.Success, FormatDiagnostics(result));
        Assert.Equal("c" + Environment.NewLine, result.Output);

        var src = session.GetAccumulatedSource();
        int stmtIdx = src.IndexOf("print(\"c\")", StringComparison.Ordinal);
        int mainIdx = src.IndexOf("def main", StringComparison.Ordinal);
        Assert.True(stmtIdx > mainIdx && mainIdx >= 0,
            $"decorated executable statement must be hoisted into main():\n{src}");
    }

    // -------------------------------------------------------------------------
    // Experimental feature gating (#1045)
    // -------------------------------------------------------------------------

    [Fact]
    public async Task EvaluateAsync_GatedSyntaxWithoutFeature_ReportsSpy0331()
    {
        var session = new ReplSession();

        // `defer` is parsed but gated; without --enable-feature the REPL must reject it
        // with SPY0331 like the batch pipelines, not silently accept it.
        var result = await session.EvaluateAsync(
            "def f() -> None:\n    defer print(\"bye\")\n    print(\"hi\")\n");

        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, d => d.Code == "SPY0331");
        Assert.Equal(0, session.EvaluationCount);
    }

    [Fact]
    public async Task EvaluateAsync_GatedSyntaxWithFeature_Compiles()
    {
        var session = new ReplSession(
            logger: null,
            features: FeatureFlags.None.Enable(new[] { "defer" }));

        // f returns a value because the REPL auto-prints bare call expressions; a
        // None-returning bare call would hit the pre-existing print(void) limitation (#1059).
        var defResult = await session.EvaluateAsync(
            "def f() -> int:\n"
            + "    defer print(\"bye\")\n"
            + "    print(\"hi\")\n"
            + "    return 1\n");
        Assert.True(defResult.Success, FormatDiagnostics(defResult));

        var callResult = await session.EvaluateAsync("f()");
        Assert.True(callResult.Success, FormatDiagnostics(callResult));
        // Deferred body runs at f's scope exit (after "hi", before the value is printed).
        Assert.Equal(
            "hi" + Environment.NewLine + "bye" + Environment.NewLine + "1" + Environment.NewLine,
            callResult.Output);
    }

    // -------------------------------------------------------------------------
    // Error handling
    // -------------------------------------------------------------------------

    [Fact]
    public async Task EvaluateAsync_SyntaxError_ReturnsFailureWithDiagnostics()
    {
        var session = new ReplSession();

        var result = await session.EvaluateAsync("def 1bad():");

        Assert.False(result.Success);
        Assert.NotEmpty(result.Diagnostics);
        Assert.Contains(result.Diagnostics, d => d.Severity == CompilerDiagnosticSeverity.Error);
        // History should not advance on failure.
        Assert.Equal(0, session.EvaluationCount);
    }

    [Fact]
    public async Task EvaluateAsync_TypeError_ReturnsFailureWithErrorDiagnostic()
    {
        var session = new ReplSession();

        var result = await session.EvaluateAsync("x: int = \"not an int\"");

        Assert.False(result.Success);
        Assert.NotEmpty(result.Diagnostics);
        Assert.Contains(result.Diagnostics, d => d.Severity == CompilerDiagnosticSeverity.Error);
        // Diagnostic codes should be populated (e.g., SPY02xx for semantic errors).
        Assert.Contains(result.Diagnostics, d => !string.IsNullOrEmpty(d.Code));
    }

    [Fact]
    public async Task EvaluateAsync_UndefinedIdentifier_ReturnsFailure()
    {
        var session = new ReplSession();

        var result = await session.EvaluateAsync("undefined_var + 1");

        Assert.False(result.Success);
        Assert.NotEmpty(result.Diagnostics);
    }

    // -------------------------------------------------------------------------
    // Recovery semantics
    // -------------------------------------------------------------------------

    [Fact]
    public async Task EvaluateAsync_ErrorAfterValidEval_DoesNotPolluteHistory()
    {
        var session = new ReplSession();

        // Establish a known-good baseline.
        var setup = await session.EvaluateAsync("y: int = 10");
        Assert.True(setup.Success, FormatDiagnostics(setup));
        Assert.Equal(1, session.EvaluationCount);

        // A failing evaluation must not advance the counter or poison history.
        var bad = await session.EvaluateAsync("y: str = 5  # type mismatch");
        Assert.False(bad.Success);
        Assert.Equal(1, session.EvaluationCount);

        // The earlier definition is still usable.
        var recovery = await session.EvaluateAsync("y * 2");
        Assert.True(recovery.Success, FormatDiagnostics(recovery));
        Assert.Equal("20" + Environment.NewLine, recovery.Output);
        Assert.Equal(2, session.EvaluationCount);
    }

    [Fact]
    public async Task EvaluateAsync_SyntaxErrorRecovery_NextValidInputSucceeds()
    {
        var session = new ReplSession();

        var bad = await session.EvaluateAsync("def @@@");
        Assert.False(bad.Success);

        var good = await session.EvaluateAsync("1 + 1");
        Assert.True(good.Success, FormatDiagnostics(good));
        Assert.Equal("2" + Environment.NewLine, good.Output);
    }

    // -------------------------------------------------------------------------
    // SPY0908 net: generated-C# emit failures never leak a raw CS code (#1059)
    // -------------------------------------------------------------------------

    [Fact]
    public void CompileCSharp_InvalidGeneratedCode_ReportsSpy0908_NeverRawCsCode()
    {
        // Deliberately invalid C# stands in for a compiler bug that emits code the final
        // Roslyn emit rejects. Every surfaced diagnostic must be SPY0908 — never a bare
        // CSxxxx code the user cannot act on.
        var (assembly, diagnostics) = ReplSession.CompileCSharp("class {", CancellationToken.None);

        Assert.Null(assembly);
        Assert.NotEmpty(diagnostics);
        Assert.All(diagnostics, d => Assert.Equal("SPY0908", d.Code));
        Assert.DoesNotContain(diagnostics,
            d => d.Code is not null && d.Code.StartsWith("CS", StringComparison.Ordinal));
    }

    // -------------------------------------------------------------------------
    // N6 at the prompt (plan-074752): a prompt-level store over a name the session bound at module
    // level writes that binding — python's prompt is the module scope. The synthesized main() states
    // the `global` the user cannot write.
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData("x = 5", "5")]
    [InlineData("x += 4", "5")]
    [InlineData("x -= 1", "0")]
    [InlineData("print(x := 5)", "5")]
    [InlineData("(x) = 5", "5")]
    public async Task PromptStore_OverSessionModuleVariable_WritesTheModuleVariable(string store, string expected)
    {
        var session = new ReplSession();
        await AssertEvaluates(session, "x: int = 1");
        // A module-level reader observes the module's binding, never a main() local.
        await AssertEvaluates(session, "def read_x() -> int:\n    return x\n");

        await AssertEvaluates(session, store);

        Assert.Equal(expected + Environment.NewLine, (await AssertEvaluates(session, "read_x()")).Output);
        Assert.Equal(expected + Environment.NewLine, (await AssertEvaluates(session, "print(x)")).Output);
    }

    [Fact]
    public async Task PromptStore_AssignThenAugmented_PrintsFiveThenSix()
    {
        var session = new ReplSession();
        await AssertEvaluates(session, "x: int = 1");
        await AssertEvaluates(session, "x = 5");
        Assert.Equal("5" + Environment.NewLine, (await AssertEvaluates(session, "print(x)")).Output);
        await AssertEvaluates(session, "x += 1");
        Assert.Equal("6" + Environment.NewLine, (await AssertEvaluates(session, "print(x)")).Output);
    }

    [Fact]
    public async Task PromptStore_TupleUnpacking_WritesEachModuleVariable()
    {
        var session = new ReplSession();
        await AssertEvaluates(session, "x: int = 1");
        await AssertEvaluates(session, "y: int = 2");
        await AssertEvaluates(session, "def read_xy() -> str:\n    return f\"{x} {y}\"\n");

        await AssertEvaluates(session, "x, y = 7, 8");

        Assert.Equal("7 8" + Environment.NewLine, (await AssertEvaluates(session, "print(x, y)")).Output);
        Assert.Equal("7 8" + Environment.NewLine, (await AssertEvaluates(session, "read_xy()")).Output);
    }

    [Fact]
    public async Task PromptStore_OverModuleProperty_CallsItsSetter()
    {
        var session = new ReplSession();
        await AssertEvaluates(session, "property get count: int = 0\nproperty set count: int\n");
        await AssertEvaluates(session, "def read_count() -> int:\n    return count\n");

        await AssertEvaluates(session, "count = 7");
        Assert.Equal("7" + Environment.NewLine, (await AssertEvaluates(session, "read_count()")).Output);

        await AssertEvaluates(session, "count += 1");
        Assert.Equal("8" + Environment.NewLine, (await AssertEvaluates(session, "print(count)")).Output);
    }

    // The out / ref argument arm and the list / star leaves of the store walk: each writes the
    // module variable, observed by a module-level reader (verify-round review, finding 4). A call is
    // inside a block: a bare void call at the prompt is echoed as print(...), #2310's cell.
    [Theory]
    [InlineData("if True:\n    set_seven(out x)\n", "7 2")]
    [InlineData("if True:\n    bump(ref x)\n", "2 2")]
    [InlineData("[x, y] = (7, 8)", "7 8")]
    [InlineData("x, *rest = [7, 8, 9]", "7 2")]
    public async Task PromptStore_ArgumentAndLeafForms_WriteTheModuleVariable(string store, string expected)
    {
        var session = new ReplSession();
        await AssertEvaluates(session, "x: int = 1");
        await AssertEvaluates(session, "y: int = 2");
        await AssertEvaluates(session, "def set_seven(v: out int) -> None:\n    v = 7\n");
        await AssertEvaluates(session, "def bump(v: ref int) -> None:\n    v += 1\n");
        await AssertEvaluates(session, "def read_xy() -> str:\n    return f\"{x} {y}\"\n");

        await AssertEvaluates(session, store);

        Assert.Equal(expected + Environment.NewLine, (await AssertEvaluates(session, "read_xy()")).Output);
    }

    // The row `x, *rest` above has no module variable behind its star, so it cannot say whether the star is followed.
    [Fact]
    public async Task PromptStore_StarOverAModuleVariable_WritesIt()
    {
        var session = new ReplSession();
        await AssertEvaluates(session, "x: int = 1");
        await AssertEvaluates(session, "xs: list[int] = [0]");
        await AssertEvaluates(session, "def read_all() -> str:\n    return f\"{x} {xs}\"\n");

        await AssertEvaluates(session, "x, *xs = [7, 8, 9]");

        Assert.Equal("7 [8, 9]" + Environment.NewLine, (await AssertEvaluates(session, "read_all()")).Output);
    }

    // Control: a fresh binder of the module variable's name at the prompt (no store) keeps its
    // meaning — no `global` is stated, so N6 never refuses it (SPY0623) — and the loop target stays
    // the loop's own, as before the declaration rule (the module variable still reads 1).
    [Fact]
    public async Task PromptBinder_ForTargetOverModuleVariable_KeepsItsMeaning_NoGlobalStated()
    {
        var session = new ReplSession();
        await AssertEvaluates(session, "x: int = 1");

        await AssertEvaluates(session, "for x in range(3):\n    pass\n");

        Assert.Equal("1" + Environment.NewLine, (await AssertEvaluates(session, "print(x)")).Output);
        Assert.DoesNotContain("global", session.GetAccumulatedSource(), StringComparison.Ordinal);
    }

    // A store to a name the prompt ALSO binds afresh writes that fresh binding (the `var` local, the
    // loop target), as before the declaration rule: no `global` is stated for it, so N6 does not
    // refuse the binder (SPY0623), and the module variable keeps its value.
    [Theory]
    [InlineData(new[] { "var x = 10", "x = 5" }, "5")]
    [InlineData(new[] { "print((let x := 5))" }, "5")]
    [InlineData(new[] { "print((var x := 10))", "x = 5" }, "5")]
    [InlineData(new[] { "for x in range(3):\n    x = 7\n" }, "1")]
    public async Task PromptStore_ToAPromptBinder_WritesThatBinding_NoGlobalStated(string[] inputs, string printed)
    {
        var session = new ReplSession();
        await AssertEvaluates(session, "x: int = 1");
        await AssertEvaluates(session, "def read_x() -> int:\n    return x\n");

        foreach (var input in inputs)
            await AssertEvaluates(session, input);

        Assert.Equal(printed + Environment.NewLine, (await AssertEvaluates(session, "print(x)")).Output);
        Assert.Equal("1" + Environment.NewLine, (await AssertEvaluates(session, "read_x()")).Output);
        Assert.DoesNotContain("global", session.GetAccumulatedSource(), StringComparison.Ordinal);
    }

    // A keyword walrus at the prompt is a new binding over an earlier prompt's `x`, whose closures keep their value.
    [Theory]
    [InlineData("let")]
    [InlineData("var")]
    public async Task PromptKeywordWalrus_ShadowsAnEarlierPromptsName(string keyword)
    {
        var session = new ReplSession();
        await AssertEvaluates(session, "var x: int = 1");
        await AssertEvaluates(session, "g: () -> int = lambda: x");

        await AssertEvaluates(session, $"print(({keyword} x := 5))");

        Assert.Equal("5" + Environment.NewLine, (await AssertEvaluates(session, "print(x)")).Output);
        Assert.Equal("1" + Environment.NewLine, (await AssertEvaluates(session, "print(g())")).Output);
    }

    // Positive control for the absences above: a store states it, for the stored module names only.
    [Fact]
    public async Task PromptStore_StatesTheGlobalDeclaration_OnlyForStoredModuleNames()
    {
        var session = new ReplSession();
        await AssertEvaluates(session, "x: int = 1");
        await AssertEvaluates(session, "y: int = 2");
        await AssertEvaluates(session, "z = 3");

        await AssertEvaluates(session, "x = 5");

        var lines = session.GetAccumulatedSource().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        Assert.Contains("    global x", lines);
        Assert.DoesNotContain(lines, l => l.Contains("global", StringComparison.Ordinal) && l != "    global x");
    }

    // The `global` line takes the blank separator's place, so every main-body line keeps its number
    // and a later input's error still points at the user's own line.
    [Fact]
    public async Task PromptStore_LaterInputError_StillReportsTheUsersLine()
    {
        var session = new ReplSession();
        await AssertEvaluates(session, "x: int = 1");
        await AssertEvaluates(session, "x = 5");

        // Line 1: `x: int = 1`; line 2: `def main() -> None:`; line 3: `    global x`; line 4: `    x = 5`.
        var source = session.GetAccumulatedSource().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        Assert.Equal("    global x", source[2]);
        Assert.Equal("    x = 5", source[3]);

        var bad = await session.EvaluateAsync("print(x + \"a\")");

        Assert.False(bad.Success);
        var error = Assert.Single(bad.Diagnostics, d => d.Severity == CompilerDiagnosticSeverity.Error);
        Assert.Equal(DiagnosticCodes.Semantic.InvalidBinaryOperation, error.Code);
        Assert.Equal(5, error.Line);
        Assert.Equal(11, error.Column);
    }

    private static async Task<ReplResult> AssertEvaluates(ReplSession session, string input)
    {
        var result = await session.EvaluateAsync(input);
        Assert.True(result.Success, $"input '{input}': " + FormatDiagnostics(result));
        return result;
    }

    // -------------------------------------------------------------------------
    // Accumulated source / introspection
    // -------------------------------------------------------------------------

    [Fact]
    public async Task GetAccumulatedSource_ContainsDefinitionsAndStatements()
    {
        var session = new ReplSession();

        await session.EvaluateAsync("def square(n: int) -> int:\n    return n * n\n");
        await session.EvaluateAsync("square(5)");

        var src = session.GetAccumulatedSource();

        // Definitions appear at module level...
        Assert.Contains("def square", src);
        // ...and the statement appears under a synthesized main().
        Assert.Contains("def main", src);
    }

    [Fact]
    public async Task EvaluateAsync_NullInput_Throws()
    {
        var session = new ReplSession();

        await Assert.ThrowsAsync<ArgumentNullException>(() => session.EvaluateAsync(null!));
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private static string FormatDiagnostics(ReplResult result)
        => result.Diagnostics.Count == 0
            ? "(no diagnostics)"
            : string.Join("\n", result.Diagnostics.Select(d => d.ToString()));

    // #2355 (R-IO): a `;` in a REPL line is the same named refusal as in a file — SPY0150 at the
    // semicolon (the file/block contexts are Parser/SemicolonSeparatorMatrixTests).
    [Theory]
    [InlineData("a = 1; b = 2", 6)]
    [InlineData("print(1);", 9)]
    [InlineData(";print(1)", 1)]
    [InlineData("x = 1;; y = 2", 6)]
    public async Task Semicolon_IsTheOneNamedRefusal(string input, int column)
    {
        var session = new ReplSession();

        var result = await session.EvaluateAsync(input);

        Assert.False(result.Success);
        var errors = result.Diagnostics.Where(d => d.Severity == CompilerDiagnosticSeverity.Error).ToList();
        var error = Assert.Single(errors);
        Assert.Equal(DiagnosticCodes.Parser.SemicolonStatementSeparator, error.Code);
        Assert.Equal(1, error.Line);
        Assert.Equal(column, error.Column);
    }

}
