using System.Text;
// Programs that nest. A shape is a name and a number; "block@K:chain" is a chain inside K nested blocks, "block+block@K:chain" alternates blocks.
public sealed class Shape
{
    public string Name; public string Group; public int N1, N2; public Func<int, Dictionary<string, string>> Make;
}
public static class Shapes
{
    public const string Prelude = @"class Node:
    n: Node
    p: Node?
    v: int
    xs: list[int]
    def __init__(self):
        self.n = self
        self.p = None()
        self.v = 1
        self.xs = [1, 2]
    def m(self) -> Node:
        return self
    def m1(self, x: int) -> Node:
        return self
    def g[T](self, x: T) -> Node:
        return self
    def __getitem__(self, i: int) -> Node:
        return self
    def __add__(self, other: Node) -> Node:
        return self
    def __enter__(self) -> Node:
        return self
    def __exit__(self) -> None:
        pass
class Box[T]:
    v: T
    def __init__(self, v: T):
        self.v = v
    def me(self) -> Box[T]:
        return Box[T](self.v)
    def to[U](self, u: U) -> Box[U]:
        return Box[U](u)
def ident[T](x: T) -> T:
    return x
def first[A, B](a: A, b: B) -> A:
    return a
def inc(x: int) -> int:
    return x + 1
def cur(x: int) -> (int) -> int:
    return inc
";
    static string Rep(string s, int n) => new StringBuilder(s.Length * n + 1).Insert(0, s, n).ToString();
    static string Sum(string item, string op, int n) => string.Join(op, Enumerable.Repeat(item, n + 1));
    static string Nest(string open, string mid, string close, int n) => Rep(open, n) + mid + Rep(close, n);

    // expression chains: name -> (the statement that holds it, limited by the parser's 120, function-level only)
    public static readonly SortedDictionary<string, (Func<int, string> Text, bool Limited)> Chains = new(StringComparer.Ordinal)
    {
        ["member"] = (n => "r = a" + Rep(".n", n), false),
        ["membercall"] = (n => "r = a" + Rep(".m()", n), false),
        ["memberint"] = (n => "r2 = a" + Rep(".n", n) + ".v", false),
        ["generic-method"] = (n => "r = a" + Rep(".g(1)", n), false),
        ["box-method"] = (n => "rb = b" + Rep(".me()", n), false),
        ["box-infer"] = (n => "rc = b" + Rep(".to(1)", n), false),
        ["index"] = (n => "r = a" + Rep("[0]", n), false),
        ["optional"] = (n => "ro = a.p" + Rep("?.n", n), false),
        ["plus"] = (n => "r2 = " + Sum("i", " + ", n), false),
        ["plus-literal"] = (n => "r2 = " + Sum("1", " + ", n), false),
        ["plus-dunder"] = (n => "r = " + Sum("a", " + ", n), false),
        ["plus-str"] = (n => "rs = " + Sum("s", " + ", n), false),
        ["and"] = (n => "r1 = " + Sum("c", " and ", n), false),
        ["or"] = (n => "r1 = " + Sum("c", " or ", n), false),
        ["and-narrow"] = (n => "r1 = " + Sum("a.p is not None", " and ", n), false),
        ["isinstance"] = (n => "r1 = " + Sum("isinstance(a, Node)", " and ", n), false),
        ["compare"] = (n => "r1 = " + Sum("i", " <= ", n), false),
        ["pipe"] = (n => "r2 = i" + Rep(" |> inc", n), false),
        ["coalesce"] = (n => "rn = " + Rep("a.p ?? ", n) + "a", false),
        ["slice"] = (n => "rx = a.xs" + Rep("[0:1]", n), false),
        ["bitor"] = (n => "r2 = " + Sum("i", " | ", n), false),
        ["cond"] = (n => "r2 = " + Rep("i if c else ", n) + "i", true),
        ["lambda"] = (n => "rl = " + Rep("lambda: ", n) + "1", true),
        ["paren"] = (n => "r2 = " + Nest("(", "i", ")", n), true),
        ["not"] = (n => "r1 = " + Rep("not ", n) + "c", true),
        ["neg"] = (n => "r2 = " + Rep("- ", n) + "i", true),
        ["power"] = (n => "r2 = " + Sum("i", " ** ", n), true),
        ["list"] = (n => "rz = " + Nest("[", "1", "]", n), true),
        ["list-typed"] = (n => "rz: " + Nest("list[", "int", "]", n) + " = " + Nest("[", "1", "]", n), true),
        ["tuple"] = (n => "rz = " + Nest("(", "1", ", 1)", n), true),
        ["dict"] = (n => "rz = " + Nest("{1: ", "1", "}", n), true),
        ["comprehension"] = (n => "rz = " + Nest("[x for x in ", "a.xs", "]", n), true),
        ["comprehension-element"] = (n => "rz = " + Nest("[", "1", " for x in a.xs]", n), true),
        ["call"] = (n => "r2 = " + Nest("inc(", "i", ")", n), true),
        ["generic-call"] = (n => "r2 = " + Nest("ident(", "i", ")", n), true),
        ["generic-call-2"] = (n => "r2 = " + Nest("first(", "i", ", s)", n), true),
        ["generic-new"] = (n => "rz = " + Nest("Box(", "i", ")", n), true),
        ["generic-new-typed"] = (n => "rz: " + Nest("Box[", "int", "]", n) + " = " + Nest("Box(", "i", ")", n), true),
        ["annotation"] = (n => "rz: " + Nest("list[", "int", "]", n) + " = []", true),
        ["annotation-dict"] = (n => "rz: " + Nest("dict[str, ", "int", "]", n) + " = {}", true),
        ["annotation-tuple"] = (n => "rz: list[" + Nest("tuple[int, ", "int", "]", n) + "] = []", true),
        ["annotation-function"] = (n => "rz: list[" + Rep("(int) -> ", n) + "int] = []", true),
        ["annotation-function-arg"] = (n => "rz: list[" + Nest("(", "int", ") -> int", n) + "] = []", true),
        ["annotation-optional"] = (n => "rz: list[" + Nest("list[", "int", "?]", n) + "] = []", true),
        ["annotation-box"] = (n => "rz: list[" + Nest("Box[", "int", "]", n) + "] = []", true),
        ["fstring"] = (n => "rs = f\"" + Rep("{i}", n) + "\"", false),
        ["fstring-chain"] = (n => "rs = f\"{a" + Rep(".n", n) + ".v}\"", false),
        ["cast"] = (n => "ry = " + Nest("(", "a", " as! Node)", n), true),
        ["walrus"] = (n => "r2 = " + Nest("(w := ", "i", ")", n), true),
        ["try-expr"] = (n => "ry = " + Nest("(try ", "i", ")", n), true),
        ["arg-chain"] = (n => "r2 = inc(a" + Rep(".n", n) + ".v)", false),
        ["generic-arg-chain"] = (n => "r = ident(a" + Rep(".n", n) + ")", false),
        ["store-chain"] = (n => "a" + Rep(".n", n) + ".v = 1", false),
        ["return-lambda-chain"] = (n => "rl = lambda: a" + Rep(".n", n), false),
        ["generic-method-explicit"] = (n => "r = a" + Rep(".g[int](1)", n), false),
        ["mixed-ops"] = (n => "r2 = i" + Rep(" + i * i - i // i", n), false),
        ["mixed-bool"] = (n => "r1 = c" + Rep(" and i < i + 1 or not c", n), false),
        ["in"] = (n => "r1 = " + Sum("i in a.xs", " or ", n), false),
        ["plus-float"] = (n => "rf = 1.5" + Rep(" + i", n), false),
        ["store-aug-chain"] = (n => "a" + Rep(".n", n) + ".v += 1", false),
        ["store-index-chain"] = (n => "a" + Rep(".n", n) + ".xs[0] = 1", false),
        ["store-tuple-chain"] = (n => "a" + Rep(".n", n) + ".v, i = 1, 2", false),
        ["tuple-target"] = (n => Nest("(", "t0", ", i)", n) + " = " + Nest("(", "1", ", 1)", n), true),
        ["tuple-target-for"] = (n => "for " + Nest("(", "t0", ", i)", n) + " in [" + Nest("(", "1", ", 1)", n) + "]:\n        pass", true),
        ["tuple-target-comprehension"] = (n => "rz = [t0 for " + Nest("(", "t0", ", t1)", n) + " in [" + Nest("(", "1", ", 1)", n) + "]]", true),
        ["fstring-nested"] = (n => { var x = "i"; for (var j = 0; j < n; j++) x = "f\"{" + x + "}\""; return "rs = " + x; }, true),
        ["lambda-typed"] = (n => "rl: " + Rep("(int) -> ", n) + "int = " + Rep("lambda x: ", n) + "1", true),
        ["lambda-in-call"] = (n => "rl = " + Nest("ident(lambda: ", "1", ")", n / 2), true),
        ["lambda-in-comprehension"] = (n => "rl = " + Nest("[(lambda: ", "1", ") for x in a.xs]", n / 2), true),
        ["annotation-result"] = (n => "rz: list[" + Nest("list[", "int", " !str]", n) + "] = []", true),
        ["isinstance-annotation"] = (n => "r1 = isinstance(a, " + Nest("list[", "int", "]", n) + ")", true),
        ["generic-call-explicit"] = (n => "rz = ident[" + Nest("list[", "int", "]", n) + "](" + Nest("[", "1", "]", n) + ")", true),
        ["cast-annotation"] = (n => "rz = a as? " + Nest("Box[", "int", "]", n), true),
        ["comp-chain"] = (n => "rz = [a" + Rep(".n", n) + " for x in a.xs]", false),
    };
    const string Locals = "    a = Node()\n    b = Box(1)\n    i = 1\n    c = True\n    s = \"s\"\n    r: Node = a\n    r1: bool = c\n    r2: int = i\n    rs: str = s\n";

