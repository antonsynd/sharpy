using System.Linq;
using System.Text;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Tests.Integration;

/// <summary>
/// The block kinds of the #1560 matrix and one way to wrap a statement body in each of them.
/// Shared by <see cref="BlockScopeRedeclarationMatrixTests"/> (executing cells) and
/// <c>TargetBindingRecordingTests</c> (recorded facts), so both range over the same rows.
/// </summary>
internal static class BlockKinds
{
    /// <summary>A context manager for the <c>with</c> kind; harmless in every other program.</summary>
    public const string Prelude =
        "class Resource:\n" +
        "    name: str\n" +
        "    def __init__(self, name: str):\n" +
        "        self.name = name\n" +
        "    def __enter__(self) -> Self:\n" +
        "        return self\n" +
        "    def __exit__(self) -> None:\n" +
        "        pass\n\n";

    /// <summary>Kinds that take a statement body (the lambda-parameter and comprehension-target kinds do not).</summary>
    public static readonly string[] BodyKinds =
    {
        "if", "elif", "else", "while", "while-else", "for", "for-else",
        "try", "except", "try-else", "finally", "with", "match-arm", "defer", "nested-def",
    };

    /// <summary>A <c>defer</c> block runs at scope exit, after everything that follows it.</summary>
    public static bool RunsAtExit(string kind) => kind == "defer";

    public static FeatureFlags FeaturesFor(string kind)
        => kind == "defer" ? FeatureFlags.None.Enable("defer") : FeatureFlags.None;

    /// <summary>
    /// Wraps <paramref name="body"/> (lines at zero indentation, may contain its own nesting) in
    /// block kind <paramref name="kind"/>; <paramref name="i"/> makes the wrapper's own names
    /// unique so two wrappers can be siblings. The result is indented for a function body.
    /// </summary>
    public static string Wrap(string kind, int i, string body)
    {
        var (prefix, depth, suffix) = kind switch
        {
            "if" => (new[] { "if True:" }, 1, System.Array.Empty<string>()),
            "elif" => (new[] { "if False:", "    pass", "elif True:" }, 1, System.Array.Empty<string>()),
            "else" => (new[] { "if False:", "    pass", "else:" }, 1, System.Array.Empty<string>()),
            "while" => (new[] { $"d{i} = False", $"while not d{i}:" }, 1, new[] { $"    d{i} = True" }),
            "while-else" => (new[] { $"d{i} = False", $"while d{i}:", "    pass", "else:" }, 1, System.Array.Empty<string>()),
            "for" => (new[] { $"for i{i} in range(1):" }, 1, System.Array.Empty<string>()),
            "for-else" => (new[] { $"for i{i} in range(0):", "    pass", "else:" }, 1, System.Array.Empty<string>()),
            "try" => (new[] { "try:" }, 1, new[] { "except Exception:", "    pass" }),
            "except" => (new[] { "try:", $"    raise ValueError(\"e{i}\")", "except ValueError:" }, 1, System.Array.Empty<string>()),
            "try-else" => (new[] { "try:", "    pass", "except Exception:", "    pass", "else:" }, 1, System.Array.Empty<string>()),
            "finally" => (new[] { "try:", "    pass", "finally:" }, 1, System.Array.Empty<string>()),
            "with" => (new[] { $"with Resource(\"r{i}\") as r{i}:" }, 1, System.Array.Empty<string>()),
            "match-arm" => (new[] { $"match {i}:", $"    case {i}:" }, 2, new[] { "    case _:", "        pass" }),
            "defer" => (new[] { "defer:" }, 1, System.Array.Empty<string>()),
            "nested-def" => (new[] { $"def inner{i}() -> None:" }, 1, new[] { $"inner{i}()" }),
            "function-body" => (System.Array.Empty<string>(), 0, System.Array.Empty<string>()),
            _ => throw new System.ArgumentException($"unknown block kind '{kind}'", nameof(kind)),
        };

        var sb = new StringBuilder();
        foreach (var line in prefix)
            sb.Append("    ").Append(line).Append('\n');
        var pad = new string(' ', 4 * (depth + 1));
        foreach (var line in body.Split('\n'))
            sb.Append(pad).Append(line).Append('\n');
        foreach (var line in suffix)
            sb.Append("    ").Append(line).Append('\n');
        return sb.ToString();
    }

