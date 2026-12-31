using System;
using System.Collections.Generic;
using System.Linq;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Tests.Integration;

/// <summary>
/// The generator of <see cref="KeywordBindingMatrixTests"/> (P21b, #1974 / #2144 / #2125 / #2150): what a
/// binding's INTRODUCER means — <c>let</c> (assigned once), <c>var</c> (mutable), and the keyword walrus
/// <c>(let x := e)</c> / <c>(var x := e)</c> — and which BINDING every read, store and definite-assignment
/// question is about. Each family is a product of closed axes; each expectation is computed from a law, never tabled per cell.
/// </summary>
internal static class KeywordBindingCells
{
    /// <summary>
    /// One generated program. Exactly one expectation is set: <see cref="Output"/> (it runs and prints this),
    /// <see cref="Code"/> (it is refused, and every error carries this code, or one of these joined by <c>|</c>), or <see cref="Twin"/> (it has the verdict of
    /// the twin program: the same output and the same C#, or the same error codes). <see cref="Lib"/> is a second module;
    /// <see cref="Feature"/> an experimental feature the program needs.
    /// </summary>
    internal sealed record Cell(string Id, string Source, string? Output = null, string? Code = null, string? Twin = null, string? Lib = null, string? Feature = null);

    private const string ReadOnlyCode = "SPY0225";
    private const string UnassignedCode = "SPY0600";
    private const string UnknownNameCode = "SPY0200";
    private const string RedeclaredCode = "SPY0204";

    internal static readonly string[] Families =
    {
        "introduce", "store", "header", "definite", "binding", "argument", "declare", "module-store", "redeclare", "callable", "target",
    };

    internal static IEnumerable<Cell> Of(string family) => family switch
    {
        "introduce" => Introduce(),
        "store" => Store(),
        "header" => Header(),
        "definite" => Definite(),
        "binding" => Binding(),
        "argument" => Argument(),
        "declare" => Declare(),
        "module-store" => ModuleStore(),
        "redeclare" => Redeclare(),
        "callable" => Callable(),
        "target" => Target(),
        _ => throw new ArgumentOutOfRangeException(nameof(family)),
    };

    private static string Indent(string text, int depth = 1)
        => string.Concat(text.Split('\n').Where(l => l.Length > 0).Select(l => new string(' ', 4 * depth) + l + "\n"));

    private static string InMain(string body) => "def main() -> None:\n" + Indent(body);

    // ================================================================
    // introduce: `var` over the binding-law matrix (R-TN, R-TS, R-UB)
    // ================================================================

    /// <summary>The <c>var</c> twins of <see cref="BlockKinds.Spellings"/>' <c>let</c> forms: each introduces a fresh binding over every predecessor.</summary>
    internal static readonly BlockKinds.Spelling[] VarSpellings = BlockKinds.Spellings.Where(s => s.IsLet)
        .Select(s => new BlockKinds.Spelling(
            "var" + s.Id["let".Length..], WritesThrough: false, IsLet: false,
            (n, v) => "var" + s.Store(n, v)["let".Length..], s.SlotType))
        .ToArray();

    /// <summary>
    /// A same-scope <c>const</c> under <c>var</c> has no cell: whether a declaring keyword shadows it (R-UB's text) or is refused
    /// (R-LD's, and <c>let</c>'s behaviour today) is a question for the owner, recorded in the plan.
    /// </summary>
    internal static bool AwaitsTheOwner(BlockKinds.Predecessor p) => p.IsConst && p.Scope == BlockKinds.PredecessorScope.SameScope;

    private static IEnumerable<Cell> Introduce()
        => from kind in BlockKinds.StoreKinds
           from spelling in VarSpellings
           from predecessor in BlockKinds.Predecessors
           where BlockKinds.BindingLawNotApplicable(kind, predecessor) == null && !AwaitsTheOwner(predecessor)
           let law = BlockKinds.BindingLaw(kind, spelling, predecessor)
           select new Cell($"introduce/{spelling.Id}/{predecessor.Id}/{kind}", law.Source, law.ExpectedOutput, law.ExpectedCode, Feature: kind == "defer" ? "defer" : null);

    // ================================================================
    // store: every store form over every introducer (R-TN: `let` is assigned once; `var` is not)
    // ================================================================

    /// <summary>What a store form needs: the slot's first value, the statement, what the read prints after it, and how to read it.</summary>
    private sealed record StoreForm(string Id, string First, string Statement, string After, string Read = "x");

