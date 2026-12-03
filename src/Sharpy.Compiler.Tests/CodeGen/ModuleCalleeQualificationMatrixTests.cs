using System.Globalization;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Tests.Conformance;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;
using Harness = Sharpy.Compiler.Tests.Conformance.NameResolutionDifferentialTests;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The call half of #2151 (plan-074752 D7, A1): a module-level function's emitted callee is named by ONE helper
/// (<c>ModuleFunctionCSharpName</c>) and put behind its members class by ONE helper (<c>QualifyModuleMember</c>, the
/// identifier read arm's containment authority) from every callee arm, so it binds from a type body exactly as from a
/// function.
///
/// <para><b>The hook</b> is two pinned inventories over <c>src/Sharpy.Compiler/CodeGen/</c>, read with Roslyn:
/// <see cref="Inventory_EveryMethodNameSpelling_IsPinnedAndClassified"/> pins every <c>NameCasing.ResolveMethod</c>
/// site (the spelling primitive of a function's C# name) with its role, and admits exactly one site that spells a
/// module function's callee name: the helper's; <see cref="Inventory_EveryModuleMemberReferenceSite_RoutesThroughTheHelper"/>
/// pins every member that reaches the containment authority, each callee arm with the callee forms it emits. A new
/// bare spelling, or an arm sent back to its own spelling, turns one of them red.</para>
///
/// <para><b>The run matrix</b> is three total axes, each the image of an enumeration: <see cref="CalleeForm"/> (the
/// callee arms' image in the pinned inventory) × the host (roster 4's bodies hosted in a type —
/// <see cref="NameResolutionDifferentialTests.ClassBodies"/> — and the type's field initializers, beside the
/// function-hosted bodies of roster 4 as the positive control) × the callee's origin (<see cref="ImportKind"/> × its
/// spellings: plain, aliased, star). Every cell is a two-file program (<c>main.spy</c> + <c>lib.spy</c>) compiled
/// through the <c>sharpyc run</c> seam and executed; each cell prints its label and its value. Measured before
/// T1 @ 8c099c9bb: every type-hosted generic-call and pipe cell CS0103, and the same cells from a function for a
/// from-imported callee, aliased or not; the plain call and every module-qualified callee ran from every host.</para>
/// </summary>
public class ModuleCalleeQualificationMatrixTests : IntegrationTestBase
{
    /// <summary>A red program re-runs each cell alone: a hundred compiles' generated C# would pass the output ceiling.</summary>
    public ModuleCalleeQualificationMatrixTests(ITestOutputHelper output) : base(output) => MuteCompilePath = true;

    // ------------------------------------------------------------------------------------------- //
    // Axis 1: the callee form — the image of the callee arms in the inventory below
    // ------------------------------------------------------------------------------------------- //

    /// <summary>A way a bare (or module-qualified) function name is written as a callee.</summary>
    public enum CalleeForm
    {
        /// <summary><c>inc(3)</c></summary>
        Call,

        /// <summary><c>ident(5)</c>: the checker's inferred type arguments are written out (#1797).</summary>
        InferredGenericCall,

        /// <summary><c>ident[int](6)</c></summary>
        GenericCall,

        /// <summary><c>7 |&gt; inc()</c></summary>
        PipeCall,

        /// <summary><c>8 |&gt; inc</c></summary>
        PipeBare,

        /// <summary><c>9 |&gt; add(_, 10)</c>: partial application, lowered to a lambda the pipe unwraps.</summary>
        PipePartial,
    }

    /// <summary>The cell's expression and the value it prints, for the callee spellings <paramref name="n"/>.</summary>
    private static (string Text, int Value) FormText(CalleeForm f, CalleeNames n) => f switch
    {
        CalleeForm.Call => ($"{n.Inc}(3)", 4),
        CalleeForm.InferredGenericCall => ($"{n.Ident}(5)", 5),
        CalleeForm.GenericCall => ($"{n.Ident}[int](6)", 6),
        CalleeForm.PipeCall => ($"7 |> {n.Inc}()", 8),
        CalleeForm.PipeBare => ($"8 |> {n.Inc}", 9),
        CalleeForm.PipePartial => ($"9 |> {n.Add}(_, 10)", 19),
        _ => throw new ArgumentOutOfRangeException(nameof(f), f, null),
    };

