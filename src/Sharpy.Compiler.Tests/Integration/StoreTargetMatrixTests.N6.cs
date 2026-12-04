using FluentAssertions;
using Sharpy.Compiler.Tests.Conformance;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Harness = Sharpy.Compiler.Tests.Conformance.NameResolutionDifferentialTests;

namespace Sharpy.Compiler.Tests.Integration;

/// <summary>
/// N6's store matrix (plan-074752 A4, D3, D8): what the name-resolution differential cannot enumerate, generated here, each
/// axis the image of the roster or the compiler enumeration named on it.
/// <list type="bullet">
/// <item><b>Coalesce</b>: <c>??=</c> (the bare-store form <c>NameResolutionRosters.N6StoreForms</c> leaves out, "A4's matrix") ×
/// body (every statement body of <c>NameResolutionRosters.StoreBodies</c>) × target × declaration.</item>
/// <item><b>Nesting</b>: the argument stores (<c>N6ArgumentStoreForms</c>' image, <c>out x</c> / <c>ref x</c>) and the inline
/// <c>out</c> declarations (<c>N6InlineOutSpellings</c>' image) × the nestings <c>N6ArgumentStoreNestings</c> leaves out (a
/// lambda, a comprehension) × the outer binding (a module variable, an enclosing function's local and its parameter, A11's
/// parameter axis; the containing function's own local in a comprehension) × declaration. A lambda cannot declare: its crossing
/// <c>out</c> / <c>ref</c> is SPY0621 whatever its function declares. A comprehension is no function (R-QS): its store is its
/// containing function's, so the declaration there decides, and over that function's own local it writes it (<c>2 15</c>).
/// An inline declaration never crosses (D8, O2): over an outer name every spelling prints what <c>out let x</c> prints; in a
/// comprehension whose containing function declared the name it is a declared name's binder target (SPY0623, R-MI, O1).</item>
/// <item><b>Import</b>: two files. The import form ({from, star, alias}) × the imported kind (<c>N6ImportedTargets</c>' keys) ×
/// the store form (axis 13's spellings) × declaration. A declared store over an imported variable writes the source module's
/// variable (Q3), so the source module's own reader prints the written value: python leaves the source alone there, which is
/// <c>docs/deviations.yaml</c>'s <c>global-import-writes-source</c>, and this matrix holds Sharpy's side of it.</item>
/// </list>
/// Python 3.15.2 was run on twins of the must-run shapes (<c>??=</c> as <c>x = v if x is None else x</c> under <c>global</c> and
/// <c>nonlocal</c>; an argument store in a comprehension as the walrus <c>(x := 15)</c>, which binds the containing function's
/// name, over its own local and under <c>global</c> / <c>nonlocal</c>; a lambda's as the walrus, which binds the lambda's own;
/// <c>global</c> over <c>from lib import x as y</c>): each prints the value the cell expects, the import's source read excepted
/// (python's reader prints 5, the deviation row).
/// </summary>
public partial class StoreTargetMatrixTests
{
    // ── Shared spelling ──

    private static string N6Join(IEnumerable<string> lines) => string.Join("\n", lines) + "\n";

    private static string N6Main(IEnumerable<string> statements)
        => "\ndef main() -> None:\n" + string.Concat(statements.Select(s => "    " + s + "\n"));

    private static IEnumerable<string> N6Indent(IEnumerable<string> lines, int by = 4)
        => lines.Select(l => new string(' ', by) + l);

    /// <summary>The callees an argument store calls: <c>f0</c> writes 15, <c>r0</c> adds one to what it is handed.</summary>
    private static readonly string[] N6ArgumentCallees =
    {
        "def f0(v: out int) -> bool:", "    v = 15", "    return True",
        "def r0(v: ref int) -> bool:", "    v = v + 1", "    return True",
    };

    /// <summary>What a matrix cell must do: print <see cref="Output"/>, or be refused with <see cref="Code"/>.</summary>
    public sealed record N6Expectation(string? Output, string? Code)
    {
        public static N6Expectation Runs(params object[] lines) => new(string.Join("\n", lines), null);

        public static N6Expectation Refused(string code) => new(null, code);

        public override string ToString() => Code ?? $"prints '{Output!.Replace("\n", " ", StringComparison.Ordinal)}'";
    }

