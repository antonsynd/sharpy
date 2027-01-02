using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Tests.Conformance;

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
    /// One generated program. Exactly one expectation is set: <see cref="Output"/> (it runs and prints this), <see cref="Twin"/>
    /// (it has the verdict of the twin program: the same output and the same C#, or the same error codes), or error marks in
    /// <see cref="Source"/>: a comment <c>#!CODE</c> ends each line the law refuses, and the program's errors must be exactly those, one for each mark,
    /// each at its line. <see cref="Files"/> are the other modules; <see cref="Features"/> the experimental features the program needs;
    /// <see cref="Warm"/>: this source is the second build of a project whose other modules come from the incremental cache.
    /// </summary>
    internal sealed record Cell(
        string Id, string Source, string? Output = null, string? Twin = null, (string Path, string Text)[]? Files = null, FeatureFlags? Features = null, bool Warm = false)
    {
        /// <summary>The refusals the law gives this program, as <c>CODE@line</c>.</summary>
        internal IReadOnlyList<string> Refusals => Source.Split('\n')
            .SelectMany((line, i) => line.Split(Mark).Skip(1).Select(code => $"{code.Trim()}@{i + 1}"))
            .ToList();
    }

    private const string Mark = "#!";

    /// <summary><paramref name="text"/> with the refusal <paramref name="code"/> marked at the end of its first line.</summary>
    private static string Refused(string text, string code)
        => text.IndexOf('\n') is var end and >= 0 ? $"{text[..end]}  {Mark}{code}{text[end..]}" : $"{text}  {Mark}{code}";

    /// <summary><paramref name="source"/> with the line that holds <paramref name="statement"/> marked. The statement stands once.</summary>
    private static string RefusedAt(string source, string statement, string code)
    {
        var at = source.IndexOf(statement, StringComparison.Ordinal);
        if (at < 0 || source.IndexOf(statement, at + 1, StringComparison.Ordinal) >= 0)
            throw new InvalidOperationException($"'{statement}' does not stand exactly once in\n{source}");
        return source[..at] + Refused(source[at..], code);
    }

    private const string ReadOnlyCode = "SPY0225";
    private const string UnassignedCode = "SPY0600";
    private const string UnknownNameCode = "SPY0200";
    private const string RedeclaredCode = "SPY0204";
    private const string WalrusPositionCode = "SPY0704";
    private const string NotAConstantCode = "SPY0401";
    private const string NoSuchBindingCode = "SPY0623";
    private const string NoSuchMemberCode = "SPY0203";
    private const string SyntaxCode = "SPY0100";
    private const string ConstantArgumentCode = "SPY0389";

    /// <summary>Every cell of every family. A cell's id starts with its family's name.</summary>
    internal static IEnumerable<Cell> All()
        => Introduce().Concat(Shadow()).Concat(Store()).Concat(Header()).Concat(Parentheses()).Concat(Outside()).Concat(Definite()).Concat(Binding())
            .Concat(Argument()).Concat(Unassigned()).Concat(Declare()).Concat(ModuleStore()).Concat(Warm()).Concat(Redeclare()).Concat(Callable()).Concat(Target());

    private static string Indent(string text, int depth = 1)
        => string.Concat(text.Split('\n').Where(l => l.Length > 0).Select(l => new string(' ', 4 * depth) + l + "\n"));

    private static string InMain(string body) => "def main() -> None:\n" + Indent(body);

    // The helpers that several families' programs call.
    private const string Identity = "def f(n: int) -> int:\n    return n\n\n";

    private const string Bump = "def bump(r: ref int) -> None:\n    r = r + 1\n\n";

    /// <summary>A function that assigns <paramref name="value"/> to its <c>out</c> parameter.</summary>
    private static string Give(int value, string name = "give") => $"def {name}(r: out int) -> bool:\n    r = {value}\n    return True\n\n";

    /// <summary>A context manager that enters with <paramref name="value"/>.</summary>
    private static string Manager(string name, string value, string type = "int")
        => $"class {name}:\n    def __enter__(self) -> {type}:\n        return {value}\n    def __exit__(self) -> None:\n        pass\n\n";

    // ================================================================
    // introduce: `var` over the binding-law matrix (R-TN, R-TS, R-UB)
    // ================================================================

    /// <summary>The <c>var</c> statements: each introduces a fresh binding over every predecessor.</summary>
    internal static readonly BlockKinds.Spelling[] VarSpellings = BlockKinds.Spellings.Where(s => s.Introducer == Introducer.Var).ToArray();

    /// <summary>The introducers that are expressions: the keyword walrus and the inline <c>out</c> argument, with each keyword.</summary>
    internal static readonly BlockKinds.Spelling[] ExpressionSpellings = new[] { "let", "var" }
        .SelectMany(k => new BlockKinds.Spelling[]
        {
            new($"{k}-walrus", WritesThrough: false, Introducer: k == "let" ? Introducer.Let : Introducer.Var, (n, v) => $"y = ({k} {n} := {v}) + 1"),
            new($"out-{k}", WritesThrough: false, Introducer: k == "let" ? Introducer.Let : Introducer.Var, (n, v) => $"give{v}(out {k} {n})"),
        })
        .ToArray();

    private static readonly string Give2 = Give(2, "give2");

    private static bool IsAFunctionsOwnConst(BlockKinds.Predecessor p) => p.IsConst && p.Scope == BlockKinds.PredecessorScope.SameScope;

    /// <summary>Every introducer over every predecessor but a constant of the same function, which it shadows: the next family.</summary>
    private static IEnumerable<Cell> Introduce()
        => from kind in BlockKinds.StoreKinds
           from spelling in VarSpellings.Concat(ExpressionSpellings)
           from predecessor in BlockKinds.Predecessors
           where BlockKinds.BindingLawNotApplicable(kind, predecessor) == null && !IsAFunctionsOwnConst(predecessor)
           let law = BlockKinds.BindingLaw(kind, spelling, predecessor)
           let source = Give2 + (law.ExpectedCode is { } code ? RefusedAt(law.Source, spelling.Store("x", "2"), code) : law.Source)
           select new Cell($"introduce/{spelling.Id}/{predecessor.Id}/{kind}", source, law.ExpectedOutput, Features: BlockKinds.FeaturesFor(kind));

    // ================================================================
    // shadow: a function's `const` against any introducer of the same scope (R-UB; owner, 2027-01-01, Q1)
    // ================================================================

    private static IEnumerable<Cell> Shadow()
    {
        var constant = new BlockKinds.Spelling("const", WritesThrough: false, Introducer: Introducer.None, (n, v) => $"const {n}: int = {v}");
        var otherType = new BlockKinds.Spelling("const-other-type", WritesThrough: false, Introducer: Introducer.None, (n, v) => $"const {n}: str = \"{v}\"");
        var keywords = BlockKinds.Spellings.Where(s => s.Introducer != Introducer.None).Concat(ExpressionSpellings).ToArray();
        var firsts = new (string Id, string Text)[] { ("const", "const x: int = 1"), ("let", "let x: int = 1"), ("var", "var x: int = 1"), ("annotated", "x: int = 1") };
        foreach (var kind in BlockKinds.StoreKinds)
            foreach (var (first, text) in firsts)
                foreach (var second in first == "const" ? keywords.Append(constant).Append(otherType) : new[] { constant, otherType })
                {
                    // The closure holds the first binding: the second is another name, so the closure still reads 1.
                    var body = $"{text}\nget: () -> int = lambda: x\n{second.Store("x", "2")}\nprint(x)\nprint(get())";
                    yield return new Cell($"shadow/{first}/{second.Id}/{kind}", Give2 + BlockKinds.Program(BlockKinds.Wrap(kind, 1, body)),
                        Output: $"{second.Literal("2")}\n1", Features: BlockKinds.FeaturesFor(kind));
                }

        foreach (var second in new[] { constant, otherType })
            yield return new Cell($"shadow/parameter/{second.Id}/function-body",
                $"def r(x: int) -> None:\n    get: () -> int = lambda: x\n    {second.Store("x", "2")}\n    print(x)\n    print(get())\n\n" + InMain("r(1)"), Output: "2\n1");
    }

    // ================================================================
    // store: every store form over every introducer (R-TN: `let` is assigned once; `var` is not)
    // ================================================================

    /// <summary>What a store form needs: the slot's first value, the statement, what the read prints after it, and how to read it.</summary>
    private sealed record StoreForm(string Id, string First, string Statement, string After, string Read = "x");

    private static readonly string StorePrelude =
        "class Mat:\n    v: int\n    def __init__(self, v: int):\n        self.v = v\n    def __matmul__(self, other: Mat) -> Mat:\n        return Mat(self.v * other.v)\n\n" +
        "def empty() -> int?:\n    return None()\n\n" +
        Give(9) + Bump;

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

    /// <summary>The introducers, each with the keyword that decides the law.</summary>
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
        ("out-var", false, _ => "give(out var x)"),
    };

    private static readonly string[] StorePositions = { "same-scope", "nested-block", "loop", "nested-def" };

    /// <summary>An inline <c>out x: int</c> under <c>nonlocal x</c> is a declared name's binder target (SPY0623, R-KX), which the name-resolution differential owns.</summary>
    private static bool StoreNotApplicable(StoreForm form, string position) => form.Id == "inline-out" && position == "nested-def";

    private static IEnumerable<Cell> Store() => StoresInAFunction().Concat(StoresInTheOtherSpelling()).Concat(StoresInAModuleLevelValue());

    private static IEnumerable<Cell> StoresInAFunction()
        => from intro in Introducers
           from form in StoreForms
           where form.Id == "Assign" || intro.Id is "let" or "var"
           from position in StorePositions
           where !StoreNotApplicable(form, position)
           // Another function's `let` is refused where the function declares it, as its constant is (R-UG).
           let statement = intro.IsLet && position != "nested-def" ? Refused(form.Statement, ReadOnlyCode) : form.Statement
           let store = position switch
           {
               "same-scope" => statement,
               "nested-block" => "if True:\n    " + statement,
               "loop" => "for i0 in range(1):\n    " + statement,
               "nested-def" => "def inner() -> None:\n    " + (intro.IsLet ? Refused("nonlocal x", ReadOnlyCode) : "nonlocal x") + "\n    " + statement + "\ninner()",
               _ => throw new ArgumentOutOfRangeException(position),
           }
           let source = StorePrelude + InMain($"{intro.Text(form.First)}\n{store}\nprint({form.Read})")
           let features = form.Id == "MatMulAssign" ? FeatureFlags.None.Enable("matmul") : null
           select new Cell($"store/{intro.Id}/{form.Id}/{position}", source, Output: intro.IsLet ? null : form.After, Features: features);

    /// <summary>A binding and a store of it that differ in the escape: one name to the question "is it a <c>let</c>?" (R5).</summary>
    private static readonly (string Id, string Declared, string Stored)[] Mixes = { ("escaped-binding", "`x`", "x"), ("escaped-store", "x", "`x`") };

    /// <summary><paramref name="text"/> with its variable <c>x</c> spelled <paramref name="spelling"/>.</summary>
    private static string Spell(string text, string spelling) => Regex.Replace(text, @"\bx\b", spelling);

    /// <summary>What a <c>let</c> answers to a store: SPY0225, and for an argument that reads the name bare, which an escaped binding is not, SPY0200 too.</summary>
    private static string LetRefusal(string mix, string form)
        => mix == "escaped-binding" && form is "out-argument" or "ref-argument" ? ReadOnlyCode + Mark + UnknownNameCode : ReadOnlyCode;

    /// <summary>A store in the other spelling: a <c>let</c> refuses it, a <c>var</c> has the verdict of its keywordless twin.</summary>
    private static IEnumerable<Cell> StoresInTheOtherSpelling()
        => from keyword in new[] { "let", "var" }
           from form in StoreForms
           from position in StorePositions
           where !StoreNotApplicable(form, position)
           from mix in Mixes
           let isLet = keyword == "let"
           let store = Spell(form.Statement, mix.Stored)
           let statement = isLet && position != "nested-def" ? Refused(store, LetRefusal(mix.Id, form.Id)) : store
           // A bare `nonlocal x` names no escaped binding.
           let declaration = isLet ? Refused($"nonlocal {mix.Stored}", mix.Id == "escaped-binding" ? NoSuchBindingCode : ReadOnlyCode) : $"nonlocal {mix.Stored}"
           let body = position switch
           {
               "same-scope" => statement,
               "nested-block" => "if True:\n    " + statement,
               "loop" => "for i0 in range(1):\n    " + statement,
               "nested-def" => $"def inner() -> None:\n    {declaration}\n    {statement}\ninner()",
               _ => throw new ArgumentOutOfRangeException(position),
           }
           let rest = $"{mix.Declared} = {form.First}\n{body}\nprint({Spell(form.Read, mix.Declared)})"
           let features = form.Id == "MatMulAssign" ? FeatureFlags.None.Enable("matmul") : null
           select new Cell($"store/{keyword}/{form.Id}/{position}/{mix.Id}", StorePrelude + InMain($"{keyword} {rest}"),
               Twin: isLet ? null : StorePrelude + InMain(rest), Features: features);

    /// <summary>The stores an expression makes, in a module-level value: no function classifies their reach.</summary>
    private static IEnumerable<Cell> StoresInAModuleLevelValue()
        => from keyword in new[] { "let", "var" }
           from store in new (string Id, string Type, string Text, string After)[]
           {
               ("out-argument", "bool", "give(out x)", "9"), ("ref-argument", "bool", "twice(ref x)", "14"),
               ("inline-out", "bool", "give(out x: int)", "9"), ("walrus", "int", "(x := 9)", "9"),
           }
           from mix in Mixes.Prepend((Id: "same-spelling", Declared: "x", Stored: "x"))
           let isArgument = store.Id is "out-argument" or "ref-argument"
           let value = $"y: {store.Type} = {Spell(store.Text, mix.Stored)}"
           let refusal = keyword == "let" ? LetRefusal(mix.Id, store.Id) : mix.Id == "escaped-binding" && isArgument ? UnknownNameCode : null
           // To a `var`, a walrus and an inline `out` in the other spelling bind a name of their own.
           let after = mix.Id == "same-spelling" || isArgument ? store.After : "7"
           select new Cell($"store/{keyword}/{store.Id}/module-value/{mix.Id}",
               Give(9) + "def twice(r: ref int) -> bool:\n    r = r * 2\n    return True\n\n" + $"{keyword} {mix.Declared}: int = 7\n"
               + (refusal == null ? value : Refused(value, refusal)) + "\n\n" + InMain($"t0 = y\nprint({mix.Declared})"),
               Output: refusal == null ? after : null);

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
    /// argument; the read is <c>x</c>, on the line that ends in <c>@</c>. <c>Own</c> is what the read prints when it reaches the
    /// walrus' binding. <c>bare-beside</c> reads <c>y</c>, a bare walrus' name of the same header, which is no name of the construct.
    /// </summary>
    internal static readonly (string Construct, string Read, Reach Reach, string Own, string Body)[] HeaderReads =
    {
        ("if", "body", Reach.Own, "4", "if (KW x := f(4)) > 0:\n    print(x)"),
        ("if", "later-test", Reach.Own, "yes", "if (KW x := f(4)) > 9:\n    pass\nelif str(x) == \"4\":\n    print(\"yes\")\nelse:\n    print(\"no\")"),
        ("if", "later-body", Reach.Own, "4", "if (KW x := f(4)) > 9:\n    pass\nelif t:\n    print(x)"),
        ("if", "else", Reach.Own, "4", "if (KW x := f(4)) > 9:\n    pass\nelse:\n    print(x)"),
        ("if", "else-unassigned", Reach.OwnUnassigned, "", "if t and (KW x := f(4)) > 9:\n    pass\nelse:\n    print(x)@"),
        ("if", "closure", Reach.Own, "4", "if (KW x := f(4)) > 0:\n    g = lambda: x\n    print(g())"),
        ("if", "bare-beside", Reach.Own, "1", "if (y := f(1)) > 0 and (KW x := f(4)) > 0:\n    pass\nprint(y)"),
        ("if", "after", Reach.Outer, "", "if (KW x := f(4)) > 0:\n    pass\nprint(x)@"),
        ("elif", "body", Reach.Own, "4", "if not t:\n    pass\nelif (KW x := f(4)) > 0:\n    print(x)"),
        ("elif", "else", Reach.Own, "4", "if not t:\n    pass\nelif (KW x := f(4)) > 9:\n    pass\nelse:\n    print(x)"),
        ("elif", "later-body", Reach.Own, "4", "if not t:\n    pass\nelif (KW x := f(4)) > 9:\n    pass\nelif t:\n    print(x)"),
        ("elif", "bare-beside", Reach.Own, "1", "y: int = 0\nif not t:\n    pass\nelif (y := f(1)) > 0 and (KW x := f(4)) > 0:\n    pass\nprint(y)"),
        ("elif", "earlier-body", Reach.Outer, "", "if t:\n    print(x)@\nelif (KW x := f(4)) > 0:\n    pass"),
        ("elif", "after", Reach.Outer, "", "if not t:\n    pass\nelif (KW x := f(4)) > 0:\n    pass\nprint(x)@"),
        ("while", "body", Reach.Own, "0\n1", "n: int = 0\nwhile (KW x := f(n)) < 2:\n    print(x)\n    n += 1"),
        ("while", "body-fresh-per-pass", Reach.Own, "[0, 1]", "n: int = 0\nfs: list[() -> object] = []\nwhile (KW x := f(n)) < 2:\n    fs.append(lambda: x)\n    n += 1\nprint([g() for g in fs])"),
        ("while", "else", Reach.Own, "2", "n: int = 0\nwhile (KW x := f(n)) < 2:\n    n += 1\nelse:\n    print(x)"),
        ("while", "closure-of-the-test-in-else", Reach.Own, "[1, 2]", "n: int = 0\nfs: list[() -> object] = []\ndef keep(g: () -> object) -> bool:\n    fs.append(g)\n    return True\nwhile (KW x := f(n) + 1) < 2 and keep(lambda: x):\n    n += 1\nelse:\n    fs.append(lambda: x)\nprint([g() for g in fs])"),
        ("while", "after-break", Reach.Own, "0", "n: int = 0\nwhile (KW x := f(n)) < 2:\n    print(x)\n    break\nelse:\n    print(\"else\")"),
        ("while", "after-continue", Reach.Own, "2", "n: int = 0\nwhile (KW x := f(n)) < 2:\n    n += 1\n    if t:\n        continue\n    print(\"no\")\nelse:\n    print(x)"),
        ("while", "bare-beside", Reach.Own, "2", "n: int = 0\nwhile (y := f(n)) < 2 and (KW x := f(n)) < 2:\n    n += 1\nprint(y)"),
        // A `break` or `continue` of the `else` belongs to the loop around it, past a `match` and under a `finally`.
        ("while", "else-break-of-the-outer-loop", Reach.Own, "1", "n: int = 0\nwhile n < 2:\n    n += 1\n    while (KW x := f(n)) > 9:\n        pass\n    else:\n        print(x)\n        break\n    print(\"no\")"),
        ("while", "else-continue-in-a-match", Reach.Own, "2", "n: int = 0\nwhile n < 2:\n    n += 1\n    while (KW x := f(n)) > 9:\n        pass\n    else:\n        match x:\n            case 1:\n                continue\n            case _:\n                pass\n        print(x)"),
        ("while", "else-break-a-finally-cancels", Reach.Own, "1\n2", "n: int = 0\nwhile n < 2:\n    n += 1\n    while (KW x := f(n)) > 9:\n        pass\n    else:\n        try:\n            try:\n                break\n            finally:\n                raise ValueError(\"c\")\n        except ValueError:\n            pass\n        print(x)"),
        // A closure made where the name may have no value is refused there, though a later store would give it one.
        ("while", "closure-of-a-pass-that-skips-it", Reach.OwnUnassigned, "", "fs: list[() -> object] = []\nn: int = 0\nwhile n < 2 and ((n != 0 and (KW x := f(7)) > 0) or n == 0):\n    fs.append(lambda: x)@\n    n += 1\nprint(len(fs))"),
        ("while", "closure-stored-later", Reach.OwnUnassigned, "", "while t or (var x := f(4)) > 0:\n    g = lambda: x@\n    x = 7\n    print(g())\n    break"),
        ("while", "after", Reach.Outer, "", "n: int = 0\nwhile (KW x := f(n)) < 2:\n    n += 1\nprint(x)@"),
        ("for", "body", Reach.Own, "4", "for v in [(KW x := f(4))]:\n    print(x)"),
        ("for", "else", Reach.Own, "4", "for v in [(KW x := f(4))]:\n    pass\nelse:\n    print(x)"),
        ("for", "closure", Reach.Own, "4", "for v in [(KW x := f(4))]:\n    g = lambda: x\n    print(g())"),
        ("for", "bare-beside", Reach.Own, "1", "for v in [(y := f(1)), (KW x := f(4))]:\n    pass\nprint(y)"),
        ("for", "after", Reach.Outer, "", "for v in [(KW x := f(4))]:\n    pass\nprint(x)@"),
        ("with", "body", Reach.Own, "4", "with Cm((KW x := f(4))) as z0:\n    print(x)"),
        ("with", "later-item", Reach.Own, "4", "with Cm((KW x := f(4))) as z0, Cm(x) as z1:\n    print(z1)"),
        ("with", "after", Reach.Outer, "", "with Cm((KW x := f(4))) as z0:\n    pass\nprint(x)@"),
        ("match", "arm", Reach.Own, "4", "match (KW x := f(4)):\n    case 9:\n        pass\n    case _:\n        print(x)"),
        ("match", "guard", Reach.Own, "yes", "match (KW x := f(4)):\n    case _ if str(x) == \"4\":\n        print(\"yes\")\n    case _:\n        print(\"no\")"),
        ("match", "bare-beside", Reach.Own, "1", "match (y := f(1)) + (KW x := f(4)):\n    case _:\n        pass\nprint(y)"),
        ("match", "after", Reach.Outer, "", "match (KW x := f(4)):\n    case _:\n        pass\nprint(x)@"),
        ("case-guard", "body", Reach.Own, "4", "match 1:\n    case 1 if (KW x := f(4)) > 0:\n        print(x)\n    case _:\n        pass"),
        ("case-guard", "later-operand", Reach.Own, "yes", "match 1:\n    case 1 if (KW x := f(4)) > 0 and str(x) == \"4\":\n        print(\"yes\")\n    case _:\n        pass"),
        ("case-guard", "later-arm", Reach.Outer, "", "match 1:\n    case 1 if (KW x := f(4)) > 9:\n        pass\n    case _:\n        print(x)@"),
        ("case-guard", "after", Reach.Outer, "", "match 1:\n    case 1 if (KW x := f(4)) > 0:\n        pass\n    case _:\n        pass\nprint(x)@"),
        ("match-expression", "arm", Reach.Own, "4", "y0: int = match (KW x := f(4)):\n    case 9: 0\n    case _: x\nprint(y0)"),
        ("match-expression", "after", Reach.Outer, "", "y0: int = match (KW x := f(4)):\n    case 9: 0\n    case _: 1\nprint(x)@"),
        ("match-expression-guard", "result", Reach.Own, "4", "y0: int = match 1:\n    case 1 if (KW x := f(4)) > 0: x\n    case _: 0\nprint(y0)"),
        ("match-expression-guard", "after", Reach.Outer, "", "y0: int = match 1:\n    case 1 if (KW x := f(4)) > 0: 1\n    case _: 0\nprint(x)@"),
        ("except-filter", "body", Reach.Own, "4", "try:\n    raise ValueError(\"e\")\nexcept ValueError when (KW x := f(4)) > 0:\n    print(x)"),
        ("except-filter", "after", Reach.Outer, "", "try:\n    raise ValueError(\"e\")\nexcept ValueError when (KW x := f(4)) > 0:\n    pass\nprint(x)@"),
        ("comprehension", "element-from-filter", Reach.Own, "[4]", "print([x for v in [4] if (KW x := f(v)) > 0])"),
        ("comprehension", "later-filter", Reach.Own, "[4]", "print([v for v in [4] if (KW x := f(v)) > 0 if str(x) == \"4\"])"),
        ("comprehension", "later-operand", Reach.Own, "[8]", "print([(KW x := f(v)) + x for v in [4]])"),
        ("comprehension", "operand-unassigned", Reach.OwnUnassigned, "", "print([(1 if t else (KW x := f(v))) + x for v in [4]])@"),
        ("comprehension", "after", Reach.Outer, "", "ys = [(KW x := f(v)) for v in [4]]\nprint(x)@"),
        ("set-comprehension", "element-from-filter", Reach.Own, "{4}", "print({x for v in [4] if (KW x := f(v)) > 0})"),
        ("set-comprehension", "later-operand", Reach.Own, "{8}", "print({(KW x := f(v)) + x for v in [4]})"),
        ("set-comprehension", "operand-unassigned", Reach.OwnUnassigned, "", "print({(1 if t else (KW x := f(v))) + x for v in [4]})@"),
        ("set-comprehension", "after", Reach.Outer, "", "ys = {(KW x := f(v)) for v in [4]}\nprint(x)@"),
        ("dict-comprehension", "element-from-filter", Reach.Own, "{4: 4}", "print({x: x for v in [4] if (KW x := f(v)) > 0})"),
        ("dict-comprehension", "value-from-key", Reach.Own, "{4: 4}", "print({(KW x := f(v)): x for v in [4]})"),
        ("dict-comprehension", "value-unassigned", Reach.OwnUnassigned, "", "print({(1 if t else (KW x := f(v))): x for v in [4]})@"),
        ("dict-comprehension", "after", Reach.Outer, "", "ys = {v: (KW x := f(v)) for v in [4]}\nprint(x)@"),
        ("dict-spread-comprehension", "element-from-filter", Reach.Own, "{4: 4}", "print({**{x: x} for v in [4] if (KW x := f(v)) > 0})"),
        ("dict-spread-comprehension", "value-from-key", Reach.Own, "{4: 4}", "print({**{(KW x := f(v)): x} for v in [4]})"),
        ("dict-spread-comprehension", "value-unassigned", Reach.OwnUnassigned, "", "print({**{(1 if t else (KW x := f(v))): x} for v in [4]})@"),
        ("dict-spread-comprehension", "after", Reach.Outer, "", "ys = {**{v: (KW x := f(v))} for v in [4]}\nprint(x)@"),
        ("generator", "element-from-filter", Reach.Own, "4", "print(sum(x for v in [4] if (KW x := f(v)) > 0))"),
        ("generator", "later-operand", Reach.Own, "8", "print(sum((KW x := f(v)) + x for v in [4]))"),
        ("lambda", "later-operand", Reach.Own, "8", "g = lambda: (KW x := f(4)) + x\nprint(g())"),
        ("lambda", "operand-unassigned", Reach.OwnUnassigned, "", "g = lambda: (1 if t else (KW x := f(4))) + x@\nprint(g())"),
        ("lambda", "closure-unassigned", Reach.OwnUnassigned, "", "g = lambda: (1 if t else (KW x := f(4))) + (lambda: x)()@\nprint(g())"),
        ("lambda", "after", Reach.Outer, "", "g = lambda: (KW x := f(4))\nprint(x)@"),
        ("statement", "later-operand", Reach.Own, "8", "print((KW x := f(4)) + x)"),
        ("statement", "next-statement", Reach.Own, "4", "y0 = (KW x := f(4)) + 1\nprint(x)"),
        ("statement", "after-block", Reach.Outer, "", "if t:\n    y0 = (KW x := f(4)) + 1\nprint(x)@"),
        // Two constructs side by side, each with its own name of the one spelling.
        ("if", "sibling", Reach.Own, "4\n5", "if (KW x := f(4)) > 0:\n    print(x)\nif (KW x := f(5)) > 0:\n    print(x)"),
        ("while", "sibling", Reach.Own, "4\n5", "while (KW x := f(4)) > 0:\n    print(x)\n    break\nwhile (KW x := f(5)) > 0:\n    print(x)\n    break"),
        ("for", "sibling", Reach.Own, "4\n5", "for v in [(KW x := f(4))]:\n    print(x)\nfor v in [(KW x := f(5))]:\n    print(x)"),
        ("with", "sibling", Reach.Own, "4\n5", "with Cm((KW x := f(4))) as z0:\n    print(x)\nwith Cm((KW x := f(5))) as z1:\n    print(x)"),
        ("match", "sibling", Reach.Own, "4\n5", "match (KW x := f(4)):\n    case _:\n        print(x)\nmatch (KW x := f(5)):\n    case _:\n        print(x)"),
        ("statement", "sibling", Reach.Own, "4\n5", "print((KW x := f(4)))\nprint((KW x := f(5)))"),
        // The `while` name is ONE binding for the test, the body and the `else`: a closure the test makes sees the `else`'s store.
        ("while", "else-store-in-the-tests-closure", Reach.Own, "7", "fs: list[() -> object] = []\ndef keep(g: () -> object) -> bool:\n    fs.append(g)\n    return False\nwhile (var x := f(1)) < 2 and keep(lambda: x):\n    pass\nelse:\n    x = 7\nprint(fs[0]())"),
    };

    /// <summary>
    /// What holds statements, clauses or arms in the syntax tree, with the construct above whose header or test it is: every one of
    /// them is a row here, or is in <see cref="NotHeaderHosts"/> (<c>KeywordBindingMatrixTests.Axes_AreTheCompilersRosters</c>).
    /// </summary>
    internal static readonly IReadOnlyDictionary<Type, string> HeaderHosts = new Dictionary<Type, string>
    {
        [typeof(IfStatement)] = "if",
        [typeof(ElifClause)] = "elif",
        [typeof(WhileStatement)] = "while",
        [typeof(ForStatement)] = "for",
        [typeof(WithStatement)] = "with",
        [typeof(MatchStatement)] = "match",
        [typeof(MatchCase)] = "case-guard",
        [typeof(MatchExpression)] = "match-expression",
        [typeof(MatchArm)] = "match-expression-guard",
        [typeof(ExceptHandler)] = "except-filter",
        [typeof(ListComprehension)] = "comprehension",
        [typeof(SetComprehension)] = "set-comprehension",
        [typeof(DictComprehension)] = "dict-comprehension",
        [typeof(DictSpreadComprehension)] = "dict-spread-comprehension",
        [typeof(GeneratorExpression)] = "generator",
        [typeof(LambdaExpression)] = "lambda",
    };

    /// <summary>The nodes with no cell in <see cref="HeaderReads"/>, each with its reason.</summary>
    internal static readonly IReadOnlyDictionary<Type, string> NotHeaderHosts = new Dictionary<Type, string>
    {
        [typeof(TryStatement)] = "no expression before its body",
        [typeof(DeferStatement)] = "no expression before its body",
        [typeof(Module)] = "no expression before its body",
        [typeof(FunctionDef)] = "a parameter default: the family outside",
        [typeof(EventDef)] = "an accessor takes no default",
        [typeof(PropertyDef)] = "a default value: the family outside",
        [typeof(PropertyObserver)] = "no expression before its body",
        [typeof(NestedDeclaration)] = "a parser's wrapper around a type's declaration",
        [typeof(ClassDef)] = "a body's values: the family outside",
        [typeof(StructDef)] = "a body's values: the family outside",
        [typeof(InterfaceDef)] = "no value in its body",
        [typeof(UnionDef)] = "no value in its body",
    };

    private const string HeaderPrelude =
        Identity +
        "class Cm:\n    n: int\n    def __init__(self, n: int):\n        self.n = n\n    def __enter__(self) -> int:\n        return self.n\n    def __exit__(self) -> None:\n        pass\n\n";

    /// <summary>A store to the walrus' name inside its construct, on the line <c>STORE</c>: a <c>let</c> refuses it.</summary>
    private static readonly (string Construct, string Body)[] HeaderStores =
    {
        ("if", "if (KW x := f(4)) > 0:\n    STORE\n    print(x)"),
        ("elif", "if not t:\n    pass\nelif (KW x := f(4)) > 0:\n    STORE\n    print(x)"),
        ("while", "while (KW x := f(4)) > 0:\n    STORE\n    print(x)\n    break"),
        ("for", "for v in [(KW x := f(4))]:\n    STORE\n    print(x)"),
        ("with", "with Cm((KW x := f(4))) as z0:\n    STORE\n    print(x)"),
        ("match", "match (KW x := f(4)):\n    case _:\n        STORE\n        print(x)"),
        ("case-guard", "match 1:\n    case 1 if (KW x := f(4)) > 0:\n        STORE\n        print(x)\n    case _:\n        pass"),
        ("except-filter", "try:\n    raise ValueError(\"e\")\nexcept ValueError when (KW x := f(4)) > 0:\n    STORE\n    print(x)"),
        ("statement", "y0 = (KW x := f(4)) + 1\nSTORE\nprint(x)"),
    };

    /// <summary>A body of the family, with an outer <c>x</c> of another type above it or none: a walrus that wrote that one could not compile.</summary>
    private static string HeaderProgram(string outer, string body)
        => HeaderPrelude + InMain("t = f(1) == 1\n" + (outer == "outer" ? "x = \"o\"\n" : "") + body);

    private static IEnumerable<Cell> Header() => HeaderReadCells().Concat(
        from row in HeaderStores
        from keyword in new[] { "let", "var" }
        from outer in new[] { "no-outer", "outer" }
        let store = keyword == "let" ? Refused("x = 2", ReadOnlyCode) : "x = 2"
        select new Cell($"header/{keyword}/{row.Construct}/store/{outer}", HeaderProgram(outer, row.Body.Replace("KW", keyword).Replace("STORE", store)),
            Output: keyword == "let" ? null : "2"));

    private static IEnumerable<Cell> HeaderReadCells()
        => from row in HeaderReads
           from keyword in new[] { "let", "var" }
           // A row that names its keyword stores to the name, which a `let` refuses.
           where row.Body.Contains("KW", StringComparison.Ordinal) || keyword == "var"
           from outer in new[] { "no-outer", "outer" }
           let code = row.Reach switch
           {
               Reach.Own => null,
               Reach.OwnUnassigned => UnassignedCode,
               _ => outer == "outer" ? null : UnknownNameCode,
           }
           let body = row.Body.Replace("KW", keyword).Replace("@", code == null ? "" : $"  {Mark}{code}")
           select new Cell($"header/{keyword}/{row.Construct}/{row.Read}/{outer}", HeaderProgram(outer, body), Output: code != null ? null : row.Reach == Reach.Own ? row.Own : "o");

    // ================================================================
    // parentheses: a keyword walrus stands in its own parentheses, and nowhere else (R-UB's spelling)
    // ================================================================

    /// <summary>Each position without the walrus' own parentheses, which is refused, and with them, which runs.</summary>
    private static IEnumerable<Cell> Parentheses()
        => from keyword in new[] { "let", "var" }
           from position in new (string Id, string Value, string Body)[]
           {
               ("argument", "1", "y0 = g(WALRUS)"),
               ("keyword-argument", "1", "y0 = g(n=WALRUS)"),
               ("value", "1", "y0 = WALRUS"),
               ("if-test", "1", "if WALRUS:\n    pass"),
               ("while-test", "1", "while WALRUS:\n    break"),
               ("for-iterable", "[1]", "for v in WALRUS:\n    pass"),
               ("list-element", "1", "y0 = [WALRUS]"),
               ("tuple-element", "1", "y0 = (1, WALRUS)"),
               ("operand-of-the-tail", "1", "y0 = (1 + WALRUS)"),
               ("index", "1", "y0 = [1, 2][WALRUS]"),
               ("filter", "1", "y0 = [v for v in [1] if WALRUS]"),
           }
           from own in new[] { false, true }
           let walrus = $"{keyword} x := {position.Value}"
           let body = own ? position.Body.Replace("WALRUS", $"({walrus})") : Refused(position.Body.Replace("WALRUS", walrus), SyntaxCode)
           select new Cell($"parentheses/{keyword}/{position.Id}/{(own ? "own" : "none")}",
               "def g(n: int) -> int:\n    return n\n\n" + InMain(body + "\nprint(\"ok\")"), Output: own ? "ok" : null);

    // ================================================================
    // outside: a keyword walrus where no function body is (owner, 2027-01-01, Q3 and Q6)
    // ================================================================

    /// <summary>A value outside a function body: where it stands, the property of the syntax tree that holds it, the text around <c>VALUE</c>, and how to read
    /// it. A constant position takes no closure.</summary>
    internal static readonly (string Id, string Property, string Text, string Read, bool Constant)[] OutsideHosts =
    {
        ("module-annotated", "VariableDeclaration.InitialValue", "y: int = VALUE\n\n", "y", false),
        ("module-let", "VariableDeclaration.InitialValue", "let y: int = VALUE\n\n", "y", false),
        ("module-var", "VariableDeclaration.InitialValue", "var y: int = VALUE\n\n", "y", false),
        ("module-const", "VariableDeclaration.InitialValue", "const y: int = VALUE\n\n", "y", false),
        ("module-property", "PropertyDef.DefaultValue", "property y: int = VALUE\n\n", "y", false),
        ("class-field", "VariableDeclaration.InitialValue", "class A:\n    y: int = VALUE\n\n", "A().y", false),
        ("class-static", "VariableDeclaration.InitialValue", "class A:\n    @static\n    y: int = VALUE\n\n", "A.y", false),
        ("class-const", "VariableDeclaration.InitialValue", "class A:\n    const y: int = VALUE\n\n", "A.y", false),
        ("class-property", "PropertyDef.DefaultValue", "class A:\n    property y: int = VALUE\n\n", "A().y", false),
        ("struct-static", "VariableDeclaration.InitialValue", "struct A:\n    z: int\n    @static\n    y: int = VALUE\n\n", "A.y", false),
        ("parameter-default", "Parameter.DefaultValue", "def g(y: int = VALUE) -> int:\n    return y\n\n", "g()", true),
        ("method-default", "Parameter.DefaultValue", "class A:\n    def g(self, y: int = VALUE) -> int:\n        return y\n\n", "A().g()", true),
        ("enum-member", "EnumMember.Value", "enum A:\n    Y = VALUE\n\n", "A.Y.value", true),
        ("lambda-default", "Parameter.DefaultValue", "def g() -> int:\n    h = lambda y: int = VALUE: y\n    return h()\n\n", "g()", true),
    };

    /// <summary>The constants outside a function body that are no host of <see cref="OutsideHosts"/>, each with its reason.</summary>
    internal static readonly IReadOnlyDictionary<string, string> NotOutsideHosts = new Dictionary<string, string>
    {
        ["Decorator.Arguments"] = "an attribute's argument: a literal",
        ["LiteralPattern.Literal"] = "a pattern stands in a function body",
        ["RelationalPattern.Value"] = "a pattern stands in a function body",
    };

    private static IEnumerable<Cell> Outside()
    {
        const string prelude = Identity + "def call(g: () -> int) -> int:\n    return g()\n\n";
        foreach (var keyword in new[] { "let", "var" })
        {
            foreach (var (host, _, text, read, constant) in OutsideHosts)
                foreach (var (form, value) in new[]
                {
                    // The name would belong to the module, the type body or the default itself: no reader, so refused.
                    ("direct", $"({keyword} w := 5) + 1"),
                    // The name has a home inside the value: the lambda or the comprehension.
                    ("lambda", $"call(lambda: ({keyword} w := f(5)) + w - 4)"),
                    ("comprehension", $"sum([w for v in [1, 6] if ({keyword} w := f(v)) > 1])"),
                    ("generator", $"sum(w for v in [1, 6] if ({keyword} w := f(v)) > 1)"),
                })
                {
                    // A comprehension in a property's default is an internal error (SPY0909) with or without a walrus: no law of this matrix.
                    if (host.EndsWith("-property", StringComparison.Ordinal) && form is "comprehension" or "generator")
                        continue;
                    // A default is a constant: no call is one, with or without a walrus.
                    var code = form == "direct" ? WalrusPositionCode : constant ? NotAConstantCode : null;
                    var source = code == null ? text.Replace("VALUE", value) : RefusedAt(text, "VALUE", code).Replace("VALUE", value);
                    yield return new Cell($"outside/{keyword}/{host}/{form}", prelude + source + InMain($"print({read})"), Output: code == null ? "6" : null);
                }

            // The iterable of a comprehension is outside it too, and stays refused (SPY0704's half that remains).
            foreach (var (node, text) in new[]
            {
                ("list", "[v for v in VALUE]"), ("set", "{v for v in VALUE}"), ("dict", "{v: v for v in VALUE}"),
                ("dict-spread", "{**{v: v} for v in VALUE}"), ("generator", "sum(v for v in VALUE)"),
            })
                yield return new Cell($"outside/{keyword}/iterable/{node}", InMain(Refused("y0 = " + text.Replace("VALUE", $"[({keyword} w := 5)]"), WalrusPositionCode)));
        }
    }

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

    /// <summary>
    /// Every condition of at most two connectives that holds the walrus once and reads its name at most once: one connective with the
    /// read on either side, plain and negated, and two with either nesting. A read to the left of the walrus is under one connective only:
    /// it is refused there, whatever follows.
    /// </summary>
    private static IEnumerable<Condition> Conditions()
    {
        Condition c = new("c"), w = new("w"), r = new("r");
        var connectives = new[] { "and", "or" };
        yield return w;
        yield return new("not", w);
        foreach (var op in connectives)
            foreach (var (left, right) in new[] { (c, w), (w, c), (w, r), (r, w) })
            {
                yield return new(op, left, right);
                yield return new("not", new(op, left, right));
            }

        foreach (var first in connectives)
            foreach (var second in connectives)
                foreach (var (one, two, three) in new[] { (w, c, c), (c, w, c), (c, c, w), (w, r, c), (w, c, r), (c, w, r) })
                {
                    yield return new(second, new(first, one, two), three);
                    yield return new(first, one, new(second, two, three));
                }
    }

    /// <summary>Where the walrus' name is read: the value of the condition on the way to the read (none: either), the read, and the program around both.</summary>
    private static readonly (string Id, bool? When, string Read, string Body)[] DefiniteReads =
    {
        ("if-body", true, "print(m)", "if COND:\n    print(m)\nelse:\n    print(0)"),
        ("if-else", false, "print(m)", "if COND:\n    print(0)\nelse:\n    print(m)"),
        ("while-body", true, "print(m)", "while COND:\n    print(m)\n    break\nelse:\n    print(0)"),
        ("while-else", false, "print(m)", "while COND:\n    print(0)\n    break\nelse:\n    print(m)"),
        ("ternary-then", true, "print(m if", "print(m if COND else 0)"),
        ("ternary-else", false, "else m)", "print(0 if COND else m)"),
        ("comprehension", true, "[m for", "print([m for v in [1] if COND])"),
        ("generator", true, "(m for", "print(sum(m for v in [1] if COND))"),
        ("lambda", true, "lambda: m", "if COND:\n    g = lambda: m\n    print(g())\nelse:\n    print(0)"),
        ("nested-def", true, "return m", "if COND:\n    def g() -> int:\n        return m\n    print(g())\nelse:\n    print(0)"),
        ("after", null, "print(m)", "if COND:\n    pass\nprint(m)"),
    };

    private static IEnumerable<Cell> Definite()
    {
        foreach (var condition in Conditions())
        {
            var ok = true;
            var (whenTrue, whenFalse) = condition.States(before: false, ref ok);
            var ran = false;
            var value = condition.Value(ref ran);
            foreach (var read in DefiniteReads)
                foreach (var keyword in new[] { "bare", "let" })
                {
                    // Outside its construct a keyword walrus' name is unknown: the header family's cell.
                    if (keyword == "let" && read.When == null)
                        continue;
                    var assigned = read.When switch { true => whenTrue, false => whenFalse, null => whenTrue && whenFalse };
                    var reached = read.When == null || read.When == value;
                    var lines = read.Body.Split('\n').Select(line =>
                    {
                        // A read to the left of the only introduction of its name finds no binding; any other unassigned read is SPY0600.
                        var marked = !ok && line.Contains("COND", StringComparison.Ordinal) ? Refused(line, condition.ReadsBeforeTheWalrus ? UnknownNameCode : UnassignedCode) : line;
                        return !assigned && line.Contains(read.Read, StringComparison.Ordinal) ? Refused(marked, UnassignedCode) : marked;
                    });
                    var source = Identity + InMain("c = f(1) == 1\n" + string.Join("\n", lines)).Replace("COND", condition.Test(keyword == "let" ? "let " : ""));
                    yield return new Cell($"definite/{keyword}/{read.Id}/{condition.Id}", source,
                        Output: !ok || !assigned ? null : read.Id == "comprehension" ? (reached ? "[5]" : "[]") : reached ? "5" : "0");
                }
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
        ("out-var", "if True:\n    give(out var x)\n    READ"),
        ("except-as", "try:\n    raise ValueError(\"5\")\nexcept ValueError as x:\n    READ"),
        ("match-as", "match 5:\n    case int() as x:\n        READ"),
        ("nested-def", "if True:\n    def x() -> int:\n        return 5\n    print(x())"),
    };

    /// <summary>The construct targets of the name-resolution differential, which takes them from the checker's own binder sites, and the binder here that is each one's image.</summary>
    internal static readonly IReadOnlyDictionary<LocalTarget, string> LocalTargetBinders = new Dictionary<LocalTarget, string>
    {
        [LocalTarget.For] = "for",
        [LocalTarget.ExceptAs] = "except-as",
        [LocalTarget.WithAs] = "with",
        [LocalTarget.Comprehension] = "comprehension",
        [LocalTarget.MatchCapture] = "match",
        [LocalTarget.AsPatternCapture] = "match-as",
        [LocalTarget.OutLet] = "out-let",
    };

    internal static IEnumerable<string> BinderIds => InnerBinders.Select(b => b.Id);

    private static readonly string BindingPrelude = Manager("Five", "5") + Give(5);

    private static IEnumerable<Cell> Binding()
    {
        foreach (var (id, body) in InnerBinders)
        {
            var bound = body.Replace("READ", "print(x)");
            // The inner binding is assigned, whatever the outer one is: its read is not judged by the outer name.
            yield return new Cell($"binding/{id}/inner-read", BindingPrelude + InMain($"x: int\n{bound}\nx = 7\nprint(x)"), Output: "5\n7");
            // The inner assignment does not assign the outer binding.
            yield return new Cell($"binding/{id}/outer-read", BindingPrelude + InMain($"x: int\n{bound}\n" + Refused("print(x)", UnassignedCode)));
            // Nor does an assigned outer binding assign an inner one of the same name.
            yield return new Cell($"binding/{id}/outer-assigned", BindingPrelude + InMain($"x: int = 7\n{bound}\nprint(x)"), Output: "5\n7");
        }

        foreach (var keyword in new[] { "", "var " })
        {
            var spelling = keyword.Length == 0 ? "keywordless" : "var";
            yield return new Cell($"binding/{spelling}-uninitialized/inner-read", InMain($"x = 7\nif True:\n    {keyword}x: int\n    {Refused("print(x)", UnassignedCode)}\nprint(x)"));
            yield return new Cell($"binding/{spelling}-uninitialized/outer-read", InMain($"x = 7\nif True:\n    {keyword}x: int\n    x = 5\n    print(x)\nprint(x)"), Output: "5\n7");
        }
    }

    // ================================================================
    // argument: an `out` argument assigns, every other mode reads, and the call is what assigns (#2144; C# §9.4.4.24)
    // ================================================================

    /// <summary>The image of <see cref="ParameterModifier"/>: how each mode passes <c>x</c>. Only <c>out</c> assigns.</summary>
    private static string ModeText(ParameterModifier mode) => mode switch
    {
        ParameterModifier.None => "plain(x)",
        ParameterModifier.Ref => "bump(ref x)",
        ParameterModifier.Out => "give(out x)",
        ParameterModifier.In => "see(in x)",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "a new argument mode needs a cell"),
    };

    private static IEnumerable<Cell> Argument()
    {
        var prelude = Give(5) +
            "def bump(r: ref int) -> bool:\n    r = r + 1\n    return True\n\n" +
            "def see(r: in int) -> bool:\n    return r > 0\n\n" +
            "def plain(r: int) -> bool:\n    return r > 0\n\n" +
            "def both(r: out int, v: int) -> bool:\n    r = 5\n    return v > 0\n\n" +
            "def first(r: out int, v: bool) -> bool:\n    r = 5\n    return v\n\n" +
            "def many(r: out int, *vs: int) -> bool:\n    r = 5\n    return True\n\n" +
            "def last(v: bool, w: int) -> bool:\n    return v and w > 0\n\n" +
            "class Box:\n    n: int\n    def __init__(self, r: out int, v: int):\n        r = 5\n        self.n = v\n\n" +
            "class Host:\n    def both(self, r: out int, v: int) -> bool:\n        r = 5\n        return v > 0\n    def give(self, r: out int) -> bool:\n        r = 5\n        return True\n\n";
        const string skipping = "def boom() -> int:\n    raise ValueError(\"e\")\n\ndef two(a: int, b: int) -> int:\n    return a + b\n\nclass Goer:\n    def go(self, v: int) -> int:\n        return v\n\n";
        string Program(string body) => prelude + InMain("c = str(1) == \"1\"\nx: int\n" + body);

        // A line has one mark for each read the law refuses on it.
        foreach (var mode in Enum.GetValues<ParameterModifier>())
        {
            var call = ModeText(mode);
            foreach (var (host, assigned, body) in new[]
            {
                ("statement", true, "CALL\nprint(x)"),
                ("if-test", true, "if CALL:\n    print(x)"),
                ("and-body", true, "if c and CALL:\n    print(x)"),
                ("and-else", false, "if c and CALL:\n    pass\nelse:\n    print(x)"),
                ("or-body", false, "if c or CALL:\n    print(x)"),
                ("later-argument", true, "print(CALL, x)"),
                ("earlier-argument", false, "print(x, CALL)"),
            })
            {
                // A mode that reads is refused at its own argument, and so is each read after that: no call assigned the name.
                var readsArgument = mode != ParameterModifier.Out;
                var unassigned = readsArgument || !assigned;
                var lines = body.Split('\n').Select(l =>
                {
                    var marked = readsArgument && l.Contains("CALL", StringComparison.Ordinal) ? Refused(l, UnassignedCode) : l;
                    return unassigned && (l.Contains("print(x", StringComparison.Ordinal) || l.Contains(", x)", StringComparison.Ordinal)) ? Refused(marked, UnassignedCode) : marked;
                });
                yield return new Cell($"argument/{mode.ToString().ToLowerInvariant()}/{host}", Program(string.Join("\n", lines)).Replace("CALL", call),
                    Output: unassigned ? null : host == "later-argument" ? "True 5" : "5");
            }
        }

        // The assignment is the CALL's, after every argument of it: another argument of the same call reads the name unassigned.
        foreach (var (host, statement) in new[]
        {
            ("positional", "both(out x, x)"),
            ("keyword", "both(out x, v=x)"),
            ("star", "many(out x, *[x])"),
            ("nested-call", "both(out x, int(plain(x)))"),
            ("ref", "first(out x, bump(ref x))"),
            ("method", "Host().both(out x, x)"),
            ("constructor", "print(Box(out x, x).n)"),
        })
            yield return new Cell($"argument/same-call/{host}", Program(Refused(statement, UnassignedCode)));
        foreach (var (host, callee) in new[] { ("conditional-access", "h?.give"), ("conditional-access-parenthesized", "(h?.give)") })
            yield return new Cell($"argument/same-call/{host}", Program($"h: Host? = Some(Host())\n{callee}(out x)\n" + Refused("print(x)", UnassignedCode)));

        // Whatever the call's form, what it assigned is assigned after it. A callee with a `*` parameter loses the argument's `out` (SPY0908,
        // CS1620, #2944) whatever its local holds: no law of this matrix.
        foreach (var (host, statement) in new[]
        {
            ("keyword", "both(out x, v=1)"),
            ("method", "Host().both(out x, 1)"),
            ("constructor", "b = Box(out x, 1)"),
        })
            yield return new Cell($"argument/after-call/{host}", Program($"{statement}\nprint(x)"), Output: "5");

        // An operand that may not run assigns nothing after it. None of these runs.
        foreach (var (host, statement) in new[]
        {
            ("try", "y0 = try two(boom(), OPERAND)"),
            ("conditional-access", "h: Goer? = None()\ny0 = h?.go(OPERAND)"),
            ("coalesce", "a: int? = Some(1)\ny0 = a ?? OPERAND"),
            ("coalesce-assign", "a: int? = Some(1)\na ??= OPERAND"),
        })
            foreach (var (form, operand) in new[] { ("walrus", "(x := 5)"), ("out", "int(give(out x))") })
                yield return new Cell($"argument/skipped-{form}/{host}", skipping + Program(statement.Replace("OPERAND", operand) + "\n" + Refused("print(x)", UnassignedCode)));

        // A `with` that suppresses may leave a store unrun, which a flag the store sets tells at run time. The call that assigns an
        // `out` argument sets none, so a read after it is refused; a read no such call can come before keeps the flag.
        var suppressing = "class Sup:\n    def __enter__(self) -> int:\n        return 1\n\n    def __exit__(self, t: object?, v: Exception?, tb: object?) -> bool:\n        return True\n\n";
        foreach (var (host, body, output) in new[]
        {
            ("walrus", "with Sup():\n    y0 = (x := 5) + 1\nprint(x)", "5"),
            ("out", "with Sup():\n    give(out x)\n" + Refused("print(x)", UnassignedCode), null),
            ("read-before-the-out", "with Sup():\n    x = 4\nprint(x)\ngive(out x)\nprint(x)", "4\n5"),
            ("read-around-the-out", "for i0 in range(2):\n    with Sup():\n        x = 4\n    " + Refused("print(x)", UnassignedCode) + "\n    with Sup():\n        give(out x)", null),
            ("closure", "with Sup():\n    give(out x)\n" + Refused("h0 = lambda: x", UnassignedCode) + "\nprint(h0())", null),
        })
            yield return new Cell($"argument/suppressed/{host}", suppressing + Program(body), Output: output);

        // And an inner call is complete before its outer call reads the next argument.
        yield return new Cell("argument/same-call/inner-call-first", Program("print(last(give(out x), x))"), Output: "True");
        yield return new Cell("argument/same-call/except-filter", Program("try:\n    raise ValueError(\"e\")\nexcept ValueError when give(out x):\n    print(x)"), Output: "5");
        // A store through an unassigned object reads the object.
        yield return new Cell("argument/store-through/for-target", prelude + InMain("box: list[int]\n" + Refused("for box[0] in [1]:\n    pass", UnassignedCode)));
        yield return new Cell("argument/store-through/with-target", prelude + Manager("Cm", "1")
            + InMain("box: list[int]\n" + Refused("with Cm() as box[0]:\n    pass", UnassignedCode)));
    }

    // ================================================================
    // unassigned: every place the syntax tree holds an expression reads its names there (#2144)
    // ================================================================

    /// <summary>
    /// A body whose local has no value yet, read at the one property of the node, on the line that ends in <c>@</c>. A text with
    /// its own <c>main</c> is the whole program's tail. Every expression-typed property of the syntax tree is a row
    /// here, or is in <see cref="NotReadWhereItStands"/> (<c>KeywordBindingMatrixTests.Axes_AreTheCompilersRosters</c>).
    /// </summary>
    internal static readonly (Type Node, string Property, string Variant, string Body)[] UnassignedReads =
    {
        (typeof(AssertStatement), nameof(AssertStatement.Test), "", "x: int\nassert x == 0  @"),
        (typeof(AssertStatement), nameof(AssertStatement.Message), "", "s: str\nassert 1 == 1, s  @"),
        (typeof(Assignment), nameof(Assignment.Target), "", "x: int\nxs = [1]\nxs[x] = 2  @"),
        (typeof(Assignment), nameof(Assignment.Target), "augmented", "x: int\nx += 1  @"),
        (typeof(Assignment), nameof(Assignment.Value), "", "x: int\ny = x  @\nprint(y)"),
        (typeof(BinaryOp), nameof(BinaryOp.Left), "", "x: int\nprint(x + 1)  @"),
        (typeof(BinaryOp), nameof(BinaryOp.Right), "", "x: int\nprint(1 + x)  @"),
        (typeof(ComparisonChain), nameof(ComparisonChain.Operands), "", "x: int\nprint(0 <= x <= 3)  @"),
        (typeof(ConditionalExpression), nameof(ConditionalExpression.Test), "", "x: int\nprint(1 if x == 0 else 2)  @"),
        (typeof(ConditionalExpression), nameof(ConditionalExpression.ThenValue), "", "x: int\nprint(x if one() == 1 else 2)  @"),
        (typeof(ConditionalExpression), nameof(ConditionalExpression.ElseValue), "", "x: int\nprint(2 if one() == 1 else x)  @"),
        (typeof(DictComprehension), nameof(DictComprehension.Key), "", "x: int\nprint({x: v for v in [1]})  @"),
        (typeof(DictComprehension), nameof(DictComprehension.Value), "", "x: int\nprint({v: x for v in [1]})  @"),
        (typeof(DictEntry), nameof(DictEntry.Key), "", "x: int\nprint({x: 1})  @"),
        (typeof(DictEntry), nameof(DictEntry.Value), "", "x: int\nprint({1: x})  @"),
        (typeof(DictSpreadComprehension), nameof(DictSpreadComprehension.Spread), "", "d: dict[int, int]\nprint({**d for v in [1]})  @"),
        (typeof(ElifClause), nameof(ElifClause.Test), "", "x: int\nif one() == 2:\n    pass\nelif x == 0:  @\n    pass"),
        (typeof(ExceptHandler), nameof(ExceptHandler.Filter), "", "x: int\ntry:\n    print(one())\nexcept ValueError when x == 0:  @\n    pass"),
        (typeof(ExpressionStatement), nameof(ExpressionStatement.Expression), "", "x: int\nx  @"),
        (typeof(FStringPart), nameof(FStringPart.Expression), "", "x: int\nprint(f\"{x}\")  @"),
        (typeof(ForClause), nameof(ForClause.Target), "", "x: int\nxs = [1]\nprint([1 for xs[x] in [1]])  @"),
        (typeof(ForClause), nameof(ForClause.Iterator), "", "x: int\nprint([v for v in range(x)])  @"),
        (typeof(ForStatement), nameof(ForStatement.Target), "", "x: int\nxs = [1]\nfor xs[x] in [1]:  @\n    pass"),
        (typeof(ForStatement), nameof(ForStatement.Iterator), "", "x: int\nfor v in range(x):  @\n    print(v)"),
        (typeof(FunctionCall), nameof(FunctionCall.Function), "", "h: () -> int\nprint(h())  @"),
        (typeof(FunctionCall), nameof(FunctionCall.Arguments), "", "x: int\nprint(two(1, x))  @"),
        (typeof(GeneratorExpression), nameof(GeneratorExpression.Element), "", "x: int\nprint(sum(x for v in [1]))  @"),
        (typeof(IfClause), nameof(IfClause.Condition), "", "x: int\nprint([v for v in [1] if x == 0])  @"),
        (typeof(IfStatement), nameof(IfStatement.Test), "", "x: int\nif x == 0:  @\n    pass"),
        (typeof(IndexAccess), nameof(IndexAccess.Object), "", "xs: list[int]\nprint(xs[0])  @"),
        (typeof(IndexAccess), nameof(IndexAccess.Index), "", "x: int\nprint([1][x])  @"),
        (typeof(KeywordArgument), nameof(KeywordArgument.Value), "", "x: int\nprint(two(a=1, b=x))  @"),
        (typeof(LambdaExpression), nameof(LambdaExpression.Body), "", "x: int\ng = lambda: x  @\nprint(g())"),
        (typeof(ListComprehension), nameof(ListComprehension.Element), "", "x: int\nprint([x for v in [1]])  @"),
        (typeof(ListLiteral), nameof(ListLiteral.Elements), "", "x: int\nprint([1, x])  @"),
        (typeof(MatchArm), nameof(MatchArm.Guard), "", "x: int\ny = match one():\n    case 1 if x == 0: 1  @\n    case _: 2\nprint(y)"),
        (typeof(MatchArm), nameof(MatchArm.Result), "", "x: int\ny = match one():\n    case 1: x  @\n    case _: 2\nprint(y)"),
        (typeof(MatchCase), nameof(MatchCase.Guard), "", "x: int\nmatch one():\n    case 1 if x == 0:  @\n        pass\n    case _:\n        pass"),
        (typeof(MatchExpression), nameof(MatchExpression.Scrutinee), "", "x: int\ny = match x:  @\n    case 1: 1\n    case _: 2\nprint(y)"),
        (typeof(MatchStatement), nameof(MatchStatement.Scrutinee), "", "x: int\nmatch x:  @\n    case _:\n        pass"),
        (typeof(MaybeExpression), nameof(MaybeExpression.Operand), "", "s: str | None\nprint(maybe s)  @"),
        (typeof(MemberAccess), nameof(MemberAccess.Object), "", "b: Box\nprint(b.n)  @"),
        (typeof(ModifiedArgument), nameof(ModifiedArgument.Argument), "ref", "x: int\nbump(ref x)  @"),
        (typeof(ModifiedArgument), nameof(ModifiedArgument.Argument), "out-element", "x: int\nxs = [1]\nys: list[int]\ngive(out ys[0])  @"),
        (typeof(Parenthesized), nameof(Parenthesized.Expression), "", "x: int\ny = (x)  @\nprint(y)"),
        (typeof(QuestionMarkExpression), nameof(QuestionMarkExpression.Operand), "", "def g() -> int?:\n    o: int?\n    return Some(o? + 1)  @\n\ndef main() -> None:\n    print(g())\n"),
        (typeof(AwaitExpression), nameof(AwaitExpression.Operand), "", "async def g(a: int) -> int:\n    return a\n\nasync def main() -> None:\n    x: int\n    print(await g(x))  @\n"),
        (typeof(RaiseStatement), nameof(RaiseStatement.Exception), "", "e: ValueError\nraise e  @"),
        (typeof(ReturnStatement), nameof(ReturnStatement.Value), "", "def g() -> int:\n    x: int\n    return x  @\n\ndef main() -> None:\n    print(g())\n"),
        (typeof(SetComprehension), nameof(SetComprehension.Element), "", "x: int\nprint({x for v in [1]})  @"),
        (typeof(SetLiteral), nameof(SetLiteral.Elements), "", "x: int\nprint({1, x})  @"),
        (typeof(StarExpression), nameof(StarExpression.Operand), "", "x: int\nys = [[0]]\n(t0, *ys[x]) = [5, 6]  @"),
        (typeof(SliceAccess), nameof(SliceAccess.Object), "", "xs: list[int]\nprint(xs[0:1])  @"),
        (typeof(SliceAccess), nameof(SliceAccess.Start), "", "x: int\nprint([1, 2][x:])  @"),
        (typeof(SliceAccess), nameof(SliceAccess.Stop), "", "x: int\nprint([1, 2][:x])  @"),
        (typeof(SliceAccess), nameof(SliceAccess.Step), "", "x: int\nprint([1, 2][::x])  @"),
        (typeof(SpreadElement), nameof(SpreadElement.Value), "", "xs: list[int]\nprint([0, *xs])  @"),
        (typeof(TryExpression), nameof(TryExpression.Operand), "", "x: int\nprint(try one() + x)  @"),
        (typeof(TupleLiteral), nameof(TupleLiteral.Elements), "", "x: int\nprint((1, x))  @"),
        (typeof(TypeCheck), nameof(TypeCheck.Value), "", "o: object\np: object = 1\nprint(o is p)  @"),
        (typeof(TypeCheck), nameof(TypeCheck.IdentityOperand), "", "o: object\np: object = 1\nprint(p is o)  @"),
        (typeof(TypeCoercion), nameof(TypeCoercion.Value), "", "o: object\nprint(o as! int)  @"),
        (typeof(UnaryOp), nameof(UnaryOp.Operand), "", "x: int\nprint(-x)  @"),
        (typeof(VariableDeclaration), nameof(VariableDeclaration.InitialValue), "", "x: int\ny: int = x  @\nprint(y)"),
        (typeof(WalrusExpression), nameof(WalrusExpression.Value), "", "x: int\nprint((y := x))  @"),
        (typeof(WhileStatement), nameof(WhileStatement.Test), "", "x: int\nwhile x == 1:  @\n    pass"),
        (typeof(WithItem), nameof(WithItem.ContextExpression), "", "m: Cm\nwith m:  @\n    pass"),
        (typeof(WithItem), nameof(WithItem.Target), "", "x: int\nxs = [1]\nwith Cm() as xs[x]:  @\n    pass"),
        (typeof(YieldStatement), nameof(YieldStatement.Value), "", "def g() -> int:\n    x: int\n    yield x  @\n\ndef main() -> None:\n    print(list(g()))\n"),
    };

    internal const string AConstant = "a constant";

    internal const string OutsideAFunction = "a value outside a function: the family outside";

    /// <summary>The expression-typed properties with no cell in <see cref="UnassignedReads"/>, each with its reason.</summary>
    internal static readonly IReadOnlyDictionary<string, string> NotReadWhereItStands = new Dictionary<string, string>
    {
        ["AsPattern.Name"] = "binds the name",
        ["BindingPattern.Name"] = "binds the name",
        ["Decorator.Arguments"] = AConstant,
        ["EnumMember.Value"] = AConstant,
        ["Parameter.DefaultValue"] = AConstant,
        ["PropertyDef.DefaultValue"] = OutsideAFunction,
        ["LiteralPattern.Literal"] = AConstant,
        ["RelationalPattern.Value"] = AConstant,
        ["GuardPattern.Guard"] = "no pattern of its own: the arm's guard",
        ["RaiseStatement.Cause"] = "refused by the parser, SPY0122",
        ["MultiAxisAccess.Object"] = "numpy's subscript: the fixtures of numpy, and SliceAccess here",
        ["SubscriptDimension.Index"] = "numpy's subscript",
        ["SubscriptDimension.Start"] = "numpy's subscript",
        ["SubscriptDimension.Stop"] = "numpy's subscript",
        ["SubscriptDimension.Step"] = "numpy's subscript",
    };

    private static IEnumerable<Cell> Unassigned()
    {
        var prelude =
            "def one() -> int:\n    return 1\n\n" +
            "def two(a: int, b: int) -> int:\n    return a + b\n\n" +
            "def give(r: out int) -> None:\n    r = 1\n\n" +
            "def bump(r: ref int) -> None:\n    r += 1\n\n" +
            "class Box:\n    n: int = 1\n\n" +
            Manager("Cm", "1");
        return from read in UnassignedReads
               let body = read.Body.Replace("@", Mark + UnassignedCode)
               select new Cell(
                   $"unassigned/{read.Node.Name}/{read.Property}{(read.Variant.Length > 0 ? "-" + read.Variant : "")}",
                   prelude + (read.Body.Contains("def main()", StringComparison.Ordinal) ? body : InMain(body)));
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
    // module-store: every Sharpy store to a module `let` or an imported `const` in the same build is refused
    // (R-TU; owner, 2026-12-31 and 2027-01-01, Q7)
    // ================================================================

    /// <summary>How a store reaches the module variable: the imports above, the declaration the function makes of the name, the spelling of the name, and the
    /// text of the package's <c>__init__</c> if <c>lib</c> is in one. A member route is a qualified spelling; a name route writes the name under <c>global</c>.</summary>
    internal sealed record Route(string Id, ImportBindingForm? Form, string Imports, string Name, string? PackageInit = null)
    {
        internal bool IsMember => Name.Contains('.');

        /// <summary>The package hands the variable on; otherwise it only holds the module that declares it.</summary>
        internal bool ReExported => PackageInit is { Length: > 0 };
    }

    private const string ReExport = "from pkg.lib import x\n";

    internal static readonly Route[] Routes =
    {
        new("global", null, "", "x"),
        new("global-in-method", null, "", "x"),
        new("from-import", ImportBindingForm.FromImport, "from lib import x\n\n", "x"),
        new("from-import-as", ImportBindingForm.FromImport, "from lib import x as w\n\n", "w"),
        new("star", ImportBindingForm.FromImport, "from lib import *\n\n", "x"),
        new("re-export-name", ImportBindingForm.FromImport, "from pkg import x\n\n", "x", ReExport),
        new("qualified", ImportBindingForm.ModuleRoot, "import lib\n\n", "lib.x"),
        new("module-alias", ImportBindingForm.ModuleAlias, "import lib as q\n\n", "q.x"),
        new("re-export", ImportBindingForm.ModuleRoot, "import pkg\n\n", "pkg.x", ReExport),
        new("module-of-package", ImportBindingForm.ModuleRoot, "import pkg.lib\n\n", "pkg.lib.x", ""),
    };

    /// <summary>A variable an <c>__init__</c> re-exports takes no store from another module at all: its re-export is a read-only C# property (SPY0908, CS0200),
    /// with every spelling of the declaration, so the <c>var</c> half of a re-export route states no law of this matrix.</summary>
    internal static bool RouteNotApplicable(string keyword, Route route) => keyword == "var" && route.ReExported;

    /// <summary>The store positions, each with what the variable holds after it (it starts at 7). A construct's target is a store only through a member:
    /// a bare name there is the construct's own. A walrus takes only a name.</summary>
    internal static readonly (string Id, string Text, string After, bool Member, bool Name)[] ModuleStores =
    {
        ("assign", "NAME = 2", "2", true, true),
        ("augmented", "NAME += 2", "9", true, true),
        ("tuple-leaf", "NAME, t0 = 2, 0", "2", true, true),
        ("nested-leaf", "t0, (NAME, t1) = 0, (2, 0)", "2", true, true),
        ("star-head", "NAME, *t0 = [2, 0]", "2", true, true),
        ("out-argument", "give(out NAME)", "9", true, true),
        ("ref-argument", "bump(ref NAME)", "8", true, true),
        ("walrus", "t0 = (NAME := 2) + 1", "2", false, true),
        ("for-target", "for NAME in [2]:\n    pass", "2", true, false),
        ("for-leaf", "for NAME, t0 in [(2, 3)]:\n    pass", "2", true, false),
        ("with-target", "with Two() as NAME:\n    pass", "2", true, false),
        ("comprehension-target", "t0 = [0 for NAME in [2]]", "2", true, false),
        ("generator-target", "t0 = sum(0 for NAME in [2])", "2", true, false),
    };

    /// <summary>The stores of <see cref="ModuleStores"/> through a target, by the checker's <c>UnpackingPosition</c> and the node that has the target.</summary>
    internal static readonly (string Position, Type Node, string[] Stores)[] ModuleStoreTargets =
    {
        ("Assignment", typeof(Assignment), new[] { "assign", "augmented", "tuple-leaf", "nested-leaf", "star-head" }),
        ("ForLoop", typeof(ForStatement), new[] { "for-target", "for-leaf" }),
        ("WithStatement", typeof(WithItem), new[] { "with-target" }),
        ("ComprehensionForClause", typeof(ForClause), new[] { "comprehension-target", "generator-target" }),
    };

    /// <summary>The stores of <see cref="ModuleStores"/> an expression makes, without a target.</summary>
    internal static readonly string[] ModuleStoresWithoutTarget = { "out-argument", "ref-argument", "walrus" };

    private static readonly string ModuleStorePrelude = Give(9) + Bump + Manager("Two", "2");

    /// <summary>A store through an imported NAME changes the variable of the module that declares it, so the program reads it there too.</summary>
    private static bool ReadsTheProvider(string keyword, Route route) => keyword == "var" && route.Form == ImportBindingForm.FromImport;

    private static Cell ModuleStoreCell(string family, string keyword, Route route, (string Id, string Text, string After, bool Member, bool Name) store)
    {
        var code = keyword == "var" ? null
            : keyword == "const" && store.Id is "out-argument" or "ref-argument" ? ConstantArgumentCode
            : ReadOnlyCode;
        // A name route is refused where the function declares the name, and a constant also where it is passed to be written.
        var statement = store.Text.Replace("NAME", route.Name);
        if (code != null && (route.IsMember || code == ConstantArgumentCode))
            statement = Refused(statement, code);
        var declare = route.IsMember ? "" : (code == null ? $"global {route.Name}" : Refused($"global {route.Name}", ReadOnlyCode)) + "\n";
        var provider = ReadsTheProvider(keyword, route);
        var print = $"print({route.Name})" + (provider ? "\nprint(lib.x)" : "");
        var declaration = $"{keyword} x: int = 7\n\n";
        var body = route.Id == "global-in-method"
            ? "class A:\n    def go(self) -> None:\n" + Indent(declare + statement, 2) + "\n" + InMain($"A().go()\n{print}")
            : InMain($"{declare}{statement}\n{print}");
        var files = route.Form == null ? null
            : route.PackageInit == null ? new[] { ("lib.spy", declaration) }
            : new[] { ("pkg/__init__.spy", route.PackageInit), ("pkg/lib.spy", declaration) };
        return new Cell($"{family}/{keyword}/{route.Id}/{store.Id}", route.Imports + (provider ? "import lib\n\n" : "") + ModuleStorePrelude + (files == null ? declaration : "") + body,
            Output: code != null ? null : provider ? $"{store.After}\n{store.After}" : store.After, Files: files, Warm: family == "warm");
    }

    private static IEnumerable<Cell> ModuleStore()
        => from keyword in new[] { "let", "var", "const" }
           from route in Routes
           from store in ModuleStores
           where (route.IsMember ? store.Member : store.Name) && !RouteNotApplicable(keyword, route)
           from cell in keyword == "let" ? LetInEitherSpelling("module-store", route, store) : new[] { ModuleStoreCell("module-store", keyword, route, store) }
           select cell;

    /// <summary>A module's <c>let</c> in the store's spelling and in the two where they differ.</summary>
    private static IEnumerable<Cell> LetInEitherSpelling(string family, Route route, (string Id, string Text, string After, bool Member, bool Name) store)
    {
        var cell = ModuleStoreCell(family, "let", route, store);
        yield return cell;
        foreach (var mix in Mixes)
        {
            // A package's re-export of an escaped variable is no C# (SPY0908), with every introducer, so a warm project has no first build.
            if (cell.Warm && route.ReExported && mix.Id == "escaped-binding")
                continue;

            // A bare name reaches no escaped binding, as a member or under `global`, with every introducer. A name the import gives it does,
            // and so does a package's re-export.
            var code = mix.Id == "escaped-store" || route.ReExported || route.Name == "w" ? ReadOnlyCode : route.IsMember ? NoSuchMemberCode : NoSuchBindingCode;
            string Respelled(string line) => Spell(line, line.StartsWith("let ", StringComparison.Ordinal) || line.Contains("print(") ? mix.Declared : mix.Stored);
            yield return cell with
            {
                Id = $"{cell.Id}/{mix.Id}",
                Source = string.Join('\n', cell.Source.Split('\n').Select(Respelled)).Replace(Mark + ReadOnlyCode, Mark + code),
                Files = cell.Files?.Select(f => (f.Path, f.Text == route.PackageInit ? f.Text : Respelled(f.Text))).ToArray(),
            };
        }
    }

    /// <summary>The fact travels through the incremental cache: the same verdicts when only the storing module is built again.</summary>
    private static IEnumerable<Cell> Warm()
        => from keyword in new[] { "let", "var", "const" }
           from route in Routes
           where route.Form != null && !RouteNotApplicable(keyword, route)
           let assign = ModuleStores.Single(store => store.Id == "assign")
           from cell in keyword == "let" ? LetInEitherSpelling("warm", route, assign) : new[] { ModuleStoreCell("warm", keyword, route, assign) }
           select cell;

    // ================================================================
    // redeclare: a second module-level declaration of a name (#2125, R-CY)
    // ================================================================

    private static IEnumerable<Cell> Redeclare()
    {
        var forms = new (string Id, string Prefix)[] { ("annotated", ""), ("const", "const "), ("let", "let "), ("var", "var ") };
        // The second declaration in the text is the refused one, in either order with a constant. Over a constant it keeps today's code.
        return from first in forms
               from second in forms
               from type in new[] { (Id: "same-type", Text: "int = 2"), (Id: "other-type", Text: "str = \"s\"") }
               let code = first.Id == "const" && second.Id != "const" ? ReadOnlyCode : RedeclaredCode
               select new Cell(
                   $"redeclare/{first.Id}/{second.Id}/{type.Id}",
                   $"{first.Prefix}x: int = 1\n{Refused($"{second.Prefix}x: {type.Text}", code)}\n\n{InMain("print(1)")}");
    }

    // ================================================================
    // callable: a call by name reaches the innermost binding (#2150, every cell green: the pin)
    // ================================================================

    private static IEnumerable<Cell> Callable()
    {
        const string value = "lambda a: int, b: int: a + b";
        var manager = Manager("Cm", value, "(int, int) -> int");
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
                        Files: shadowedId is "from-import" or "module-alias" ? new[] { ("lib.spy", "def mul(a: int, b: int) -> int:\n    return -1\n") } : null);
                }
    }

    // ================================================================
    // target: a store to a comprehension's own target reaches every later read (R-UB; SPY0704's target half retired)
    // ================================================================

    /// <summary>The comprehension nodes of the syntax tree, each with the collection it builds.</summary>
    internal static readonly IReadOnlyDictionary<Type, string> ComprehensionNodes = new Dictionary<Type, string>
    {
        [typeof(ListComprehension)] = "list",
        [typeof(SetComprehension)] = "set",
        [typeof(DictComprehension)] = "dict",
        [typeof(DictSpreadComprehension)] = "dict-spread",
        [typeof(GeneratorExpression)] = "generator",
    };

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
        {
            foreach (var collection in ComprehensionNodes.Values)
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
                        "dict-spread" => ($"print(sum({{**{{0: {element}}} {clauses}}}.values()))", $"{results[^1]}"),
                        _ => ($"print(sum({element} {clauses}))", $"{results.Sum()}"),
                    };
                    yield return new Cell($"target/{store}/{collection}/{position}", prelude + InMain(program), Output: output);
                }

            // A generator expression is lazy: each item is stored, and yielded, before the next one is taken from the source.
            yield return new Cell($"target/{store}/generator/lazy",
                prelude + "def source() -> int:\n    print(\"a\")\n    yield 1\n    print(\"b\")\n    yield 2\n\n" + InMain($"for w in (v for v in source() if {inFilter}):\n    print(w)"),
                Output: $"a\n{values[0]}\nb\n{values[1]}");
        }
    }
}