    // ------------------------------------------------------------------------------------------- //
    // Axis 2: the host
    // ------------------------------------------------------------------------------------------- //

    /// <summary>Whether a host position sits in a type body (the cells under test) or a function (the positive control).</summary>
    public enum HostClass
    {
        TypeBody,
        Function,
    }

    /// <summary>The type-hosted initializers a call may sit in: roster 1's class-body positions, less the ones whose
    /// value must be a compile-time constant (they refuse any call, SPY0401 / the const rule, whatever its callee).</summary>
    private static readonly IReadOnlyDictionary<ReadPosition, string?> InitializerMembership =
        Harness.ClassBodyInitializers.ToDictionary(
            p => p,
            p => Harness.IsConstantOnly(p) || p == ReadPosition.ConstInitializer
                ? "the value must be a compile-time constant: any call is refused, whatever its callee"
                : (string?)null);

    /// <summary>The function-hosted bodies of roster 4 (and the nestings a body rides): the positive control. A body that
    /// rides a method in <see cref="NameResolutionDifferentialTests.ClassBodies"/> (a generator, a lambda, a
    /// comprehension) is hosted in a function here too.</summary>
    private static IEnumerable<ReadPosition> FunctionHosts() =>
        NameResolutionRosters.BodyPositions
            .Concat(Harness.ClassBodies)
            .Distinct()
            .Where(p => !NameResolutionRosters.ClassEnclosedBodies.Contains(p))
            .OrderBy(p => p);

    private static IEnumerable<ReadPosition> TypeHosts() =>
        Harness.ClassBodies
            .Concat(InitializerMembership.Where(e => e.Value == null).Select(e => e.Key))
            .Distinct()
            .OrderBy(p => p);

    private static IEnumerable<ReadPosition> Hosts(HostClass h) => h == HostClass.TypeBody ? TypeHosts() : FunctionHosts();

    // ------------------------------------------------------------------------------------------- //
    // Axis 3: the callee's origin — ImportKind × its spellings
    // ------------------------------------------------------------------------------------------- //

    public enum OriginSpelling
    {
        Plain,
        Aliased,
        Star,
    }

