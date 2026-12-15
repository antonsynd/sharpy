using System.Globalization;
using FluentAssertions;
using Sharpy.Compiler.Tests.Conformance;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;
using Harness = Sharpy.Compiler.Tests.Conformance.NameResolutionDifferentialTests;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The store half of #2151 (plan-074752 D5, "Qualify everywhere"): a store the function's <c>global</c> declaration
/// sends to a module binding is spelled from the binding the checker recorded (<c>TargetBinding.Writes</c>) through
/// <c>QualifyModuleMember</c>, the read arm's containment authority, in every host — a plain function's body as much as
/// a method's, an accessor's or a nested def's. A declared import's store (Q3) is the source module's, spelled as the
/// qualified <c>lib.x = v</c> is: <c>LibModule.X__set(v)</c> for a project module, the public accessor for a referenced
/// assembly (<c>StringModuleModule.Digits = v</c>), and a later read of the name in that function is the same binding.
///
/// <para>Two axes, both total over what they name: the host (every body <see cref="Harness"/>'s <c>Host</c> spells — the
/// type-body hosts are the cells under test, the function-like ones the positive control, which ran before T6) × the
/// store form (<see cref="Forms"/>: plain, augmented, <c>??=</c>, walrus, tuple element, star element, <c>out</c>
/// argument), over three target origins: this module's variable, a project module's from-imported variable (two files),
/// and a referenced assembly's (<c>from string import digits</c>). Each cell prints, after its store in the host and
/// again from <c>main</c>, the value python3 prints for the same program (CPython 3.15.2: the <c>out</c> argument's twin
/// is a plain store of the callee's value; <c>??=</c>'s is <c>x = v if x is None else x</c>).</para>
///
/// <para>Measured before T6 @ 7ec72996d: every type-hosted own-module cell CS0103 (<c>A0__set</c>, behind SPY0908), and
/// every declared import cell CS0103 from every host (<c>Digits</c>), the function hosts' own-module cells running.</para>
/// </summary>
public class ModuleStoreTargetQualificationTests : IntegrationTestBase
{
    public ModuleStoreTargetQualificationTests(ITestOutputHelper output) : base(output) => MuteCompilePath = true;

    /// <summary>A body that hosts the declaring function: the image of <see cref="Harness"/>'s <c>Host</c>.</summary>
    public enum StoreHost
    {
        FunctionBody,
        NestedDefInFunction,
        GeneratorBody,
        ModuleAccessorBody,
        MethodBody,
        StaticMethodBody,
        InitBody,
        AccessorGetBody,
        AccessorSetBody,
        NestedDefInMethod,
        NestedClassMethodBody,
    }

    /// <summary>Where the stored variable is declared.</summary>
    public enum TargetOrigin
    {
        /// <summary>This module's variable.</summary>
        OwnModule,

        /// <summary><c>from lib import a0, …</c>: a project module's variable, two files.</summary>
        ProjectImport,
    }

    private static ReadPosition PositionOf(StoreHost h) => h switch
    {
        StoreHost.FunctionBody => ReadPosition.FunctionBody,
        StoreHost.NestedDefInFunction => ReadPosition.NestedDefInFunction,
        StoreHost.GeneratorBody => ReadPosition.GeneratorBody,
        StoreHost.ModuleAccessorBody => ReadPosition.ModuleAccessorBody,
        StoreHost.MethodBody => ReadPosition.MethodBody,
        StoreHost.StaticMethodBody => ReadPosition.StaticMethodBody,
        StoreHost.InitBody => ReadPosition.InitBody,
        StoreHost.AccessorGetBody => ReadPosition.AccessorGetBody,
        StoreHost.AccessorSetBody => ReadPosition.AccessorSetBody,
        StoreHost.NestedDefInMethod => ReadPosition.NestedDefInMethod,
        StoreHost.NestedClassMethodBody => ReadPosition.NestedClassMethodBody,
        _ => throw new ArgumentOutOfRangeException(nameof(h), h, null),
    };