    // nested blocks: (level) -> header lines, and lines after the body
    public static readonly SortedDictionary<string, (Func<int, string[]> Open, Func<int, string[]> Close)> Blocks = new(StringComparer.Ordinal)
    {
        ["try"] = (_ => ["try:"], _ => ["finally:", "    pass"]),
        ["try-except"] = (_ => ["try:"], _ => ["except Exception:", "    pass"]),
        ["in-except"] = (_ => ["try:", "    pass", "except Exception:"], _ => []),
        ["in-finally"] = (_ => ["try:", "    pass", "finally:"], _ => []),
        ["while"] = (_ => ["while c:"], _ => []),
        ["if"] = (_ => ["if c:"], _ => []),
        ["if-narrow"] = (_ => ["if a.p is not None:"], _ => []),
        ["else"] = (_ => ["if c:", "    pass", "else:"], _ => []),
        ["elif"] = (_ => ["if c:", "    pass", "elif c:"], _ => []),
        ["for"] = (k => [$"for f{k} in a.xs:"], _ => []),
        ["for-range"] = (k => [$"for f{k} in range(2):"], _ => []),
        ["with"] = (k => [$"with a as w{k}:"], _ => []),
        ["match"] = (_ => ["match i:", "    case 1:"], _ => []),
        ["def"] = (k => [$"def f{k}() -> None:"], k => [$"f{k}()"]),
        ["def-generic"] = (k => [$"def f{k}[T{k}](x{k}: T{k}) -> None:"], k => [$"f{k}(1)"]),
    };
    static Dictionary<string, string> One(string text) => new() { ["main.spy"] = text };
    static string Text(string body) => Prelude + "def main():\n" + Locals + body + "    print(1)\n";