    private const string StorePrelude =
        "class Mat:\n    v: int\n    def __init__(self, v: int):\n        self.v = v\n    def __matmul__(self, other: Mat) -> Mat:\n        return Mat(self.v * other.v)\n\n" +
        "def empty() -> int?:\n    return None()\n\n" +
        "def give(r: out int) -> bool:\n    r = 9\n    return True\n\n" +
        "def bump(r: ref int) -> None:\n    r = r + 1\n\n";

    /// <summary>The operator forms: the image of <see cref="AssignmentOperator"/>. A new operator throws here until it has a cell.</summary>
    private static StoreForm OperatorForm(AssignmentOperator op) => op switch
    {
        AssignmentOperator.Assign => new("Assign", "7", "x = 2", "2"),
        AssignmentOperator.PlusAssign => new("PlusAssign", "7", "x += 2", "9"),
        AssignmentOperator.MinusAssign => new("MinusAssign", "7", "x -= 2", "5"),
        AssignmentOperator.StarAssign => new("StarAssign", "7", "x *= 2", "14"),
        AssignmentOperator.SlashAssign => new("SlashAssign", "7.0", "x /= 2.0", "3.5"),
        AssignmentOperator.DoubleSlashAssign => new("DoubleSlashAssign", "7", "x //= 2", "3"),
        AssignmentOperator.PercentAssign => new("PercentAssign", "7", "x %= 2", "1"),
        AssignmentOperator.PowerAssign => new("PowerAssign", "7", "x **= 2", "49"),
        AssignmentOperator.AndAssign => new("AndAssign", "7", "x &= 2", "2"),
        AssignmentOperator.OrAssign => new("OrAssign", "5", "x |= 2", "7"),
        AssignmentOperator.XorAssign => new("XorAssign", "7", "x ^= 2", "5"),
        AssignmentOperator.LeftShiftAssign => new("LeftShiftAssign", "7", "x <<= 2", "28"),
        AssignmentOperator.RightShiftAssign => new("RightShiftAssign", "7", "x >>= 2", "1"),
        AssignmentOperator.NullCoalesceAssign => new("NullCoalesceAssign", "empty()", "x ??= 2", "2", "x.unwrap()"),
        AssignmentOperator.MatMulAssign => new("MatMulAssign", "Mat(7)", "x @= Mat(2)", "14", "x.v"),
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, "a new assignment operator needs a store cell"),
    };

    private static readonly StoreForm[] StoreForms = Enum.GetValues<AssignmentOperator>().Select(OperatorForm).Concat(new StoreForm[]
    {
        new("tuple-leaf", "7", "x, t0 = 2, 0", "2"),
        new("nested-leaf", "7", "t0, (x, t1) = 0, (2, 0)", "2"),
        new("star-head", "7", "x, *t0 = [2, 0]", "2"),
        new("star-leaf", "[7]", "t0, *x = [0, 2]", "[2]"),
        new("walrus", "7", "print((x := 2) > 5)", "False\n2"),
        new("out-argument", "7", "give(out x)", "9"),
        new("ref-argument", "7", "bump(ref x)", "8"),
        new("inline-out", "7", "give(out x: int)", "9"),
    }).ToArray();

    /// <summary>The introducers, each with the keyword that decides the law. <c>out var x</c> has no cell: it awaits the owner.</summary>
    private static readonly (string Id, bool IsLet, Func<string, string> Text)[] Introducers =
    {
        ("let", true, v => $"let x = {v}"),
        ("var", false, v => $"var x = {v}"),
        ("let-annotated", true, v => $"let x: int = {v}"),
        ("var-annotated", false, v => $"var x: int = {v}"),
        ("let-tuple", true, v => $"let x, y0 = {v}, 0"),
        ("var-tuple", false, v => $"var x, y0 = {v}, 0"),
        ("let-star", true, v => $"let x, *y0 = [{v}, 0]"),
        ("var-star", false, v => $"var x, *y0 = [{v}, 0]"),
        ("let-walrus", true, v => $"y0 = (let x := {v}) + 1"),
        ("var-walrus", false, v => $"y0 = (var x := {v}) + 1"),
        ("out-let", true, _ => "give(out let x)"),
    };

    private static readonly string[] StorePositions = { "same-scope", "nested-block", "loop", "nested-def" };

    /// <summary>An inline <c>out x: int</c> under <c>nonlocal x</c> is a declared name's binder target (SPY0623, R-KX), which the name-resolution differential owns.</summary>
    private static bool StoreNotApplicable(StoreForm form, string position) => form.Id == "inline-out" && position == "nested-def";

    private static IEnumerable<Cell> Store()
        => from intro in Introducers
           from form in StoreForms
           where form.Id == "Assign" || intro.Id is "let" or "var"
           from position in StorePositions
           where !StoreNotApplicable(form, position)
           let store = position switch
           {
               "same-scope" => form.Statement,
               "nested-block" => "if True:\n    " + form.Statement,
               "loop" => "for i0 in range(1):\n    " + form.Statement,
               "nested-def" => "def inner() -> None:\n    nonlocal x\n    " + form.Statement + "\ninner()",
               _ => throw new ArgumentOutOfRangeException(position),
           }
           let source = StorePrelude + InMain($"{intro.Text(form.First)}\n{store}\nprint({form.Read})")
           let feature = form.Id == "MatMulAssign" ? "matmul" : null
           select intro.IsLet
               ? new Cell($"store/{intro.Id}/{form.Id}/{position}", source, Code: ReadOnlyCode, Feature: feature)
               : new Cell($"store/{intro.Id}/{form.Id}/{position}", source, Output: form.After, Feature: feature);

    // ================================================================
    // header: the keyword walrus' construct scope (R-UC)
    // ================================================================

    internal enum Reach
    {
        /// <summary>The walrus' own binding is in scope and assigned.</summary>
        Own,

        /// <summary>In scope, and not assigned on this path.</summary>
        OwnUnassigned,

        /// <summary>Outside the walrus' construct: the outer binding of the name, or none.</summary>
        Outer,
    }

    /// <summary>
    /// The read positions of each construct that can hold a keyword walrus. <c>KW</c> is the keyword; <c>f</c> returns its
    /// argument; the read is <c>x</c>. <c>Own</c> is what the read prints when it reaches the walrus' binding.
    /// </summary>
    internal static readonly (string Construct, string Read, Reach Reach, string Own, string Body)[] HeaderReads =
    {
        ("if", "body", Reach.Own, "4", "if (KW x := f(4)) > 0:\n    print(x)"),
        ("if", "later-test", Reach.Own, "yes", "if (KW x := f(4)) > 9:\n    pass\nelif str(x) == \"4\":\n    print(\"yes\")\nelse:\n    print(\"no\")"),
        ("if", "later-body", Reach.Own, "4", "if (KW x := f(4)) > 9:\n    pass\nelif t:\n    print(x)"),
        ("if", "else", Reach.Own, "4", "if (KW x := f(4)) > 9:\n    pass\nelse:\n    print(x)"),
        ("if", "else-unassigned", Reach.OwnUnassigned, "", "if t and (KW x := f(4)) > 9:\n    pass\nelse:\n    print(x)"),
        ("if", "closure", Reach.Own, "4", "if (KW x := f(4)) > 0:\n    g = lambda: x\n    print(g())"),
        ("if", "after", Reach.Outer, "", "if (KW x := f(4)) > 0:\n    pass\nprint(x)"),
        ("elif", "body", Reach.Own, "4", "if not t:\n    pass\nelif (KW x := f(4)) > 0:\n    print(x)"),
        ("elif", "else", Reach.Own, "4", "if not t:\n    pass\nelif (KW x := f(4)) > 9:\n    pass\nelse:\n    print(x)"),
        ("elif", "later-body", Reach.Own, "4", "if not t:\n    pass\nelif (KW x := f(4)) > 9:\n    pass\nelif t:\n    print(x)"),
        ("elif", "earlier-body", Reach.Outer, "", "if t:\n    print(x)\nelif (KW x := f(4)) > 0:\n    pass"),
        ("elif", "after", Reach.Outer, "", "if not t:\n    pass\nelif (KW x := f(4)) > 0:\n    pass\nprint(x)"),
        ("while", "body", Reach.Own, "0\n1", "n: int = 0\nwhile (KW x := f(n)) < 2:\n    print(x)\n    n += 1"),
        ("while", "body-fresh-per-pass", Reach.Own, "[0, 1]", "n: int = 0\nfs: list[() -> object] = []\nwhile (KW x := f(n)) < 2:\n    fs.append(lambda: x)\n    n += 1\nprint([g() for g in fs])"),
        ("while", "else", Reach.Own, "2", "n: int = 0\nwhile (KW x := f(n)) < 2:\n    n += 1\nelse:\n    print(x)"),
        ("while", "after", Reach.Outer, "", "n: int = 0\nwhile (KW x := f(n)) < 2:\n    n += 1\nprint(x)"),
        ("comprehension", "element-from-filter", Reach.Own, "[4]", "print([x for v in [4] if (KW x := f(v)) > 0])"),
        ("comprehension", "later-filter", Reach.Own, "[4]", "print([v for v in [4] if (KW x := f(v)) > 0 if str(x) == \"4\"])"),
        ("comprehension", "later-operand", Reach.Own, "[8]", "print([(KW x := f(v)) + x for v in [4]])"),
        ("comprehension", "after", Reach.Outer, "", "ys = [(KW x := f(v)) for v in [4]]\nprint(x)"),
        ("generator", "element-from-filter", Reach.Own, "4", "print(sum(x for v in [4] if (KW x := f(v)) > 0))"),
        ("generator", "later-operand", Reach.Own, "8", "print(sum((KW x := f(v)) + x for v in [4]))"),
        ("lambda", "later-operand", Reach.Own, "8", "g = lambda: (KW x := f(4)) + x\nprint(g())"),
        ("lambda", "after", Reach.Outer, "", "g = lambda: (KW x := f(4))\nprint(x)"),
        ("statement", "later-operand", Reach.Own, "8", "print((KW x := f(4)) + x)"),
        ("statement", "next-statement", Reach.Own, "4", "y0 = (KW x := f(4)) + 1\nprint(x)"),
        ("statement", "after-block", Reach.Outer, "", "if t:\n    y0 = (KW x := f(4)) + 1\nprint(x)"),
    };

    private static IEnumerable<Cell> Header()
        => from row in HeaderReads
           from keyword in new[] { "let", "var" }
           from outer in new[] { "no-outer", "outer" }
           // The outer binding has another type, so a walrus that wrote it could not compile.
           let source = "def f(n: int) -> int:\n    return n\n\n" + InMain("t = f(1) == 1\n" + (outer == "outer" ? "x = \"o\"\n" : "") + row.Body.Replace("KW", keyword))
           let id = $"header/{keyword}/{row.Construct}/{row.Read}/{outer}"
           select row.Reach switch
           {
               Reach.Own => new Cell(id, source, Output: row.Own),
               Reach.OwnUnassigned => new Cell(id, source, Code: UnassignedCode),
               _ => outer == "outer" ? new Cell(id, source, Output: "o") : new Cell(id, source, Code: UnknownNameCode),
           };

    // ================================================================
    // definite: a walrus under a connective (#2144; C# §9.4.4.22-28, the when-true / when-false states)
    // ================================================================

    /// <summary>A condition: a leaf (<c>c</c> true, <c>w</c> the walrus, <c>r</c> a read of its name), a negation or a connective.</summary>
    private sealed record Condition(string Op, Condition? Left = null, Condition? Right = null)
    {
        public string Id => Left == null ? Op : Right == null ? $"not({Left.Id})" : $"({Left.Id}-{Op}-{Right.Id})";

        public string Text(string keyword) => Op switch
        {
            "c" => "c",
            "w" => $"({keyword}m := f(5)) > 0",
            "r" => "m > 1",
            "not" => $"(not {Left!.Text(keyword)})",
            _ => $"({Left!.Text(keyword)} {Op} {Right!.Text(keyword)})",
        };

        /// <summary>The condition as a test: the outermost connective without its parentheses, so both spellings are generated.</summary>
        public string Test(string keyword) => Right == null ? Text(keyword) : $"{Left!.Text(keyword)} {Op} {Right.Text(keyword)}";

        /// <summary>Whether the name is read to the left of the walrus that introduces it.</summary>
        public bool ReadsBeforeTheWalrus => Left?.Op == "r" || Left?.ReadsBeforeTheWalrus == true;

        /// <summary>The value at run time (every leaf is true) and whether the walrus ran.</summary>
        public bool Value(ref bool ran)
        {
            switch (Op)
            {
                case "w":
                    ran = true;
                    return true;
                case "c" or "r":
                    return true;
                case "not":
                    return !Left!.Value(ref ran);
                default:
                    var left = Left!.Value(ref ran);
                    return Op == "and" ? left && Right!.Value(ref ran) : left || Right!.Value(ref ran);
            }
        }

        /// <summary>The definite-assignment states after the condition, given the state before it; <paramref name="ok"/> falls on a read that is not assigned.</summary>
        public (bool WhenTrue, bool WhenFalse) States(bool before, ref bool ok)
        {
            switch (Op)
            {
                case "w":
                    return (true, true);
                case "c":
                    return (before, before);
                case "r":
                    ok &= before;
                    return (before, before);
                case "not":
                    var inner = Left!.States(before, ref ok);
                    return (inner.WhenFalse, inner.WhenTrue);
                default:
                    var left = Left!.States(before, ref ok);
                    var right = Right!.States(Op == "and" ? left.WhenTrue : left.WhenFalse, ref ok);
                    return Op == "and"
                        ? (right.WhenTrue, left.WhenFalse && right.WhenFalse)
                        : (left.WhenTrue && right.WhenTrue, right.WhenFalse);
            }
        }
    }

    /// <summary>Every condition of at most two connectives that holds the walrus once and reads its name at most once.</summary>
    private static IEnumerable<Condition> Conditions()
    {
        Condition c = new("c"), w = new("w"), r = new("r");
        yield return w;
        yield return new("not", w);
        foreach (var op in new[] { "and", "or" })
        {
            foreach (var (left, right) in new[] { (c, w), (w, c), (w, r), (r, w) })
            {
                yield return new(op, left, right);
                yield return new("not", new(op, left, right));
                if (left != r && right != r)
                    foreach (var outer in new[] { "and", "or" })
                        yield return new(outer, new(op, left, right), r);
            }
        }
    }

    /// <summary>Where the walrus' name is read: the program around the condition, and which of its states the read needs.</summary>
    private static readonly (string Id, Func<bool, bool, bool> Assigned, bool ReadsWhen, string Body)[] DefiniteReads =
    {
        ("if-body", (t, _) => t, true, "if COND:\n    print(m)\nelse:\n    print(0)"),
        ("if-else", (_, e) => e, false, "if COND:\n    print(0)\nelse:\n    print(m)"),
        ("while-body", (t, _) => t, true, "while COND:\n    print(m)\n    break\nelse:\n    print(0)"),
        ("while-else", (_, e) => e, false, "while COND:\n    print(0)\n    break\nelse:\n    print(m)"),
        ("ternary-then", (t, _) => t, true, "print(m if COND else 0)"),
        ("ternary-else", (_, e) => e, false, "print(0 if COND else m)"),
        ("comprehension", (t, _) => t, true, "print([m for v in [1] if COND])"),
        ("generator", (t, _) => t, true, "print(sum(m for v in [1] if COND))"),
        ("lambda", (t, _) => t, true, "if COND:\n    g = lambda: m\n    print(g())\nelse:\n    print(0)"),
        ("nested-def", (t, _) => t, true, "if COND:\n    def g() -> int:\n        return m\n    print(g())\nelse:\n    print(0)"),
        ("after", (t, e) => t && e, true, "if COND:\n    pass\nprint(m)"),
    };

    private static IEnumerable<Cell> Definite()
    {
        foreach (var condition in Conditions())
            foreach (var read in DefiniteReads)
                foreach (var keyword in new[] { "bare", "let" })
                {
                    // Outside its construct a keyword walrus' name is unknown: the header family's cell.
                    if (keyword == "let" && read.Id == "after")
                        continue;
                    var ok = true;
                    var (whenTrue, whenFalse) = condition.States(before: false, ref ok);
                    var ran = false;
                    var value = condition.Value(ref ran);
                    var source = "def f(n: int) -> int:\n    return n\n\n"
                        + InMain("c = f(1) == 1\n" + read.Body.Replace("COND", condition.Test(keyword == "let" ? "let " : "")));
                    var id = $"definite/{keyword}/{read.Id}/{condition.Id}";
                    var reads = read.Id == "after" || value == read.ReadsWhen;
                    yield return ok && read.Assigned(whenTrue, whenFalse)
                        ? new Cell(id, source, Output: read.Id == "comprehension" ? (reads ? "[5]" : "[]") : reads ? "5" : "0")
                        // A read before the only introduction of its name finds no binding, or an unassigned one: which is not this law's.
                        : new Cell(id, source, Code: condition.ReadsBeforeTheWalrus ? $"{UnknownNameCode}|{UnassignedCode}" : UnassignedCode);
                }
    }

    // ================================================================
    // binding: definite assignment is per binding, not per name (#2144)
    // ================================================================

    /// <summary>A construct that binds its own <c>x</c> to 5, with its read of that <c>x</c>.</summary>
    private static readonly (string Id, string Body)[] InnerBinders =
    {
        ("let", "if True:\n    let x = 5\n    READ"),
        ("var", "if True:\n    var x = 5\n    READ"),
        ("annotated", "if True:\n    x: int = 5\n    READ"),
        ("for", "for x in [5]:\n    READ"),
        ("with", "with Five() as x:\n    READ"),
        ("match", "match 5:\n    case x:\n        READ"),
        ("comprehension", "print([x for x in [5]][0])"),
        ("lambda-parameter", "g: (int) -> int = lambda x: x\nprint(g(5))"),
        ("def-parameter", "def g(x: int) -> None:\n    READ\ng(5)"),
        ("out-let", "if True:\n    give(out let x)\n    READ"),
        ("let-walrus", "if (let x := 5) > 0:\n    READ"),
        ("var-walrus", "if (var x := 5) > 0:\n    READ"),
    };

    private const string BindingPrelude =
        "class Five:\n    def __enter__(self) -> int:\n        return 5\n    def __exit__(self) -> None:\n        pass\n\n" +
        "def give(r: out int) -> bool:\n    r = 5\n    return True\n\n";

    private static IEnumerable<Cell> Binding()
    {
        foreach (var (id, body) in InnerBinders)
        {
            var bound = body.Replace("READ", "print(x)");
            // The inner binding is assigned, whatever the outer one is: its read is not judged by the outer name.
            yield return new Cell($"binding/{id}/inner-read", BindingPrelude + InMain($"x: int\n{bound}\nx = 7\nprint(x)"), Output: "5\n7");
            // The inner assignment does not assign the outer binding.
            yield return new Cell($"binding/{id}/outer-read", BindingPrelude + InMain($"x: int\n{bound}\nprint(x)"), Code: UnassignedCode);
            // Nor does an assigned outer binding assign an inner one of the same name.
            yield return new Cell($"binding/{id}/outer-assigned", BindingPrelude + InMain($"x: int = 7\n{bound}\nprint(x)"), Output: "5\n7");
        }

        foreach (var keyword in new[] { "", "var " })
        {
            var spelling = keyword.Length == 0 ? "keywordless" : "var";
            yield return new Cell($"binding/{spelling}-uninitialized/inner-read", InMain($"x = 7\nif True:\n    {keyword}x: int\n    print(x)\nprint(x)"), Code: UnassignedCode);
            yield return new Cell($"binding/{spelling}-uninitialized/outer-read", InMain($"x = 7\nif True:\n    {keyword}x: int\n    x = 5\n    print(x)\nprint(x)"), Output: "5\n7");
        }
    }

    // ================================================================
    // argument: an `out` argument assigns and a `ref` argument reads (#2144)
    // ================================================================

    private static IEnumerable<Cell> Argument()
    {
        const string prelude = "def give(r: out int) -> bool:\n    r = 5\n    return True\n\ndef bump(r: ref int) -> bool:\n    r = r + 1\n    return True\n\n";
        foreach (var mode in new[] { "out", "ref" })
        {
            var call = mode == "out" ? "give(out x)" : "bump(ref x)";
            foreach (var (host, assigned, body) in new[]
            {
                ("statement", true, $"{call}\nprint(x)"),
                ("if-test", true, $"if {call}:\n    print(x)"),
                ("and-body", true, $"if c and {call}:\n    print(x)"),
                ("and-else", false, $"if c and {call}:\n    pass\nelse:\n    print(x)"),
                ("or-body", false, $"if c or {call}:\n    print(x)"),
                ("later-argument", true, $"print({call}, x)"),
                ("earlier-argument", false, $"print(x, {call})"),
            })
            {
                var source = prelude + "def main() -> None:\n" + Indent("c = str(1) == \"1\"\nx: int\n" + body);
                // `ref` reads before it writes, so it never assigns an unassigned variable.
                yield return mode == "out" && assigned
                    ? new Cell($"argument/{mode}/{host}", source, Output: host == "later-argument" ? "True 5" : "5")
                    : new Cell($"argument/{mode}/{host}", source, Code: UnassignedCode);
            }
        }
    }

    // ================================================================
    // declare: `var` and `let` where a declaration is not a statement of a function (R-TN, R-UA; owner, 2026-12-31)
    // ================================================================

    private static IEnumerable<Cell> Declare()
    {
        // KW is the keyword (with its space) and nothing in the twin, so the keyword form means exactly the keywordless one.
        var forms = new (string Id, string Text)[]
        {
            ("module/annotated", "KWx: int = 3\n\ndef main() -> None:\n    print(x)\n"),
            ("module/computed", "def f() -> int:\n    return 3\n\nKWx: int = f()\n\ndef main() -> None:\n    print(x)\n"),
            ("module/unannotated", "KWx = 3\n\ndef main() -> None:\n    print(x)\n"),
            ("class/annotated", "class A:\n    KWx: int = 3\n\ndef main() -> None:\n    a = A()\n    a.x += 1\n    print(a.x)\n"),
            ("class/uninitialized", "class A:\n    KWx: int\n    def __init__(self):\n        self.x = 4\n\ndef main() -> None:\n    print(A().x)\n"),
            ("class/static", "class A:\n    @static\n    KWx: int = 3\n\ndef main() -> None:\n    A.x += 1\n    print(A.x)\n"),
            ("class/private", "class A:\n    @private\n    KWx: int = 3\n    def show(self) -> None:\n        print(self.x)\n\ndef main() -> None:\n    A().show()\n"),
            ("class/dataclass", "@dataclass\nclass A:\n    KWx: int\n    KWy: int = 4\n\ndef main() -> None:\n    print(A(3))\n"),
            ("struct/uninitialized", "struct S:\n    KWx: int\n    KWy: int = 4\n\ndef main() -> None:\n    s = S(3, 5)\n    print(s.x, s.y)\n"),
            ("struct/static", "struct S:\n    KWx: int\n    @static\n    KWn: int = 4\n\ndef main() -> None:\n    S.n += 1\n    print(S(3).x, S.n)\n"),
            ("interface/uninitialized", "interface I:\n    KWx: int\n\ndef main() -> None:\n    print(1)\n"),
        };

        foreach (var (id, text) in forms)
            foreach (var keyword in new[] { "var", "let" })
            {
                // A class-body `let` is not this plan's (a later one gives it the constructor's single store).
                if (keyword == "let" && !id.StartsWith("module/", StringComparison.Ordinal))
                    continue;
                yield return new Cell($"declare/{keyword}/{id}", text.Replace("KW", keyword + " "), Twin: text.Replace("KW", ""));
            }
    }

    // ================================================================
    // module-store: every Sharpy store to a module `let` in the same build is refused (R-TU; owner, 2026-12-31)
    // ================================================================

    private static IEnumerable<Cell> ModuleStore()
    {
        const string give = "def give(r: out int) -> bool:\n    r = 9\n    return True\n\n";
        var stores = new (string Id, string Text, string After)[]
        {
            ("assign", "NAME = 2", "2"),
            ("augmented", "NAME += 2", "9"),
            ("tuple-leaf", "NAME, t0 = 2, 0", "2"),
            ("out-argument", "give(out NAME)", "9"),
        };
        foreach (var keyword in new[] { "let", "var" })
            foreach (var route in new[] { "global", "global-in-method", "qualified", "from-import" })
                foreach (var (store, text, after) in stores)
                {
                    var name = route == "qualified" ? "lib.x" : "x";
                    var statement = text.Replace("NAME", name);
                    var declaration = $"{keyword} x: int = 7\n\n";
                    var (source, lib) = route switch
                    {
                        "global" => (give + declaration + InMain($"global x\n{statement}\nprint(x)"), (string?)null),
                        "global-in-method" => (give + declaration + "class A:\n    def go(self) -> None:\n" + Indent($"global x\n{statement}", 2) + "\n" + InMain("A().go()\nprint(x)"), null),
                        "qualified" => ("import lib\n\n" + give + InMain($"{statement}\nprint(lib.x)"), declaration),
                        _ => ("from lib import x\n\n" + give + InMain($"global x\n{statement}\nprint(x)"), declaration),
                    };
                    var id = $"module-store/{keyword}/{route}/{store}";
                    // `global x` over a from-imported variable writes the declaring module's variable, so it is a store like the others.
                    yield return keyword == "let"
                        ? new Cell(id, source, Code: ReadOnlyCode, Lib: lib)
                        : new Cell(id, source, Output: after, Lib: lib);
                }
    }

    // ================================================================
    // redeclare: a second module-level declaration of a name (#2125, R-CY)
    // ================================================================

    private static IEnumerable<Cell> Redeclare()
    {
        var forms = new (string Id, string Text)[]
        {
            ("annotated", "x: TYPE = VALUE"), ("const", "const x: TYPE = VALUE"), ("let", "let x: TYPE = VALUE"), ("var", "var x: TYPE = VALUE"),
        };
        return from first in forms
               from second in forms
               from type in new[] { "same-type", "other-type" }
               select new Cell(
                   $"redeclare/{first.Id}/{second.Id}/{type}",
                   first.Text.Replace("TYPE", "int").Replace("VALUE", "1") + "\n"
                   + (type == "same-type" ? second.Text.Replace("TYPE", "int").Replace("VALUE", "2") : second.Text.Replace("TYPE", "str").Replace("VALUE", "\"s\""))
                   + "\n\n" + InMain("print(1)"),
                   // Beside a constant the refusal exists, as SPY0225 in one order; #2125 is the pair that runs.
                   Code: (first.Id == "const") != (second.Id == "const") ? $"{RedeclaredCode}|{ReadOnlyCode}" : RedeclaredCode);
    }

    // ================================================================
    // callable: a call by name reaches the innermost binding (#2150, every cell green: the pin)
    // ================================================================

    private static IEnumerable<Cell> Callable()
    {
        const string value = "lambda a: int, b: int: a + b";
        const string manager = "class Cm:\n    def __enter__(self) -> (int, int) -> int:\n        return lambda a: int, b: int: a + b\n    def __exit__(self) -> None:\n        pass\n\n";
        var shadowed = new (string Id, string Text)[]
        {
            ("variable", "f: (int, int) -> int = lambda a: int, b: int: -1\n\n"),
            ("literal-const", "const f: int = -1\n\n"),
            ("def", "def f(a: int, b: int = 9) -> int:\n    return -1\n\n"),
            ("class", "class f:\n    pass\n\n"),
            ("from-import", "from lib import mul as f\n\n"),
            ("module-alias", "import lib as f\n\n"),
            ("property", "property get f() -> int:\n    return -1\n\n"),
        };
        var binders = new (string Id, string Body)[]
        {
            ("parameter", "print(f(1, 2))"),
            ("annotated", $"f: (int, int) -> int = {value}\nprint(f(1, 2))"),
            ("let", $"let f = {value}\nprint(f(1, 2))"),
            ("let-annotated", $"let f: (int, int) -> int = {value}\nprint(f(1, 2))"),
            ("for", $"for f in [{value}]:\n    print(f(1, 2))"),
            ("with", "with Cm() as f:\n    print(f(1, 2))"),
            ("nested-def", "def f(a: int, b: int) -> int:\n    return a + b\nprint(f(1, 2))"),
            ("comprehension", $"print([f(1, 2) for f in [{value}]][0])"),
            ("block-let", $"if True:\n    let f = {value}\n    print(f(1, 2))"),
            ("closure", $"let f = {value}\ndef g() -> int:\n    return f(1, 2)\nprint(g())"),
        };
        foreach (var (shadowedId, declaration) in shadowed)
            foreach (var (binder, body) in binders)
                foreach (var host in new[] { "function", "method" })
                {
                    var parameter = binder == "parameter" ? "f: (int, int) -> int" : "";
                    var argument = binder == "parameter" ? value : "";
                    var self = host == "method" ? (parameter.Length > 0 ? "self, " : "self") : "";
                    var def = $"def r({self}{parameter}) -> None:\n" + Indent(body);
                    yield return new Cell(
                        $"callable/{binder}/{shadowedId}/{host}",
                        declaration + manager + (host == "method" ? "class H:\n" + Indent(def) : def) + "\n"
                        + InMain(host == "method" ? $"H().r({argument})" : $"r({argument})"),
                        Output: "3",
                        Lib: shadowedId is "from-import" or "module-alias" ? "def mul(a: int, b: int) -> int:\n    return -1\n" : null);
                }
    }

    // ================================================================
    // target: a store to a comprehension's own target reaches every later read (R-UB; SPY0704's target half retired)
    // ================================================================

    private static IEnumerable<Cell> Target()
    {
        // `v` runs over 1 and 2; the store makes it v * 10. The element reads it after the store.
        const string prelude = "def tenfold(r: ref int) -> bool:\n    r = r * 10\n    return True\n\ndef hundred(r: out int) -> bool:\n    r = 100\n    return True\n\n";
        foreach (var (store, inFilter, inElement, values) in new[]
        {
            ("walrus", "(v := v * 10) > 0", "(v := v * 10) + v", new[] { 10, 20 }),
            ("ref-argument", "tenfold(ref v)", "int(tenfold(ref v)) * 0 + v + v", new[] { 10, 20 }),
            ("out-argument", "hundred(out v)", "int(hundred(out v)) * 0 + v + v", new[] { 100, 100 }),
        })
            foreach (var collection in new[] { "list", "set", "dict", "generator" })
                foreach (var position in new[] { "filter", "element", "outer-target" })
                {
                    var (element, clauses) = position switch
                    {
                        "filter" => ("v", $"for v in [1, 2] if {inFilter}"),
                        "element" => (inElement, "for v in [1, 2]"),
                        // The outer clause's target, stored in the inner clause's filter: the store lasts for that outer pass.
                        _ => ("v + w", $"for v in [1, 2] for w in [0] if {inFilter}"),
                    };
                    var results = values.Select(v => position == "element" ? 2 * v : v).ToList();
                    var (program, output) = collection switch
                    {
                        "list" => ($"print([{element} {clauses}])", $"[{string.Join(", ", results)}]"),
                        "set" => ($"print(sorted({{{element} {clauses}}}))", $"[{string.Join(", ", results.Distinct())}]"),
                        "dict" => ($"print(sum({{i0: {element} for i0 in [0] {clauses}}}.values()))", $"{results[^1]}"),
                        _ => ($"print(sum({element} {clauses}))", $"{results.Sum()}"),
                    };
                    yield return new Cell($"target/{store}/{collection}/{position}", prelude + InMain(program), Output: output);
                }
    }
}