    /// <summary>One store form over its own module variable: the declaration, the store, and the value python3 prints after it.</summary>
    private sealed record Form(string Name, string Declaration, string Store, string Printed);

    /// <summary>The store forms (<c>BareStoreForm</c>'s five, the star element beside the tuple element, and an <c>out</c> argument).</summary>
    private static readonly Form[] Forms =
    {
        new("a0", "a0: int = 1", "a0 = 15", "15"),
        new("a1", "a1: int = 1", "a1 += 10", "11"),
        new("a2", "a2: int | None = None", "a2 ??= 7", "7"),
        new("a3", "a3: int = 1", "(a3 := 21)", "21"),
        new("a4", "a4: int = 1", "a4, t0 = 31, 0", "31"),
        new("a5", "a5: int = 1", "a5, *t1 = [41, 0]", "41"),
        new("a6", "a6: int = 1", "put(out a6)", "51"),
    };

    private static readonly string[] PutHelper = { "def put(v: out int) -> None:", "    v = 51" };

    public static TheoryData<StoreHost, TargetOrigin> Programs()
    {
        var data = new TheoryData<StoreHost, TargetOrigin>();
        foreach (var origin in Enum.GetValues<TargetOrigin>())
            foreach (var host in Enum.GetValues<StoreHost>())
                data.Add(host, origin);
        return data;
    }

    /// <summary>
    /// Every store form, declared <c>global</c> in <paramref name="host"/>, writes the module's (or, imported, the source
    /// module's) variable: the host reads each back after its store, and <c>main</c> reads each again.
    /// </summary>
    [Theory]
    [MemberData(nameof(Programs))]
    public void EveryDeclaredStoreForm_WritesTheModuleVariable_FromEveryHost(StoreHost host, TargetOrigin origin)
    {
        var body = new List<string> { "global " + string.Join(", ", Forms.Select(f => f.Name)) };
        foreach (var f in Forms)
        {
            body.Add(f.Store);
            body.Add($"print({f.Name})");
        }
        var (lines, call) = Harness.Host(PositionOf(host), body);
        var main = call.Concat(Forms.Select(f => $"print({f.Name})"));
        var expected = string.Concat(Forms.Concat(Forms).Select(f => f.Printed + "\n"));

        ExecutionResult result;
        if (origin == TargetOrigin.OwnModule)
        {
            var source = Join(Forms.Select(f => f.Declaration).Concat(PutHelper).Concat(lines)) + MainBlock(main);
            result = CompileAndExecute(source);
        }
        else
        {
            var lib = Join(Forms.Select(f => f.Declaration));
            var header = new[] { "from lib import " + string.Join(", ", Forms.Select(f => f.Name)), "" };
            var source = Join(header.Concat(PutHelper).Concat(lines)) + MainBlock(main);
            result = RunTwoFiles(source, lib);
        }

        result.Success.Should().BeTrue($"{host}/{origin}: " + result.FailureSummary(1500));
        Normalize(result.StandardOutput).Should().Be(expected, $"{host}/{origin}");
    }

    public static TheoryData<StoreHost> Hosts()
    {
        var data = new TheoryData<StoreHost>();
        foreach (var host in Enum.GetValues<StoreHost>())
            data.Add(host);
        return data;
    }

