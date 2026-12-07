using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Tests.Properties.Differential;
using Sharpy.TestInfrastructure.Oracles;
using Xunit;

namespace Sharpy.Compiler.Tests.Conformance;

/// <summary>What the python twin of a cell is predicted to do (D2): computed from the axes, never read back from python.</summary>
public enum PyKind
{
    Ran,
    NameError,
    UnboundLocalError,
    OtherError,
    SyntaxError,
    TimedOut,
}

/// <summary>A python outcome. <see cref="Value"/> is the stdout for <see cref="PyKind.Ran"/>, the name for the two name
/// errors and the exception type for <see cref="PyKind.OtherError"/>.</summary>
internal sealed record PyOutcome(PyKind Kind, string Value)
{
    public static PyOutcome Ran(object stdout) => new(PyKind.Ran, Convert.ToString(stdout, CultureInfo.InvariantCulture)!);
    public static PyOutcome Name(string name) => new(PyKind.NameError, name);
    public static PyOutcome Unbound(string name) => new(PyKind.UnboundLocalError, name);
    public static PyOutcome Other(string type) => new(PyKind.OtherError, type);
    public override string ToString() => $"{Kind}({Value})";
}

/// <summary>The Sharpy tag of a cell (D2's table). Set by <c>Expect</c>, never per cell.</summary>
internal enum SharpyTag
{
    MustRun,
    MustRefuse,
    MustRefuseOrThrow,
    MayRefuse,
    Unruled,
}

internal enum Family
{
    Read,
    Store,
    TypeMember,
    Local,
    Seed,
}

/// <summary>The Sharpy outcome classes of D2.</summary>
internal enum SharpyKind
{
    Ran,
    Refused,
    Ice,
    RuntimeThrow,
    TimedOut,
    Harness,
}

/// <summary>The verdict classes of D2. Red = FalseRefusal, SilentWrong, RuntimeThrow, Ice when not allowlisted.</summary>
internal enum VerdictClass
{
    Match,
    RefuseOk,
    Unruled,
    FalseRefusal,
    SilentWrong,
    RuntimeThrow,
    Ice,
    GeneratorBug,
    Harness,
}

/// <summary>One generated cell: one Sharpy program, its twin (rendered from the source) and both predictions.</summary>
internal sealed record NameCell
{
    private readonly string? _id;

    /// <summary>The cell's id. A generated cell's is its <see cref="Key"/>'s text; a fact's literal cell sets it alone.</summary>
    public string Id
    {
        get => _id ?? Key?.Text ?? throw new InvalidOperationException("a cell carries an id or a key");
        init => _id = value;
    }

    /// <summary>The values the generator built the id from, each with its type: what the rule table's key axes read
    /// (<c>NameResolutionDifferentialTests.RuleTableAxes</c>), so no axis is read back from the id's text.</summary>
    public CellKey? Key { get; init; }
    public required Family Family { get; init; }
    public required string Source { get; init; }
    public required SharpyTag Tag { get; init; }

    /// <summary>The stdout a <see cref="SharpyTag.MustRun"/> cell must print.</summary>
    public string? Model { get; init; }
    public required PyOutcome Python { get; init; }

    /// <summary>The rule the tag cites (N1…N7, S1…S3, R-Y, R-KG, …).</summary>
    public required string Rule { get; init; }

    /// <summary>A <c>docs/deviations.yaml</c> row id when the python prediction differs from the model by design.</summary>
    public string? Deviation { get; init; }

    // Axes the closed-set assertions and the roster-fed assertions read.
    public BindingKind Target { get; init; } = BindingKind.None;
    public BindingKind Outer { get; init; } = BindingKind.None;
    public ReadPosition? Position { get; init; }
    public StoreForm? Form { get; init; }
    public LocalTarget? Construct { get; init; }
    public string? Shape { get; init; }

    /// <summary>Set by the type-position cells: which value of roster 6 this cell feeds (D3.c).</summary>
    public TypePosition? TypeAt { get; init; }

    /// <summary>Set by SEED cells: the error codes the refusal may carry, from the seed table (a seed's rule names none).</summary>
    public IReadOnlySet<string>? SeedRefusalCodes { get; init; }

    /// <summary>The Sharpy source the twin renders from when python has no spelling of the construct (a module accessor).</summary>
    public string? TwinSource { get; init; }

    /// <summary>Set by the generator on a cell whose source carries a Stdlib import (D2.9), never read back from the source.
    /// Every other cell compiles against Sharpy.Core alone.</summary>
    public bool NeedsStdlib { get; init; }

    /// <summary>Set by SEED cells: the table's issue cite for a red.</summary>
    public string? SeedCite { get; init; }

    /// <summary>Set by LOCAL cells: when the read happens against the binding (axis 4).</summary>
    public ReadTimings? Timing { get; init; }

    /// <summary>Set by READ cells that name a declaring class: how that class relates to the reader's (axis 10).</summary>
    public DeclaringRelation? Relation { get; init; }

    /// <summary>Set by the declaration cells: which of N6's shapes this cell spells (axis 12).</summary>
    public DeclarationShapes? Declaration { get; init; }

    /// <summary>The python text itself, for the one program whose meaning the renderer's annotation row would change: <c>global x</c> then
    /// <c>x: int = 3</c> is python's SyntaxError and <c>x = 3</c> is not (D2.12).</summary>
    public string? RawPythonTwin { get; init; }

    /// <summary>P77b's generated axes: <c>axis: value × value</c>, the key <see cref="NameResolutionDifferentialTests"/>' fed check
    /// computes from the axis's roster, so a roster value the generator owes a cell cannot go missing without a red.</summary>
    public string? AxisCell { get; init; }

    /// <summary>The inventory's python verdict, compared in the runner's normal form instead of <see cref="Python"/>.</summary>
    public string? SeedPythonVerdict { get; init; }
}

public partial class NameResolutionDifferentialTests
{
    private const int SharpyExecTimeoutMs = 12_000;
    private const int PythonBatchTimeoutMs = 3_600_000;
    private const string AllowlistFileName = "name-resolution-differential-allowlist.txt";
    internal const string StrideEnv = "NAME_RES_DIFF_LIMIT";

    /// <summary>D3's budget: the pool's size, with the wall as its other half: 1000 s uncached on a dev machine (the owner's answer of 2026-12-04,
    /// #2424 comment 7422935752: "Raise to 1000 s (Recommended)"; it was 840 s), measured by hand and enforced by no test.</summary>
    private const int CellBudget = 16224;

    /// <summary>Edit-loop only: a JSON file of Sharpy arm results keyed by source hash. A run that reads it prints the
    /// CACHED banner and is never a gate: a cached verdict cannot see a compiler change.</summary>
    internal const string CacheEnv = "NAME_RES_DIFF_SHARPY_CACHE";

    /// <summary>D2's ICE set: any of these in <c>RawDiagnostics</c> is an internal failure, never a refusal.</summary>
    internal static readonly HashSet<string> IceCodes = new(StringComparer.Ordinal)
    {
        "SPY0904", "SPY0906", "SPY0907", "SPY0908", "SPY0909", "SPY0510",
    };

    /// <summary>Infrastructure failures: the harness could not judge the program. SPY0901 is cancellation-only and
    /// SPY0912 is formatter-only; neither can surface under <c>CompileAndExecute</c>.</summary>
    private static readonly HashSet<string> InfrastructureCodes = new(StringComparer.Ordinal)
    {
        "SPY0902", "SPY0903", "SPY0910", "SPY0911", "SPY0913",
    };

    /// <summary>Summary rows that never classify: SPY0905 sits beside real errors, SPY0900 is the REPL's.</summary>
    private static readonly HashSet<string> IgnoredCodes = new(StringComparer.Ordinal) { "SPY0905", "SPY0900" };

    private static readonly Regex NameErrorLine = new(@"^NameError: name '(\w+)' is not defined", RegexOptions.CultureInvariant);
    private static readonly Regex FreeVariableLine = new(@"^NameError: cannot access free variable '(\w+)'", RegexOptions.CultureInvariant);
    private static readonly Regex UnboundLine = new(@"^UnboundLocalError: cannot access local variable '(\w+)'", RegexOptions.CultureInvariant);
    private static readonly Regex ExceptionTypeLine = new(@"^([A-Za-z_][\w.]*)(?::|$)", RegexOptions.CultureInvariant);
    private static readonly Regex IssueCite = new(@"#\d+", RegexOptions.CultureInvariant);

    /// <summary>What the Sharpy arm observed, the only input of <see cref="ClassifySharpy"/>. It is plain data so an edit
    /// loop can cache it (<see cref="CacheEnv"/>); the classifier still runs over it on every run.</summary>
    internal sealed record SharpyRun(
        bool Success,
        int? ExitCode,
        bool ThrewInHarness,
        bool TimedOut,
        string Stdout,
        string Stderr,
        IReadOnlyList<string> ErrorCodes,
        IReadOnlyList<string> AllCodes,
        string? CsCode);