    private void AssertN6(string id, ExecutionResult result, N6Expectation expected, string program)
    {
        var diagnostics = string.Join("\n", result.RawDiagnostics.Select(d => $"{d.Code}: {d.Message}"));
        result.RawDiagnostics.Should().NotContain(d => d.Code == "SPY0908", $"{id}: an ICE is never the refusing party\n{program}\n{diagnostics}");
        if (expected.Code == null)
        {
            result.Success.Should().BeTrue($"{id} must run and print '{expected.Output}'\n{program}\n{diagnostics}\n{result.StandardError}");
            result.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd().Should().Be(expected.Output, $"{id}\n{program}");
        }
        else
        {
            result.Success.Should().BeFalse($"{id} must be refused with {expected.Code}\n{program}\nstdout: {result.StandardOutput}");
            result.RawDiagnostics.Should().Contain(d => d.Code == expected.Code, $"{id} is refused with {expected.Code}\n{program}\n{diagnostics}");
        }
    }

    // ================================================================
    // ??= × body × target × declaration
    // ================================================================

    /// <summary>The <c>??=</c> targets: N6's writable bindings (the module variable and property, an enclosing function's local)
    /// and one of each refusing kind beside them (a constant, SPY0225; a def, SPY0622: R-KY).</summary>
    public enum CoalesceTarget
    {
        ModuleVar,
        ModuleProperty,
        EnclosingLocal,
        ModuleConst,
        ModuleDef,
    }

    /// <summary>Every statement body axis 13 stores from: <c>StoreBodies</c>' statement bodies that hold a plain store.</summary>
    private static IReadOnlyList<ReadPosition> N6StatementBodies() =>
        NameResolutionRosters.StoreBodies
            .Where(e => Harness.IsStatementBody(e.Key) && e.Value.Image.Contains(StoreForm.Assign))
            .Select(e => e.Key)
            .OrderBy(p => p)
            .ToList();

    internal sealed record CoalesceCell(string Id, string Program, N6Expectation Expected);

    internal static CoalesceCell BuildCoalesceCell(ReadPosition body, CoalesceTarget target, bool declared)
    {
        var id = $"coalesce/{body}/{target}/{(declared ? "declared" : "no-decl")}";
        var module = new List<string>();
        var stmts = new List<string>();
        var later = new List<string>();
        N6Expectation expected;
        if (target == CoalesceTarget.EnclosingLocal)
        {
            // The body holds the local; a nested def `k` stores it, as axis 13's enclosing cells do.
            stmts.AddRange(new[] { "x: int | None = None", "def k() -> None:" });
            if (declared)
                stmts.Add("    nonlocal x");
            stmts.AddRange(new[] { "    x ??= 15", "    print(x)", "k()", "print(x)" });
            expected = declared ? N6Expectation.Runs(15, 15) : N6Expectation.Refused("SPY0621");
        }
        else
        {
            module.AddRange(target switch
            {
                CoalesceTarget.ModuleVar => new[] { "x: int | None = None" },
                CoalesceTarget.ModuleProperty => new[] { "property x: int | None = None" },
                CoalesceTarget.ModuleConst => new[] { "const x: int | None = None" },
                CoalesceTarget.ModuleDef => new[] { "def x() -> int | None:", "    return None" },
                _ => throw new ArgumentOutOfRangeException(nameof(target)),
            });
            if (declared)
                stmts.Add("global x");
            stmts.AddRange(new[] { "x ??= 15", "print(x)" });
            later.Add("print(x)");
            expected = target switch
            {
                CoalesceTarget.ModuleConst => N6Expectation.Refused("SPY0225"),
                CoalesceTarget.ModuleDef => N6Expectation.Refused("SPY0622"),
                _ => declared ? N6Expectation.Runs(15, 15) : N6Expectation.Refused("SPY0621"),
            };
        }

        var (lines, call) = Harness.Host(body, stmts);
        var program = N6Join(module.Concat(lines)) + N6Main(call.Concat(later));
        return new CoalesceCell(id, program, expected);
    }

    internal static IEnumerable<CoalesceCell> CoalesceCells() =>
        from body in N6StatementBodies()
        from target in Enum.GetValues<CoalesceTarget>()
        from declared in new[] { false, true }
        select BuildCoalesceCell(body, target, declared);