    /// <summary>A whole program: the prelude, <c>def main()</c>, then the given function-body text.</summary>
    public static string Program(string mainBody)
        => Program("", mainBody);

    /// <summary>A whole program: the prelude, module-level declarations, <c>def main()</c>, then the function-body text.</summary>
    public static string Program(string modulePrefix, string mainBody)
        => Prelude + modulePrefix + "def main() -> None:\n" + mainBody;

    // ================================================================
    // The binding-law matrix (#1974, P21a): store kind × spelling × predecessor
    // ================================================================

    /// <summary>
    /// The store kinds of the binding-law matrix: every <see cref="BodyKinds"/> body plus the
    /// function body itself (<c>function-body</c> — <see cref="Wrap"/> adds no wrapper).
    /// </summary>
    public static readonly string[] StoreKinds = BodyKinds.Append("function-body").ToArray();

    /// <summary>
    /// One spelling of a statement store of a name. <see cref="WritesThrough"/> IS the spelling's
    /// law: <c>true</c> — the store writes through to the nearest existing binding of the name and
    /// declares only when none exists (bare <c>x = e</c>, Stage 1 and Stage 2 alike); <c>false</c> —
    /// the store always introduces a fresh binding (every <c>let</c> and <c>var</c> form, #1974; and, in Stage 1,
    /// the annotated <c>x: T = e</c>, which shadows today). <see cref="Store"/> spells the store of
    /// <c>name</c> with the int <c>value</c>; the tuple and star forms also bind a fresh <c>y</c> /
    /// <c>rest</c>, which no predecessor ever names. <see cref="SlotType"/> is the stored name's
    /// type — <c>list[int]</c> for the star-LEAF spellings, where the name is the starred target
    /// and receives a list — and <see cref="Literal"/> spells an int value in that slot.
    /// </summary>
    public sealed record Spelling(
        string Id, bool WritesThrough, Introducer Introducer, System.Func<string, string, string> Store, string SlotType = "int")
    {
        public string Literal(string value) => SlotType == "int" ? value : $"[{value}]";
    }

    /// <summary>
    /// The spelling axis. <c>let-tuple</c> (literal RHS) reaches the inline binder of
    /// <c>CheckTupleUnpackingElements</c>; <c>let-star</c> reaches <c>BindAssignmentUnpackingIdentifier</c>
    /// — the two tuple binder sites besides the identifier arm, so a seam that gates only one arm
    /// leaves the other spelling red. <c>bare-tuple</c> and <c>bare-star</c> are the write-through
    /// controls on those two binders: each must write through to every existing binding and be
    /// refused SPY0225 on reaching a const (lead ruling, P21a: in contract — the star binder had no
    /// const refusal and crashed instead).
    /// </summary>
    public static readonly Spelling[] Spellings = WithVarTwins(
        new("bare", WritesThrough: true, Introducer: Introducer.None, (n, v) => $"{n} = {v}"),
        new("annotated", WritesThrough: false, Introducer: Introducer.None, (n, v) => $"{n}: int = {v}"),
        new("let", WritesThrough: false, Introducer: Introducer.Let, (n, v) => $"let {n} = {v}"),
        new("let-annotated", WritesThrough: false, Introducer: Introducer.Let, (n, v) => $"let {n}: int = {v}"),
        new("let-tuple", WritesThrough: false, Introducer: Introducer.Let, (n, v) => $"let {n}, y = {v}, 3"),
        new("let-star", WritesThrough: false, Introducer: Introducer.Let, (n, v) => $"let {n}, *rest = [{v}, 3]"),
        new("bare-tuple", WritesThrough: true, Introducer: Introducer.None, (n, v) => $"{n}, y = {v}, 3"),
        new("bare-star", WritesThrough: true, Introducer: Introducer.None, (n, v) => $"{n}, *rest = [{v}, 3]"),
        // The star-LEAF position (#1974, P21a): the predecessor's name is the starred target, not
        // the head — the star arm of BindUnpackingLeaf, flat and nested.
        new("bare-star-leaf", WritesThrough: true, Introducer: Introducer.None, (n, v) => $"y, *{n} = [0, {v}]", "list[int]"),
        new("let-star-leaf", WritesThrough: false, Introducer: Introducer.Let, (n, v) => $"let y, *{n} = [0, {v}]", "list[int]"),
        new("bare-nested-star-leaf", WritesThrough: true, Introducer: Introducer.None, (n, v) => $"y, (z, *{n}) = 0, [0, {v}]", "list[int]"),
        new("let-nested-star-leaf", WritesThrough: false, Introducer: Introducer.Let, (n, v) => $"let y, (z, *{n}) = 0, [0, {v}]", "list[int]"));