    /// <summary>D2's Sharpy outcome: reads codes AND the exit path. A run-time throw is read positively from
    /// <c>ExitCode</c> and any other combination is Harness, never a verdict.</summary>
    internal static SharpyKind ClassifySharpy(SharpyRun run)
    {
        if (run.TimedOut)
            return SharpyKind.TimedOut;
        if (run.ThrewInHarness || run.AllCodes.Any(IceCodes.Contains))
            return SharpyKind.Ice;
        if (run.AllCodes.Any(InfrastructureCodes.Contains))
            return SharpyKind.Harness;
        if (run.ErrorCodes.Any(c => !IgnoredCodes.Contains(c)))
            return SharpyKind.Refused;
        if (run.ExitCode == 0 && run.Success)
            return SharpyKind.Ran;
        if (run.ExitCode is int code && code != 0)
            return SharpyKind.RuntimeThrow;
        return SharpyKind.Harness;
    }

    /// <summary>D2's python outcome: kind and name from the LAST stderr line, prefix-anchored because python 3.12
    /// appends a <c>Did you mean</c> suggestion to the same line.</summary>
    internal static PyOutcome ClassifyPython(PyResult result)
    {
        if (result.TimedOut)
            return new PyOutcome(PyKind.TimedOut, "");
        if (result.SyntaxError)
            return new PyOutcome(PyKind.SyntaxError, LastLine(result.Stderr));
        if (result.Ok)
            return PyOutcome.Ran(Normalize(result.Stdout));

        var last = LastLine(result.Stderr);
        var match = NameErrorLine.Match(last);
        if (match.Success)
            return PyOutcome.Name(match.Groups[1].Value);
        match = FreeVariableLine.Match(last);
        if (match.Success)
            return PyOutcome.Name(match.Groups[1].Value);
        match = UnboundLine.Match(last);
        if (match.Success)
            return PyOutcome.Unbound(match.Groups[1].Value);
        match = ExceptionTypeLine.Match(last);
        return PyOutcome.Other(match.Success ? match.Groups[1].Value : last);
    }

    private static string LastLine(string text)
        => text.Split('\n').Select(l => l.TrimEnd()).LastOrDefault(l => l.Length > 0) ?? "";

    internal static string Normalize(string stdout)
        => string.Join("\n", stdout.Replace("\r\n", "\n").TrimEnd().Split('\n').Select(l => l.TrimEnd()));

    /// <summary>D2's table: tag × Sharpy outcome → verdict class, the python control already passed.</summary>
    internal static VerdictClass Judge(NameCell cell, SharpyKind kind, string stdout)
    {
        if (kind is SharpyKind.TimedOut or SharpyKind.Harness)
            return VerdictClass.Harness;
        if (kind == SharpyKind.Ice)
            return VerdictClass.Ice;

        switch (cell.Tag)
        {
            case SharpyTag.Unruled:
                // The question is what the program should mean, and no answer to it is an uncaught CLR exception.
                return kind == SharpyKind.RuntimeThrow ? VerdictClass.RuntimeThrow : VerdictClass.Unruled;
            case SharpyTag.MustRun:
                return kind switch
                {
                    SharpyKind.Ran => Normalize(stdout) == cell.Model ? VerdictClass.Match : VerdictClass.SilentWrong,
                    SharpyKind.Refused => VerdictClass.FalseRefusal,
                    _ => VerdictClass.RuntimeThrow,
                };
            case SharpyTag.MustRefuse:
                return kind switch
                {
                    SharpyKind.Refused => VerdictClass.Match,
                    SharpyKind.Ran => VerdictClass.SilentWrong,
                    _ => VerdictClass.RuntimeThrow,
                };
            case SharpyTag.MustRefuseOrThrow:
                return kind == SharpyKind.Ran ? VerdictClass.SilentWrong : VerdictClass.Match;
            case SharpyTag.MayRefuse:
                return kind switch
                {
                    SharpyKind.Refused => VerdictClass.RefuseOk,
                    SharpyKind.Ran => Normalize(stdout) == cell.Model ? VerdictClass.Match : VerdictClass.SilentWrong,
                    _ => VerdictClass.RuntimeThrow,
                };
            default:
                throw new InvalidOperationException($"Unhandled tag {cell.Tag}");
        }
    }

    /// <summary>The python control (D2): a python outcome the cell did not predict is a generator bug, never allowlistable.</summary>
    private static string? PythonControlFailure(NameCell cell, PyOutcome observed)
    {
        // A seed's prediction is its recorded verdict, and TwinRenderer_SeedPythonVerdicts_Reproduce holds the twin to that record.
        if (observed != cell.Python)
            return $"predicted {cell.Python}, python {observed}";

        // D2: a must-run program either runs in python or fails only on declaration order. A tag cannot call anything else must-run.
        if (cell.Tag == SharpyTag.MustRun && observed.Kind is not (PyKind.Ran or PyKind.NameError))
            return $"tagged must-run and python raises {observed}";

        // Acceptance 3: where python runs a must-run program, python and the model agree. Only a named deviation may differ.
        if (cell.Tag is SharpyTag.MustRun or SharpyTag.MayRefuse && observed.Kind == PyKind.Ran
            && observed.Value != cell.Model && cell.Deviation == null)
            return $"model '{cell.Model}' differs from python's '{observed.Value}' and the cell names no deviation";
        return null;
    }

    /// <summary>A rule that names a code. A must-refuse cell refused under another code is the right direction for the wrong
    /// reason, so it is read here: a code drifting (SPY0290 to SPY0200) stays visible, which the verdict class cannot show.</summary>
    private static readonly Regex RuleNamesCode = new(@"^(?:kind:)?(SPY\d{4})$", RegexOptions.CultureInvariant);

    /// <summary>The refusals that fire before the rule's own code today, with their counts. Anything else is red. No N6 rule has an entry
    /// (plan-074752 A5): since P79 every N6 cell is refused by N6's own codes, or by the program's own other line its rule admits.</summary>
    private static readonly IReadOnlyDictionary<(string Rule, string Seen), int> EarlierRefusals = new Dictionary<(string, string), int>
    {
        // A comprehension's walrus over a visible module name: SPY0600 refuses the read ahead of the rule's own code (#2425).
        [("S2-walrus", "SPY0600")] = 21,
        // R-LJ: an import its module redeclares is refused at the declaration, the collision, before the read (plan-777361 D6).
        [("N2-module", "SPY0204")] = 4,
        // D2.9: the imported outer's read is `len(digits)`, and over an int-valued member of the name that is the protocol refusal.
        [("N1-type-error", "SPY0320")] = 21,
        // The restored enum outer's read is `.RED`, and on a later const or an earlier int member that is the no-such-member refusal.
        [("SPY0401", "SPY0203")] = 9,
        // A bare value in a `T !E` body above an earlier E: the return's type mismatch, the right direction until the kind's own refusal (#2249).
        // 2 since plan-777361 D2: the later order's bare value is typed against its declared `T !E` too (#2249's cell drained).
        [("kind:result-wrap", "SPY0260")] = 2,
        // A method's name stored through a member access: the type mismatch or the via-type refusal, until #2435 lands SPY0606 there.
        [("kind:SPY0606", "SPY0220")] = 6,
        [("kind:SPY0606", "SPY0290")] = 3,
    };