    public static TheoryData<string> CoalesceCellIds()
    {
        var data = new TheoryData<string>();
        foreach (var cell in CoalesceCells())
            data.Add(cell.Id);
        return data;
    }

    /// <summary>
    /// <c>??=</c> is a bare store like the other four (D3): from every body, refused undeclared (SPY0621) and written declared, over the
    /// module variable, the module property and an enclosing local; over a constant SPY0225 and over a def SPY0622, either way.
    /// Mutation M4a (plan-074752): <c>??=</c> taken off the seam in <c>CheckAssignment</c> turns its undeclared cells to running.
    /// </summary>
    [Theory]
    [MemberData(nameof(CoalesceCellIds))]
    public void N6Coalesce_ProductCell_IsTheRule(string id)
    {
        var cell = CoalesceCells().Single(c => c.Id == id);
        AssertN6(id, CompileAndExecute(cell.Program), cell.Expected, cell.Program);
    }

    // ================================================================
    // Argument stores and inline out declarations × nesting × outer × declaration
    // ================================================================

    /// <summary>Where the store sits: a stored lambda's expression, or a list comprehension's element. The image of
    /// <c>N6ArgumentStoreNestings</c>' out values.</summary>
    public enum ArgumentNesting
    {
        Lambda,
        Comprehension,
    }

    /// <summary>The binding the stored name has outside the store: a module variable, an enclosing function's local or parameter
    /// (A11's parameter axis), or the containing function's own local (in a comprehension, the same function's: R-QS).</summary>
    public enum ArgumentOuter
    {
        ModuleVar,
        EnclosingLocal,
        EnclosingParameter,
        OwnLocal,
    }

    /// <summary>The spellings: the argument stores of <c>N6ArgumentStoreForms</c> and the inline declarations of
    /// <c>N6InlineOutSpellings</c>, by the rosters' names.</summary>
    private static IReadOnlyList<string> ArgumentSpellings() =>
        NameResolutionRosters.N6ArgumentStoreForms.OrderBy(e => e.Key).SelectMany(e => e.Value.Image)
            .Concat(NameResolutionRosters.N6InlineOutSpellings.Values.SelectMany(e => e.Image))
            .ToList();

    private static bool IsInlineSpelling(string spelling) => spelling.StartsWith("Out", StringComparison.Ordinal) && spelling != "OutArg";

    private static string ArgumentText(string spelling) => spelling switch
    {
        "OutArg" => "f0(out x)",
        "RefArg" => "r0(ref x)",
        "OutTyped" => "f0(out x: int)",
        "OutAuto" => "f0(out x: auto)",
        "OutLet" => "f0(out let x)",
        "OutLetTyped" => "f0(out let x: int)",
        "OutLetAuto" => "f0(out let x: auto)",
        _ => throw new ArgumentOutOfRangeException(nameof(spelling), spelling, "a spelling the rosters name and this matrix has no text for"),
    };

    /// <summary>Why a (nesting, outer, declaration) triple has no cell, or null.</summary>
    internal static string? ArgumentCellExclusion(ArgumentNesting nesting, ArgumentOuter outer, bool declared)
    {
        if (nesting == ArgumentNesting.Lambda && outer == ArgumentOuter.OwnLocal)
            return "a lambda is a function: the binding outside it is its function's local, the EnclosingLocal cell";
        if (declared && outer == ArgumentOuter.OwnLocal)
            return "the containing function's own local takes no declaration: the name is its own";
        if (declared && nesting == ArgumentNesting.Lambda && outer != ArgumentOuter.ModuleVar)
            return "a lambda cannot declare, and its function declaring `nonlocal` over its own binding declares nothing for the lambda";
        return null;
    }

    internal sealed record ArgumentCell(string Id, string Program, N6Expectation Expected);