    /// <summary>The spellings, each <c>let</c> form followed by the same form under <c>var</c>: both introduce, over every predecessor.</summary>
    private static Spelling[] WithVarTwins(params Spelling[] spellings) => spellings
        .SelectMany(s => s.Introducer != Introducer.Let ? new[] { s } : new[]
        {
            s,
            s with { Id = "var" + s.Id["let".Length..], Introducer = Introducer.Var, Store = (n, v) => "var" + s.Store(n, v)["let".Length..] },
        })
        .ToArray();

    public enum PredecessorScope { None, SameScope, EnclosingBlock, EnclosingFunction, Module }

    /// <summary>
    /// Where an existing binding of the stored name lives before the store, and whether it is
    /// <c>const</c> — or, with <see cref="IsDef"/>, a nested <c>def x()</c> in the same scope, which
    /// no statement store of the name may rebind or shadow.
    /// </summary>
    public sealed record Predecessor(string Id, PredecessorScope Scope, bool IsConst, bool IsDef = false);

    public static readonly Predecessor[] Predecessors =
    {
        new("none", PredecessorScope.None, IsConst: false),
        new("same-scope", PredecessorScope.SameScope, IsConst: false),
        new("enclosing-block", PredecessorScope.EnclosingBlock, IsConst: false),
        new("enclosing-function", PredecessorScope.EnclosingFunction, IsConst: false),
        new("module-variable", PredecessorScope.Module, IsConst: false),
        new("module-const", PredecessorScope.Module, IsConst: true),
        new("same-scope-const", PredecessorScope.SameScope, IsConst: true),
        new("enclosing-function-const", PredecessorScope.EnclosingFunction, IsConst: true),
        // A same-scope class is not a cell: a class declared inside a function body is refused
        // SPY0202 before any store (measured @ 3b582f581), so it has no predecessor to test.
        new("same-scope-def", PredecessorScope.SameScope, IsConst: false, IsDef: true),
    };

    /// <summary>The law: the store writes through iff its spelling does AND a binding exists to write to.</summary>
    public static bool StoreWritesThrough(Spelling spelling, Predecessor predecessor)
        => spelling.WritesThrough && predecessor.Scope != PredecessorScope.None;

    /// <summary>
    /// N6 (plan-074752 D6, A6): does the predecessor sit across a function boundary from the store? A module binding always does
    /// (<c>main</c> is a function), and an enclosing block's or function's does for the <c>nested-def</c> kind, whose store is in
    /// <c>inner1</c>. Across that boundary the write-through law holds only under <c>global</c> / <c>nonlocal</c>: refused
    /// undeclared (SPY0621), writes through declared.
    /// </summary>
    public static bool CrossesAFunction(string kind, Predecessor predecessor)
        => predecessor.Scope == PredecessorScope.Module
           || (kind == "nested-def" && predecessor.Scope is PredecessorScope.EnclosingBlock or PredecessorScope.EnclosingFunction);