    // class bodies: the classes nest at module level
    static string InBlocks(string[] kinds, int k, string stmt)
    {
        var sb = new StringBuilder(); var tail = new List<string>();
        if (kinds[0] == "class")
        {
            sb.Append(Prelude);
            for (var j = 0; j < k; j++) sb.Append(' ', 4 * j).Append($"class C{j}:\n");
            sb.Append(' ', 4 * k).Append("def f(self) -> None:\n");
            foreach (var l in Locals.Split('\n', StringSplitOptions.RemoveEmptyEntries)) sb.Append(' ', 4 * k + 4).Append(l.TrimStart()).Append('\n');
            sb.Append(' ', 4 * k + 4).Append(stmt).Append('\n').Append("def main():\n    print(1)\n");
            return sb.ToString();
        }
        // a def stores to names of its own
        if (kinds.Any(x => x.StartsWith("def"))) stmt = System.Text.RegularExpressions.Regex.Replace(stmt, "^(r[0-9a-z]? = )", "let $1");
        sb.Append(Prelude).Append("def main():\n").Append(Locals);
        var ind = 4; var closes = new Stack<(int, string[])>();
        for (var j = 0; j < k; j++)
        {
            var b = Blocks[kinds[j % kinds.Length]]; var open = b.Open(j);
            foreach (var l in open) sb.Append(' ', ind).Append(l).Append('\n');
            closes.Push((ind, b.Close(j)));
            ind += open[^1].StartsWith(' ') ? 8 : 4;
        }
        sb.Append(' ', ind).Append(stmt).Append('\n');
        while (closes.Count > 0) { var (at, ls) = closes.Pop(); foreach (var l in ls) sb.Append(' ', at).Append(l).Append('\n'); }
        return sb.Append("    print(1)\n").ToString();
    }

    static string Lines(int n, Func<int, string> f) { var sb = new StringBuilder(); for (var j = 0; j < n; j++) sb.Append(f(j)).Append('\n'); return sb.ToString(); }
    const string End = "def main():\n    print(1)\n";