    internal static ArgumentCell BuildArgumentCell(string spelling, ArgumentNesting nesting, ArgumentOuter outer, bool declared)
    {
        var id = $"argument/{spelling}/{nesting}/{outer}/{(declared ? "declared" : "no-decl")}";
        var store = ArgumentText(spelling);
        var use = nesting == ArgumentNesting.Lambda
            ? new[] { $"h: () -> bool = lambda: {store}", "b0: bool = h()" }
            : new[] { $"v0: list[bool] = [{store} for i0 in range(1)]" };
        bool reads = spelling == "RefArg";
        int written = reads ? 3 : 15;
        var module = new List<string>(N6ArgumentCallees);
        var fn = new List<string>();
        var main = new List<string>();
        switch (outer)
        {
            case ArgumentOuter.ModuleVar:
                module.Add("x: int = 2");
                fn.Add("def f() -> None:");
                if (declared)
                    fn.Add("    global x");
                fn.AddRange(N6Indent(use));
                fn.Add("    print(x)");
                main.AddRange(new[] { "f()", "print(x)" });
                break;
            case ArgumentOuter.EnclosingLocal:
            case ArgumentOuter.EnclosingParameter:
                var inner = new List<string>();
                if (nesting == ArgumentNesting.Comprehension)
                {
                    // The comprehension is in a nested def `k`, which crosses to f's binding (and declares it).
                    inner.Add("def k() -> None:");
                    if (declared)
                        inner.Add("    nonlocal x");
                    inner.AddRange(N6Indent(use));
                    inner.Add("    print(x)");
                    inner.Add("k()");
                }
                else
                {
                    // The lambda crosses to f's binding itself.
                    inner.AddRange(use);
                    inner.Add("print(x)");
                }
                fn.Add(outer == ArgumentOuter.EnclosingParameter ? "def f(x: int) -> None:" : "def f() -> None:");
                if (outer == ArgumentOuter.EnclosingLocal)
                    fn.Add("    x: int = 2");
                fn.AddRange(N6Indent(inner));
                fn.Add("    print(x)");
                main.Add(outer == ArgumentOuter.EnclosingParameter ? "f(2)" : "f()");
                break;
            case ArgumentOuter.OwnLocal:
                fn.AddRange(new[] { "def f() -> None:", "    x: int = 2", "    print(x)" });
                fn.AddRange(N6Indent(use));
                fn.Add("    print(x)");
                main.Add("f()");
                break;
        }

        N6Expectation expected;
        if (IsInlineSpelling(spelling) && declared && nesting == ArgumentNesting.Comprehension)
        {
            // R-MI, O1: the comprehension's store is its containing function's (R-QS), and that function declared the name, so the
            // inline declaration's target is a declared name, which a construct that binds a fresh name may not take (SPY0623). In a
            // lambda the declaration is its function's, not the lambda's: the lambda's inline declaration stays fresh (below).
            expected = N6Expectation.Refused("SPY0623");
        }
        else if (IsInlineSpelling(spelling))
        {
            // D8: an inline declaration binds a fresh local where it sits, and never reaches an outer binding: the outer prints its own 2
            // after the store, in the lambda (its own function) and the comprehension (its containing function's, R-QS) alike, and
            // over the containing function's own local only the spellings with no `let` rebind it (the same-function predecessor).
            expected = outer == ArgumentOuter.OwnLocal
                ? N6Expectation.Runs(2, spelling.StartsWith("OutLet", StringComparison.Ordinal) ? 2 : 15)
                : N6Expectation.Runs(2, 2);
        }
        else if (outer == ArgumentOuter.OwnLocal)
        {
            // A comprehension's store is its containing function's (R-QS): over that function's own local it writes it.
            expected = N6Expectation.Runs(2, written);
        }
        else if (nesting == ArgumentNesting.Lambda || !declared)
        {
            // A lambda cannot declare (D3): its crossing `out` / `ref` is always SPY0621; a comprehension's undeclared one is N6's too.
            expected = N6Expectation.Refused("SPY0621");
        }
        else
        {
            expected = N6Expectation.Runs(written, written);
        }

        var program = N6Join(module.Concat(fn)) + N6Main(main);
        return new ArgumentCell(id, program, expected);
    }

    internal static IEnumerable<ArgumentCell> ArgumentCells() =>
        from spelling in ArgumentSpellings()
        from nesting in Enum.GetValues<ArgumentNesting>()
        from outer in Enum.GetValues<ArgumentOuter>()
        from declared in new[] { false, true }
        where ArgumentCellExclusion(nesting, outer, declared) == null
        select BuildArgumentCell(spelling, nesting, outer, declared);

    public static TheoryData<string> ArgumentCellIds()
    {
        var data = new TheoryData<string>();
        foreach (var cell in ArgumentCells())
            data.Add(cell.Id);
        return data;
    }