    /// <summary>
    /// The declaration axis (plan-074752 D6): <c>global x</c> / <c>nonlocal x</c> in the storing function, for a write-through
    /// spelling over a predecessor across a function boundary. An introducing spelling under a declaration is a declared name's
    /// binder target (SPY0623, R-KX / Q4), which the name-resolution differential's axis 12 generates; it is no write-through cell.
    /// </summary>
    public static bool HasDeclaredTwin(string kind, Spelling spelling, Predecessor predecessor)
        => spelling.WritesThrough && CrossesAFunction(kind, predecessor);

    /// <summary>The declaration's keyword: <c>global</c> over the module, <c>nonlocal</c> over the function that encloses <c>inner1</c>.</summary>
    public static string DeclarationKeyword(Predecessor predecessor)
        => predecessor.Scope == PredecessorScope.Module ? "global" : "nonlocal";

    /// <summary>
    /// The law's refusal (SPY0225): a store is refused when it would reach a <c>const</c> — by
    /// writing through to it, or, without a keyword, by re-declaring it in the SAME scope. A <c>let</c> or <c>var</c>
    /// shadows a <c>const</c> of any scope of the function (Q1), the annotated form an OUTER one.
    /// </summary>
    public static bool StoreRefused(Spelling spelling, Predecessor predecessor)
        => predecessor.IsConst
           && ((predecessor.Scope == PredecessorScope.SameScope && spelling.Introducer == Introducer.None)
               || StoreWritesThrough(spelling, predecessor));

    /// <summary>
    /// The law's refusal code for a cell, or null when it runs: SPY0204 for EVERY spelling over a
    /// same-scope <c>def</c> of the name (a function is not a variable, so no store — write-through
    /// or introducing — may bind it); SPY0225 per <see cref="StoreRefused"/>.
    /// </summary>
    public static string? RefusalCode(Spelling spelling, Predecessor predecessor)
        => predecessor.IsDef ? "SPY0204"
            : StoreRefused(spelling, predecessor) ? "SPY0225"
            : null;

    /// <summary>
    /// The law's refusal code with N6's half (plan-074752 D6): a write-through spelling over a predecessor across a function
    /// boundary is SPY0621 undeclared and writes through declared; over a <c>const</c> it is SPY0225 either way (D2: the
    /// declaration over a constant is refused as any write to it is). Otherwise <see cref="RefusalCode(Spelling, Predecessor)"/>.
    /// </summary>
    public static string? RefusalCode(string kind, Spelling spelling, Predecessor predecessor, bool declared)
        => RefusalCode(spelling, predecessor) is { } code ? code
            : spelling.WritesThrough && CrossesAFunction(kind, predecessor) && !declared ? "SPY0621"
            : null;

    /// <summary>
    /// A generated binding-law program. <see cref="ExpectedOutput"/> (a run) or
    /// <see cref="ExpectedCode"/> (a refusal) is COMPUTED from <see cref="StoreWritesThrough"/> /
    /// <see cref="StoreRefused"/>, never tabled by hand.
    /// </summary>
    public sealed record BindingLawCell(
        string Kind, Spelling Spelling, Predecessor Predecessor, string Source, string? ExpectedOutput, string? ExpectedCode, bool Declared = false)
    {
        /// <summary>The cell's name inside its kind, the ratchet key's second half.</summary>
        public string Cell => $"{Spelling.Id}/{Predecessor.Id}{(Declared ? "/declared" : "")}";
    }

    /// <summary>
    /// Why a (kind, predecessor) pair has no cell, or null. The function body is the outermost
    /// function scope: it has no enclosing block, and its enclosing-function predecessor IS the
    /// same-scope cell.
    /// </summary>
    public static string? BindingLawNotApplicable(string kind, Predecessor predecessor)
        => kind == "function-body" && predecessor.Scope is PredecessorScope.EnclosingBlock or PredecessorScope.EnclosingFunction
            ? "the function body has no enclosing block, and its enclosing function is its own scope (the same-scope cell)"
            : null;

