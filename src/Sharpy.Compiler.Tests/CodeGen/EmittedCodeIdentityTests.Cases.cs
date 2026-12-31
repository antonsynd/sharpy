using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.CodeGen;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Lowering;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Text;
using Sharpy.TestInfrastructure.Integration;
using Xunit;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>The always-on cases: the probes emit, the map is total, and compare goes red on everything it must.</summary>
public partial class EmittedCodeIdentityTests
{
    [Fact]
    public void EveryProbe_EmitsWithoutAnError_InItsConfiguration()
    {
        var probes = ReadProbes(ProbeDirectory);
        probes.Select(p => p.Name).Should().Contain(["t1_library", "t1_generator"]);

        using var workspace = new Workspace();
        var results = new[] { "c", "d", "probes" }.SelectMany(leg => InputsOf(leg, [], probes))
            .Select(i => (i.Id, Result: RunInput(i, workspace))).ToList();

        results.SelectMany(r => r.Result.Recorded.Failures.Select(f => $"{r.Id}: {f}")).Should().BeEmpty();
        results.Where(r => r.Result.Recorded.Units == 0).Should().BeEmpty();
        results.SelectMany(r => r.Result.Seen).Should().Contain("called from " + GeneratorRoute);
    }

    [Fact]
    public void EverySettablePropertyOfTheContext_IsMapped()
    {
        MapProblems(ContextAxes, typeof(CodeGenContext)).Should().BeEmpty();

        var without = ContextAxes.Where(a => a.Key != nameof(CodeGenContext.Features)).ToDictionary(StringComparer.Ordinal);
        MapProblems(without, typeof(CodeGenContext)).Should().ContainSingle().Which.Should().Contain("not mapped");
        without[nameof(CodeGenContext.Features)] = Axis.Fixed(" ");
        without["Gone"] = Axis.Fixed("a reason");
        MapProblems(without, typeof(CodeGenContext)).Should().BeEquivalentTo(
            "Gone is mapped and not a settable property", "Features has neither values nor a reason");
    }

    [Theory]
    [InlineData("host=on; lines=off; output=library; namespace=Foo.Bar; features=defer,opt_const_fold",
        "host=on lines=off output=library namespace=Foo.Bar features=defer,opt_const_fold")]
    [InlineData("", "host=off lines=on output=exe namespace= features=")]
    [InlineData("namespace=", "host=off lines=on output=exe namespace= features=")]
    [InlineData("hosts=on", null)]
    [InlineData("host=yes", null)]
    [InlineData("host", null)]
    [InlineData("host=on; host=on", null)]
    [InlineData("features=opt_const_flod", null)]
    [InlineData("namespace=Foo..Bar", null)]
    [InlineData("output=Library", null)]
    public void ProbeConfiguration_IsReadWhole_OrRefused(string stated, string? expected)
    {
        var parse = () => ParseProbeConfiguration(stated).ToString();
        if (expected is null)
            parse.Should().Throw<FormatException>();
        else
            parse().Should().Be(expected);
    }