    /// <summary>The spellings of a function reached through <paramref name="kind"/>: the axis is the product
    /// <see cref="ImportKind"/> × <see cref="OriginSpelling"/>, each pair in or out with its reason.</summary>
    private static string? OriginExclusion(ImportKind kind, OriginSpelling s) => (kind, s) switch
    {
        (ImportKind.None, OriginSpelling.Plain) => null,
        (ImportKind.None, _) => "a function of this module has one spelling: its own name",
        (ImportKind.ModuleImport, OriginSpelling.Plain) => null,
        (ImportKind.ModuleImport, OriginSpelling.Aliased) => null,
        (ImportKind.ModuleImport, OriginSpelling.Star) => "a star is a from-import",
        (ImportKind.FromImport, OriginSpelling.Plain) => null,
        (ImportKind.FromImport, OriginSpelling.Star) => null,
        (ImportKind.FromImport, OriginSpelling.Aliased) => "an aliased from-import is its own ImportKind, FromImportWithAlias",
        (ImportKind.FromImportWithAlias, OriginSpelling.Aliased) => null,
        (ImportKind.FromImportWithAlias, _) => "FromImportWithAlias is the aliased spelling by definition",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "an ImportKind this axis does not know"),
    };

    private sealed record CalleeNames(string Inc, string Ident, string Add);

    private static (string[] Header, CalleeNames Names) OriginText(ImportKind kind, OriginSpelling s) => (kind, s) switch
    {
        (ImportKind.None, OriginSpelling.Plain) => (LibFunctions, new("inc", "ident", "add")),
        (ImportKind.ModuleImport, OriginSpelling.Plain) => (new[] { "import lib" }, new("lib.inc", "lib.ident", "lib.add")),
        (ImportKind.ModuleImport, OriginSpelling.Aliased) => (new[] { "import lib as L" }, new("L.inc", "L.ident", "L.add")),
        (ImportKind.FromImport, OriginSpelling.Plain) => (new[] { "from lib import inc, ident, add" }, new("inc", "ident", "add")),
        (ImportKind.FromImport, OriginSpelling.Star) => (new[] { "from lib import *" }, new("inc", "ident", "add")),
        (ImportKind.FromImportWithAlias, OriginSpelling.Aliased) =>
            (new[] { "from lib import inc as plus1, ident as same, add as plus" }, new("plus1", "same", "plus")),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), (kind, s), "an excluded origin has no text"),
    };

    private static readonly string[] LibFunctions =
    {
        "def inc(x: int) -> int:",
        "    return x + 1",
        "",
        "def ident[T](x: T) -> T:",
        "    return x",
        "",
        "def add(x: int, y: int) -> int:",
        "    return x + y",
    };

    private static IEnumerable<(ImportKind Kind, OriginSpelling Spelling)> Origins() =>
        from k in Enum.GetValues<ImportKind>()
        from s in Enum.GetValues<OriginSpelling>()
        where OriginExclusion(k, s) == null
        select (k, s);

    // ------------------------------------------------------------------------------------------- //
    // Totality, one assertion per axis
    // ------------------------------------------------------------------------------------------- //

    [Fact]
    public void CalleeFormAxis_IsTheImageOfTheInventorysCalleeArms()
    {
        var image = ModuleMemberReferenceSites.Values.SelectMany(r => r.Forms).ToList();
        image.Should().OnlyHaveUniqueItems("each callee form is emitted by exactly one callee arm");
        image.Should().BeEquivalentTo(Enum.GetValues<CalleeForm>(),
            "the callee-form axis is the image of the pinned callee arms: a form no arm claims is untested, an arm's form missing from the enum is unenumerated");
    }

    [Fact]
    public void HostAxis_IsTotalOverRoster4AndTheClassBodyInitializers()
    {
        var source = NameResolutionRosters.BodyPositions.Concat(Harness.ClassBodies).Concat(Harness.ClassBodyInitializers).ToHashSet();
        var excluded = InitializerMembership.Where(e => e.Value != null).Select(e => e.Key);
        TypeHosts().Concat(FunctionHosts()).Concat(excluded).Distinct().Should().BeEquivalentTo(source,
            "every roster-4 body and class-body initializer is a host of this matrix or excluded with its reason");
        FunctionHosts().Should().NotIntersectWith(NameResolutionRosters.ClassEnclosedBodies,
            "a body a class encloses has no function-hosted twin");
        TypeHosts().Should().Contain(NameResolutionRosters.ClassEnclosedBodies,
            "every body a class encloses is a type-hosted cell");
        TypeHosts().Should().Contain(ReadPosition.InstanceFieldInitializer, "the field initializer is a type-hosted cell");
    }

    [Fact]
    public void OriginAxis_IsTotalOverImportKind()
    {
        foreach (var k in Enum.GetValues<ImportKind>())
        {
            foreach (var s in Enum.GetValues<OriginSpelling>())
                _ = OriginExclusion(k, s); // throws for an ImportKind the axis does not know
            Origins().Should().Contain(o => o.Kind == k, $"ImportKind.{k} reaches at least one origin cell");
        }
    }

    // ------------------------------------------------------------------------------------------- //
    // The run matrix
    // ------------------------------------------------------------------------------------------- //

    public static IEnumerable<object[]> Programs() =>
        from o in Origins()
        from h in Enum.GetValues<HostClass>()
        select new object[] { o.Kind, o.Spelling, h };

    /// <summary>A cell: its declarations (a host type or function), the lines <c>main</c> runs, and what it prints.</summary>
    private sealed record Cell(string Label, int Value, IReadOnlyList<string> Declarations, IReadOnlyList<string> Main);

    private static IReadOnlyList<Cell> Cells(HostClass hostClass, CalleeNames names)
    {
        var cells = new List<Cell>();
        var n = 0;
        foreach (var p in Hosts(hostClass))
        {
            foreach (var f in Enum.GetValues<CalleeForm>())
            {
                var (e, value) = FormText(f, names);
                var label = $"{f}/{p}";
                if (hostClass == HostClass.TypeBody)
                {
                    var placed = Harness.PlaceInClass(p, Harness.Nesting.Direct, e);
                    var cls = $"H{n}";
                    string Re(string l) => Rename(Rename(l, "H", cls), "h0", $"h{n}");
                    var decls = Harness.HostHeader(p).Split('\n').Select(Re)
                        .Concat(placed.Members.Select(l => "    " + l))
                        .ToList();
                    var main = (placed.Setup ?? Array.Empty<string>()).Select(Re)
                        .Append($"print(\"{label}\", {Re(placed.Access)})")
                        .ToList();
                    cells.Add(new Cell(label, value, decls, main));
                }
                else
                {
                    var (placedLines, access) = Harness.PlaceAtModule(p, Harness.Nesting.Direct, e);
                    var fn = $"r{n}";
                    cells.Add(new Cell(label, value,
                        placedLines.Select(l => Rename(l, "r", fn)).ToList(),
                        new[] { $"print(\"{label}\", {Rename(access, "r", fn)})" }));
                }
                n++;
            }
        }
        return cells;
    }

    private static string Render(IEnumerable<string> header, IReadOnlyList<Cell> cells)
    {
        var lines = new List<string>(header) { "" };
        foreach (var c in cells)
        {
            lines.AddRange(c.Declarations);
            lines.Add("");
        }
        if (lines.Any(l => l.Contains("ap(lambda", StringComparison.Ordinal)))
            lines.AddRange(new[] { "def ap(f: () -> int) -> int:", "    return f()", "" });
        lines.Add("def main() -> None:");
        lines.AddRange(cells.SelectMany(c => c.Main).Select(l => "    " + l));
        return string.Join("\n", lines) + "\n";
    }

    /// <summary>
    /// One program per origin × host class: every callee form × host of that class is a cell that prints its label and
    /// value. When the program does not run, each cell is run alone, so the report names exactly the red cells.
    /// </summary>
    [Theory]
    [MemberData(nameof(Programs))]
    public void EveryCalleeForm_RunsFromEveryHost(ImportKind kind, OriginSpelling spelling, HostClass hostClass)
    {
        var (header, names) = OriginText(kind, spelling);
        var cells = Cells(hostClass, names);
        var expected = cells.Select(c => Printed(c)).ToList();
        var origin = $"{kind}/{spelling}/{hostClass}";

        var result = RunTwoFiles(Render(header, cells));
        if (result.Success && Lines(result.StandardOutput).SequenceEqual(expected, StringComparer.Ordinal))
            return;

        var red = new List<string>();
        foreach (var c in cells)
        {
            var alone = RunTwoFiles(Render(header, new[] { c }));
            if (!alone.Success)
            {
                var first = alone.RawDiagnostics.FirstOrDefault(d => d.IsError);
                red.Add($"{c.Label}: {first?.Code} {first?.Message ?? alone.FailureSummary(300)}");
            }
            else if (!Lines(alone.StandardOutput).SequenceEqual(new[] { Printed(c) }, StringComparer.Ordinal))
            {
                red.Add($"{c.Label}: printed [{string.Join(" | ", Lines(alone.StandardOutput))}], expected {Printed(c)}");
            }
        }
        Assert.Fail($"{origin}: {red.Count} of {cells.Count} cells red\n" + string.Join("\n", red.Take(120))
            + (red.Count == 0 ? "\nevery cell runs alone; together:\n" + result.FailureSummary(2000) : ""));
    }

    private static string Printed(Cell c) => $"{c.Label} {c.Value.ToString(CultureInfo.InvariantCulture)}";

    private static IEnumerable<string> Lines(string stdout)
        => stdout.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>A sibling of the pipe arm's own spelling, fixed by the same seam (the read arm for a non-function
    /// target): a parameter or a local holding a callable, piped bare, was spelled as a PascalCased method name
    /// (<c>H(3)</c>, CS0103 behind SPY0908) from every host.</summary>
    [Fact]
    public void PipeTarget_ParameterOrLocalCallable_IsTheReadArmsValue()
    {
        var main = string.Join("\n", new[]
        {
            "def g(h: (int) -> int) -> int:",
            "    return 3 |> h",
            "",
            "class C:",
            "    def m(self, h: (int) -> int) -> int:",
            "        return 4 |> h",
            "",
            "def main() -> None:",
            "    sq: (int) -> int = lambda x: x * x",
            "    print(g(sq))",
            "    print(5 |> sq)",
            "    print(C().m(sq))",
        }) + "\n";
        var result = RunTwoFiles(main);
        result.Success.Should().BeTrue(result.FailureSummary(1500));
        result.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal).Should().Be("9\n25\n16\n");
    }

    private ExecutionResult RunTwoFiles(string main)
    {
        var dir = Path.Combine(Path.GetTempPath(), $"sharpy_callee_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "lib.spy"), string.Join("\n", LibFunctions) + "\n");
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

    private static string Rename(string line, string from, string to)
        => Regex.Replace(line, $@"\b{Regex.Escape(from)}\b", to);

    // ------------------------------------------------------------------------------------------- //
    // The hook: two pinned inventories of CodeGen/
    // ------------------------------------------------------------------------------------------- //

    /// <summary>What a <c>NameCasing.ResolveMethod</c> site spells.</summary>
    public enum SpellingRole
    {
        /// <summary>The callee name of a function written as a bare identifier: admitted in the helper alone.</summary>
        ModuleCalleeName,

        /// <summary>A builtin, emitted behind <c>global::Sharpy.Builtins</c>.</summary>
        Builtin,

        /// <summary>A member behind an explicit receiver: an instance, a module path, a module-qualified generic.</summary>
        ReceiverMember,

        /// <summary>The name a declaration is emitted with (method, local function, property, event, operator impl), or a
        /// type member's declared name its own type maps <c>self.x</c> onto.</summary>
        Declaration,

        /// <summary>A symbol-kind casing for a symbol with no materialized name (no CodeGenInfo).</summary>
        KindFallback,
    }

    /// <summary>
    /// Every <c>NameCasing.ResolveMethod</c> site in <c>CodeGen/</c>, by file and enclosing member, its roles in source
    /// order. Pinned: a new site, a moved one or a second one in a member is red until it is classified here — and a
    /// <see cref="SpellingRole.ModuleCalleeName"/> outside the helper is never admitted.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, SpellingRole[]> MethodNameSpellings = new Dictionary<string, SpellingRole[]>(StringComparer.Ordinal)
    {
        ["RoslynEmitter.Expressions.cs::ModuleFunctionCSharpName"] = new[] { SpellingRole.ModuleCalleeName },
        ["RoslynEmitter.Expressions.cs::GenerateIdentifierExpression"] = new[] { SpellingRole.Builtin, SpellingRole.Builtin },
        ["RoslynEmitter.Expressions.cs::GenerateConstructorReference"] = new[] { SpellingRole.Builtin },
        ["RoslynEmitter.Expressions.Operators.cs::GeneratePipeCallTarget"] = new[] { SpellingRole.Builtin },
        ["RoslynEmitter.Expressions.Access.cs::GenerateCall"] = new[] { SpellingRole.Builtin, SpellingRole.ReceiverMember },
        ["RoslynEmitter.Expressions.Access.cs::GenerateGenericFunctionInvocation"] = new[] { SpellingRole.Builtin },
        ["RoslynEmitter.Expressions.Access.cs::GenerateGenericBuiltinCall"] = new[] { SpellingRole.Builtin },
        ["RoslynEmitter.Expressions.Access.Calls.cs::TryGenerateMinMaxValueFormWithKey"] = new[] { SpellingRole.Builtin },
        ["RoslynEmitter.Expressions.Access.cs::GenerateModuleGenericFunctionCall"] = new[] { SpellingRole.ReceiverMember },
        ["RoslynEmitter.Expressions.Access.cs::GenerateInstanceGenericMethodCall"] = new[] { SpellingRole.ReceiverMember },
        ["RoslynEmitter.Expressions.Access.cs::BuildModuleAccessExpression"] = new[] { SpellingRole.ReceiverMember, SpellingRole.ReceiverMember },
        ["RoslynEmitter.cs::GetMangledVariableName"] = new[] { SpellingRole.KindFallback },
        ["NameResolutionService.cs::ResolveBySymbolKind"] = new[] { SpellingRole.KindFallback },
        ["RoslynEmitter.Statements.cs::GenerateLocalFunction"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.TypeDeclarations.cs::GenerateFunctionDeclaration"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.cs::GenerateClassMembers"] = new[] { SpellingRole.Declaration, SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Constructors.cs::StructConstructorRoster"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Events.cs::GenerateAutoEvent"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Events.cs::GenerateFunctionStyleEvent"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Events.cs::GenerateInterfaceEvent"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.LruCache.cs::GenerateLruCacheWrappedFunction"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Methods.cs::GenerateClassMethod"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Methods.cs::GenerateInterfaceMethod"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Properties.cs::GenerateAutoProperty"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Properties.cs::GenerateCombinedFunctionStyleProperty"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Properties.cs::GenerateFunctionStyleProperty"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Properties.cs::GenerateInterfaceGroupedProperty"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Properties.cs::GenerateInterfaceProperty"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Properties.cs::GenerateInterfacePropertyFromDef"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Properties.cs::GenerateMixedAutoCustomProperty"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Properties.cs::GenerateObserverProperty"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.ClassMembers.Properties.cs::GenerateSplitAutoProperty"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.Operators.cs::GenerateInlinedBinaryOperator"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.Operators.cs::GenerateInlinedComparisonOperator"] = new[] { SpellingRole.Declaration },
        ["RoslynEmitter.Operators.cs::GenerateInlinedUnaryOperator"] = new[] { SpellingRole.Declaration },
    };

    /// <summary>The helper that owns the one <see cref="SpellingRole.ModuleCalleeName"/> site.</summary>
    private const string CalleeNameHelper = "RoslynEmitter.Expressions.cs::ModuleFunctionCSharpName";

    [Fact]
    public void Inventory_EveryMethodNameSpelling_IsPinnedAndClassified()
    {
        var observed = InvocationSites("ResolveMethod", receiver: "NameCasing")
            .GroupBy(s => s.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

        var problems = new List<string>();
        foreach (var (key, count) in observed.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            if (!MethodNameSpellings.TryGetValue(key, out var roles))
                problems.Add($"unpinned: {key} spells a method name {count}× — classify it; a callee of a module function is named by ModuleFunctionCSharpName");
            else if (roles.Length != count)
                problems.Add($"{key}: {count} site(s), pinned {roles.Length} — a new spelling here is a new bare site until it routes through the helper");
        }
        foreach (var key in MethodNameSpellings.Keys.Where(k => !observed.ContainsKey(k)))
            problems.Add($"stale pin: {key} no longer spells a method name");

        var calleeNameSites = MethodNameSpellings.Where(e => e.Value.Contains(SpellingRole.ModuleCalleeName)).Select(e => e.Key).ToList();
        if (calleeNameSites.Count != 1 || calleeNameSites[0] != CalleeNameHelper || MethodNameSpellings[CalleeNameHelper].Length != 1)
            problems.Add($"a module function's callee name is spelled in {CalleeNameHelper} alone; found [{string.Join(", ", calleeNameSites)}]");

        problems.Should().BeEmpty("every CodeGen site spelling a function's C# name is pinned with its role:\n" + string.Join("\n", problems));
    }

    private sealed record ReferenceSite(string Role, string[] Helpers, CalleeForm[] Forms);

    private const string Qualify = "QualifyModuleMember";
    private const string Container = "ModuleMemberContainerSegments";
    private const string CalleeName = "ModuleFunctionCSharpName";
    private const string CalleeMember = "ModuleFunctionMember";

    private static readonly CalleeForm[] NoForms = Array.Empty<CalleeForm>();

    /// <summary>
    /// Every member that reaches the containment authority or the callee-name helper, with the helpers it invokes
    /// and, for a callee arm, the callee forms it emits. A callee arm must invoke both: the name helper (the one
    /// spelling) and <c>QualifyModuleMember</c> (the one container). An arm sent back to its own spelling changes its
    /// helper set or drops out; a new member reaching them is unpinned. The forms' union is the matrix's first axis.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, ReferenceSite> ModuleMemberReferenceSites = new Dictionary<string, ReferenceSite>(StringComparer.Ordinal)
    {
        ["RoslynEmitter.Expressions.Access.cs::GenerateCall"] =
            new("callee arm: the plain call", new[] { CalleeName, Qualify }, new[] { CalleeForm.Call, CalleeForm.InferredGenericCall }),
        ["RoslynEmitter.Expressions.Access.cs::GenerateGenericFunctionInvocation"] =
            new("callee arm: the generic call", new[] { CalleeMember, Qualify }, new[] { CalleeForm.GenericCall }),
        ["RoslynEmitter.Expressions.Operators.cs::GeneratePipeCallTarget"] =
            new("callee arm: every pipe target", new[] { CalleeMember, Qualify }, new[] { CalleeForm.PipeCall, CalleeForm.PipeBare, CalleeForm.PipePartial }),
        ["RoslynEmitter.Expressions.cs::GenerateIdentifierExpression"] = new("the identifier read arm", new[] { Qualify }, NoForms),
        ["RoslynEmitter.Expressions.cs::StoreTargetName"] = new("the bare-name store arm (plan-074752 D5): the read arm's container", new[] { Qualify }, NoForms),
        ["RoslynEmitter.Patterns.cs::GenerateMatchPattern"] = new("a module const in a constant pattern", new[] { Qualify }, NoForms),
        ["RoslynEmitter.Expressions.cs::QualifyModuleMember"] = new("the container helper", new[] { Container }, NoForms),
        ["RoslynEmitter.Expressions.cs::ModuleFunctionMember"] = new("the callee-name helper", new[] { CalleeName }, NoForms),
    };

    private static readonly string[] HelperNames = { Qualify, Container, CalleeName, CalleeMember };

    [Fact]
    public void Inventory_EveryModuleMemberReferenceSite_RoutesThroughTheHelper()
    {
        var observed = HelperNames
            .SelectMany(h => InvocationSites(h, receiver: null).Select(s => (s.Key, Helper: h)))
            .GroupBy(s => s.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(s => s.Helper).Distinct().OrderBy(h => h, StringComparer.Ordinal)), StringComparer.Ordinal);
        var pinned = ModuleMemberReferenceSites.ToDictionary(
            e => e.Key, e => string.Join(", ", e.Value.Helpers.OrderBy(h => h, StringComparer.Ordinal)), StringComparer.Ordinal);

        var problems = new List<string>();
        foreach (var (key, helpers) in observed.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            if (!pinned.TryGetValue(key, out var want))
                problems.Add($"unpinned: {key} reaches [{helpers}]");
            else if (want != helpers)
                problems.Add($"{key} reaches [{helpers}], pinned [{want}]");
        }
        foreach (var key in pinned.Keys.Where(k => !observed.ContainsKey(k)))
            problems.Add($"{key} no longer reaches the helpers (pinned [{pinned[key]}]) — a callee arm sent back to its own spelling");
        foreach (var (key, site) in ModuleMemberReferenceSites.Where(e => e.Value.Forms.Length > 0))
        {
            if (!site.Helpers.Contains(Qualify) || !site.Helpers.Any(h => h is CalleeName or CalleeMember))
                problems.Add($"{key} is a callee arm: it must name its callee by {CalleeName}/{CalleeMember} and qualify it by {Qualify}");
        }

        problems.Should().BeEmpty("every member reaching the module-member containment authority is pinned with the helpers it invokes:\n"
            + string.Join("\n", problems));
    }

    /// <summary>Every invocation of <paramref name="method"/> (optionally <c>receiver.method</c>) in CodeGen source, keyed
    /// by <c>file::enclosing member</c> (the outermost method, constructor or property: a local function is its host's).</summary>
    private static IEnumerable<(string Key, int Line)> InvocationSites(string method, string? receiver)
    {
        var dir = EmitterBannedTokenScanTests.FindCodeGenSourceDirectory();
        Directory.Exists(dir).Should().BeTrue($"the CodeGen sources are expected at {dir}");
        foreach (var file in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
            foreach (var inv in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var matches = inv.Expression switch
                {
                    MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText == method
                        && (receiver == null || ma.Expression.ToString() == receiver),
                    IdentifierNameSyntax id => receiver == null && id.Identifier.ValueText == method,
                    _ => false,
                };
                if (!matches)
                    continue;
                var member = inv.Ancestors().LastOrDefault(a => a is BaseMethodDeclarationSyntax or BasePropertyDeclarationSyntax) switch
                {
                    MethodDeclarationSyntax m => m.Identifier.ValueText,
                    ConstructorDeclarationSyntax c => c.Identifier.ValueText + ".ctor",
                    PropertyDeclarationSyntax p => p.Identifier.ValueText,
                    _ => "<type level>",
                };
                var line = inv.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                yield return ($"{Path.GetFileName(file)}::{member}", line);
            }
        }
    }
}