    /// <summary>
    /// Builds the program for one binding-law cell. The store <c>x = 2</c> (in the cell's
    /// spelling) sits in a <paramref name="kind"/> body and is followed by <c>print(x)</c>; a
    /// predecessor <c>x = 1</c> is planted at the predecessor's scope, and the program then reads
    /// the PREDECESSOR binding so that write-through (prints 2) and introduce (prints 1) differ:
    /// <list type="bullet">
    /// <item>same scope — a lambda planted beside the predecessor captures it (<c>print(get())</c>
    /// after the store: C# captures the variable, so only a write-through reaches it);</item>
    /// <item>enclosing block / enclosing function — <c>print(x)</c> after the block;</item>
    /// <item>module — <c>print(outer_x())</c> after the block, a module function reading the module binding.</item>
    /// </list>
    /// A <c>defer</c> body runs at the exit of its enclosing block, so for that kind the outer read
    /// is itself a <c>defer</c> registered BEFORE the store's (LIFO: it runs after), which keeps
    /// the printed order "inner, then outer" for every kind.
    /// </summary>
    public static BindingLawCell BindingLaw(string kind, Spelling spelling, Predecessor predecessor, bool declared = false)
    {
        if (declared && !HasDeclaredTwin(kind, spelling, predecessor))
            throw new System.ArgumentException($"{kind}/{spelling.Id}/{predecessor.Id} has no declared twin", nameof(declared));
        var scope = predecessor.Scope;
        var plant = (predecessor.IsConst ? "const " : "") + $"x: {spelling.SlotType} = {spelling.Literal("1")}";

        var inner = new System.Collections.Generic.List<string>();
        // The storing function declares the name: inner1 for the nested-def kind, main otherwise (below).
        if (declared && kind == "nested-def")
            inner.Add($"{DeclarationKeyword(predecessor)} x");
        var capturesPredecessor = scope == PredecessorScope.SameScope && RefusalCode(spelling, predecessor) == null;
        if (predecessor.IsDef)
        {
            inner.Add("def x() -> None:");
            inner.Add("    pass");
        }
        else if (scope == PredecessorScope.SameScope)
        {
            inner.Add(plant);
            if (capturesPredecessor)
                inner.Add($"get: () -> {spelling.SlotType} = lambda: x");
        }

        inner.Add(spelling.Store("x", "2"));
        inner.Add("print(x)");
        if (capturesPredecessor)
            inner.Add("print(get())");

        var outerRead = scope switch
        {
            PredecessorScope.EnclosingBlock or PredecessorScope.EnclosingFunction => "print(x)",
            PredecessorScope.Module => "print(outer_x())",
            _ => null,
        };

        var level = new StringBuilder();
        if (scope is PredecessorScope.EnclosingBlock or PredecessorScope.EnclosingFunction)
            level.Append("    ").Append(plant).Append('\n');
        if (outerRead != null && RunsAtExit(kind))
            level.Append("    defer:\n        ").Append(outerRead).Append('\n');
        level.Append(Wrap(kind, 1, string.Join("\n", inner)));
        if (outerRead != null && !RunsAtExit(kind))
            level.Append("    ").Append(outerRead).Append('\n');

        var mainBody = level.ToString();
        if (scope == PredecessorScope.EnclosingBlock)
            mainBody = "    if True:\n" + string.Concat(mainBody.Split('\n').Select(l => l.Length == 0 ? "" : "    " + l + "\n"));
        if (declared && kind != "nested-def")
            mainBody = $"    {DeclarationKeyword(predecessor)} x\n" + mainBody;

        var modulePrefix = scope == PredecessorScope.Module
            ? plant + $"\n\ndef outer_x() -> {spelling.SlotType}:\n    return x\n\n"
            : "";

        string? expectedOutput = null;
        string? expectedCode = null;
        if (RefusalCode(kind, spelling, predecessor, declared) is { } refusal)
        {
            expectedCode = refusal;
        }
        else
        {
            var lines = new System.Collections.Generic.List<string> { spelling.Literal("2") };
            if (scope != PredecessorScope.None)
                lines.Add(spelling.Literal(StoreWritesThrough(spelling, predecessor) ? "2" : "1"));
            expectedOutput = string.Join("\n", lines);
        }

        return new BindingLawCell(kind, spelling, predecessor, Program(modulePrefix, mainBody), expectedOutput, expectedCode, declared);
    }