    /// <summary>
    /// A declared store over a referenced assembly's variable (Q3: <c>from string import digits</c>), in every form a
    /// <c>str</c> admits, writes the Stdlib module's variable through its public accessor: the store and every later read
    /// in the host name <c>StringModuleModule.Digits</c>, as <c>string.digits = v</c> does.
    /// </summary>
    [Theory]
    [MemberData(nameof(Hosts))]
    public void DeclaredStore_OverAReferencedAssemblysVariable_WritesItsAccessor(StoreHost host)
    {
        var body = new List<string>
        {
            "global digits",
            "puts(out digits)", "print(digits)",
            "digits += \"a\"", "print(digits)",
            "(digits := digits + \"b\")", "print(digits)",
            "digits, t0 = digits + \"c\", 0", "print(digits)",
            "digits, *t1 = [digits + \"d\", \"z\"]", "print(digits)",
        };
        var (lines, call) = Harness.Host(PositionOf(host), body);
        var header = new[] { "from string import digits", "", "def puts(v: out str) -> None:", "    v = \"q\"" };
        var source = Join(header.Concat(lines)) + MainBlock(call.Append("print(digits)"));

        _needsStdlib = true;
        var result = CompileAndExecute(source);

        result.Success.Should().BeTrue($"{host}: " + result.FailureSummary(1500));
        Normalize(result.StandardOutput).Should().Be("q\nqa\nqab\nqabc\nqabcd\nqabcd\n", host.ToString());
    }

    /// <summary>
    /// A constructor's chaining call storing a declared module variable through <c>out</c> (plan-074752 D1, A3): the
    /// declaration must precede every use of its name (SPY0623), so it stands ahead of the call, and it runs nothing —
    /// the call is still the first statement the constructor runs, hoisted into <c>: base(…)</c> / <c>: this(…)</c>.
    /// python3 3.15.2 prints 7 and 9 for the twin (the callee's store written in the constructor after the chaining call).
    /// Counted as a statement ahead of the call, both cells were SPY0292, with no legal spelling.
    /// </summary>
    [Fact]
    public void DeclarationAheadOfAConstructorChainingCall_RunsNothing()
    {
        var result = CompileAndExecute("""
            g: int = 0
            h: int = 0

            class Base:
                def __init__(self, a: out int) -> None:
                    a = 7

            class Chain(Base):
                def __init__(self) -> None:
                    global g
                    super().__init__(out g)

            class Own:
                def __init__(self, a: out int) -> None:
                    a = 9
                def __init__(self) -> None:
                    global h
                    self.__init__(out h)

            def main() -> None:
                Chain()
                print(g)
                Own()
                print(h)
            """);

        result.Success.Should().BeTrue(result.FailureSummary(1500));
        Normalize(result.StandardOutput).Should().Be("7\n9\n");
    }

    /// <summary>The control: a statement that runs, ahead of the chaining call, is still SPY0292 (it would run after the
    /// hoisted initializer), with the declaration beside it.</summary>
    [Fact]
    public void ExecutableStatementAheadOfAConstructorChainingCall_IsRefused()
    {
        var result = CompileAndExecute("""
            g: int = 0

            class Base:
                def __init__(self, a: int) -> None:
                    pass

            class Chain(Base):
                def __init__(self) -> None:
                    global g
                    g = 3
                    super().__init__(g)

            def main() -> None:
                Chain()
                print(g)
            """);

        result.Success.Should().BeFalse();
        result.RawDiagnostics.Where(d => d.IsError).Select(d => d.Code).Should().Equal("SPY0292");
    }

    private bool _needsStdlib;

    protected override IEnumerable<string> GetAdditionalReferenceAssemblyPaths()
        => _needsStdlib ? base.GetAdditionalReferenceAssemblyPaths().Append(SharpyStdlibReference.Location) : base.GetAdditionalReferenceAssemblyPaths();

    private static string Join(IEnumerable<string> lines) => string.Join("\n", lines) + "\n";

    private static string MainBlock(IEnumerable<string> call)
        => "\ndef main() -> None:\n" + string.Concat(call.Select(c => "    " + c + "\n"));

    private static string Normalize(string stdout) => stdout.Replace("\r\n", "\n", StringComparison.Ordinal);

    private ExecutionResult RunTwoFiles(string main, string lib)
    {
        var dir = Path.Combine(Path.GetTempPath(), $"sharpy_store_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "lib.spy"), lib);
            var entry = Path.Combine(dir, "main.spy");
            File.WriteAllText(entry, main);
            return CompileAndExecuteEntryFile(entry);
        }
        finally
        {
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
                // A temp directory left behind is not a test result.
            }
        }
    }
}