    /// <summary>The error codes a refusal may carry, per rule. A refusal is only agreement when it is THIS rule's refusal: a
    /// program refused for an unrelated reason would otherwise read Match and hide the cell. N2 and N3 are refused by the
    /// neighbouring checks named here where the rule's own diagnostic is #2423's and #2422's; N6 by its own codes since P79
    /// (plan-074752 D6): SPY0621 (an undeclared crossing store), SPY0622 (a store to no variable), SPY0623 (a declaration
    /// misused) and SPY0225 (a write to a `let` or a constant, declared or not).</summary>
    private static readonly IReadOnlyDictionary<string, string[]> AdmittedRefusals = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["N1-methods"] = new[] { "SPY0200" },
        // The outer binding is read and the read is ill-typed. SPY0401 is the default position's own refusal beside it.
        // SPY0320 is `len(7)` over the imported outer's same-named member (D2.9).
        ["N1-type-error"] = new[] { "SPY0203", "SPY0230", "SPY0320", "SPY0401" },
        // N2 admits its own code alone (plan-777361 D3, D9): the class-body rule judges it before the kind refusal, the
        // constant position and every read the outer binding would have typed.
        ["N2"] = new[] { "SPY0619" },
        // SPY0340 is the module `let` declaration refused beside the cycle.
        ["N3-cycle"] = new[] { "SPY0200", "SPY0278", "SPY0340" },
        ["N5"] = new[] { "SPY0200", "SPY0230", "SPY0600" },
        // N2 at module level admits its own code, SPY0619 (a load-time read of a builtin its module declares at or after the
        // reader), and SPY0204: an import its module redeclares is refused at the declaration (R-LJ; plan-777361 D6, D9).
        ["N2-module"] = new[] { "SPY0204", "SPY0619" },
        // R-KX: a local read above its own binding, with no outer the read could mean, is the name check today.
        ["N5-declared-later"] = new[] { "SPY0200", "SPY0230" },
        // R-LE: a lambda-typed local reading itself stays refused, as C# refuses `Func<int> f = () => f();`.
        ["N5-self"] = new[] { "SPY0200" },
        // N6's declaration shapes (plan-074752 D2): SPY0623, and SPY0225 over a `let` or a constant. SPY0200 is the program's own read in
        // `main` of the module binding `global` does not create (R-RK's cells: python creates it, so the twin's `main` reads it). In an enum
        // or union body the member parser meets the keyword first: SPY0101, SPY0104.
        ["N6-declaration"] = new[] { "SPY0101", "SPY0104", "SPY0200", "SPY0225", "SPY0623" },
        // R-KY (plan-074752 D4): SPY0622. The cell's own `print(x)` after the refused store reads the class, struct, alias, enum, union,
        // interface or imported class it names as a value: SPY0342 or SPY0346 on that line, the right direction under the value-position check.
        ["N6-type-kind"] = new[] { "SPY0342", "SPY0346", "SPY0622" },
        // N6's own refusal of an undeclared crossing store (plan-074752 D3).
        ["N6"] = new[] { "SPY0621" },
        // R-SY (#2151): a type-body initializer's store to a module binding is SPY0621 with the type-body steer (plan-4f7aad D4; #2424 comment
        // 7421509157, Q1 "SPY0621"); the position's own refusals are admitted only where the position makes them (ScopedAdmissions).
        ["R-SY"] = new[] { "SPY0621" },
        // N1-arity: nothing refuses today (the CS1729 ICE is #2021's, ruling 47), so the entry is a ratchet: a refusal under this rule is red until it names its code.
        ["N1-arity"] = Array.Empty<string>(),
        // A comprehension's walrus over a module or enclosing name is N6's store of the containing function (R-QS): SPY0621. SPY0600 refuses
        // the read first where #2144's gap leaves one, until the rule's own code lands with #2425.
        ["S2-walrus"] = new[] { "SPY0600", "SPY0621" },
        ["R-KG"] = new[] { "SPY0200" },
        // R-KT: nothing refuses a struct `self` capture today, and the refusal's code lands with #2434.
        ["R-KT"] = Array.Empty<string>(),
        ["R1(b)"] = new[] { "SPY0200" },
        // S2: a capture past its block over a visible outer runs today, and the refusal's code lands with #2425. Empty, so the entry is a ratchet.
        ["S2"] = Array.Empty<string>(),
        ["S3"] = new[] { "SPY0200", "SPY0230" },
        ["SPY0401"] = new[] { "SPY0203", "SPY0230", "SPY0320", "SPY0401" },
        ["SPY0606"] = new[] { "SPY0200", "SPY0606" },
        ["kind:SPY0212"] = new[] { "SPY0212" },
        ["kind:SPY0606"] = new[] { "SPY0220", "SPY0290", "SPY0606" },
        // R-KU: nothing refuses a @static store through self or a derived type today, and the refusal's code lands with #2435.
        ["R-KU"] = Array.Empty<string>(),
        ["kind:result-wrap"] = new[] { "SPY0260" },
        // A constant passed as an `out` / `ref` argument under `global` / `nonlocal` keeps SPY0389 beside the declaration's SPY0225, by design:
        // the modifier requires a variable whatever the declaration says (plan-074752 D3).
        ["kind:SPY0225"] = new[] { "SPY0225", "SPY0389" },
        ["kind:SPY0290"] = new[] { "SPY0290", "SPY0401" },
        // A property or constant named by an `out` / `ref` argument (plan-074752 D3: it stays SPY0389). A consumer cell refused with SPY0390 or SPY0600
        // beside it is #2424's red (a nearer binding answered the store validation or definite assignment), judged FalseRefusal (WrongReasonIsAVerdict).
        ["kind:SPY0389"] = new[] { "SPY0389" },
        ["kind:SPY0340"] = new[] { "SPY0200", "SPY0340", "SPY0401" },
        // An enum member's value that is no constant is the constant position's refusal (plan-777361 D8, D9).
        ["kind:enum-member-constant"] = new[] { "SPY0401" },
        ["kind:instance-at-initializer"] = new[] { "SPY0200" },
    };

    /// <summary>A code a rule admits only at the cells whose position makes it (P79b's review, R2): beside the rule's own refusal the position refuses
    /// the program by itself, and nowhere else may the code ride along. Each entry's cells are the measured ones (@ 25462ae26); a scoped code no cell
    /// produces is red (<see cref="ScopedAdmissionFailures"/>), as an <see cref="AdmittedRefusals"/> code is.</summary>
    internal sealed record ScopedAdmission(string Rule, string Code, string Where, Func<NameCell, bool> Holds);

    /// <summary>The type-body positions that take a constant only, so a store there is the constant position's refusal (SPY0401) too.</summary>
    private static readonly ReadPosition[] ConstantOnlyTypeBodyHosts =
    {
        ReadPosition.DataclassFieldInitializer, ReadPosition.StructFieldInitializer, ReadPosition.ParameterDefault, ReadPosition.EnumMemberValue,
    };

    private static bool IsTypeBodyStoreAt(NameCell c, params ReadPosition[] hosts) =>
        c.Key?.Route == "type-body-store" && c.Position is ReadPosition p && hosts.Contains(p);

    internal static readonly IReadOnlyList<ScopedAdmission> ScopedAdmissions = new ScopedAdmission[]
    {
        // R-SY's walrus or argument store at a position that takes a constant: the position refuses the store itself (SPY0401).
        new("R-SY", "SPY0401", "a type-body store at a constant-only position", c => IsTypeBodyStoreAt(c, ConstantOnlyTypeBodyHosts)),
        // R-SY's walrus in a field initializer's comprehension iterable: python's SyntaxError too (SPY0704).
        new("R-SY", "SPY0704", "a type-body walrus in a comprehension's iterable",
            c => c.Key?.Route == "type-body-store" && c.Key.Part<Nesting>() == Nesting.ComprehensionIterable && c.Form == StoreForm.Walrus),
        // A property passed as an `out` / `ref` argument at a constant-only type-body position: SPY0401 beside SPY0389.
        new("kind:SPY0389", "SPY0401", "a type-body argument store at a constant-only position", c => IsTypeBodyStoreAt(c, ConstantOnlyTypeBodyHosts)),
        // The owner (#2424 comment 7430743614, 2026-12-05, "Refuse, as the spec says (Recommended)"): `global` over the module's own def, class or
        // struct is SPY0623 at the declaration, and a store under it is D4's SPY0622 besides (plan-4f7aad T9).
        new("N6-type-kind", "SPY0623", "a declared store over a module class, struct or def (7430743614)",
            c => c.Family == Family.Store && c.Key?.Route != "consumer" && c.Key?.Marks.Contains("global") == true
                && c.Outer is BindingKind.ModuleDef or BindingKind.ModuleClass or BindingKind.ModuleStruct),
    };

    /// <summary>The codes this cell's rule admits there or at this cell (<see cref="ScopedAdmissions"/>); null where the rule has no entry.</summary>
    internal static IReadOnlySet<string>? AdmittedCodesAt(NameCell cell) =>
        cell.SeedRefusalCodes
        ?? (AdmittedRefusals.TryGetValue(cell.Rule, out var codes)
            ? codes.Concat(ScopedAdmissions.Where(a => a.Rule == cell.Rule && a.Holds(cell)).Select(a => a.Code)).ToHashSet(StringComparer.Ordinal)
            : null);

    /// <summary>Is every error code of this refusal one its rule admits, there or at this cell (<see cref="ScopedAdmissions"/>)? A rule with no entry admits
    /// nothing.</summary>
    internal static string? RefusalReasonFailure(NameCell cell, SharpyRun run)
    {
        var admitted = AdmittedCodesAt(cell);
        if (admitted == null)
            return $"RefusalReason: {cell.Id}: rule {cell.Rule} has no admitted codes";
        var foreign = run.ErrorCodes.Where(c => !IgnoredCodes.Contains(c) && !admitted.Contains(c)).Distinct().ToList();
        return foreign.Count == 0 ? null : $"RefusalReason: {cell.Id}: rule {cell.Rule} does not admit {string.Join(",", foreign)}";
    }

    /// <summary>P79b's three routes (#2424, #2151): a must-refuse cell refused under a code its rule does not admit there is the right direction for the wrong
    /// reason, a red the allowlist carries (FalseRefusal) and the cure drains, as <c>ScopeMeaningDifferentialTests.Judge</c> holds. Elsewhere it stays a
    /// sweep failure (<see cref="RefusalCodeFailures"/>).</summary>
    internal static bool WrongReasonIsAVerdict(NameCell cell) =>
        cell.Key?.Route is "consumer" or "type-body-store" or "declaration-position";

    /// <summary><see cref="Judge"/>, and one more red on P79b's routes: a must-refuse cell refused for a reason its rule does not admit.</summary>
    internal static VerdictClass JudgeWithReason(NameCell cell, SharpyKind kind, SharpyRun run)
    {
        var verdict = Judge(cell, kind, run.Stdout);
        return verdict == VerdictClass.Match && cell.Tag == SharpyTag.MustRefuse && kind == SharpyKind.Refused && WrongReasonIsAVerdict(cell)
            && RefusalReasonFailure(cell, run) != null
            ? VerdictClass.FalseRefusal
            : verdict;
    }

    /// <summary>The scoped admissions' ratchet: each is produced by a cell it holds at, and names a code its rule does not admit everywhere.</summary>
    internal static IEnumerable<string> ScopedAdmissionFailures(IReadOnlyList<ScopedAdmission> scoped, IReadOnlySet<(string Rule, string Code)> observedWhereHeld)
    {
        foreach (var a in scoped)
        {
            if (!AdmittedRefusals.TryGetValue(a.Rule, out var codes))
                yield return $"ScopedAdmissions: {a.Rule} has no AdmittedRefusals entry, so its {a.Code} at {a.Where} admits nothing";
            else if (codes.Contains(a.Code))
                yield return $"ScopedAdmissions: {a.Rule} admits {a.Code} everywhere, so its scope ({a.Where}) narrows nothing";
            if (!observedWhereHeld.Contains((a.Rule, a.Code)))
                yield return $"ScopedAdmissions: {a.Rule}'s {a.Code} at {a.Where}: no cell there was refused with it: delete the entry";
        }
    }

    /// <summary>An admitted code no cell produces today, and the cure that lands it. <see cref="AdmittedRefusals"/> is a ratchet only if it cannot be opened with no red, and
    /// these are the entries that hold a code ahead of the refusal it names. Each cites the issue whose fix produces the code, which is when the entry goes.</summary>
    internal static readonly IReadOnlyDictionary<(string Rule, string Code), string> AdmittedWaitingOnACure = new Dictionary<(string, string), string>
    {
        // A method's name stored through a member access is the type mismatch or the via-type refusal until the receiver matrix lands the rule's own code.
        [("kind:SPY0606", "SPY0606")] = "#2435",
    };

    /// <summary>The ratchet's other direction: an admitted code some cell under the rule produces, or one named as waiting with its cite. A waiting code that is produced now, or
    /// that the rule no longer admits, has outlived its entry. The inputs are plain data, so a fact holds this without a sweep.</summary>
    internal static IEnumerable<string> AdmittedCodeFailures(
        IReadOnlyDictionary<string, string[]> admitted,
        IReadOnlyDictionary<(string Rule, string Code), string> waiting,
        IReadOnlySet<(string Rule, string Code)> observed)
    {
        foreach (var (rule, codes) in admitted)
            foreach (var code in codes.Where(c => !observed.Contains((rule, c)) && !waiting.ContainsKey((rule, c))))
                yield return $"AdmittedRefusals: {rule} admits {code}, and no cell under it was refused with {code}: delete the code, or name it as waiting on its cure";
        foreach (var ((rule, code), cite) in waiting)
        {
            if (!IssueCite.IsMatch(cite))
                yield return $"AdmittedRefusals: {rule}'s {code} is waiting on '{cite}', which cites no issue";
            if (observed.Contains((rule, code)))
                yield return $"AdmittedRefusals: {rule}'s {code} is waiting on {cite}, and a cell was refused with it: delete the waiting entry";
            if (!admitted.TryGetValue(rule, out var codes) || !codes.Contains(code))
                yield return $"AdmittedRefusals: {rule}'s {code} is waiting on {cite}, and the rule does not admit it";
        }
    }

    private static IEnumerable<string> RefusalCodeFailures(IReadOnlyList<CellResult> results, bool partial)
    {
        var seen = new Dictionary<(string Rule, string Seen), int>();
        // A wrong-reason refusal on P79b's routes is a verdict (JudgeWithReason): the allowlist holds it, so it is no failure here.
        bool WrongReason(CellResult r) => r.Class == VerdictClass.FalseRefusal && r.Cell.Tag != SharpyTag.MustRun;
        foreach (var r in results.Where(r => r.Kind == SharpyKind.Refused && r.Cell.Tag is SharpyTag.MustRefuse or SharpyTag.MustRefuseOrThrow or SharpyTag.MayRefuse
                     && !WrongReason(r)))
        {
            if (RefusalReasonFailure(r.Cell, r.Run) is string reason)
                yield return reason;
        }
        foreach (var r in results.Where(r => r.Kind == SharpyKind.Refused && !WrongReason(r)))
        {
            var named = RuleNamesCode.Match(r.Cell.Rule);
            if (!named.Success)
            {
                // A rule that names no code still pins the neighbouring refusals it stands on, or one could spread under its name.
                foreach (var code in r.Run.ErrorCodes.Distinct().Where(c => EarlierRefusals.ContainsKey((r.Cell.Rule, c))))
                    seen[(r.Cell.Rule, code)] = seen.GetValueOrDefault((r.Cell.Rule, code)) + 1;
                continue;
            }

            if (r.Run.ErrorCodes.Contains(named.Groups[1].Value))
                continue;
            var first = r.Run.ErrorCodes.First(c => !IgnoredCodes.Contains(c));
            if (!EarlierRefusals.ContainsKey((r.Cell.Rule, first)))
                yield return $"RefusalCode: {r.Cell.Id} names {r.Cell.Rule} and was refused with {first}";
            seen[(r.Cell.Rule, first)] = seen.GetValueOrDefault((r.Cell.Rule, first)) + 1;
        }
        if (partial)
            yield break;
        foreach (var (key, count) in EarlierRefusals.Where(e => seen.GetValueOrDefault(e.Key) != e.Value))
            yield return $"RefusalCode: {key.Rule} refused with {key.Seen} is pinned at {count} cells and measured {seen.GetValueOrDefault(key)}";

        var observed = results.Where(r => r.Kind == SharpyKind.Refused && r.Cell.SeedRefusalCodes == null && !WrongReason(r))
            .SelectMany(r => r.Run.ErrorCodes.Select(code => (r.Cell.Rule, code)))
            .ToHashSet();
        foreach (var failure in AdmittedCodeFailures(AdmittedRefusals, AdmittedWaitingOnACure, observed))
            yield return failure;
        var observedWhereHeld = results.Where(r => r.Kind == SharpyKind.Refused && r.Cell.SeedRefusalCodes == null && !WrongReason(r))
            .SelectMany(r => ScopedAdmissions.Where(a => a.Rule == r.Cell.Rule && a.Holds(r.Cell) && r.Run.ErrorCodes.Contains(a.Code)).Select(a => (a.Rule, a.Code)))
            .ToHashSet();
        foreach (var failure in ScopedAdmissionFailures(ScopedAdmissions, observedWhereHeld))
            yield return failure;
    }

    /// <summary>A row of the allowlist: the class it pins, the issue that drains it and its lane.</summary>
    internal sealed record AllowRow(VerdictClass Class, string Cite);

    /// <summary>D4's loader, in the shape of <c>TypeDefinitionOwnSymbolMatrixTests.LoadAllowlist</c>: a row names a
    /// generated cell, names a red class, cites an issue, appears once. No globs.</summary>
    internal static Dictionary<string, AllowRow> LoadAllowlist(IReadOnlySet<string> universe, out List<string> problems)
    {
        problems = new List<string>();
        var path = PythonInterpreter.FindRepoFile("src", "Sharpy.Compiler.Tests", "Conformance", AllowlistFileName)
            ?? throw new InvalidOperationException($"Conformance/{AllowlistFileName} is missing. Its presence is what arms the ratchet.");
        var rows = new Dictionary<string, AllowRow>(StringComparer.Ordinal);
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            var split = line.IndexOf(" #", StringComparison.Ordinal);
            var head = split < 0 ? line : line[..split].Trim();
            var cite = split < 0 ? "" : line[(split + 2)..].Trim();
            var space = head.LastIndexOf(' ');
            if (space <= 0 || !Enum.TryParse<VerdictClass>(head[(space + 1)..], out var cls)
                || cls is not (VerdictClass.Ice or VerdictClass.FalseRefusal or VerdictClass.SilentWrong or VerdictClass.RuntimeThrow))
            {
                problems.Add($"'{line}' must be '<cell-id> <Ice|FalseRefusal|SilentWrong|RuntimeThrow> # #<issue> <lane>'");
                continue;
            }
            var id = head[..space].Trim();
            if (!IssueCite.IsMatch(cite))
                problems.Add($"'{line}' must cite an issue (#N)");
            if (!universe.Contains(id))
                problems.Add($"'{id}' names no generated cell");
            if (!rows.TryAdd(id, new AllowRow(cls, cite)))
                problems.Add($"'{id}' is listed twice");
        }
        return rows;
    }

    /// <summary>The row a red cell would carry (D4): the IMPLEMENTING issue of its class, whose fix turns it green.</summary>
    internal static string ProposedCite(NameCell cell, VerdictClass verdict, SharpyRun run)
    {
        if (cell.SeedCite != null)
            return $"{cell.SeedCite} {Lane(cell, verdict)}";
        return $"{ImplementingIssue(cell, verdict, run)} {Lane(cell, verdict)}";
    }

    private static string Lane(NameCell cell, VerdictClass verdict) => verdict switch
    {
        VerdictClass.Ice => "ice",
        VerdictClass.FalseRefusal => "false-refusal",
        VerdictClass.RuntimeThrow => "runtime-throw",
        VerdictClass.SilentWrong when cell.Tag == SharpyTag.MustRefuse => "missing-refusal",
        _ => "silent-wrong",
    };

    /// <summary>The ICE codes a consumer cell was measured with (@ 25462ae26), each one the plan cures: CS1628 a nested def's capture of an `in` parameter (T3
    /// for a declared reader; #2025's for an undeclared one), and of a `ref` / `out` one (W5). T2 cured and deleted CS0117 (the property's `out` spelling, c6)
    /// and CS0149 (a call through a nearer value that is not callable); T4 CS0165 (an accessor body's unassigned read, now definite assignment's SPY0600).</summary>
    internal static readonly IReadOnlySet<string> ConsumerIceCodes = new HashSet<string>(StringComparer.Ordinal) { "CS1628" };

    /// <summary>The refusals a consumer cell was measured with (@ 25462ae26), each a nearer binding answering a check D1's fact answers. T2 cured and deleted
    /// the type and arity checks of a call or an operand (SPY0203, SPY0220, SPY0222, SPY0230); T3 the store validation's mutability (SPY0225) and the `in`
    /// parameter's store (SPY0390); T4 definite assignment's (SPY0600); T9 a lambda-body call's or operand's inference off a refused declaration (SPY0343,
    /// R-SZ's four BoundAfter cells: a refused declaration is the one diagnostic). Empty: a consumer cell refused for a reason its rule does not admit is
    /// UNROUTED again.</summary>
    internal static readonly IReadOnlySet<string> ConsumerRefusalCodes = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>P79b's routes (charter §3.20m′), on the verdict and code combinations measured and cured by the plan only (the review's R1): a consumer of a
    /// declared name that does not read the declared binding is #2424's (R-TA's narrowing cell included), a type-body initializer's store no function hosts
    /// #2151's (R-SY), a declaration position #2424's (c12–c13). Any other red of these routes is null here, and <see cref="ImplementingIssue"/> cites it
    /// UNROUTED: never another class's cite through the code switch. The consumer cite routes on the READING function's declaration (the owner's F2 answer, #2424 comment 7424075320:
    /// "Re-cite to #2025"): a reader that declares nothing (the undeclared half, or SiblingRead's sibling) of its holder's `in`, `ref` or `out` parameter (W5) is #2025's
    /// by-ref host class (its comment 7421452489), whose fix, not P79b's, turns the cell green.</summary>
    internal static string? P79bRouteIssue(NameCell cell, VerdictClass verdict, SharpyRun run)
    {
        var errors = P79bRefusalCodes(cell, run);
        switch (cell.Key?.Route)
        {
            case "consumer":
                bool measured = verdict switch
                {
                    VerdictClass.Ice => run.CsCode is string cs && ConsumerIceCodes.Contains(cs),
                    VerdictClass.FalseRefusal => errors.Count > 0 && errors.All(ConsumerRefusalCodes.Contains),
                    VerdictClass.SilentWrong => true,
                    VerdictClass.RuntimeThrow => cell.Key.Part<N6Consumer>() == N6Consumer.Narrowing,
                    _ => false,
                };
                if (!measured)
                    return null;
                return cell.Key.Part<N6Nearer>() is N6Nearer nearer && IsModifiedParameter(nearer)
                    && (cell.Key.Marks.Contains("no-decl") || cell.Key.Part<N6Consumer>() == N6Consumer.SiblingRead) ? "#2025" : "#2424";
            case "type-body-store":
                // The emitter's unresolved setter (CS0103 `x__set`) and the nested initializer's SPY0909, or an argument store that runs (#2151's cells).
                return verdict switch
                {
                    VerdictClass.Ice when run.CsCode == "CS0103" || run.AllCodes.Contains("SPY0909") => "#2151",
                    VerdictClass.SilentWrong => "#2151",
                    _ => null,
                };
            case "declaration-position":
                return verdict == VerdictClass.SilentWrong ? "#2424" : null;
            default:
                return null;
        }
    }

    /// <summary>A refusal's codes as P79b's routes read them. A wrong-reason refusal's foreign codes: the codes its rule admits there (SPY0389 beside SPY0390)
    /// are not the red. A must-run cell's rule admits no refusal, so every code of it is the red.</summary>
    private static List<string> P79bRefusalCodes(NameCell cell, SharpyRun run)
    {
        var admitted = cell.Tag == SharpyTag.MustRun ? null : AdmittedCodesAt(cell);
        return run.ErrorCodes.Where(c => !IgnoredCodes.Contains(c) && admitted?.Contains(c) != true).ToList();
    }

    /// <summary>The codes of <see cref="ConsumerIceCodes"/> and <see cref="ConsumerRefusalCodes"/> this red was routed on: the ratchet's evidence.</summary>
    internal static IEnumerable<string> ConsumerCodesRoutedOn(NameCell cell, VerdictClass verdict, SharpyRun run)
    {
        if (cell.Key?.Route != "consumer" || P79bRouteIssue(cell, verdict, run) == null)
            return Array.Empty<string>();
        return verdict switch
        {
            VerdictClass.Ice => new[] { run.CsCode! },
            VerdictClass.FalseRefusal => P79bRefusalCodes(cell, run),
            _ => Array.Empty<string>(),
        };
    }

    /// <summary>The consumer lists' ratchet, as <see cref="AdmittedCodeFailures"/>: a listed code no consumer red was routed on would admit an unmeasured red.</summary>
    internal static IEnumerable<string> ConsumerCodeFailures(string list, IReadOnlySet<string> listed, IReadOnlySet<string> routedOn) =>
        listed.Where(c => !routedOn.Contains(c)).OrderBy(c => c, StringComparer.Ordinal)
            .Select(c => $"{list}: no consumer cell's red was routed on {c}: delete the code");

    private static string ImplementingIssue(NameCell cell, VerdictClass verdict, SharpyRun run)
    {
        // P79b's routes are closed (the review's R1): a red they did not measure is UNROUTED, never another class's cite through the code switch.
        if (WrongReasonIsAVerdict(cell))
        {
            return P79bRouteIssue(cell, verdict, run) ?? verdict switch
            {
                VerdictClass.Ice => $"UNROUTED({run.CsCode ?? string.Join(",", run.AllCodes)})",
                VerdictClass.FalseRefusal => $"UNROUTED({string.Join(",", run.ErrorCodes)})",
                _ => $"UNROUTED({verdict})",
            };
        }
        switch (verdict)
        {
            case VerdictClass.Ice:
                // An augmented `//=`/`**=` through a type-name receiver on a @static property records no
                // operator lowering (#2503's class, every position) — not the nested-initializer SPY0909 route.
                if (run.AllCodes.Contains("SPY0909") && IsAugmentedStaticPropertyStore(cell))
                    return "#2503";
                if (run.AllCodes.Contains("SPY0909"))
                    return "#2398";
                return run.CsCode switch
                {
                    // The store side of #2147's receiver matrix: one member through every receiver, one verdict. A
                    // computed const's accessor returns `ref readonly` under plan-775c50 D4, so its store is CS8331 where it was CS0198.
                    "CS0176" or "CS0131" or "CS0198" or "CS8331" or "CS1656" when IsAttributeStore(cell) => "#2435",
                    "CS0176" => "#2147",
                    // A @static interface method read through its interface: the emitter renders it an instance member.
                    "CS0120" when cell.Family == Family.TypeMember && cell.Target == BindingKind.ModuleInterface => "#2111",
                    // Checked first: `x().v` through `type x = T` is CS0103 in a plain main, with no store, lambda or order in it.
                    "CS0103" when IsAliasConstructorCell(cell) => "#1925",
                    // A setter's value parameter is rewritten by name (#2153): a nested def's fresh local of that name, or the enclosing binding
                    // `nonlocal` names, is spelled as the parameter, which the local function does not hold.
                    "CS0103" when IsOverASettersValueParameter(cell) && cell.Tag == SharpyTag.MustRun => "#2153",
                    // No store route to #2424 or #2151 (plan-074752 T7): N6 refuses every undeclared crossing store and the emitter spells every
                    // declared one through the module (D3, D5), so a store ICE here is a regression of the rule, red until it is triaged.
                    "CS0103" when cell.Source.Contains("lambda", StringComparison.Ordinal) => "#2420",
                    // A nested type's bare constructor read as a member invocation: #2397's cell, whichever nested type the reader sits in.
                    "CS1955" when cell.Target == BindingKind.NestedType => "#2397",
                    // A lambda or local function capturing a struct's `this`: R-KT's refusal is the cure.
                    "CS1673" when cell.Rule == "R-KT" => "#2434",
                    // The same CS1673 on a @static member, which needs no capture: `this.X()` is #2147's spelling.
                    "CS1673" => "#2147",
                    // S3 and the read above a same-scope declaration are N5's, whichever check the bad read reaches.
                    "CS1955" when cell.Family == Family.Local && cell.Rule is "S3" or "N5-declared-later" => "#2425",
                    // `T !E` with no `Ok`: the spec has no implicit wrap, and the refusal is the cure.
                    "CS0029" when cell.Rule == "kind:result-wrap" => "#2249",
                    // A class that declares no `__init__`, called with an argument: the call is not checked against the constructor it gets,
                    // whatever the class is named, so no binding is at fault and the cell is #2021's (the owner's ruling 47, #2423 comment
                    // 7208261340). Under any other rule the code has no route: a constructor call a name decides is red until it is triaged.
                    "CS1729" when cell.Rule == "N1-arity" => "#2021",
                    // The checker and the emitter disagree on which binding a call means (#2150's route); N1 makes them agree.
                    "CS1955" or "CS8917" or "CS0029" or "CS1501" => "#2423",
                    // A method's read of an import beside a same-named earlier member: the checker reads the import and the emitter
                    // qualifies it through the program's own module.
                    "CS0117" when cell.Outer == BindingKind.ImportedName => "#2423",
                    // A position that needs a constant was handed something else and nothing refused it.
                    "CS0133" or "CS1736" => "#2432",
                    "CS0149" or "CS0266" or "CS1061" when cell.Target == BindingKind.NestedType => "#2397",
                    // `.RED` on a method's own name: the method is what the name means here (N1 binds it), and nothing refuses a
                    // member access on a function value, in any host (#2814's class; lead ruling (b) on plan-777361 T5c, 2026-11-29).
                    "CS1061" when cell.Target == BindingKind.StaticMethod => "#2814",
                    "CS0149" or "CS0266" when cell.Target == BindingKind.StaticProperty => "#2417",
                    // A later binding reaches the emitter untyped; N1's order-free resolution types it. CS0019 and CS1950 are the
                    // same untyped read in a comprehension's filter and a dict spread, once the later module variable binds (plan-777361 D1).
                    "CS0149" or "CS0266" or "CS1503" or "CS0019" or "CS1950" => "#2423",
                    // No default arm: an ICE nobody has triaged is red until a route names the check that cures it.
                    _ => $"UNROUTED({run.CsCode})",
                };
            case VerdictClass.FalseRefusal:
                if (cell.Family == Family.TypeMember)
                    return IsAliasConstructorCell(cell) ? "#1925" : "#2249";
                // A must-run store refused: SPY0600 is #2144's gap. N6's own codes have no route (plan-074752 T7): a declared store, a fresh
                // binder or an inline `out` declaration refused by them is a regression of the rule, red until it is triaged.
                if (cell.Family == Family.Store)
                    return run.AllCodes.Contains("SPY0600") ? "#2144"
                        : $"UNROUTED({string.Join(",", run.ErrorCodes)})";
                // An alias at a type position is refused as an unknown type (p17): #1925's class, the alias positions.
                if (cell.TypeAt != null && cell.Target == BindingKind.ModuleTypeAlias)
                    return "#1925";
                // A nested-scope `def` over a same-function `def` of the name is SPY0204: #1974's question, whose B-rules admit nested shadowing.
                if (cell.Rule == "#1974")
                    return "#1974";
                // `self.N()` / `A.N()` on a nested type is refused as no such member (SPY0203). R-LQ admits it, in P16: the cell is
                // #2397's (the owner's ruling of 2026-11-20, #2423 comment 7030074628).
                if (cell.Target == BindingKind.NestedType && cell.Rule == "N7")
                    return "#2397";
                // A read refused at a module initializer is refused because a later module VARIABLE is not visible yet (SPY0200): N1's
                // order-free resolution is the cure, and values-ready (#2422) cannot make a name visible (owner, 2026-11-16, #2422
                // comment 6920337855).
                return "#2423";
            case VerdictClass.RuntimeThrow:
                return "#2422";
            case VerdictClass.SilentWrong:
                if (cell.Rule == "R-KT")
                    return "#2434";
                if (IsConstCycleThroughAlias(cell))
                    return "#2412";
                if (cell.Family == Family.TypeMember)
                    return "#2249";
                // A must-run attribute store that prints the wrong value is `self.x op= v` in `__init__` losing its read (#2439); a must-refuse one is R-KU's.
                if (IsAttributeStore(cell))
                    return cell.Tag == SharpyTag.MustRun ? "#2439" : "#2435";
                if (cell.Rule == "S2-walrus")
                    return "#2425";
                // A fresh local over a setter's value parameter reads the parameter (#2153's rewrite by name); N6 has nothing to refuse there.
                if (cell.Tag == SharpyTag.MustRun && IsOverASettersValueParameter(cell))
                    return "#2153";
                // Every other store that prints a value is a regression of N6 (plan-074752 T7), red until it is triaged.
                if (cell.Family == Family.Store)
                    return "UNROUTED(store)";
                if (cell.Family == Family.Local)
                    return cell.Rule.StartsWith("S2", StringComparison.Ordinal) || cell.Rule is "S3" or "N5-declared-later" ? "#2425" : "#2423";
                // Only a read with no other binding can print a storage default; values-ready cannot change which binding is read.
                return cell.Tag == SharpyTag.MustRefuse || cell.Outer != BindingKind.None ? "#2423" : "#2422";
            default:
                throw new InvalidOperationException($"{verdict} is not a red class");
        }
    }

    /// <summary>#2412 is a CONST cycle written through an alias (SPY0278 misses it). Axis 2's other alias cycles have values to wait
    /// on, and N3's readiness is what cures them.</summary>
    private static bool IsConstCycleThroughAlias(NameCell cell)
    {
        if (cell.Rule != "N3-cycle" || !cell.Id.Contains("/Alias/", StringComparison.Ordinal))
            return false;
        return cell.AxisCell == null || cell.AxisCell.Split(" × ").TakeLast(2).All(k => k.EndsWith("ComputedConst", StringComparison.Ordinal));
    }

    /// <summary>A nested def's store over the value parameter of the setter that encloses it (axis 13, <c>N6EnclosingKindHolders</c>' setter).</summary>
    private static bool IsOverASettersValueParameter(NameCell cell) =>
        cell.Family == Family.Store && cell.Target == BindingKind.Parameter && cell.Outer == BindingKind.EnclosingLocal
        && cell.Position == ReadPosition.AccessorSetBody;

    private static bool IsAugmentedStaticPropertyStore(NameCell cell) =>
        cell.Id.StartsWith("store/attribute/augmented/", StringComparison.Ordinal)
        && cell.Id.Contains("/TypeName/StaticProperty/", StringComparison.Ordinal);

    private static bool IsAttributeStore(NameCell cell) => cell.AxisCell?.StartsWith("attribute-store:", StringComparison.Ordinal) == true;

    private static bool IsAliasConstructorCell(NameCell cell)
        => cell.Target == BindingKind.ModuleTypeAlias || cell.Outer == BindingKind.ModuleTypeAlias
            || (cell.Family == Family.TypeMember && cell.Id.Contains("/alias/", StringComparison.Ordinal));

    /// <summary>D2.9: set immediately before each compile and read back by the override below. The Sharpy arm is a sequential
    /// loop over one test instance, so a field is the whole mechanism (<c>DifferentialExecutionTests</c>' shape).</summary>
    private bool _currentCellNeedsStdlib;

    protected override IEnumerable<string> GetAdditionalReferenceAssemblyPaths()
    {
        if (_currentCellNeedsStdlib)
            yield return SharpyStdlibReference.Location;
    }

    private SharpyRun RunSharpy(string source, int executionTimeoutMs = SharpyExecTimeoutMs, bool needsStdlib = false)
    {
        _currentCellNeedsStdlib = needsStdlib;
        var r = CompileAndExecute(source, "name_resolution.spy", executionTimeoutMs: executionTimeoutMs);
        var diagnostics = r.RawDiagnostics;
        var all = diagnostics.Select(d => d.Code).Where(c => c != null).Select(c => c!).ToList();
        var errors = diagnostics.Where(d => d.Severity == CompilerDiagnosticSeverity.Error)
            .Select(d => d.Code).Where(c => c != null).Select(c => c!).ToList();
        var cs = diagnostics.Where(d => d.Code == "SPY0908")
            .Select(d => Regex.Match(d.Message, @"\bCS\d{4}\b"))
            .Where(m => m.Success).Select(m => m.Value).FirstOrDefault();
        return new SharpyRun(r.Success, r.ExitCode, r.Exception != null, r.TimedOut,
            r.StandardOutput, r.StandardError, errors, all, cs);
    }

    /// <summary>D4.3: one slow cell on a loaded runner is not a verdict, so a timed-out run gets ONE more run at twice
    /// the timeout before <see cref="ClassifySharpy"/> sees it. A second timeout comes back as it is and stays Harness.
    /// The report's <c>retried</c> count keeps a real slowdown visible.</summary>
    internal static SharpyRun RetryingATimeout(Func<int, SharpyRun> runAt, int timeoutMs, out bool retried)
    {
        var run = runAt(timeoutMs);
        retried = run.TimedOut;
        return retried ? runAt(timeoutMs * 2) : run;
    }

    /// <summary>What <see cref="RunSharpyRetryingATimeout"/> runs a program with, when a fact sets it. No run has timed out
    /// in any sweep so far, so a stub is the only way through the helper's retry; a fact holds what the sweep calls.</summary>
    private Func<string, int, bool, SharpyRun>? _sharpyRunnerForAFact;

    private SharpyRun RunSharpyRetryingATimeout(string source, int timeoutMs, bool needsStdlib, out bool retried)
        => RetryingATimeout(ms => (_sharpyRunnerForAFact ?? RunSharpy)(source, ms, needsStdlib), timeoutMs, out retried);

    /// <summary>The sweep's own reductions. On a dev machine each is an edit-loop tool with a banner. <c>CI</c> is set on
    /// the runner that is the gate, where the workflow says the full pool always runs: a strided ratchet is a partial
    /// guarantee, and a cached verdict cannot see a compiler change.</summary>
    internal static IEnumerable<string> ReducedRunFailures(string? ci, bool partial, int limit, string? cachePath)
    {
        if (string.IsNullOrEmpty(ci))
            yield break;
        if (partial)
            yield return $"{StrideEnv}={limit} ran a stride of the pool and CI is set: the full pool always runs in CI";
        if (cachePath != null)
            yield return $"{CacheEnv}={cachePath} reused recorded Sharpy results and CI is set: a cached verdict cannot see a compiler change";
    }

    private static string SourceKey(string source)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)));

    [SkippableFact]
    public void NameResolutionDifferential_Sweep()
    {
        var oracle = PythonBatchOracle.Over(PythonInterpreter.RequireOrSkip(minMinor: 12));
        var wall = Stopwatch.StartNew();

        var pool = GeneratedCells();
        var failures = new List<string>();

        // The generator's own totality: cell ids are unique, and every exemption tag is in its closed set.
        foreach (var dup in pool.GroupBy(c => c.Id, StringComparer.Ordinal).Where(g => g.Count() > 1).Take(20))
            failures.Add($"duplicate cell id {dup.Key}");
        failures.AddRange(ClosedSetFailures(pool));
        failures.AddRange(CensusFailures(pool));
        failures.AddRange(RosterFedFailures(pool));
        if (pool.Count > CellBudget)
            failures.Add($"the pool is {pool.Count} cells and the budget is {CellBudget}: prune in D3.e's order");

        int limit = int.TryParse(Environment.GetEnvironmentVariable(StrideEnv), out var parsed) ? parsed : 0;
        bool partial = limit > 0 && limit < pool.Count;
        var cells = partial
            ? pool.Where((_, i) => i % Math.Max(1, pool.Count / limit) == 0).ToList()
            : pool;

        // --- Python arm: one batch. A twin the renderer cannot produce is a generator bug, never a skip. ---
        var requests = new List<PyRequest>(cells.Count);
        var twinFailures = new Dictionary<int, string>();
        for (int i = 0; i < cells.Count; i++)
        {
            if (cells[i].Family == Family.Seed)
                continue; // the seed's python verdicts are TwinRenderer_SeedPythonVerdicts_Reproduce's control
            try
            {
                requests.Add(new PyRequest(i, cells[i].RawPythonTwin ?? TwinRenderer.Render(cells[i].TwinSource ?? cells[i].Source)));
            }
            catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException)
            {
                twinFailures[i] = $"renderer: {ex.Message}";
            }
        }
        var pythonById = oracle.RunBatch(requests, PythonBatchTimeoutMs);

        // --- Sharpy arm: production compile + execute, sequential, `run` and never `emit`. ---
        var cachePath = Environment.GetEnvironmentVariable(CacheEnv);
        failures.AddRange(ReducedRunFailures(Environment.GetEnvironmentVariable("CI"), partial, limit, cachePath));
        var cache = LoadCache(cachePath);
        int cached = 0;
        int retried = 0;
        var importedWall = new Stopwatch();
        var runs = new SharpyRun[cells.Count];
        for (int i = 0; i < cells.Count; i++)
        {
            var key = SourceKey(cells[i].Source);
            if (cachePath != null && cache.TryGetValue(key, out var hit))
            {
                runs[i] = hit;
                cached++;
            }
            else
            {
                if (cells[i].NeedsStdlib)
                    importedWall.Start();
                runs[i] = RunSharpyRetryingATimeout(cells[i].Source, SharpyExecTimeoutMs, cells[i].NeedsStdlib, out var timedOutOnce);
                importedWall.Stop();
                if (timedOutOnce)
                    retried++;
                if (cachePath != null)
                    cache[key] = runs[i];
            }
        }
        if (cachePath != null)
            File.WriteAllText(cachePath, JsonSerializer.Serialize(cache));

        // --- Judge. ---
        var results = new List<CellResult>(cells.Count);
        for (int i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            PyOutcome py = cell.Family == Family.Seed
                ? cell.Python
                : pythonById.TryGetValue(i, out var verdict)
                    ? ClassifyPython(verdict)
                    : new PyOutcome(PyKind.SyntaxError, twinFailures.GetValueOrDefault(i, "no verdict from the runner"));
            var run = runs[i];
            var kind = ClassifySharpy(run);
            var control = twinFailures.TryGetValue(i, out var twin) ? twin : PythonControlFailure(cell, py);
            var cls = control != null ? VerdictClass.GeneratorBug : JudgeWithReason(cell, kind, run);
            results.Add(new CellResult(cell, run, kind, py, cls, control));
        }

        // --- Ratchet. ---
        var universe = pool.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var rows = LoadAllowlist(universe, out var loaderProblems);
        failures.AddRange(loaderProblems);

        var offenders = new List<CellResult>();
        var stale = new List<string>();
        var moved = new List<string>();
        var ineffective = new List<string>();
        var generatorBugs = results.Where(r => r.Class == VerdictClass.GeneratorBug).ToList();
        var harness = results.Where(r => r.Class == VerdictClass.Harness).ToList();
        foreach (var r in results)
        {
            var isRed = r.Class is VerdictClass.Ice or VerdictClass.FalseRefusal or VerdictClass.SilentWrong or VerdictClass.RuntimeThrow;
            rows.TryGetValue(r.Cell.Id, out var row);
            if (r.Class == VerdictClass.GeneratorBug && row != null)
                ineffective.Add($"{r.Cell.Id}: row names a GeneratorBug cell — not allowlistable");
            if (isRed && row == null)
                offenders.Add(r);
            else if (isRed && row!.Class != r.Class)
                moved.Add($"{r.Cell.Id}: listed as {row.Class}, now {r.Class} — update or delete the row");
            else if (!isRed && row != null && r.Class is not (VerdictClass.GeneratorBug or VerdictClass.Harness))
                stale.Add($"{r.Cell.Id}: listed as {row.Class}, now {r.Class} — STALE: delete the row");

            // D4: a row cites the issue whose fix turns it green, and that route is the code's. A hand-edited cite cannot hide here.
            if (isRed && row != null && row.Class == r.Class && row.Cite != ProposedCite(r.Cell, r.Class, r.Run))
                failures.Add($"{r.Cell.Id}: the row cites '{row.Cite}' and the route says '{ProposedCite(r.Cell, r.Class, r.Run)}'");
        }
        failures.AddRange(RefusalCodeFailures(results, partial));
        var models = ModelReaders(results, ModelPairing(pool).Judged);
        if (!partial)
        {
            failures.AddRange(ModelReaderFailures(models, ModelsReadByNothingCensus));
            var routedOn = results.SelectMany(r => ConsumerCodesRoutedOn(r.Cell, r.Class, r.Run)).ToHashSet(StringComparer.Ordinal);
            failures.AddRange(ConsumerCodeFailures(nameof(ConsumerIceCodes), ConsumerIceCodes, routedOn));
            failures.AddRange(ConsumerCodeFailures(nameof(ConsumerRefusalCodes), ConsumerRefusalCodes, routedOn));
        }

        wall.Stop();
        var report = WriteReport(pool, results, rows, offenders, stale, moved, ineffective, models, partial, cached, retried, wall.Elapsed, importedWall.Elapsed);
        WriteProposedAllowlist(results);

        Output.WriteLine(report);
        if (partial)
            Output.WriteLine($"*** PARTIAL RUN {StrideEnv}={limit}: the allowlist's guarantee is scoped to these cells. ***");
        if (cachePath != null)
            Output.WriteLine($"*** CACHED RUN {CacheEnv}: {cached}/{cells.Count} Sharpy results reused; never a gate. ***");

        foreach (var g in generatorBugs.Take(40))
            failures.Add($"GeneratorBug {g.Cell.Id}: {g.Control}");
        if (generatorBugs.Count > 40)
            failures.Add($"… {generatorBugs.Count - 40} more GeneratorBug cells");
        foreach (var h in harness.Take(20))
            failures.Add($"Harness {h.Cell.Id}: Sharpy {h.Kind}, exit {h.Run.ExitCode}, codes [{string.Join(",", h.Run.AllCodes)}]");
        foreach (var o in offenders.Take(40))
            failures.Add($"{o.Class} {o.Cell.Id} ({o.Cell.Rule}): Sharpy {Describe(o)}; tag {o.Cell.Tag}, model '{o.Cell.Model}'; python {o.Python}");
        if (offenders.Count > 40)
            failures.Add($"… {offenders.Count - 40} more non-allowlisted red cells");
        failures.AddRange(stale);
        failures.AddRange(moved);
        failures.AddRange(ineffective);
        if (failures.Count > 0)
            Assert.Fail($"{failures.Count} failures. {report}\n{string.Join("\n", failures)}");
    }

    /// <summary>A seed cell's python column is its verdict from the seed table (the renderer facts' control), not a batch run.</summary>
    private static string PythonText(CellResult r) => r.Cell.SeedPythonVerdict ?? r.Python.ToString();

    /// <summary>The verdict's text: a refusal and an internal failure are their codes, and a throw, which has none, is
    /// what the program wrote on the way out.</summary>
    private static string Describe(CellResult r)
        => r.Kind == SharpyKind.Ran
            ? $"Ran '{Normalize(r.Run.Stdout)}'"
            : $"{r.Kind} [{string.Join(",", r.Run.AllCodes.Distinct())}{(r.Run.CsCode != null ? " " + r.Run.CsCode : "")}]"
                + (r.Kind == SharpyKind.RuntimeThrow ? $" stderr '{FirstLineBounded(r.Run.Stderr)}'" : "");

    private static string FirstLineBounded(string text)
    {
        var line = text.TrimStart().Split('\n', 2)[0].TrimEnd();
        return line.Length <= 200 ? line : line[..200] + "…";
    }

    internal sealed record CellResult(
        NameCell Cell, SharpyRun Run, SharpyKind Kind, PyOutcome Python, VerdictClass Class, string? Control);

    private static Dictionary<string, SharpyRun> LoadCache(string? path)
    {
        if (path == null || !File.Exists(path))
            return new Dictionary<string, SharpyRun>(StringComparer.Ordinal);
        var loaded = JsonSerializer.Deserialize<Dictionary<string, CachedRun>>(File.ReadAllText(path))!;
        return loaded.ToDictionary(kv => kv.Key, kv => kv.Value.ToRun(), StringComparer.Ordinal);
    }

    private sealed record CachedRun(
        bool Success, int? ExitCode, bool ThrewInHarness, bool TimedOut, string Stdout, string Stderr,
        List<string> ErrorCodes, List<string> AllCodes, string? CsCode)
    {
        public SharpyRun ToRun() => new(Success, ExitCode, ThrewInHarness, TimedOut, Stdout, Stderr, ErrorCodes, AllCodes, CsCode);
    }

    private string WriteReport(
        IReadOnlyList<NameCell> pool,
        IReadOnlyList<CellResult> results,
        IReadOnlyDictionary<string, AllowRow> rows,
        IReadOnlyList<CellResult> offenders,
        IReadOnlyList<string> stale,
        IReadOnlyList<string> moved,
        IReadOnlyList<string> ineffective,
        ModelReadCensus models,
        bool partial,
        int cached,
        int retried,
        TimeSpan wall,
        TimeSpan importedWall)
    {
        int importedCells = results.Count(r => r.Cell.NeedsStdlib);
        double importedSecondsPerCell = importedCells == 0 ? 0 : importedWall.TotalSeconds / importedCells;
        var perFamily = results.GroupBy(r => r.Cell.Family).OrderBy(g => g.Key).ToDictionary(
            g => g.Key.ToString(),
            g => g.GroupBy(r => r.Class).OrderBy(c => c.Key).ToDictionary(c => c.Key.ToString(), c => c.Count()));
        int pythonAgreed = results.Count(r => r.Control == null);
        var report = new
        {
            commit = CurrentCommit(),
            pool = pool.Count,
            run = results.Count,
            coveragePercent = pool.Count == 0 ? 0 : 100.0 * results.Count / pool.Count,
            partial,
            cachedSharpyResults = cached,
            perFamily,
            perFamilyTargetOuter = results.GroupBy(r => $"{r.Cell.Family}/{r.Cell.Target}/{r.Cell.Outer}")
                .OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count()),
            pythonControlAgreed = pythonAgreed,
            pythonControlCells = results.Count,
            generatorBugs = results.Count(r => r.Class == VerdictClass.GeneratorBug),
            harness = results.Count(r => r.Class == VerdictClass.Harness),
            retried,
            allowlistSize = rows.Count,
            nonAllowlistedRed = offenders.Count,
            staleRows = stale,
            movedRows = moved,
            ineffectiveRows = ineffective,
            modelsReadByNothing = models.Unread.ToDictionary(e => e.Key, e => e.Value.Count),
            modelsReadByNothingTotal = models.UnreadCount,
            judgedPairs = models.JudgedPairs,
            judgedPairsReadByNothingElse = models.JudgedPairsReadByNothingElse,
            excludedAxes = Enum.GetNames<ExcludedAxis>(),
            rosters = RosterReport(results),
            unruledCells = results.Where(r => r.Cell.Tag == SharpyTag.Unruled).Select(r => new
            {
                id = r.Cell.Id,
                shape = r.Cell.Shape,
                sharpy = Describe(r),
                python = PythonText(r),
            }).ToList(),
            secondsPerCell = results.Count == 0 ? 0 : wall.TotalSeconds / results.Count,
            importedOuterCells = importedCells,
            importedOuterSecondsPerCell = importedSecondsPerCell,
            wallSeconds = wall.TotalSeconds,
        };

        var dir = ReportDirectory();
        File.WriteAllText(
            Path.Combine(dir, "name-resolution-differential-report.json"),
            JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        using (var writer = new StreamWriter(Path.Combine(dir, "name-resolution-differential-cells.jsonl")))
        {
            foreach (var r in results)
            {
                writer.WriteLine(JsonSerializer.Serialize(new
                {
                    id = r.Cell.Id,
                    family = r.Cell.Family.ToString(),
                    verdict = r.Class.ToString(),
                    tag = r.Cell.Tag.ToString(),
                    rule = r.Cell.Rule,
                    model = r.Cell.Model,
                    predicted = r.Cell.SeedPythonVerdict ?? r.Cell.Python.ToString(),
                    python = PythonText(r),
                    control = r.Control,
                    sharpy = Describe(r),
                    cs = r.Run.CsCode,
                    source = r.Cell.Source,
                }));
            }
        }

        var counts = string.Join("; ", perFamily.Select(f => $"{f.Key}: " + string.Join(" ", f.Value.Select(c => $"{c.Key}={c.Value}"))));
        return $"name-resolution-differential: pool {pool.Count}, run {results.Count}, python agreed {pythonAgreed}/{results.Count}, "
            + $"allowlist {rows.Count}, non-allowlisted {offenders.Count}, stale {stale.Count}, moved {moved.Count}, retried {retried}, "
            + $"models read by nothing {models.UnreadCount}, judged pairs {models.JudgedPairs} of which {models.JudgedPairsReadByNothingElse} read by nothing else, "
            + $"wall {wall.TotalSeconds:F1}s ({(results.Count == 0 ? 0 : wall.TotalSeconds / results.Count):F3}s/cell; "
            + $"imported outer {importedCells} cells at {importedSecondsPerCell:F3}s/cell). {counts}";
    }

    private static void WriteProposedAllowlist(IReadOnlyList<CellResult> results)
    {
        var lines = results
            .Where(r => r.Class is VerdictClass.Ice or VerdictClass.FalseRefusal or VerdictClass.SilentWrong or VerdictClass.RuntimeThrow)
            .OrderBy(r => r.Cell.Id, StringComparer.Ordinal)
            .Select(r => $"{r.Cell.Id} {r.Class} # {ProposedCite(r.Cell, r.Class, r.Run)}");
        File.WriteAllLines(Path.Combine(ReportDirectory(), "name-resolution-differential-proposed-allowlist.txt"), lines);
    }

    /// <summary>The report's sha, so its counts read `@ sha`. A tree with no git says so; the sweep's verdict does not depend on it.</summary>
    private static string CurrentCommit()
    {
        try
        {
            using var git = Process.Start(new ProcessStartInfo("git", "rev-parse --short HEAD")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = ReportDirectory(),
            })!;
            var sha = git.StandardOutput.ReadToEnd().Trim();
            git.WaitForExit();
            return git.ExitCode == 0 ? sha : "unknown";
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return "unknown";
        }
    }

    private static string ReportDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "sharpy.sln")))
            dir = dir.Parent;
        var tmp = Path.Combine(dir?.FullName ?? Path.GetTempPath(), ".claude", "tmp");
        Directory.CreateDirectory(tmp);
        return tmp;
    }
}