    /// <summary>
    /// An <c>out</c> / <c>ref</c> argument is a store (Q2) and an inline <c>out</c> declaration a fresh local (D8, O2), in a lambda and in a
    /// comprehension as in a statement. Mutation M11 (plan-074752): an inline <c>out x: T</c> / <c>out x: auto</c> keeping the outer
    /// predecessor (<c>CheckModifiedArgument</c>'s lookup searching the parents) turns the inline cells over an outer name red; the
    /// same-function rebind (<c>control_flow/inline_out_sibling_1560</c>) is the positive control and stays green.
    /// </summary>
    [Theory]
    [MemberData(nameof(ArgumentCellIds))]
    public void N6ArgumentStore_ProductCell_IsTheRule(string id)
    {
        var cell = ArgumentCells().Single(c => c.Id == id);
        AssertN6(id, CompileAndExecute(cell.Program), cell.Expected, cell.Program);
    }

    // ================================================================
    // The import target across two files
    // ================================================================

    /// <summary>How the store's module binds the source module's name.</summary>
    public enum ImportForm
    {
        /// <summary><c>from lib import x</c>; for the module's own name, <c>import lib</c>.</summary>
        From,

        /// <summary><c>from lib import *</c>.</summary>
        Star,

        /// <summary><c>from lib import x as y</c>; for the module's own name, <c>import lib as y</c>.</summary>
        Alias,
    }

    /// <summary>Why an (import form, kind) pair has no cell, or null.</summary>
    internal static string? ImportCellExclusion(ImportForm form, string kind) =>
        form == ImportForm.Star && kind == NameResolutionRosters.ImportedModuleKey
            ? "a star import binds the source module's names, never the module's own name"
            : null;