    [Theory]
    [InlineData("Bad-Name.spy", "x: int = 1\n")]
    [InlineData("t1_notes.txt", "x")]
    [InlineData("t1_late.spy", "x: int = 1\n# probe: host=on\n")]
    [InlineData("t1_typo.spy", "# probe: hots=on\nx: int = 1\n")]
    [InlineData("t1_case.spy", "# Probe: host=on\nx: int = 1\n")]
    [InlineData("t1_plural.spy", " #probes host=on\nx: int = 1\n")]
    [InlineData("t1_no_config/main.spy", "x: int = 1\n")]
    [InlineData("t1_no_entry/probe.cfg", "")]
    public void AnEntryThatIsNoProbe_IsAnError(string path, string text)
    {
        using var scratch = new Workspace();
        var file = Path.Combine(scratch.Sources, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);

        var read = () => ReadProbes(scratch.Sources);
        read.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("OUT=/r")]
    [InlineData("OUT=/r BASE=/b JOBS=2 SECONDS=30")]
    [InlineData("OUT=/r BASE=/b LEGS=a,b,c,d,probes,wrong,limits,warm,edited,lsp,registry,crowded,variants,shapes,echo")]
    [InlineData("OUT=/r BASE=/b AA=1")]
    [InlineData("OUT=/r LEGS=c PROBES=t1_library")]
    [InlineData("COMPARE=/b|/n AA=1")]
    [InlineData("OOT=/r", "OOT")]
    [InlineData("BASE=/b", "OUT")]
    [InlineData("OUT=", "empty")]
    [InlineData("OUT=/r BASE=", "empty")]
    [InlineData("LEGS=a", "OUT")]
    [InlineData("SECONDS=5", "OUT")]
    [InlineData("AA=1", "AA")]
    [InlineData("OUT=/r AA=1", "AA")]
    [InlineData("OUT=/r AA=yes", "AA")]
    [InlineData("OUT=r", "absolute")]
    [InlineData("OUT=/r BASE=/r", "same directory")]
    [InlineData("OUT=/r LEGS=a,e", "no leg e")]
    [InlineData("OUT=/r JOBS=0", "JOBS")]
    [InlineData("OUT=/r SECONDS=0", "SECONDS")]
    [InlineData("OUT=/r BASE=/b LEGS=a", "full record")]
    [InlineData("OUT=/r BASE=/b PROBES=t1_library", "full record")]
    [InlineData("OUT=/r/ BASE=/r", "same directory")]
    [InlineData("COMPARE=/b", "COMPARE")]
    [InlineData("COMPARE=/b|/b/", "twice")]
    [InlineData("COMPARE=/b|/b AA=1")]
    [InlineData("OUT=/r COMPARE=/b|/n", "COMPARE")]
    public void ASettingThatWouldBeIgnored_IsRefused(string variables, string? refusal = null)
    {
        var parse = () => Settings.Parse(variables.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(v => v.Split('=', 2)).ToDictionary(v => v[0], v => v[1], StringComparer.Ordinal));
        if (refusal is null)
            parse.Should().NotThrow();
        else
            parse.Should().Throw<InvalidOperationException>().WithMessage($"*{refusal}*");
    }

    [Fact]
    public void TreeDigest_SeesADifferentTreeBehindEqualText()
    {
        static CompilationUnitSyntax Field(TypeSyntax type, VariableDeclaratorSyntax name) =>
            SyntaxFactory.CompilationUnit().AddMembers(SyntaxFactory.FieldDeclaration(SyntaxFactory.VariableDeclaration(type).AddVariables(name)))
                .NormalizeWhitespace();
        static CompilationUnitSyntax Value(SyntaxToken literal) => Field(SyntaxFactory.IdentifierName("T"), SyntaxFactory.VariableDeclarator("f")
            .WithInitializer(SyntaxFactory.EqualsValueClause(SyntaxFactory.LiteralExpression(SyntaxKind.NumericLiteralExpression, literal))));
        static SyntaxNode Led(StructuredTriviaSyntax directive) =>
            SyntaxFactory.IdentifierName("x").WithLeadingTrivia(SyntaxFactory.Trivia(directive));
        static SyntaxNode Nullable(SyntaxToken setting, bool isActive) => Led(SyntaxFactory.NullableDirectiveTrivia(setting, isActive));
        static SyntaxNode Pragma(SyntaxToken code) => Led(SyntaxFactory.PragmaWarningDirectiveTrivia(
            SyntaxFactory.Token(SyntaxKind.DisableKeyword),
            SyntaxFactory.SingletonSeparatedList<ExpressionSyntax>(SyntaxFactory.LiteralExpression(SyntaxKind.NumericLiteralExpression, code)), isActive: true));
        var name = SyntaxFactory.VariableDeclarator("f");

        // Built tokens carry empty elastic trivia and parsed ones do not, so no pair may rest on that.
        (SyntaxNode, SyntaxNode)[] pairs =
        [
            (Field(SyntaxFactory.IdentifierName("T"), SyntaxFactory.VariableDeclarator(SyntaxFactory.Identifier("@x"))),
                Field(SyntaxFactory.IdentifierName("T"), SyntaxFactory.VariableDeclarator(RoslynEmitter.EscapedIdentifier("@x")))),
            (Field(SyntaxFactory.IdentifierName("A.B"), name), Field(SyntaxFactory.ParseTypeName("A.B"), name)),
            (Value(SyntaxFactory.Literal("1", 1)), Value(SyntaxFactory.Literal("1", 1L))),
            // Lone surrogates: an encoder writes every one of them as the same replacement character.
            (Value(SyntaxFactory.Literal("\"?\"", "\ud800")), Value(SyntaxFactory.Literal("\"?\"", "\ud801"))),
            (SyntaxFactory.ParseTypeName("A.B"), SyntaxFactory.ParseExpression("A.B")),
            (SyntaxFactory.IdentifierName("x").WithTrailingTrivia(SyntaxFactory.Comment("/* y */")),
                SyntaxFactory.IdentifierName("x").WithTrailingTrivia(SyntaxFactory.DisabledText("/* y */"))),
            (Nullable(SyntaxFactory.Token(SyntaxKind.EnableKeyword), isActive: true), Nullable(SyntaxFactory.Token(SyntaxKind.EnableKeyword), isActive: false)),
            (Pragma(SyntaxFactory.Literal("1", 1)), Pragma(SyntaxFactory.Literal("1", 1L))),
            (SyntaxFactory.IdentifierName(SyntaxFactory.Identifier("")), SyntaxFactory.IdentifierName(SyntaxFactory.MissingToken(SyntaxKind.IdentifierToken))),
            (SyntaxFactory.ParseExpression("0b"), SyntaxFactory.LiteralExpression(SyntaxKind.NumericLiteralExpression, SyntaxFactory.Literal(default, "0b", 0, default))),
        ];

        foreach (var (one, other) in pairs)
        {
            one.ToFullString().Should().Be(other.ToFullString());
            TreeDigest(one, Unchanged).Should().NotBe(TreeDigest(other, Unchanged));
            TreeDigest(one, Unchanged).Should().Be(TreeDigest(one, Unchanged));
        }

        static string Sequence(params string[] texts)
        {
            using var digest = new Digest();
            foreach (var text in texts)
                digest.Add(text);
            return digest.Finish();
        }

        Sequence("ab", "c").Should().NotBe(Sequence("a", "bc"));
    }