    /// <summary>Every applicable binding-law cell, in kind × spelling × predecessor × declaration order.</summary>
    public static System.Collections.Generic.IEnumerable<BindingLawCell> BindingLawCells()
    {
        foreach (var kind in StoreKinds)
            foreach (var spelling in Spellings)
                foreach (var predecessor in Predecessors)
                    if (BindingLawNotApplicable(kind, predecessor) == null)
                    {
                        yield return BindingLaw(kind, spelling, predecessor);
                        if (HasDeclaredTwin(kind, spelling, predecessor))
                            yield return BindingLaw(kind, spelling, predecessor, declared: true);
                    }
    }

    /// <summary>The cell with id <c>kind/spelling/predecessor[/declared]</c> (theory rows carry ids, not records).</summary>
    public static BindingLawCell BindingLawCellById(string id)
    {
        var parts = id.Split('/');
        return BindingLaw(
            parts[0],
            Spellings.Single(s => s.Id == parts[1]),
            Predecessors.Single(p => p.Id == parts[2]),
            declared: parts.Length > 3 && parts[3] == "declared");
    }

    /// <summary>
    /// Ratcheted known-red cells (verification-contract §1: an allowlist entry cites an issue and is
    /// deleted when fixed). The #1560 cells have been empty since the 2026-08-27 round: <c>for-else</c>/<c>while-else</c>
    /// bodies are type-checked (#1659) and their UseBeforeAssign cells flipped to
    /// <c>DefinitelyRunBeforeSibling</c> once DA-proved bare locals gained a definite initializer
    /// (#1656); the <c>defer</c> entry drained when the CFG builder gained a scope-exit model for
    /// defer bodies (#1657, f2d5270b7).
    /// <para>
    /// The binding-law entries (#1974, P21a) were red-first and drained when the introduce seam
    /// (<c>TypeChecker.StatementStorePredecessor</c>) landed: every <c>let</c> spelling is fresh over
    /// every predecessor, and every write-through store that reaches a <c>const</c> — the star
    /// binder's included — is refused SPY0225.
    /// </para>
    /// <para>
    /// The star-leaf and same-scope-def entries (#1974, P21a) drained when the starred leaf of an
    /// assignment went through the same seam as every other leaf (<c>BindUnpackingLeaf</c> →
    /// <c>BindAssignmentUnpackingIdentifier</c> → <c>StatementStorePredecessor</c>) and every leaf
    /// binder asked <c>TryReportNonVariableRedefinition</c> (SPY0204).
    /// </para>
    /// </summary>
    private static readonly System.Collections.Generic.Dictionary<(string Kind, string Cell), string> KnownRed = new()
    {
    };

    /// <summary>
    /// Runs a cell's assertion. A cell not in <see cref="KnownRed"/> must pass. A known-red cell
    /// must still FAIL its assertion: the moment it passes, this fails loudly so the entry (and
    /// the issue) are drained — never a silent skip.
    /// </summary>
    public static void Cell(string kind, string cell, System.Action assertion)
    {
        // A "*" kind entry holds the cell red in every kind (a class of cells red for one reason).
        if (!KnownRed.TryGetValue((kind, cell), out var issue) && !KnownRed.TryGetValue(("*", cell), out issue))
        {
            assertion();
            return;
        }

        try
        {
            assertion();
        }
        catch (Xunit.Sdk.XunitException)
        {
            return; // still red, as the issue records
        }

        Xunit.Assert.Fail($"[{kind}/{cell}] now passes — {issue} is fixed for this cell: delete its KnownRed entry.");
    }
}