    /// <summary>The source module's declaration of <c>x</c>, by <c>N6ImportedTargets</c>' key, and the verdict a store to it owes.</summary>
    private static (string[] Lib, bool Writable) ImportedKind(string kind) => kind switch
    {
        nameof(BindingKind.ModuleVar) => (new[] { "x: int = 5" }, true),
        nameof(BindingKind.ModuleLiteralConst) => (new[] { "const x: int = 5" }, false),
        nameof(BindingKind.ModuleComputedConst) => (new[] { "def five() -> int:", "    return 5", "const x: int = five()" }, false),
        nameof(BindingKind.ModuleProperty) => (new[] { "property x: int = 5" }, true),
        nameof(BindingKind.ModuleDef) => (new[] { "def x() -> int:", "    return 5" }, false),
        nameof(BindingKind.ModuleClass) => (new[] { "class x:", "    v: int = 5" }, false),
        nameof(BindingKind.ModuleStruct) => (new[] { "struct x:", "    v: int = 5" }, false),
        nameof(BindingKind.ModuleEnum) => (new[] { "enum x:", "    RED = 5" }, false),
        nameof(BindingKind.ModuleUnion) => (new[] { "union x:", "    case V(f: int)", "    case L()" }, false),
        nameof(BindingKind.ModuleInterface) => (new[] { "interface x:", "    def m(self) -> int: ..." }, false),
        nameof(BindingKind.ModuleTypeAlias) => (new[] { "class Tgt:", "    v: int = 5", "type x = Tgt" }, false),
        NameResolutionRosters.ImportedModuleKey => (Array.Empty<string>(), false),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "a key of N6ImportedTargets this matrix has no declaration for"),
    };

    /// <summary>Axis 13's store spellings, by the rosters' names: <c>N6StoreForms</c>' image, then <c>N6ArgumentStoreForms</c>'.</summary>
    private static IReadOnlyList<string> ImportStoreSpellings() =>
        NameResolutionRosters.N6StoreForms.Values.SelectMany(e => e.Image)
            .Concat(NameResolutionRosters.N6ArgumentStoreForms.OrderBy(e => e.Key).SelectMany(e => e.Value.Image))
            .ToList();

    private static string ImportStoreText(string spelling, string n) => spelling switch
    {
        "Assign" => $"{n} = 15",
        "Augmented" => $"{n} += 1",
        "Walrus" => $"({n} := 15)",
        "TupleLeaf" => $"{n}, t0 = 15, 0",
        "StarHead" => $"{n}, *t0 = [15, 0]",
        "OutArg" => $"f0(out {n})",
        "RefArg" => $"r0(ref {n})",
        _ => throw new ArgumentOutOfRangeException(nameof(spelling), spelling, "a spelling the rosters name and this matrix has no text for"),
    };

    internal sealed record ImportCell(string Id, string Main, string Lib, N6Expectation Expected);

    internal static ImportCell BuildImportCell(ImportForm form, string kind, string spelling, bool declared)
    {
        var id = $"import/{form}/{kind}/{spelling}/{(declared ? "global" : "no-decl")}";
        var module = kind == NameResolutionRosters.ImportedModuleKey;
        var (decl, writable) = ImportedKind(kind);
        var name = form == ImportForm.Alias ? "y" : module ? "lib" : "x";
        var lib = N6Join(decl.Concat(new[] { "def read_x() -> int:", writable ? "    return x" : "    return 5" }));
        var imports = form switch
        {
            ImportForm.From when module => new[] { "import lib", "from lib import read_x" },
            ImportForm.Alias when module => new[] { "import lib as y", "from lib import read_x" },
            ImportForm.From => new[] { "from lib import x", "from lib import read_x" },
            ImportForm.Alias => new[] { "from lib import x as y", "from lib import read_x" },
            ImportForm.Star => new[] { "from lib import *" },
            _ => throw new ArgumentOutOfRangeException(nameof(form)),
        };
        var fn = new List<string> { "def f() -> None:" };
        if (declared)
            fn.Add($"    global {name}");
        fn.Add("    " + ImportStoreText(spelling, name));
        fn.Add(writable ? $"    print({name})" : "    pass");
        var main = new List<string> { "f()" };
        if (writable)
            main.AddRange(new[] { $"print({name})", "print(read_x())" });
        var program = N6Join(imports.Concat(N6ArgumentCallees).Concat(fn)) + N6Main(main);

        bool argument = spelling is "OutArg" or "RefArg";
        int written = spelling is "Augmented" or "RefArg" ? 6 : 15;
        N6Expectation expected = kind switch
        {
            // A variable is N6's: refused undeclared, and declared it writes the source module's variable (Q3), which lib's reader prints.
            nameof(BindingKind.ModuleVar) => declared ? N6Expectation.Runs(written, written, written) : N6Expectation.Refused("SPY0621"),
            // A property is a module binding (N7), and as an `out` / `ref` argument no variable (SPY0389, D3).
            nameof(BindingKind.ModuleProperty) => argument ? N6Expectation.Refused("SPY0389")
                : declared ? N6Expectation.Runs(written, written, written) : N6Expectation.Refused("SPY0621"),
            // A constant is never written (D2: SPY0225, declared too); undeclared as an argument it is no variable (SPY0389).
            nameof(BindingKind.ModuleLiteralConst) or nameof(BindingKind.ModuleComputedConst) =>
                N6Expectation.Refused(!declared && argument ? "SPY0389" : "SPY0225"),
            // A def, a type, an alias or the module's own name is no variable (D4, R-KY).
            _ => N6Expectation.Refused("SPY0622"),
        };
        return new ImportCell(id, program, lib, expected);
    }

    internal static IEnumerable<ImportCell> ImportCells() =>
        from form in Enum.GetValues<ImportForm>()
        from kind in NameResolutionRosters.N6ImportedTargets.Keys
        where ImportCellExclusion(form, kind) == null
        from spelling in ImportStoreSpellings()
        from declared in new[] { false, true }
        select BuildImportCell(form, kind, spelling, declared);

    public static TheoryData<string> ImportCellIds()
    {
        var data = new TheoryData<string>();
        foreach (var cell in ImportCells())
            data.Add(cell.Id);
        return data;
    }

    /// <summary>
    /// A store over an imported name, two files: the kind decides, as from the module that declares it, and a declared store over a
    /// variable or property writes the source module's binding (Q3), which the source module's own reader then prints. Mutation M4b
    /// (plan-074752): the import's store target spelled bare in <c>StoreTargetName</c> turns the declared variable cells CS0103.
    /// </summary>
    [Theory]
    [MemberData(nameof(ImportCellIds))]
    public void N6ImportStore_ProductCell_IsTheRule(string id)
    {
        var cell = ImportCells().Single(c => c.Id == id);
        var result = RunN6TwoFiles(cell.Main, cell.Lib);
        var program = cell.Main + "\n# lib.spy\n" + cell.Lib;
        if (ImportKnownRed(id) is not { } finding)
        {
            AssertN6(id, result, cell.Expected, program);
            return;
        }

        // A known-red cell must still fail its rule; the moment it holds, this fails so the entry is drained.
        try
        {
            AssertN6(id, result, cell.Expected, program);
        }
        catch (Xunit.Sdk.XunitException)
        {
            return;
        }

        Assert.Fail($"[{id}] now holds: {finding} is fixed for this cell, delete its ImportKnownRed entry.");
    }

    /// <summary>
    /// The import cells red for a production defect, each with the finding it is held for. An aliased import of a type alias
    /// (<c>from lib import x as y</c>, <c>type x = Tgt</c>) binds no module symbol: undeclared the store runs as a fresh local and
    /// declared it is SPY0623 ("names no module binding"), where the unaliased and star imports, and the alias of every other
    /// non-variable kind, are SPY0622 (R-KY). The import binder's (<c>ImportResolver.CreateReExportSymbol</c> does not rename a
    /// <c>TypeAliasSymbol</c> to its <c>as</c> name, so the import binds <c>x</c>): a cell of class tracker #2402, out of N6's contract.
    /// </summary>
    private static string? ImportKnownRed(string id) =>
        id.StartsWith("import/Alias/ModuleTypeAlias/", StringComparison.Ordinal)
            ? "#2402 (an aliased import of a type alias binds the source name, not its `as` name)"
            : null;

    private ExecutionResult RunN6TwoFiles(string main, string lib)
    {
        var dir = Path.Combine(Path.GetTempPath(), $"sharpy_n6_{Guid.NewGuid():N}");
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

    // ================================================================
    // Totality
    // ================================================================

    /// <summary>
    /// The three products are total over their axes, each axis the image of its roster, anchored to literal counts: <c>??=</c> 11 bodies × 5
    /// targets × 2; the argument product 7 spellings × (lambda 3 + comprehension 4 undeclared, lambda 1 + comprehension 3 declared); the
    /// import product (3 forms × 12 kinds − the star import of the module's own name) × 7 spellings × 2. Every cell id is distinct,
    /// and the refusals by code are literals.
    /// </summary>
    [Fact]
    public void N6StoreMatrix_IsTotalOverItsAxes()
    {
        N6StatementBodies().Should().HaveCount(11, "a measured literal: roster 4's statement bodies");
        ArgumentSpellings().Should().Equal("RefArg", "OutArg", "OutTyped", "OutAuto", "OutLet", "OutLetTyped", "OutLetAuto");
        ImportStoreSpellings().Should().Equal("Assign", "Augmented", "Walrus", "TupleLeaf", "StarHead", "RefArg", "OutArg");
        NameResolutionRosters.N6ImportedTargets.Keys.Should().HaveCount(12, "a measured literal: N6ImportedTargets' keys, every one generated here");
        NameResolutionRosters.N6StoreForms.Where(e => e.Value.Excluded != null).Select(e => e.Key).Should().Equal(new[] { "CoalesceAssign" },
            "the bare-store form the differential leaves to this matrix");

        var coalesce = CoalesceCells().ToList();
        var argument = ArgumentCells().ToList();
        var import = ImportCells().ToList();
        coalesce.Should().HaveCount(11 * 5 * 2);
        argument.Should().HaveCount(7 * (3 + 4 + 1 + 3));
        import.Should().HaveCount((3 * 12 - 1) * 7 * 2);
        var ids = coalesce.Select(c => c.Id).Concat(argument.Select(c => c.Id)).Concat(import.Select(c => c.Id)).ToList();
        ids.Should().OnlyHaveUniqueItems();

        // The refusals by code, literals: the undeclared crossing stores are SPY0621 and no declared store is.
        coalesce.Count(c => c.Expected.Code == "SPY0621").Should().Be(11 * 3);
        argument.Count(c => c.Expected.Code == "SPY0621").Should().Be(2 * (3 + 3 + 1));
        argument.Count(c => c.Expected.Code == "SPY0623").Should().Be(5 * 3, "the inline declarations under the comprehension's containing declaration");
        import.Count(c => ImportKnownRed(c.Id) != null).Should().Be(7 * 2, "the known-red cells: the aliased type alias");
        import.Count(c => c.Expected.Code == "SPY0621").Should().Be(3 * 7 + 3 * 5);
        import.Count(c => c.Expected.Code == null).Should().Be(3 * 7 + 3 * 5);
    }
}