    private static string Unchanged(string? text) => text ?? "";

    /// <summary>M3 at the source of the text: a column, the order within a file; the order of the files is not recorded.</summary>
    [Fact]
    public void RenderedDiagnostics_KeepTheOrderWithinAFile()
    {
        static CompilerDiagnostic At(string file, int column) =>
            new("m", CompilerDiagnosticSeverity.Warning, Line: 1, Column: column, FilePath: file, Code: "SPY0453");
        static string Text(params CompilerDiagnostic[] diagnostics) => Render(
            new Input("a/x", "g", MustEmit: true, Configuration.Default, (_, _) => throw new NotSupportedException()),
            new Outcome(diagnostics, new Dictionary<string, string>(), [], null), Unchanged);

        var text = Text(At("a", 1), At("b", 1), At("a", 2));
        Text(At("b", 1), At("a", 1), At("a", 2)).Should().Be(text);
        Text(At("a", 2), At("b", 1), At("a", 1)).Should().NotBe(text);
        Text(At("a", 1), At("b", 1), At("a", 3)).Should().NotBe(text);
        Text(At("a", 1) with { Message = "\n" }).Should().NotBe(Text(At("a", 1) with { Message = "\\n" }));
    }

    /// <summary>An empty list of related places is not the same as none, though neither has a place to write.</summary>
    [Fact]
    public void ADiagnosticWithAnEmptyListOfRelatedPlaces_IsWrittenOtherwise()
    {
        var plain = new CompilerDiagnostic("m", CompilerDiagnosticSeverity.Warning, Line: 1, Column: 1, FilePath: "a", Code: "SPY0453");

        RenderDiagnostic(plain with { RelatedLocations = [] }, Unchanged).Should().NotBe(RenderDiagnostic(plain, Unchanged));
    }