    // declarations that chain
    static readonly SortedDictionary<string, (int N1, int N2, Func<int, Dictionary<string, string>> Make)> Decls = new(StringComparer.Ordinal)
    {
        ["alias"] = (200, 400, n => One("type A0 = int\n" + Lines(n, j => $"type A{j + 1} = A{j}") + $"def f(x: A{n}) -> None:\n    pass\n" + End)),
        ["alias-reverse"] = (200, 400, n => One(Lines(n, j => $"type A{j} = A{j + 1}") + $"type A{n} = int\ndef f(x: A0) -> None:\n    pass\n" + End)),
        ["alias-list"] = (40, 80, n => One("type A0 = int\n" + Lines(n, j => $"type A{j + 1} = list[A{j}]") + $"def f(x: A{n}) -> None:\n    pass\n" + End)),
        ["alias-generic"] = (40, 80, n => One("type A0[T] = T\n" + Lines(n, j => $"type A{j + 1}[T] = list[A{j}[T]]") + $"def f(x: A{n}[int]) -> None:\n    pass\n" + End)),
        ["alias-function"] = (40, 80, n => One("type A0 = int\n" + Lines(n, j => $"type A{j + 1} = (A{j}) -> int") + $"def f(x: A{n}) -> None:\n    pass\n" + End)),
        ["alias-local"] = (200, 400, n => One("def main():\n    type A0 = int\n" + Lines(n, j => $"    type A{j + 1} = A{j}") + $"    x: A{n} = 1\n    print(x)\n")),
        ["base"] = (100, 200, n => One("class C0:\n    v: int = 1\n" + Lines(n, j => $"class C{j + 1}(C{j}):\n    pass") + $"def main():\n    print(C{n}().v)\n")),
        ["base-reverse"] = (100, 200, n => One(Lines(n, j => $"class C{j}(C{j + 1}):\n    pass") + $"class C{n}:\n    v: int = 1\ndef main():\n    print(C0().v)\n")),
        ["base-generic"] = (50, 100, n => One("class C0[T]:\n    v: T\n    def __init__(self, v: T):\n        self.v = v\n" + Lines(n, j => $"class C{j + 1}[T](C{j}[T]):\n    def __init__(self, v: T):\n        super().__init__(v)") + $"def main():\n    print(C{n}[int](1).v)\n")),
        ["base-generic-growing"] = (10, 20, n => One("class C0[T]:\n    v: list[T]\n    def __init__(self):\n        self.v = []\n" + Lines(n, j => $"class C{j + 1}[T](C{j}[list[T]]):\n    def __init__(self):\n        super().__init__()") + $"def main():\n    print(len(C{n}[int]().v))\n")),
        ["interface"] = (50, 100, n => One("interface I0:\n    def m(self) -> int: ...\n" + Lines(n, j => $"interface I{j + 1}(I{j}):\n    pass") + $"class C(I{n}):\n    def m(self) -> int:\n        return 1\ndef main():\n    x: I0 = C()\n    print(x.m())\n")),
        ["interface-generic"] = (25, 50, n => One("interface I0[T]:\n    def m(self) -> T: ...\n" + Lines(n, j => $"interface I{j + 1}[T](I{j}[T]):\n    pass") + $"class C(I{n}[int]):\n    def m(self) -> int:\n        return 1\ndef main():\n    x: I0[int] = C()\n    print(x.m())\n")),
        ["struct-fields"] = (100, 200, n => One("struct S0:\n    v: int\n    def __init__(self, v: int):\n        self.v = v\n" + Lines(n, j => $"struct S{j + 1}:\n    v: S{j}\n    def __init__(self, v: S{j}):\n        self.v = v") + End)),
        ["const-chain"] = (100, 200, n => One("const C0: int = 1\n" + Lines(n, j => $"const C{j + 1}: int = C{j} + 0") + $"def main():\n    print(C{n})\n")),
        ["const-chain-reverse"] = (100, 200, n => One(Lines(n, j => $"const C{j}: int = C{j + 1}") + $"const C{n}: int = 1\ndef main():\n    print(C0)\n")),
        ["const-expr"] = (200, 400, n => One("const C: int = " + Sum("1", " + ", n) + "\ndef main():\n    print(C)\n")),
        ["const-str"] = (200, 400, n => One("const C: str = " + Sum("\"a\"", " + ", n) + "\ndef main():\n    print(C)\n")),
        ["default-expr"] = (200, 400, n => One("def f(x: int = " + Sum("1", " + ", n) + ") -> int:\n    return x\ndef main():\n    print(f())\n")),
        ["field-chain"] = (100, 200, n => One("class C0:\n    v: int = 1\n" + Lines(n, j => $"class C{j + 1}:\n    v: C{j}\n    def __init__(self, v: C{j}):\n        self.v = v") + $"def f(x: C{n}) -> int:\n    return x" + Rep(".v", n + 1) + "\n" + End)),
        ["module-infer"] = (100, 200, n => One("v0: int = 1\n" + Lines(n, j => $"v{j + 1}: int = v{j}") + $"def main():\n    print(v{n})\n")),
        ["module-expr"] = (200, 400, n => One("v0: int = 1\nv1: int = " + Sum("v0", " + ", n) + "\ndef main():\n    print(v1)\n")),
        ["infer-chain"] = (100, 200, n => One("def main():\n    v0 = [1]\n" + Lines(n, j => $"    v{j + 1} = [v{j}[0]]") + $"    print(v{n}[0])\n")),
        ["def-chain"] = (100, 200, n => One("def f0(x: int) -> int:\n    return x\n" + Lines(n, j => $"def f{j + 1}(x: int) -> int:\n    return f{j}(x)") + $"def main():\n    print(f{n}(1))\n")),
        ["signature-annotation"] = (40, 80, n => One("def f(x: " + Nest("list[", "int", "]", n) + ") -> " + Nest("list[", "int", "]", n) + ":\n    return x\n" + End)),
        ["field-annotation"] = (40, 80, n => One("class C:\n    x: " + Nest("dict[str, ", "int", "]", n) + "\n    def __init__(self):\n        self.x = {}\n" + End)),
        ["base-annotation"] = (40, 80, n => One("class B[T]:\n    pass\nclass C(B[" + Nest("list[", "int", "]", n) + "]):\n    pass\n" + End)),
        ["typevar-bound"] = (40, 80, n => One("class B[T]:\n    pass\ndef f[T: B[" + Nest("list[", "int", "]", n) + "]](x: T) -> T:\n    return x\n" + End)),
        ["substitute"] = (30, 60, n => One("class B[T]:\n    v: " + Nest("list[", "T", "]", n) + "\n    def __init__(self):\n        self.v = []\n    def m(self, x: " + Nest("list[", "T", "]", n) + ") -> " + Nest("list[", "T", "]", n) + ":\n        return x\ndef main():\n    b = B[int]()\n    y = b.m(b.v)\n    print(len(y))\n")),
        ["infer-deep"] = (30, 60, n => One("def f[T](x: " + Nest("list[", "T", "]", n) + ") -> T?:\n    return None()\ndef g(x: " + Nest("list[", "int", "]", n) + ") -> None:\n    y = f(x)\n    print(y)\n" + End)),
        ["infer-tuple"] = (30, 60, n => One("def f[T](x: " + Nest("tuple[int, ", "T", "]", n) + ") -> None:\n    pass\ndef g(x: " + Nest("tuple[int, ", "str", "]", n) + ") -> None:\n    f(x)\n" + End)),
        ["assign-deep"] = (30, 60, n => One("def g(x: " + Nest("list[", "int", "]", n) + ") -> None:\n    y: " + Nest("list[", "int", "]", n) + " = x\n    print(len(y))\n" + End)),
        ["except-union"] = (20, 40, n => One(Lines(n, j => $"class E{j}(Exception):\n    pass") + "def main():\n    try:\n        print(1)\n    except (" + string.Join(", ", Enumerable.Range(0, n).Select(j => $"E{j}")) + ") as e:\n        print(e)\n")),
        ["union-wide"] = (50, 100, n => One("union U:\n" + Lines(n, j => $"    case K{j}(v: int)") + "def f(u: U) -> int:\n    match u:\n" + Lines(n, j => $"        case U.K{j}(v):\n            return v") + "def main():\n    print(f(U.K0(1)))\n")),
        ["union-nested"] = (100, 200, n => One("union U0:\n    case A(v: int)\n    case B()\n" + Lines(n, j => $"union U{j + 1}:\n    case A(v: U{j})\n    case B()") + End)),
        ["enum-wide"] = (100, 200, n => One("enum E:\n" + Lines(n, j => $"    K{j} = {j}") + "def main():\n    print(E.K0)\n")),
        ["elif-chain"] = (100, 200, n => One("def main():\n    i = 1\n    if i == 0:\n        print(0)\n" + Lines(n, j => $"    elif i == {j + 1}:\n        print(1)") )),
        ["pattern-list"] = (40, 80, n => One("def f(x: " + Nest("list[", "int", "]", n) + ") -> None:\n    match x:\n        case " + Nest("[", "y", "]", n) + ":\n            print(y)\n        case _:\n            pass\n" + End)),
        ["pattern-tuple"] = (40, 80, n => One("def f(x: " + Nest("tuple[int, ", "int", "]", n) + ") -> None:\n    match x:\n        case " + Nest("(1, ", "y", ")", n) + ":\n            print(y)\n        case _:\n            pass\n" + End)),
        ["pattern-class"] = (40, 80, n => One("class N:\n    k: N\n    def __init__(self):\n        self.k = self\ndef f(x: N) -> None:\n    match x:\n        case " + Nest("N(k=", "_", ")", n) + ":\n            print(1)\n        case _:\n            pass\n" + End)),
        ["pattern-or"] = (100, 200, n => One("def f(x: int) -> None:\n    match x:\n        case " + string.Join(" | ", Enumerable.Range(0, n)) + ":\n            print(1)\n        case _:\n            pass\n" + End)),
        ["pattern-and"] = (100, 200, n => One("def f(x: int) -> None:\n    match x:\n        case " + Sum("> 0", " and ", n) + ":\n            print(1)\n        case _:\n            pass\n" + End)),
        ["decorator-chain"] = (50, 100, n => One("class C0:\n    @virtual\n    def m(self) -> int:\n        return 1\n" + Lines(n, j => $"class C{j + 1}(C{j}):\n    @override\n    def m(self) -> int:\n        return super().m()") + $"def main():\n    print(C{n}().m())\n")),
        ["nested-class"] = (100, 200, n => One(string.Concat(Enumerable.Range(0, n).Select(j => new string(' ', 4 * j) + $"class C{j}:\n")) + new string(' ', 4 * n) + "v: int = 1\n" + End)),
        ["nested-class-path"] = (60, 120, n => One(string.Concat(Enumerable.Range(0, n).Select(j => new string(' ', 4 * j) + $"class C{j}:\n")) + new string(' ', 4 * n) + "v: int = 1\n" + "def f(x: " + string.Join('.', Enumerable.Range(0, n).Select(j => $"C{j}")) + ") -> int:\n    return x.v\n" + End)),
        ["default-chain"] = (20, 40, n => One("class C0[T = int]:\n    pass\n" + Lines(n, j => $"class C{j + 1}[T = C{j}]:\n    pass") + $"def f(x: C{n}) -> None:\n    pass\n" + End)),
        ["default-chain-reverse"] = (20, 40, n => One(Lines(n, j => $"class C{j}[T = C{j + 1}]:\n    pass") + "class C" + n + "[T = int]:\n    pass\ndef f(x: C0) -> None:\n    pass\n" + End)),
        ["default-chain-box"] = (20, 40, n => One("class C0[T = int]:\n    pass\n" + Lines(n, j => $"class C{j + 1}[T = list[C{j}]]:\n    pass") + $"def f(x: C{n}) -> None:\n    pass\n" + End)),
        ["default-deep"] = (40, 80, n => One("class C[T = " + Nest("list[", "int", "]", n) + "]:\n    pass\ndef f(x: C) -> None:\n    pass\n" + End)),
        ["default-deep-call"] = (40, 80, n => One("def g[T = " + Nest("list[", "int", "]", n) + "]() -> None:\n    pass\ndef main():\n    g()\n    print(1)\n")),
        ["default-params"] = (100, 200, n => One("class C[T0 = int" + string.Concat(Enumerable.Range(1, n).Select(j => $", T{j} = T{j - 1}")) + "]:\n    pass\ndef f(x: C) -> None:\n    pass\n" + End)),
        ["alias-default"] = (20, 40, n => One("class B[T = int]:\n    pass\ntype A0 = B\n" + Lines(n, j => $"class B{j}[T = A{j}]:\n    pass\ntype A{j + 1} = B{j}") + $"def f(x: A{n}) -> None:\n    pass\n" + End)),
        ["alias-ring"] = (100, 200, n => One(Lines(n, j => $"type A{j} = A{j + 1}") + $"type A{n} = A0\ndef f(x: A0) -> None:\n    pass\n" + End)),
        ["alias-ring-list"] = (40, 80, n => One(Lines(n, j => $"type A{j} = list[A{j + 1}]") + $"type A{n} = list[A0]\ndef f(x: A0) -> None:\n    pass\n" + End)),
        ["alias-tuple"] = (40, 80, n => One("type A0 = int\n" + Lines(n, j => $"type A{j + 1} = tuple[int, A{j}]") + $"def f(x: A{n}) -> None:\n    pass\n" + End)),
        ["alias-optional"] = (40, 80, n => One("type A0 = int\n" + Lines(n, j => $"type A{j + 1} = list[A{j}?]") + $"def f(x: A{n}) -> None:\n    pass\n" + End)),
        ["alias-generic-same"] = (40, 80, n => One("type A0[T] = list[T]\n" + Lines(n, j => $"type A{j + 1}[T] = A{j}[T]") + $"def f(x: A{n}[int]) -> None:\n    pass\n" + End)),
        ["alias-generic-arg"] = (40, 80, n => One("type A[T] = list[T]\ndef f(x: " + Nest("A[", "int", "]", n) + ") -> None:\n    pass\n" + End)),
        ["alias-function-generic"] = (40, 80, n => One("type A0[T] = (T) -> T\n" + Lines(n, j => $"type A{j + 1}[T] = (A{j}[T]) -> T") + $"def f(x: A{n}[int]) -> None:\n    pass\n" + End)),
        ["alias-of-class-chain"] = (40, 80, n => One("class B[T]:\n    pass\ntype A0 = B[int]\n" + Lines(n, j => $"type A{j + 1} = B[A{j}]") + $"class D(A{n}):\n    pass\ndef f(x: A{n}) -> None:\n    pass\n" + End)),
        ["base-ring"] = (100, 200, n => One(Lines(n, j => $"class C{j}(C{j + 1}):\n    pass") + $"class C{n}(C0):\n    pass\n" + End)),
        ["base-ring-generic"] = (25, 50, n => One(Lines(n, j => $"class C{j}[T](C{j + 1}[T]):\n    pass") + $"class C{n}[T](C0[T]):\n    pass\n" + End)),
        ["interface-ring"] = (50, 100, n => One(Lines(n, j => $"interface I{j}(I{j + 1}):\n    pass") + $"interface I{n}(I0):\n    pass\n" + End)),
        ["struct-ring"] = (50, 100, n => One(Lines(n + 1, j => $"struct S{j}:\n    v: S{(j + 1) % (n + 1)}\n    def __init__(self, v: S{(j + 1) % (n + 1)}):\n        self.v = v") + End)),
        ["const-ring"] = (100, 200, n => One(Lines(n, j => $"const C{j}: int = C{j + 1}") + $"const C{n}: int = C0\ndef main():\n    print(C0)\n")),
        ["const-chain-class"] = (100, 200, n => One("class K:\n    const C0: int = 1\n" + Lines(n, j => $"    const C{j + 1}: int = C{j} + 0") + $"def main():\n    print(K.C{n})\n")),
        ["const-chain-str"] = (100, 200, n => One("const C0: str = \"a\"\n" + Lines(n, j => $"const C{j + 1}: str = C{j}") + $"def main():\n    print(C{n})\n")),
        ["base-and-interface"] = (50, 100, n => One("interface I0:\n    def m(self) -> int: ...\nclass C0(I0):\n    @virtual\n    def m(self) -> int:\n        return 1\n" + Lines(n, j => $"interface I{j + 1}(I{j}):\n    pass\nclass C{j + 1}(C{j}, I{j + 1}):\n    @override\n    def m(self) -> int:\n        return 1") + $"def main():\n    x: I0 = C{n}()\n    print(x.m())\n")),
        ["interface-self"] = (25, 50, n => One("interface I0:\n    def me(self) -> Self: ...\n" + Lines(n, j => $"interface I{j + 1}(I{j}):\n    pass") + $"class C(I{n}):\n    def me(self) -> Self:\n        return self\n" + End)),
        ["nested-class-generic"] = (40, 80, n => One(string.Concat(Enumerable.Range(0, n).Select(j => new string(' ', 4 * j) + $"class C{j}[T{j}]:\n")) + new string(' ', 4 * n) + "v: int = 1\n" + End)),
        ["nested-class-members"] = (40, 80, n => One(string.Concat(Enumerable.Range(0, n).Select(j => new string(' ', 4 * j) + $"class C{j}:\n" + new string(' ', 4 * j + 4) + "w: int = 1\n" + new string(' ', 4 * j + 4) + "def m(self) -> int:\n" + new string(' ', 4 * j + 8) + "return self.w\n")) + new string(' ', 4 * n) + "v: int = 1\n" + End)),
        ["nested-struct"] = (40, 80, n => One(string.Concat(Enumerable.Range(0, n).Select(j => new string(' ', 4 * j) + $"struct C{j}:\n" + new string(' ', 4 * j + 4) + "w: int\n")) + new string(' ', 4 * n) + "v: int\n" + End)),
        ["nested-interface"] = (40, 80, n => One(string.Concat(Enumerable.Range(0, n).Select(j => new string(' ', 4 * j) + $"interface C{j}:\n" + new string(' ', 4 * j + 4) + "def m(self) -> int: ...\n")) + new string(' ', 4 * n) + "def n(self) -> int: ...\n" + End)),
        ["delegate-chain"] = (50, 100, n => One("delegate D0(x: int) -> int\n" + Lines(n, j => $"delegate D{j + 1}(x: D{j}) -> D{j}") + $"def f(x: D{n}) -> None:\n    pass\n" + End)),
        ["bound-chain"] = (50, 100, n => One("class B0[T]:\n    pass\n" + Lines(n, j => $"class B{j + 1}[T: B{j}[int]]:\n    pass") + End)),
        ["staged"] = (100, 200, n => One("from system.collections.generic import List\ndef main():\n    l: List[int] = List[int]()\n    l.add(3)\n    print(list(l" + Rep(".where(lambda x: x > 0)", n) + "))\n")),
        ["staged-select"] = (100, 200, n => One("from system.collections.generic import List\ndef main():\n    l: List[int] = List[int]()\n    l.add(3)\n    print(list(l" + Rep(".select(lambda x: x + 1)", n) + "))\n")),
        ["staged-nested"] = (10, 20, n => One("from system.collections.generic import List\ndef main():\n    l: List[int] = List[int]()\n    l.add(3)\n    print(list(" + Nest("l.where(lambda x: x > len(list(", "l", ")))", n) + "))\n")),
        ["pattern-union"] = (40, 80, n => One("union U:\n    case A(v: U)\n    case B()\ndef f(x: U) -> None:\n    match x:\n        case " + Nest("U.A(", "_", ")", n) + ":\n            print(1)\n        case _:\n            pass\n" + End)),
        ["pattern-class-as"] = (40, 80, n => One("class N:\n    k: N\n    def __init__(self):\n        self.k = self\ndef f(x: N) -> None:\n    match x:\n        case " + Nest("N(k=", "N()", ")", n) + " as z if z.k" + Rep(".k", n) + " is not None:\n            print(1)\n        case _:\n            pass\n" + End)),
        ["pattern-list-star"] = (40, 80, n => One("def f(x: " + Nest("list[", "int", "]", n) + ") -> None:\n    match x:\n        case " + Nest("[", "y", ", *_]", n) + ":\n            print(y)\n        case _:\n            pass\n" + End)),
        ["pattern-or-nested"] = (40, 80, n => One("def f(x: int) -> None:\n    match x:\n        case " + Nest("(", "1", " | 2)", n) + ":\n            print(1)\n        case _:\n            pass\n" + End)),
        ["infer-callable"] = (20, 40, n => One("def f[T](x: " + Nest("(int) -> list[", "T", "]", n) + ") -> None:\n    pass\ndef g(x: " + Nest("(int) -> list[", "str", "]", n) + ") -> None:\n    f(x)\n" + End)),
        ["equality-tuple"] = (30, 60, n => One("class B:\n    pass\ndef g(x: " + Nest("tuple[int, ", "B", "]", n) + ", c: bool) -> None:\n    y: " + Nest("tuple[int, ", "B", "]", n) + " = x if c else x\n    print(1)\n" + End)),
        ["equality-function"] = (30, 60, n => One("class B:\n    pass\ndef g(x: " + Nest("(int) -> list[", "B", "]", n) + ", c: bool) -> None:\n    y: " + Nest("(int) -> list[", "B", "]", n) + " = x if c else x\n    print(1)\n" + End)),
        ["equality-typeparam"] = (30, 60, n => One("def g[T](x: " + Nest("list[", "T", "]", n) + ", c: bool) -> " + Nest("list[", "T", "]", n) + ":\n    y: " + Nest("list[", "T", "]", n) + " = x if c else x\n    return y\n" + End)),
        ["equality-union"] = (30, 60, n => One("union U:\n    case A(v: int)\n    case B()\ndef g(x: " + Nest("list[", "U", "]", n) + ", c: bool) -> None:\n    y: " + Nest("list[", "U", "]", n) + " = x if c else x\n    print(1)\n" + End)),
        ["override-deep"] = (30, 60, n => One("class B:\n    @virtual\n    def m(self, x: " + Nest("list[", "int", "]", n) + ") -> " + Nest("list[", "int", "]", n) + ":\n        return x\nclass D(B):\n    @override\n    def m(self, x: " + Nest("list[", "int", "]", n) + ") -> " + Nest("list[", "int", "]", n) + ":\n        return x\n" + End)),
        ["modules-ring"] = (20, 40, n => Mods(n, j => $"import m{j + 1}\ndef f{j}(x: int) -> int:\n    return x\n", $"import m0\ndef f{n}(x: int) -> int:\n    return x\n", "import m0\ndef main():\n    print(m0.f0(1))\n")),
        ["modules-default"] = (20, 40, n => Mods(n, j => $"from m{j + 1} import C{j + 1}\nclass C{j}[T = C{j + 1}]:\n    pass\n", $"class C{n}[T = int]:\n    pass\n", "from m0 import C0\ndef f(x: C0) -> None:\n    pass\n" + End)),
        ["modules-alias-list"] = (20, 40, n => Mods(n, j => $"from m{j + 1} import A{j + 1}\ntype A{j} = list[A{j + 1}]\n", $"type A{n} = int\n", "from m0 import A0\ndef f(x: A0) -> None:\n    pass\n" + End)),
        ["modules-alias-generic"] = (20, 40, n => Mods(n, j => $"from m{j + 1} import A{j + 1}\ntype A{j}[T] = list[A{j + 1}[T]]\n", $"type A{n}[T] = list[T]\n", "from m0 import A0\ndef f(x: A0[int]) -> None:\n    pass\n" + End)),
        ["modules-interface"] = (20, 40, n => Mods(n, j => $"from m{j + 1} import I{j + 1}\ninterface I{j}(I{j + 1}):\n    pass\n", $"interface I{n}:\n    def m(self) -> int: ...\n", "from m0 import I0\nclass C(I0):\n    def m(self) -> int:\n        return 1\n" + End)),
        ["modules-union-nested"] = (20, 40, n => Mods(n, j => $"from m{j + 1} import U{j + 1}\nunion U{j}:\n    case A(v: U{j + 1})\n    case B()\n", $"union U{n}:\n    case A(v: int)\n    case B()\n", "from m0 import U0\ndef f(x: U0) -> None:\n    pass\n" + End)),
        // the type nests by inference, one statement a level: no annotation and no expression is deep, so the walks over types stand alone
        ["type-list"] = (100, 200, n => One("class B:\n    pass\ndef main():\n    c = True\n    v0 = [B()]\n" + Lines(n, j => $"    v{j + 1} = [v{j}]") + $"    w = v{n} if c else v{n}\n    w = v{n}\n    print(len(w))\n")),
        ["type-list-union"] = (100, 200, n => One("union U:\n    case A(v: int)\n    case B()\ndef g(u: U, c: bool) -> None:\n    v0 = [u]\n" + Lines(n, j => $"    v{j + 1} = [v{j}]") + $"    w = v{n} if c else v{n}\n    w = v{n}\n    print(len(w))\n" + End)),
        ["type-list-param"] = (100, 200, n => One("def g[T](u: T, c: bool) -> None:\n    v0 = [u]\n" + Lines(n, j => $"    v{j + 1} = [v{j}]") + $"    w = v{n} if c else v{n}\n    w = v{n}\n    print(len(w))\n" + End)),
        ["type-list-box"] = (100, 200, n => One("class B[T]:\n    v: T\n    def __init__(self, v: T):\n        self.v = v\ndef main():\n    c = True\n    v0 = B(1)\n" + Lines(n, j => $"    v{j + 1} = B(v{j})") + $"    w = v{n} if c else v{n}\n    w = v{n}\n    print(1)\n")),
        ["type-tuple"] = (100, 200, n => One("class B:\n    pass\ndef main():\n    c = True\n    v0 = (B(), 1)\n" + Lines(n, j => $"    v{j + 1} = (v{j}, 1)") + $"    w = v{n} if c else v{n}\n    w = v{n}\n    print(1)\n")),
        ["type-function"] = (100, 200, n => One("class B:\n    pass\ndef main():\n    c = True\n    b = B()\n    v0 = lambda: b\n" + Lines(n, j => $"    v{j + 1} = lambda: v{j}") + $"    w = v{n} if c else v{n}\n    w = v{n}\n    print(1)\n")),
        ["type-infer-call"] = (100, 200, n => One("class B:\n    pass\ndef f[T](x: list[T], y: T) -> T:\n    return y\ndef main():\n    v0 = [B()]\n" + Lines(n, j => $"    v{j + 1} = [v{j}]") + $"    w = f(v{n}, v{n - 1})\n    print(len(w))\n")),
        ["type-of-net"] = (50, 100, n => One("from system.collections.generic import List\ndef main():\n    c = True\n    v0 = List[int]()\n    x0 = [v0]\n" + Lines(n, j => $"    x{j + 1} = [x{j}]") + $"    w = x{n} if c else x{n}\n    print(len(w))\n")),
        ["modules"] = (40, 80, n => Mods(n, j => $"from m{j + 1} import f{j + 1}\ndef f{j}(x: int) -> int:\n    return f{j + 1}(x)\n", $"def f{n}(x: int) -> int:\n    return x\n", "from m0 import f0\ndef main():\n    print(f0(1))\n")),
        ["modules-plain"] = (40, 80, n => Mods(n, j => $"import m{j + 1}\ndef f{j}(x: int) -> int:\n    return m{j + 1}.f{j + 1}(x)\n", $"def f{n}(x: int) -> int:\n    return x\n", "import m0\ndef main():\n    print(m0.f0(1))\n")),
        ["modules-reexport"] = (40, 80, n => Mods(n, j => $"from m{j + 1} import g\n", "def g(x: int) -> int:\n    return x\n", "from m0 import g\ndef main():\n    print(g(1))\n")),
        ["modules-star"] = (40, 80, n => Mods(n, j => $"from m{j + 1} import *\n", "def g(x: int) -> int:\n    return x\n", "from m0 import *\ndef main():\n    print(g(1))\n")),
        ["modules-base"] = (40, 80, n => Mods(n, j => $"from m{j + 1} import C{j + 1}\nclass C{j}(C{j + 1}):\n    pass\n", $"class C{n}:\n    v: int = 1\n", "from m0 import C0\ndef main():\n    print(C0().v)\n")),
        ["modules-alias"] = (40, 80, n => Mods(n, j => $"from m{j + 1} import A{j + 1}\ntype A{j} = A{j + 1}\n", $"type A{n} = int\n", "from m0 import A0\ndef main():\n    x: A0 = 1\n    print(x)\n")),
        ["modules-const"] = (40, 80, n => Mods(n, j => $"from m{j + 1} import K{j + 1}\nconst K{j}: int = K{j + 1}\n", $"const K{n}: int = 1\n", "from m0 import K0\ndef main():\n    print(K0)\n")),
        ["modules-generic-base"] = (20, 40, n => Mods(n, j => $"from m{j + 1} import C{j + 1}\nclass C{j}[T](C{j + 1}[T]):\n    pass\n", $"class C{n}[T]:\n    def m(self, x: T) -> T:\n        return x\n", "from m0 import C0\ndef main():\n    print(C0[int]().m(1))\n")),
    };
    static Dictionary<string, string> Mods(int n, Func<int, string> mid, string last, string main)
    {
        var d = new Dictionary<string, string>(); for (var j = 0; j < n; j++) d[$"m{j}.spy"] = mid(j);
        d[$"m{n}.spy"] = last; d["main.spy"] = main; return d;
    }

