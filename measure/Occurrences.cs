// One construct, n times: the statement holds {k}, a number that makes its names differ.
public static class Occurrences
{
    const string Fun = "def main():\n    a = Node()\n    b = Box(1)\n    i = 1\n    c = True\n    s = \"s\"\n    xs = [1, 2]\n    d = {1: \"a\"}\n    o: int? = None()\n";
    static readonly (string, string)[] Statements =
    [
        ("decl-int", "v{k} = 1"), ("decl-annotated", "v{k}: int = 1"), ("decl-list", "v{k}: list[int] = []"), ("decl-nested", "v{k}: dict[str, list[int]] = {}"), ("decl-optional", "v{k}: int? = None()"),
        ("decl-tuple", "v{k}: tuple[int, str] = (1, s)"), ("decl-function", "v{k}: (int) -> int = inc"), ("decl-box", "v{k}: Box[int] = Box(1)"), ("decl-node", "v{k}: Node = a"),
        ("store", "i = 1"), ("aug", "i += 1"), ("store-field", "a.v = 1"), ("store-index", "xs[0] = 1"), ("unpack", "p{k}, q{k} = 1, s"),
        ("name", "print(i)"), ("binary", "i = i + 1"), ("binary-dunder", "a = a + a"), ("compare", "c = i < 2"), ("and", "c = c and c"), ("not", "c = not c"), ("cond", "i = i if c else 2"),
        ("call", "i = inc(i)"), ("call-generic", "i = ident(i)"), ("call-generic-2", "i = first(i, s)"), ("call-method", "a = a.m()"), ("call-method-generic", "a = a.g(1)"), ("call-box", "b{k} = b.to(s)"),
        ("call-builtin", "i = len(xs)"), ("call-overload", "i = max(i, 2)"), ("call-str", "s = s.upper()"), ("call-list", "xs.append(1)"), ("new", "a = Node()"), ("new-generic", "w{k} = Box(s)"), ("new-explicit", "w{k} = Box[str](s)"),
        ("member", "a = a.n"), ("optional-member", "w{k} = a.p?.v"), ("coalesce", "i = o ?? 1"), ("index", "i = xs[0]"), ("slice", "xs = xs[0:1]"), ("lambda", "w{k}: (int) -> int = lambda x: x + 1"),
        ("list", "xs = [1, 2, 3]"), ("dict", "d = {1: s}"), ("set", "w{k} = {1, 2}"), ("tuple", "w{k} = (1, s)"), ("comprehension", "xs = [x for x in xs if x > 0]"), ("dict-comprehension", "d = {x: s for x in xs}"), ("fstring", "s = f\"{i} {s}\""),
        ("cast", "w{k} = a as! Node"), ("isinstance", "c = isinstance(a, Node)"), ("pipe", "i = i |> inc"),
        ("if", "if c:\n        i = 1"), ("if-narrow", "if o is not None:\n        i = o"), ("while", "while c:\n        break"), ("for", "for e{k} in xs:\n        i = e{k}"), ("for-range", "for e{k} in range(3):\n        i = e{k}"),
        ("try", "try:\n        i = 1\n    except ValueError as e:\n        print(e)"), ("with", "with a as w{k}:\n        print(w{k}.v)"), ("match", "match i:\n        case 1:\n            pass\n        case _:\n            pass"),
        ("assert", "assert c"), ("raise", "if c:\n        raise ValueError(s)"), ("def", "def h{k}(x: int) -> int:\n        return x\n    i = h{k}(1)"), ("def-generic", "def h{k}[T](x: T) -> T:\n        return x\n    i = h{k}(1)"),
        ("local-alias", "type L{k} = list[int]\n    w{k}: L{k} = []"), ("local-const", "const K{k}: int = 1 + 2"),
    ];
    static readonly (string, string)[] Declarations =
    [
        ("top-def", "def h{k}(x: int, y: str) -> int:\n    return x"), ("top-def-generic", "def h{k}[T](x: T) -> list[T]:\n    return [x]"), ("top-def-bound", "def h{k}[T: Node](x: T) -> T:\n    return x"), ("top-def-default", "def h{k}(x: int = 1, y: str = \"a\") -> int:\n    return x"),
        ("class", "class C{k}:\n    v: int\n    def __init__(self, v: int):\n        self.v = v"), ("class-base", "class C{k}(Node):\n    pass"), ("class-generic", "class C{k}[T]:\n    v: T\n    def __init__(self, v: T):\n        self.v = v"), ("class-generic-base", "class C{k}(Box[int]):\n    pass"),
        ("class-interface", "class C{k}(I):\n    def im(self) -> int:\n        return 1"), ("interface", "interface J{k}:\n    def jm(self) -> int: ..."), ("struct", "struct S{k}:\n    v: int"), ("enum", "enum E{k}:\n    A = 1\n    B = 2"), ("union", "union U{k}:\n    case A(v: int)\n    case B()"),
        ("dataclass", "@dataclass\nclass C{k}:\n    v: int\n    w: str = \"a\""), ("property", "class C{k}:\n    property x(self) -> int:\n        return 1"), ("nested-class", "class C{k}:\n    class D:\n        v: int = 1"), ("dunder-class", "class C{k}:\n    def __eq__(self, other: C{k}) -> bool:\n        return True\n    def __hash__(self) -> int:\n        return 1"),
        ("override", "class C{k}(V):\n    @override\n    def vm(self) -> int:\n        return super().vm()"), ("alias", "type A{k} = int"), ("alias-generic", "type A{k}[T] = list[T]"), ("alias-used", "type A{k} = dict[str, int]\ndef h{k}(x: A{k}) -> A{k}:\n    return x"), ("const", "const K{k}: int = 1"), ("const-expr", "const K{k}: int = 1 + 2 * 3"), ("const-str", "const K{k}: str = \"a\" + \"b\""), ("module-var", "g{k}: int = 1"), ("module-var-inferred", "g{k} = [1]"), ("delegate", "delegate D{k}(x: int) -> int"),
        ("import", "from math import sqrt as sq{k}"), ("import-module", "import math as mm{k}"), ("import-net", "from system import Console as Co{k}"), ("import-net-generic", "from system.collections.generic import List as Li{k}"),
    ];
    // generic values that meet a supertype: the walk over supertypes runs once per such expression (F7, F8)
    const string GenericTypes = "interface IG[T]:\n    def ig(self) -> T: ...\ninterface IN:\n    def inn(self) -> int: ...\nclass GI[T](IG[T]):\n    v: T\n    def __init__(self, v: T):\n        self.v = v\n    def ig(self) -> T:\n        return self.v\nclass GD[T](Box[T]):\n    def __init__(self, v: T):\n        super().__init__(v)\nclass GP[T]:\n    v: T\n    def __init__(self, v: T):\n        self.v = v\nclass GN[T](GP[T], IN):\n    def __init__(self, v: T):\n        super().__init__(v)\n    def inn(self) -> int:\n        return 1\nclass GX[T](IN):\n    v: T\n    def __init__(self, v: T):\n        self.v = v\n    def inn(self) -> int:\n        return 1\ndef takeg(x: IG[int]) -> int:\n    return 1\ndef takeb(x: Box[int]) -> int:\n    return 1\ndef taken(x: IN) -> int:\n    return 1\ndef infb[T](x: Box[T]) -> T:\n    return x.v\ndef infg[T](x: IG[T]) -> T:\n    return x.ig()\ndef ov(x: dict[int, int]) -> int:\n    return 1\ndef ov(x: IG[int]) -> int:\n    return 2\ndef ov(x: GX[int]) -> int:\n    return 3\n";
    const string GenericValues = "    gi = GI(1)\n    gd = GD(1)\n    gn = GN(1)\n    gx = GX(1)\n";
    static readonly (string, string)[] Generics =
    [
        ("declare-interface", "w{k}: IG[int] = gi"), ("declare-base", "w{k}: Box[int] = gd"), ("declare-base-of-base", "w{k}: GP[int] = gn"), ("declare-plain-interface", "w{k}: IN = gx"), ("pass-interface", "i = takeg(gi)"), ("pass-base", "i = takeb(gd)"), ("pass-plain-interface", "i = taken(gx)"),
        ("infer-base", "i = infb(gd)"), ("infer-interface", "i = infg(gi)"), ("overload-interface", "i = ov(gi)"), ("overload-last", "i = ov(gx)"), ("ternary", "w{k}: IG[int] = gi if c else gi"), ("isinstance-generic", "c = isinstance(gd, Box[int])"),
        ("sum", "i = sum(xs)"), ("sorted", "xs = sorted(xs)"), ("list-of", "xs = list(xs)"), ("enumerate", "for i{k}, j{k} in enumerate(xs):\n        i = j{k}"), ("zip", "for i{k}, j{k} in zip(xs, xs):\n        i = j{k}"), ("join", "s = \",\".join([s])"), ("list-extend", "xs.extend(xs)"), ("any", "c = any([c])"), ("set-of", "w{k} = set(xs)"), ("spread", "xs = [*xs, 1]"),
    ];
    static readonly (string, string)[] GenericDeclarations =
    [
        ("class-iter", "class C{k}:\n    xs: list[int]\n    def __init__(self):\n        self.xs = [1]\n    def __iter__(self) -> Iterator[int]:\n        return iter(self.xs)"), ("class-iter-generic", "class C{k}[T]:\n    xs: list[T]\n    def __init__(self):\n        self.xs = []\n    def __iter__(self) -> Iterator[T]:\n        return iter(self.xs)"), ("class-len-contains", "class C{k}:\n    def __len__(self) -> int:\n        return 1\n    def __contains__(self, x: int) -> bool:\n        return True"),
        ("class-lt", "class C{k}:\n    v: int = 1\n    def __eq__(self, o: object) -> bool:\n        return True\n    def __hash__(self) -> int:\n        return 1\n    def __lt__(self, o: C{k}) -> bool:\n        return True"), ("class-generic-interface", "class C{k}(IG[int]):\n    def ig(self) -> int:\n        return 1"), ("class-two-interfaces", "class C{k}(IG[int], IN):\n    def ig(self) -> int:\n        return 1\n    def inn(self) -> int:\n        return 1"),
        ("class-generic-both", "class C{k}[T](GP[T], IG[T]):\n    def __init__(self, v: T):\n        super().__init__(v)\n    def ig(self) -> T:\n        return self.v"), ("union-generic", "union U{k}[T]:\n    case A(v: T)\n    case B()"), ("struct-eq", "struct S{k}:\n    v: int\n    def __eq__(self, o: object) -> bool:\n        return True\n    def __hash__(self) -> int:\n        return 1"),
    ];
    const string Extra = "interface I:\n    def im(self) -> int: ...\nclass V:\n    @virtual\n    def vm(self) -> int:\n        return 1\n";
    public static IEnumerable<(string, Func<int, string>)> All()
    {
        foreach (var (n, t) in Statements) yield return (n, c => Shapes.Prelude + Fun + string.Concat(Enumerable.Range(1000, c).Select(k => "    " + t.Replace("{k}", k.ToString()) + "\n")));
        foreach (var (n, t) in Generics) yield return ("generic/" + n, c => Shapes.Prelude + GenericTypes + Fun + GenericValues + string.Concat(Enumerable.Range(1000, c).Select(k => "    " + t.Replace("{k}", k.ToString()) + "\n")));
        foreach (var (n, t) in GenericDeclarations) yield return ("generic/top/" + n, c => Shapes.Prelude + GenericTypes + string.Concat(Enumerable.Range(1000, c).Select(k => t.Replace("{k}", k.ToString()) + "\n")) + "def main():\n    print(1)\n");
        foreach (var (n, t) in Declarations)
        {
            var import = t.StartsWith("from") || t.StartsWith("import");
            yield return ("top/" + n, c => { var d = string.Concat(Enumerable.Range(1000, c).Select(k => t.Replace("{k}", k.ToString()) + "\n")); return import ? d + "def main():\n    print(1)\n" : Shapes.Prelude + Extra + d + "def main():\n    print(1)\n"; });
        }
    }
}
