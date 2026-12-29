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
    const string Extra = "interface I:\n    def im(self) -> int: ...\nclass V:\n    @virtual\n    def vm(self) -> int:\n        return 1\n";
    public static IEnumerable<(string, Func<int, string>)> All()
    {
        foreach (var (n, t) in Statements) yield return (n, c => Shapes.Prelude + Fun + string.Concat(Enumerable.Range(1000, c).Select(k => "    " + t.Replace("{k}", k.ToString()) + "\n")));
        foreach (var (n, t) in Declarations)
        {
            var import = t.StartsWith("from") || t.StartsWith("import");
            yield return ("top/" + n, c => { var d = string.Concat(Enumerable.Range(1000, c).Select(k => t.Replace("{k}", k.ToString()) + "\n")); return import ? d + "def main():\n    print(1)\n" : Shapes.Prelude + Extra + d + "def main():\n    print(1)\n"; });
        }
    }
}