    public static readonly string[] MixChains = ["member", "membercall", "plus", "and", "index", "cond", "lambda", "list", "comprehension", "generic-call", "annotation", "fstring-chain", "box-infer", "coalesce", "pipe", "optional", "store-chain", "tuple-target", "generic-method-explicit", "annotation-box"];
    public static readonly string[] MixBlocks = ["try", "try-except", "in-except", "in-finally", "while", "if", "else", "for", "for-range", "with", "match", "def", "class"];

    public static Shape Get(string name)
    {
        var colon = name.IndexOf(':');
        if (colon >= 0)
        {
            var at = name.IndexOf('@'); var k = int.Parse(name[(at + 1)..colon]); var kinds = name[..at].Split('+'); var chain = Chains[name[(colon + 1)..]];
            return new Shape { Name = name, Group = "mixed", N1 = chain.Limited ? 30 : 600, N2 = chain.Limited ? 60 : 1200, Make = n => One(InBlocks(kinds, k, chain.Text(n))) };
        }
        if (name.StartsWith("block/")) { var kinds = name[6..].Split('+'); return new Shape { Name = name, Group = "block", N1 = 100, N2 = 200, Make = n => One(InBlocks(kinds, n, "r2 = i")) }; }
        if (name.StartsWith("chain/")) { var c = Chains[name[6..]]; return new Shape { Name = name, Group = "chain", N1 = c.Limited ? 40 : 200, N2 = c.Limited ? 80 : 400, Make = n => One(Text("    " + c.Text(n) + "\n")) }; }
        if (name.StartsWith("warm/") || name.StartsWith("decl/") || name.StartsWith("outside/")) { var g = name[..name.IndexOf('/')]; var d = Decls[name[(g.Length + 1)..]]; return new Shape { Name = name, Group = g, N1 = d.N1, N2 = d.N2, Make = d.Make }; }
        if (name.StartsWith("prompt/"))
        {
            // one statement as the prompt gets it: target nests, inside K blocks or none
            var k = name.Contains('@') ? int.Parse(name[(name.IndexOf('@') + 1)..]) : 0; var what = name[7..].Split('@')[0];
            Func<int, string> s = what switch { "tuple-target" => n => Nest("(", "t0", ", i)", n) + " = " + Nest("(", "1", ", 1)", n), "list-target" => n => Nest("[", "t0", ", i]", n) + " = 1", "paren-target" => n => Nest("(", "t0", ")", n) + " = 1", "for-target" => n => "for " + Nest("(", "t0", ", i)", n) + " in x: pass", _ => throw new ArgumentException(name) };
            return new Shape { Name = name, Group = "prompt", N1 = 40, N2 = 80, Make = n => { var sb = new StringBuilder(); for (var j = 0; j < k; j++) sb.Append(' ', 4 * j).Append(j % 2 == 0 ? "while c:" : "if c:").Append('\n'); sb.Append(' ', 4 * k).Append(s(n)).Append('\n'); return One(sb.ToString()); } };
        }
        throw new ArgumentException("no shape " + name);
    }
    public static IEnumerable<string> All(int k)
    {
        foreach (var c in Chains.Keys) yield return "chain/" + c;
        foreach (var b in Blocks.Keys) yield return "block/" + b;
        yield return "block/try+while+if";
        foreach (var d in Decls.Keys) yield return "decl/" + d;
        foreach (var d in Decls.Keys.Where(d => d.StartsWith("modules") || d is "alias" or "default-chain" or "nested-class-generic" or "interface-generic" or "alias-generic" or "base" or "base-generic" or "interface" or "const-chain" or "alias-list" or "substitute" or "field-annotation" or "nested-class")) yield return "warm/" + d;
        foreach (var d in Decls.Keys.Where(d => d.StartsWith("modules"))) yield return "outside/" + d;
        foreach (var w in new[] { "tuple-target", "list-target", "paren-target", "for-target" }) { yield return "prompt/" + w; yield return $"prompt/{w}@{k}"; }
        foreach (var b in MixBlocks.Append("try+while+if")) foreach (var c in MixChains) yield return $"{b}@{k}:{c}";
    }
}