    /// <summary>
    /// What an outcome holds reaches the text: a channel that is dropped would make the comparison blind to it. Three
    /// fields do not, because another check reads them: <c>Logs</c> and <c>EntryPath</c> are held against the
    /// configuration asked for, and <c>Seen</c> goes to the manifest.
    /// </summary>
    [Fact]
    public void RenderedText_ChangesWithEveryChannel()
    {
        static CompilerDiagnostic Diagnostic() => new("m", CompilerDiagnosticSeverity.Warning, 1, 2, "a", "SPY0453", CompilerPhase.Validation,
            new TextSpan(3, 4), new Dictionary<string, string> { ["k"] = "v" }, [new DiagnosticRelatedLocation("r", 5, 6, "a", new TextSpan(7, 8))]);
        static string Text(Outcome outcome) =>
            Render(new Input("a/x", "g", MustEmit: true, Configuration.Default, (_, _) => throw new NotSupportedException()), outcome, Unchanged);

        var call = new EmitterCall("a", "route", Logs: true, Host: true, Lines: true, IsEntryPoint: true, IsPackageInit: true, "N", "/r",
            ["defer"], [], ["info l"], [Diagnostic()], "digest", null);
        var outcome = new Outcome([Diagnostic()], new Dictionary<string, string> { ["a"] = "class C;" }, [call], "a");
        CompilerDiagnostic[] diagnostics =
        [
            Diagnostic() with { Message = "n" },
            Diagnostic() with { Severity = CompilerDiagnosticSeverity.Error },
            Diagnostic() with { Line = 9 },
            Diagnostic() with { Column = 9 },
            Diagnostic() with { FilePath = "b" },
            Diagnostic() with { Code = "SPY0454" },
            Diagnostic() with { Phase = CompilerPhase.CodeGeneration },
            Diagnostic() with { Span = new TextSpan(3, 5) },
            Diagnostic() with { Data = new Dictionary<string, string> { ["k"] = "w" } },
            Diagnostic() with { RelatedLocations = [new DiagnosticRelatedLocation("s", 5, 6, "a", new TextSpan(7, 8))] },
            Diagnostic() with { RelatedLocations = [new DiagnosticRelatedLocation("r", 9, 6, "a", new TextSpan(7, 8))] },
            Diagnostic() with { RelatedLocations = [new DiagnosticRelatedLocation("r", 5, 9, "a", new TextSpan(7, 8))] },
            Diagnostic() with { RelatedLocations = [new DiagnosticRelatedLocation("r", 5, 6, "b", new TextSpan(7, 8))] },
            Diagnostic() with { RelatedLocations = [new DiagnosticRelatedLocation("r", 5, 6, "a", new TextSpan(7, 9))] },
        ];
        EmitterCall[] calls =
        [
            call with { SourceFile = "b" }, call with { Route = "other" }, call with { Host = false }, call with { Lines = false },
            call with { IsEntryPoint = false }, call with { IsPackageInit = false }, call with { Namespace = "M" }, call with { RootPath = "/s" },
            call with { Features = [] }, call with { Log = ["info k"] }, call with { Digest = "other" }, call with { Exception = "boom" },
            .. diagnostics.Select(d => call with { Diagnostics = [d] }),
        ];
        Outcome[] outcomes =
        [
            outcome with { Exception = "boom" },
            outcome with { Units = new Dictionary<string, string> { ["b"] = "class C;" } },
            outcome with { Units = new Dictionary<string, string> { ["a"] = "class D;" } },
            .. diagnostics.Select(d => outcome with { Diagnostics = [d] }),
            .. calls.Select(c => outcome with { Calls = [c] }),
        ];

        outcomes.Select(Text).Append(Text(outcome)).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void AFixture_MustEmit_UnlessItExpectsAnError()
    {
        var fixtures = FixtureDiscoveryHelper.DiscoverFixturesFrom(FixtureRoots.All.ToArray()).ToList();
        var inputs = InputsOf("b", fixtures, []).ToList();
        inputs.Should().HaveSameCount(fixtures);
        var mustEmit = inputs.Zip(fixtures).ToLookup(i => i.First.MustEmit, i => i.Second.ErrorFile);
        mustEmit[true].Should().NotBeEmpty().And.OnlyContain(error => error == null);
        mustEmit[false].Should().NotBeEmpty().And.OnlyContain(error => error != null);
    }

    [Fact]
    public void Normalize_ChangesPathsAndNothingElse()
    {
        using var workspace = new Workspace("/record");
        var scratch = Path.GetDirectoryName(workspace.Sources)!;
        workspace.Normalize("Var 12 := \"x1\" / 3.50\r\n").Should().Be("Var 12 := \"x1\" / 3.50\r\n");
        workspace.Normalize($"{scratch}/a1 /record/b2 {FixtureRoots.RepositoryRoot}/c3").Should().Be("<WORK>/a1 <OUT>/b2 <REPO>/c3");
    }

    /// <summary>An emitter that visits its one node twice, with the same warning and a structured event each time.</summary>
    private sealed class TwiceEmitter(CodeGenContext context) : ICodeEmitter
    {
        public CompilationUnitSyntax GenerateCompilationUnit(Module module)
        {
            for (var visit = 0; visit < 2; visit++)
            {
                context.AddWarning("again", "SPY0453", 1, 1);
                context.Logger.LogEvent(new PhaseStartEvent("visit"));
            }

            return SyntaxFactory.CompilationUnit();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnEmitterCall_IsRecordedAsReported_WhetherLoggingIsEnabledOrNot(bool quiet)
    {
        using var workspace = new Workspace();
        var logger = new CapturingLogger(quiet);
        var context = new CodeGenContext(new SymbolTable(new BuiltinRegistry()), new BuiltinRegistry()) { Logger = logger, Ir = IrCompilation.Empty };
        var calls = new List<EmitterCall>();
        new CapturingEmitter(new TwiceEmitter(context), context, "test", logger, workspace, calls).GenerateCompilationUnit(null!);

        var call = calls.Should().ContainSingle().Which;
        call.Diagnostics.Select(d => d.Message).Should().Equal("again", "again");
        call.Log.Should().OnlyContain(l => l.StartsWith("event PhaseStartEvent", StringComparison.Ordinal)).And.HaveSameCount(call.Diagnostics);
        call.Seen.Should().Contain("Logger=" + OnOff(!quiet));
    }

    /// <summary>M4 and M5 where they arise: an input is red by itself, so both sides failing alike cannot hide it.</summary>
    [Fact]
    public void AnInputThatCannotBeTrusted_IsRedByItself()
    {
        using var workspace = new Workspace();
        const string folds = "def main():\n    x: int = 1 + 2\n    print(x)\n";
        const string defers = "def main():\n    defer:\n        print(1)\n    print(2)\n";
        IReadOnlyList<string> Failures(string name, string source, string[] features, Func<Configuration, Configuration> pass, bool mustEmit = true)
        {
            var file = Path.Combine(workspace.Sources, "given", name + ".spy");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, source);
            var asked = Configuration.Default with { Features = features };
            var input = new Input(name, "g", mustEmit, asked, (passed, ws) => CompileSingleFile(name, file, passed, [CoreReference], ws));
            return RunInput(input, pass(asked), workspace).Recorded.Failures;
        }

        Failures("folds", folds, ["opt_const_fold"], c => c).Should().BeEmpty();
        Failures("folds_unflagged", folds, ["opt_const_fold"], c => c with { Features = [] })
            .Should().ContainSingle().Which.Should().Contain("emitted with features , asked for opt_const_fold");
        Failures("defers", defers, ["defer"], c => c).Should().BeEmpty();
        Failures("defers_unflagged", defers, ["defer"], c => c with { Features = [] }).Should().Contain(f => f.Contains("must emit"));
        Failures("lines", folds, [], c => c with { Lines = false }).Should().ContainSingle().Which.Should().Contain("#line off, asked for on");
        Failures("host", folds, [], c => c with { Host = true }).Should().ContainSingle().Which.Should().Contain("test host on, asked for off");
        Failures("quiet", folds, [], c => c with { Quiet = true }).Should().ContainSingle().Which.Should().Contain("logging off, asked for on");
        Failures("output", folds, [], c => c with { Output = "library" }).Should().ContainSingle().Which.Should().Contain("entry point off, asked for on");
        Failures("namespace", folds, [], c => c with { Namespace = "N" }).Should().ContainSingle().Which.Should().Contain("namespace N, asked for");
        Failures("refused", "def main():\n    x: int = \"a\"\n", [], c => c, mustEmit: false).Should().BeEmpty();

        var thrower = new Input("throws", "g", MustEmit: false, Configuration.Default, (_, _) => throw new InvalidOperationException("boom"));
        RunInput(thrower, workspace).Recorded.Failures.Should().ContainSingle().Which.Should().Contain("boom");
        var infrastructure = new CompilerDiagnostic("m", CompilerDiagnosticSeverity.Error, Code: DiagnosticCodes.Infrastructure.InternalCompilerError);
        var broken = thrower with { Compile = (_, _) => new Outcome([infrastructure], new Dictionary<string, string>(), [], null) };
        RunInput(broken, workspace).Recorded.Failures.Should().ContainSingle().Which.Should().Contain("compiler failure");
        foreach (var code in new[] { "SPY0524", "SPY0550", "SPY0599" })
        {
            var generated = thrower with { Compile = (_, _) => new Outcome([infrastructure with { Code = code }], new Dictionary<string, string>(), [], null) };
            RunInput(generated, workspace).Recorded.Failures.Should().ContainSingle().Which.Should().Contain("compiler failure " + code);
        }

        var call = new EmitterCall(null, "r", true, true, true, true, false, "", null, [], [], [], [], "none", "boom");
        FailuresOf(thrower, new Outcome([], new Dictionary<string, string>(), [call], null)).Should().Contain("the emitter threw boom");
        var reported = call with { Exception = null, Diagnostics = [infrastructure] };
        FailuresOf(thrower, new Outcome([], new Dictionary<string, string>(), [reported], null)).Should().Contain(f => f.StartsWith("compiler failure"));
        var refused = new Outcome([infrastructure with { Code = "SPY0220" }], new Dictionary<string, string> { ["x"] = "class C;" }, [call with { Exception = null }], null);
        FailuresOf(thrower with { MustEmit = true }, refused).Should().Contain(f => f.Contains("reported SPY0220, and it must compile"));
        FailuresOf(thrower, refused).Should().NotContain(f => f.Contains("must compile"));
        var unobserved = thrower with { Compile = (_, _) => new Outcome([], new Dictionary<string, string> { ["x"] = "class C;" }, [], null) };
        RunInput(unobserved, workspace).Recorded.Failures.Should().ContainSingle().Which.Should().Contain("emitter calls");
    }

    [Fact]
    public void PublicSurface_ListsMembersWithTheirSignatures()
    {
        var surface = PublicSurface(CompilerAssembly);
        MissingSurfaceControls(surface).Should().BeEmpty();
        MissingSurfaceControls([]).Should().NotBeEmpty();
        surface.Should().Contain(l => l.StartsWith("enum Sharpy.Compiler.CodeGen.OperandSlot", StringComparison.Ordinal))
            .And.Contain(l => l.StartsWith("Sharpy.Compiler.CodeGen.OperandSlot: public static", StringComparison.Ordinal) && l.EndsWith(" = 1", StringComparison.Ordinal))
            .And.NotContain(l => l.Contains("CodeGen.RoslynEmitter", StringComparison.Ordinal));
    }

    private abstract class SurfaceOne<T> where T : class
    {
        public int Accessor { get; set; }
        public string Marked => "";
        public string? Nullness = "";
        public abstract void Reference(in int x);
        public abstract void Rest(params int[] x);
        public abstract void Constrained<U>() where U : struct;
    }

    private abstract class SurfaceTwo<T> where T : notnull, new()
    {
        public int Accessor { get; init; }
        [System.ComponentModel.Browsable(false)] public string Marked => "";
        public string Nullness = "";
        public abstract void Reference(ref int x);
        public abstract void Rest(int[] x);
        public abstract void Constrained<U>();
    }

    [Theory]
    [InlineData("set_Accessor")]
    [InlineData("property System.String Marked")]
    [InlineData("Nullness")]
    [InlineData(" Reference(")]
    [InlineData("Rest")]
    [InlineData("Constrained")]
    [InlineData("class ")]
    public void PublicSurface_TellsApart(string member)
    {
        string Line(Type type) => MembersOf(type).Prepend(Describe(type)).Single(l => l.Contains(member, StringComparison.Ordinal))
            .Replace(type.ToString(), "TYPE", StringComparison.Ordinal);
        Line(typeof(SurfaceOne<>)).Should().NotBe(Line(typeof(SurfaceTwo<>)));
    }

    /// <summary>M6, a stale build: the checksums come from the running compiler's PDB, and each way to drift is seen.</summary>
    [Fact]
    public void StaleSources_NamesEveryFileThatIsNotTheOneBuilt()
    {
        CompilerSourcesInPdb().Should().ContainKey(CodeGenPrefix + "RoslynEmitter.cs");
        CompilerSourcesOnDisk().Should().ContainKey(CodeGenPrefix + "RoslynEmitter.cs");

        var built = new Dictionary<string, string> { ["same"] = "1", ["edited"] = "1", ["deleted"] = "1" };
        var disk = new Dictionary<string, string> { ["same"] = "1", ["edited"] = "2", ["added"] = "1" };
        StaleSources(built, disk).Should().Equal("added", "deleted", "edited");
        StaleSources(built, built).Should().BeEmpty();
    }

    private const string SampleUnit = "#line (2, 5) - (2, 13) 12 \"x.spy\"\n    F();\nwarning 1:3 a\nwarning 1:4 b\n";

    /// <summary>A small full record; <paramref name="edit"/> is what one mutation does to it before it is written.</summary>
    private static EmitRecord Synthetic(
        Workspace workspace, string name, string compiler, Action<Dictionary<string, string>>? edit = null, Func<EmitRecord, EmitRecord>? shape = null)
    {
        var directory = Path.Combine(workspace.Sources, name);
        var writer = new RecordWriter(directory);
        var texts = AllGroups.ToDictionary(g => "x/" + g.Replace(": ", "/", StringComparison.Ordinal), _ => SampleUnit, StringComparer.Ordinal);
        edit?.Invoke(texts);
        foreach (var (id, text) in texts)
        {
            var group = AllGroups.FirstOrDefault(g => id == "x/" + g.Replace(": ", "/", StringComparison.Ordinal)) ?? "other";
            writer.Add(id, new Result(new Recorded(group, null, Units: 1, HashOf(text), [], Errors: 1), text, RequiredSeen));
        }

        var record = writer.Complete(FullScope) with { Assembly = compiler, Sources = new(EmitRecord.SourceControls.ToDictionary(s => s, _ => compiler)) };
        return shape?.Invoke(record) ?? record;
    }

    [Fact]
    public void Compare_IsGreen_OnEqualRecordsOfTwoCompilers_AndOnAnAskedForAA()
    {
        using var workspace = new Workspace();
        var (one, two) = (Synthetic(workspace, "one", "1"), Synthetic(workspace, "two", "2"));
        Compare(one, two, sameCompiler: false).FullReport().Should().NotContainAny("problem ", "missing ", "differs ");
        Compare(one, two, sameCompiler: false).IsIdentical.Should().BeTrue();
        Compare(one, Synthetic(workspace, "again", "1"), sameCompiler: true).IsIdentical.Should().BeTrue();
        Compare(one, two, sameCompiler: true).Problems.Should().ContainSingle().Which.Should().Contain("A/A");
    }

    /// <summary>M3 and M4: the text of one input.</summary>
    [Fact]
    public void Compare_NamesEveryInputThatDiffersOrIsMissing()
    {
        using var workspace = new Workspace();
        var baseline = Synthetic(workspace, "base", "1");
        const string id = "x/b/single-file fixtures";
        foreach (var (mutation, before, after) in new[]
        {
            ("line", "#line (2, 5) - (2, 13)", "#line (3, 5) - (3, 13)"),
            ("column", "1:3", "1:2"),
            ("order", "warning 1:3 a\nwarning 1:4 b", "warning 1:4 b\nwarning 1:3 a"),
        })
        {
            var mutant = Synthetic(workspace, mutation, "2", t => t[id] = t[id].Replace(before, after, StringComparison.Ordinal));
            var comparison = Compare(baseline, mutant, sameCompiler: false);
            comparison.Differing.Should().Equal(id);
            comparison.Problems.Concat(comparison.Missing).Should().BeEmpty();
            comparison.Summary.Should().Contain("differing=1 missing=0 problems=0");
            comparison.ShortReport("list").Should().Contain("differs " + id).And.Contain("\n-").And.Contain("\n+");
        }

        var larger = Synthetic(workspace, "larger", "2", t => t["x/extra"] = SampleUnit);
        Compare(baseline, larger, sameCompiler: false).Missing.Should().Equal("in base: x/extra");
        Compare(larger, baseline, sameCompiler: false).Missing.Should().Equal("in new: x/extra");
    }

    /// <summary>A refused run must not leave the record of the run before it, nor may it touch a record it was to read.</summary>
    [Theory]
    [InlineData("JOBS=0", false)]
    [InlineData("OOT=1", false)]
    [InlineData("AA=1", false)]
    [InlineData("LEGS=a", true)]
    [InlineData("BASE=OUT", false, true)]
    [InlineData("COMPARE=OUT/|/b", false, true)]
    public void ARefusedRecording_LeavesNoGreenRecord(string setting, bool isStale, bool isRead = false)
    {
        using var workspace = new Workspace();
        var record = Synthetic(workspace, "old", "1");
        string[] reports = [Path.Combine(record.Directory, SummaryFile), Path.Combine(record.Directory, CompareFile)];
        foreach (var report in reports)
            File.WriteAllText(report, "differing=0");
        var stated = setting.Replace("OUT", record.Directory, StringComparison.Ordinal).Split('=', 2);
        var variables = new Dictionary<string, string> { ["OUT"] = record.Directory, [stated[0]] = stated[1] };

        var begin = () => BeginRecording(variables, () => isStale ? ["CodeGen/RoslynEmitter.cs"] : []);

        begin.Should().Throw<Exception>();
        reports.Where(File.Exists).Should().BeEquivalentTo(isRead ? reports : []);
        EmitRecord.Load(record.Directory).Problems("old", requireFull: true).Any(p => p.Contains("the record is unfinished")).Should().Be(!isRead);
        BeginRecording(new Dictionary<string, string>(), () => throw new NotSupportedException()).Should().BeNull();
    }

    [Fact]
    public void AReport_NamesBothSidesAndTheirSources()
    {
        using var workspace = new Workspace();
        var (one, two) = (Synthetic(workspace, "one", "1"), Synthetic(workspace, "two", "2"));
        var sides = Compare(one, two, sameCompiler: false).Sides;
        Compare(one, two, sameCompiler: false).FullReport().Should().ContainAll(sides);
        sides[0].Should().StartWith($"base {one.Directory} ");
        sides[1].Should().StartWith($"new  {two.Directory} ");
        sides.Select(s => s[s.IndexOf("sources=", StringComparison.Ordinal)..]).Should().OnlyHaveUniqueItems();
    }

    /// <summary>M4 to M6 and M8: what disqualifies a record or a pair although every input compares equal.</summary>
    [Fact]
    public void Compare_RefusesRecordsThatProveNothing()
    {
        using var workspace = new Workspace();
        var baseline = Synthetic(workspace, "base", "1");
        List<string> Problems(string name, Func<EmitRecord, EmitRecord> shape, string compiler = "2", bool bothSides = false)
        {
            var mutant = Synthetic(workspace, name, compiler, shape: shape);
            return Compare(bothSides ? Synthetic(workspace, name + "_base", "1", shape: shape) : baseline, mutant, sameCompiler: false).Problems.ToList();
        }

        static EmitRecord With(EmitRecord record, string id, Func<Recorded, Recorded> change)
        {
            record.Inputs[id] = change(record.Inputs[id]);
            return record;
        }

        // M5: alike on both sides.
        foreach (var failure in new[] { "the compiler threw boom", "compiler failure SPY0909", "emitted nothing, and it must emit" })
        {
            Problems("fails_" + failure[..9].Replace(' ', '_'), r => With(r, "x/d/t1 programs", i => i with { Failures = [failure] }), bothSides: true)
                .Should().BeEquivalentTo($"base: x/d/t1 programs: {failure}", $"new: x/d/t1 programs: {failure}");
        }

        Problems("silent", r => With(r, "x/a/tests.spyproj", i => i with { Units = 0 }), bothSides: true)
            .Should().OnlyContain(p => p.Contains("no input of 'a: tests.spyproj' emitted a unit")).And.HaveSameCount(new[] { "base", "new" });
        Problems("unseen", r => r with { Seen = r.Seen.Where(s => !s.Contains("opt_const_fold", StringComparison.Ordinal)).ToList() }, bothSides: true)
            .Should().OnlyContain(p => p.Contains("no input was emitted with Features=opt_const_fold")).And.HaveSameCount(new[] { "base", "new" });
        Problems("unquiet", r => r with { Seen = r.Seen.Where(s => s != "Logger=off").ToList() }, bothSides: true)
            .Should().OnlyContain(p => p.Contains("no input was emitted with Logger=off")).And.HaveSameCount(new[] { "base", "new" });
        Problems("partial", r => r with { Scope = "partial legs=a probes=" }).Should().ContainSingle().Which.Should().Contain("only a full one");
        Problems("unfinished", r => r with { Scope = UnfinishedScope }).Should().ContainSingle().Which.Should().Contain("only a full one");
        Problems("edited", r =>
        {
            File.AppendAllText(EmitRecord.PathOf(r.Directory, "x/d/t1 programs"), "x");
            return r;
        }).Should().ContainSingle().Which.Should().Contain("not the one recorded");
        Problems("left_over", r =>
        {
            File.WriteAllText(EmitRecord.PathOf(r.Directory, "x/d/left over"), "x");
            return r;
        }).Should().ContainSingle().Which.Should().Contain("a file the manifest does not name");

        // M6: one assembly, or two assemblies of one source.
        Problems("itself", r => r, compiler: "1").Should().ContainSingle().Which.Should().Contain("compared with itself");
        Problems("stale", r => r with { Assembly = "2" }, compiler: "1").Should().ContainSingle().Which.Should().Contain("same CodeGen/ sources");

        // M8: one member of the surface.
        var member = PublicSurface(CompilerAssembly).First(l => l.Contains("OperandSlot: ", StringComparison.Ordinal));
        Problems("surface", r => r with { Surface = r.Surface.Where(l => l != member).ToList() })
            .Should().ContainSingle().Which.Should().Be("public surface: lost " + member);
        Problems("larger_surface", r => r with { Surface = [.. r.Surface, "extra"] })
            .Should().ContainSingle().Which.Should().Be("public surface: gained extra");
        Problems("no_surface", r => r with { Surface = [] }, bothSides: true).Should().Contain(p => p.Contains("lacks its control EmittedTreePrecedence.Violations"));
    }
}
