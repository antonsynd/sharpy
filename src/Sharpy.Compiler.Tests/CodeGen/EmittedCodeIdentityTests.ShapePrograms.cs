namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>The programs of the leg <c>shapes</c>, by what gives a symbol its unusual shape.</summary>
public partial class EmittedCodeIdentityTests
{
    private static IEnumerable<Shape> Shapes() => NameShapes().Concat(InterfaceShapes()).Concat(PathShapes()).Append(SetWithoutArguments).Concat(OutsideShapes()).Concat(AssemblyShapes()).Concat(ModuleShapes()).Concat(ProbeShapes());

    // ---- a base class found again by its simple name ----

    /// <summary>
    /// The class <c>Raw</c> of <c>Shapes.Aa</c>, and in one other namespace each a <c>Raw</c> of every other kind, with
    /// members of the same names and other types. The names are written as Sharpy reads them.
    /// </summary>
    private const string RawTypes = """
        namespace Shapes.Aa
        {
            public class Raw
            {
                public Raw() { }
                public Raw(int count) { }
                public string monday = "field";
                public string tuesday { get; set; } = "property";
                public string wednesday(int count) => "method";
                public event System.EventHandler? thursday;
                public virtual string friday() => "virtual";
                public void raise() => thursday?.Invoke(this, System.EventArgs.Empty);
            }
        }
        namespace Shapes.Enums { public enum Raw { monday, sunday } }
        namespace Shapes.Structs
        {
            public struct Raw
            {
                public int monday;
                public int tuesday { get; set; }
                public int wednesday(string text) => 1;
                public event System.Action thursday { add { } remove { } }
            }
        }
        namespace Shapes.Interfaces
        {
            public interface Raw
            {
                int tuesday { get; set; }
                int wednesday(string text);
                event System.Action thursday;
            }
        }
        namespace Shapes.Delegates { public delegate int Raw(int count); }
        namespace Shapes.Classes
        {
            public class Raw
            {
                public Raw(string one, string two) { }
                public int monday;
                public int tuesday { get; set; }
                public int wednesday(string text) => 1;
                public event System.Action? thursday;
                public virtual int friday(int count) => count;
                public void raise() => thursday?.Invoke();
            }
        }
        namespace Shapes.Generics
        {
            public class Raw<T>
            {
                public T? monday;
                public T? tuesday { get; set; }
                public T? wednesday(T value) => value;
            }
        }
        namespace Shapes.Statics { public static class Raw { public static int monday = 1; public static int wednesday(string text) => 1; } }
        """;

    private static readonly string[] RawKinds = ["Enums", "Structs", "Interfaces", "Delegates", "Classes", "Generics", "Statics"];

    /// <summary>A <c>Raw</c> of <c>main.spy</c>'s own.</summary>
    private static readonly (string Kind, string Text)[] OwnRaws =
    [
        ("enum", "enum Raw:\n    monday = 1\n    sunday = 2\n"),
        ("class", "class Raw:\n    monday: int = 1\n\n    def wednesday(self, text: str) -> int:\n        return 1\n"),
        ("struct", "struct Raw:\n    monday: int\n"),
        ("interface", "interface Raw:\n    def wednesday(self, text: str) -> int: ...\n"),
        ("union", "union Raw:\n    case A(monday: int)\n    case B\n"),
        ("delegate", "delegate Raw(count: int) -> int\n"),
        ("alias", "type Raw = int\n"),
    ];

    /// <summary>What reads the base of <c>E</c>; <c>{0}</c> stands for the class that is read.</summary>
    private static readonly (string Reader, string Text)[] BaseReaders =
    [
        ("field", "def f(e: {0}) -> None:\n    s: str = e.`monday`\n    print(s)\n    e.`monday` = \"x\"\n"),
        ("property", "def f(e: {0}) -> None:\n    s: str = e.`tuesday`\n    print(s)\n    e.`tuesday` = \"x\"\n"),
        ("method", "def f(e: {0}) -> None:\n    s: str = e.`wednesday`(1)\n    print(s, e.`wednesday`(count=1))\n"),
        ("event", "def on(sender: object, args: EventArgs) -> None:\n    print(1)\n\ndef f(e: {0}) -> None:\n    e.`thursday` += on\n    e.`thursday` -= on\n    e.`raise`()\n"),
        ("suggest", "def f(e: {0}) -> None:\n    print(e.mondy, e.wednesda(1), e.yy)\n"),
        ("super", "class F({0}):\n    def go(self) -> str:\n        return super().`wednesday`(1)\n\n    @override\n    def `friday`(self) -> str:\n        print(super().`wednesday`(1), super().`tuesday`, super().wednesda(1))\n        print(super().`monday`)\n        return super().`friday`()\n"),
        ("init", "class F({0}):\n    def __init__(self):\n        super().__init__(1)\n\nclass G({0}):\n    def __init__(self):\n        super().__init__(count=1)\n\nclass H({0}):\n    def __init__(self):\n        super().__init__(\"a\", \"b\")\n"),
        ("override", "class F({0}):\n    @override\n    def `friday`(self) -> str:\n        return \"f\"\n"),
        ("assign", "def f(e: {0}) -> None:\n    r: Raw = e\n    print(isinstance(e, Raw), r is None)\n\ndef g(r: Raw) -> None:\n    if isinstance(r, {0}):\n        print(r.y)\n"),
        ("operators", "def f(e: {0}) -> None:\n    print(e == e, e + 1, e[0], len(e), -e, str(e))\n    for x in e:\n        print(x)\n    with e as w:\n        print(w)\n    print(e(1))\n"),
        ("match", "def f(e: {0}) -> None:\n    match e:\n        case {0}(y=1):\n            print(1)\n        case Raw():\n            print(2)\n        case _:\n            print(3)\n"),
        ("construct", "def f() -> None:\n    print({0}().y, {0}(1).y, {0}(count=1).y)\n"),
    ];

    private const string PlainE = "from Shapes.Aa import Raw\n\nclass E(Raw):\n    y: int = 2\n";

    private static string ReadE(string reader, string first) =>
        first + "from system import EventArgs\nfrom lib import E\n\n" + string.Format(BaseReaders.Single(r => r.Reader == reader).Text, "E") + "\n" + NothingYet;

    private static IEnumerable<Shape> NameShapes()
    {
        Shape Named(string id, string lib, string main) => new("name-" + id, lib, main) { Before = NothingYet };

        // The first of b551018dc's three: the nested class of E keeps the walk over E's own fields from answering.
        const string members = "monday tuesday wednesday thursday";
        foreach (var kind in RawKinds)
        {
            var import = $"from Shapes.{kind} import Raw\n";
            foreach (var (member, index) in members.Split(' ').Select((m, i) => (m, i)))
            {
                var reader = new[] { "field", "property", "method", "event" }[index];
                yield return Named($"{kind.ToLowerInvariant()}-{reader}-nested",
                    $"from Shapes.Aa import Raw\n\nclass E(Raw):\n    class {member}:\n        x: int = 1\n    y: int = 2\n", ReadE(reader, import))
                    with
                { Phases = [Cold, Edited, Limited] };
            }

            foreach (var (reader, _) in BaseReaders)
                yield return Named($"{kind.ToLowerInvariant()}-{reader}", PlainE, ReadE(reader, import));
        }

        foreach (var (kind, text) in OwnRaws)
        {
            foreach (var (reader, _) in BaseReaders)
                yield return Named($"own-{kind}-{reader}", PlainE, ReadE(reader, "") + "\n" + text);
        }

        // The base of the cached class derives from that class: E becomes its own ancestor. The base compiler finishes
        // where the class overrides a member and nowhere else.
        foreach (var reader in new[] { "field", "override" })
        {
            yield return Named($"ring-{reader}", PlainE,
                "from system import EventArgs\nfrom lib import E\n\nclass Raw(E):\n    z: int = 3\n\n" + string.Format(BaseReaders.Single(r => r.Reader == reader).Text, "E") + "\n" + NothingYet)
                with
            { Hangs = reader == "field" ? [Edited] : [] };
        }

        const string timer = "from system.timers import Timer\n\nclass E(Timer):\n    y: int = 2\n";
        yield return Named("timer-import", timer,
            "from system.threading import Timer\nfrom lib import E\n\ndef main():\n    e = E()\n    print(e.auto_reset, e.y)\n    print(Timer.active_count)\n");
        yield return Named("timer-ring", timer, "from lib import E\n\nclass Timer(E):\n    z: int = 3\n\ndef main():\n    print(Timer().z)\n") with { Hangs = [Edited] };
        yield return Named("nested-sharpy", "class P:\n    pa: int = 1\n\nclass H:\n    class P:\n        q: int = 5\n\nclass E(P):\n    y: int = 2\n",
            "from lib import E\n\ndef main():\n    n: int = E().pa\n    print(n)\n");
        yield return Named("signature", "from Shapes.Aa import Raw\n\ndef make() -> Raw:\n    return Raw()\n\nxs: list[Raw] = [Raw()]\n\ndef take(r: Raw, n: int = 1) -> tuple[Raw, int]:\n    return (r, n)\n",
            "from Shapes.Classes import Raw\nfrom lib import make, xs, take\n\ndef main():\n    s: str = make().`monday`\n    print(s, xs[0].`tuesday`)\n    r, n = take(make())\n    print(r.`wednesday`(n))\n    other: Raw = make()\n    take(Raw(\"a\", \"b\"))\n");
    }

    // ---- a cached class that implements a .NET interface ----

    /// <summary>The interface of a restored class is not bound again: what reads it answers otherwise than in a cold build.</summary>
    private static IEnumerable<Shape> InterfaceShapes()
    {
        yield return new Shape("interface-with", "from system import IDisposable\n\nclass Res(IDisposable):\n    def dispose(self) -> None:\n        print(\"disposed\")\n\nclass Sub(Res):\n    pass\n",
            "from lib import Sub\n\ndef main():\n    with Sub() as s:\n        print(1)\n")
        { Phases = [Cold, Untouched, Edited] };
    }

    // ---- a project path that holds what separates the parts of a cached type ----

    private static readonly (string Slug, string Name)[] HostileDirectories =
    [
        ("plain", "plain"), ("parens", "f(x)"), ("at", "a@b"), ("colon", "a:b"), ("brackets", "a[b]"),
        ("comma", "a,b"), ("open-bracket", "a[b"), ("open-paren", "a(b"), ("close-paren", "a)b"), ("close-bracket", "a]b"),
        ("arrow", "a)->x"), ("bracket-arrow", "a]->x"),
        ("v5", "a|5|0)->x"), ("v1", "a|1|0)->x"), ("v0", "a|0|0)->x"), ("vneg", "a|-1|0)->x"),
        ("oneg", "a|-|-1)->x"), ("o3", "a|-|3)->x"), ("comma-o1", "a,b|-|1)->x"), ("comma-v1", "a,b|1|0)->x"),
        ("no-number", "a|x|0)->x"), ("one-bar", "a|0)->x"), ("bang", "a!b"), ("injected", "a,builtin:int,b"),
    ];

    private const string PathP = "class P:\n    x: int = 1\n\n";

    /// <summary>One form of type each, as one compiler failure hides every other report.</summary>
    private static readonly (string Form, string Lib, string Main)[] PathPrograms =
    [
        ("call", PathP + "g: (P, P) -> int = lambda p, q: p.x + q.x\n", "from lib import g, P\n\ndef main():\n    print(g(P(), P()))\n"),
        ("tuple", PathP + "h: tuple[P, int] = (P(), 3)\n", "from lib import h, P\n\ndef main():\n    print(h[1])\n    p, n = h\n    print(p.x, n)\n    m: int = h[1]\n"),
        ("generic", PathP + "class Box[T]:\n    item: T\n\n    def __init__(self, item: T):\n        self.item = item\n\nb: Box[P] = Box[P](P())\n",
            "from lib import b, P\n\ndef main():\n    p: P = b.item\n    print(p.x, b.item.x)\n"),
        ("result", PathP + "def r(n: int) -> P !ValueError:\n    if n > 0:\n        return Ok(P())\n    return Err(ValueError(\"n\"))\n",
            "from lib import r, P\n\ndef main():\n    match r(1):\n        case Ok(p):\n            print(p.x)\n        case Err(e):\n            print(e)\n    q = r(2)\n    print(q.is_ok, r(1).unwrap().x)\n"),
        ("pipe", PathP + "f: (P) -> int = lambda p: p.x\n\ndef g(p: P, n: int) -> int:\n    return p.x + n\n", "from lib import f, g, P\n\ndef main():\n    print(P() |> f)\n    print(P() |> g(1))\n"),
        ("store", PathP + "g: (P, P) -> int = lambda p, q: p.x + q.x\n", "from lib import g, P\n\ndef take(f: (P, P) -> int) -> int:\n    return f(P(), P())\n\ndef main():\n    k: (P, P) -> int = g\n    print(k(P(), P()), take(g))\n    u = g\n    print(u(P(), P()))\n"),
        ("containers", PathP + "d: dict[str, P] = {\"a\": P()}\ns: list[tuple[P, int]] = [(P(), 1)]\n", "from lib import d, s, P\n\ndef main():\n    for k, v in d.items():\n        print(k, v.x)\n    for p, n in s:\n        print(p.x, n)\n    print(d[\"a\"].x)\n"),
        ("higher", PathP + "def hof(f: (P, int) -> int, p: P) -> (P, P) -> int:\n    return lambda a, b: f(a, b.x)\n", "from lib import hof, P\n\ndef main():\n    print(hof(lambda p, n: p.x + n, P())(P(), P()))\n    print(hof(f=lambda p, n: n, p=P())(P(), P()))\n"),
        ("optional", PathP + "o: P? = Some(P())\nn: P | None = P()\nc: ((P, P) -> int)? = Some(lambda p, q: p.x)\n", "from lib import o, n, c, P\n\ndef main():\n    if n is not None:\n        print(n.x)\n    match o:\n        case Some(p):\n            print(p.x)\n        case None():\n            print(0)\n    match c:\n        case Some(f):\n            print(f(P(), P()))\n        case None():\n            print(0)\n"),
        ("member", PathP + "class H:\n    f: (P, P) -> int = lambda p, q: p.x\n    t: tuple[P, int] = (P(), 1)\n\n    def m(self, a: P, b: P, n: int = 1, *rest: P) -> tuple[P, P]:\n        return (a, b)\n",
            "from lib import H, P\n\nclass I(H):\n    def go(self) -> int:\n        a, b = self.m(P(), P())\n        return a.x + b.x + self.t[1]\n\ndef main():\n    h = H()\n    print(h.f(P(), P()), h.t[1], h.m(P(), P(), 2, P())[1].x, I().go())\n"),
        ("union", PathP + "union U:\n    case A(p: P, n: int)\n    case B(f: (P, P) -> int)\n", "from lib import U, P\n\ndef main():\n    u: U = U.A(P(), 1)\n    match u:\n        case U.A(p, n):\n            print(p.x, n)\n        case U.B(f):\n            print(f(P(), P()))\n"),
        ("async", PathP + "async def later(p: P) -> tuple[P, int]:\n    return (p, 1)\n\ndef each(p: P) -> tuple[P, int]:\n    yield (p, 1)\n",
            "from lib import later, each, P\n\nasync def go() -> int:\n    p, n = await later(P())\n    return p.x + n\n\ndef main():\n    for p, n in each(P()):\n        print(p.x, n)\n"),
        // Three reports, each wrong cold too: a split type changes the texts and the count.
        ("wrong", PathP + "g: (P, P) -> int = lambda p, q: p.x + q.x\n", "from lib import g, P\n\ndef main():\n    g(P())\n    g(P(), P(), P())\n    g(1, P())\n    s: str = g(P(), P())\n    j: (P) -> int = g\n    k: (P, P) -> str = g\n    print(P() |> g)\n"),
    ];

    private static IEnumerable<Shape> PathShapes() =>
        from directory in HostileDirectories
        from program in PathPrograms
        select new Shape($"path-{directory.Slug}-{program.Form}", program.Lib, program.Main)
        {
            Directory = directory.Name,
            Before = program.Form == "wrong" ? NothingYet : null,
            Phases = [.. directory.Slug == "plain" ? [Cold] : Array.Empty<string>(), .. program.Form is "call" or "member" ? [Untouched] : Array.Empty<string>(), Edited],
        };

    /// <summary>The comma cuts the class's own type short: what comes back is a generic type named <c>set</c> without arguments.</summary>
    private static readonly Shape SetWithoutArguments = new("path-comma-set",
        "class `set`[T]:\n    x: T\n\n    def __init__(self, x: T):\n        self.x = x\n\ndef pair() -> tuple[`set`[int], int]:\n    raise ValueError(\"x\")\n",
        "from lib import pair\n\ndef main() -> None:\n    t = pair()\n    s = t[0]\n    s |= s\n    s &= {1}\n    u: set[int] = {1}\n    u |= t[0]\n    u -= s\n    print(1)\n")
    { Directory = "a,b", Before = NothingYet };

    // ---- a module that is no source of the project ----

    private const string OutsideClass = """
        class E:
            y: int = 2
            f: (int, str) -> int = lambda n, s: n
            property size: int = 3
            event changed: EventHandler

            def __init__(self, n: int = 1):
                self.y = n

            def go(self, a: int, b: str = "b", *rest: int) -> str:
                return b

            @virtual
            def over(self) -> int:
                return 1

            @staticmethod
            def make() -> E:
                return E()

        class Box[T]:
            item: T

            def __init__(self, item: T):
                self.item = item

            def get(self) -> T:
                return self.item

        @dataclass
        class D:
            a: int
            b: str = "b"

        enum Color:
            RED = 1
            GREEN = 2

        interface Speaks:
            def speak(self, loud: bool = False) -> str: ...

        @abstract
        class Shape(Speaks):
            @abstract
            def area(self) -> float: ...

        union U:
            case A(n: int)
            case B

        struct S:
            a: int

        type Pairs = list[tuple[E, int]]

        LIMIT: int = 5

        def helper(e: E, *more: int, flag: bool = False) -> E:
            return e

        """;

    private static readonly (string Id, string Outside, string Main)[] OutsidePrograms =
    [
        ("right", OutsideClass, "from ext import E, Box, D, Color, U, S, LIMIT, helper\n\ndef main():\n    e = E(3)\n    print(e.y, e.go(1), e.go(1, \"c\", 2, 3), e.over(), e.size, e.f(1, \"s\"))\n    b = Box[int](1)\n    n: int = b.get()\n    print(n, Box(E()).item.y, D(1).b, D(a=1, b=\"c\").a, Color.RED, LIMIT, helper(e, 1, 2, flag=True).y, E.make().y, S(1).a)\n    match U.A(1):\n        case U.A(n):\n            print(n)\n        case U.B:\n            print(0)\n"),
        ("wrong-members", OutsideClass, "from ext import E, Box, D, Color, U, S, helper\n\ndef main():\n    e = E(3)\n    print(e.yy, e.goo(1), e.missing, e.sise, Box(1).gett(), D(1).c, Color.REDD, U.C, S(1).b)\n    e.nope = 1\n    e.changd += print\n    e.size = \"s\"\n    e.y = \"s\"\n"),
        ("wrong-calls", OutsideClass, "from ext import E, Box, D, S, helper\n\ndef main():\n    e = E(1, 2)\n    E(m=1)\n    e.go()\n    e.go(\"s\")\n    e.go(1, b=2)\n    e.go(1, c=2)\n    e.f(1)\n    D()\n    D(1, 2)\n    D(a=1, a=2)\n    S()\n    helper(1)\n    helper(e, \"s\")\n    helper(e, flag=1)\n    Box[int](\"s\")\n    x: str = e.go(1).y\n"),
        ("super", OutsideClass, "from ext import E, Shape\n\nclass F(E):\n    def __init__(self):\n        super().__init__(1)\n\n    @override\n    def over(self) -> int:\n        return super().over() + 1\n\nclass G(E):\n    def __init__(self):\n        super().__init__(\"s\", 2)\n\n    @override\n    def over(self) -> str:\n        return super().y\n\n    def go2(self) -> None:\n        super().goo()\n\nclass C(Shape):\n    pass\n\nclass K(Shape):\n    @override\n    def area(self) -> float:\n        return 1.0\n\n    def speak(self, loud: bool = False) -> str:\n        return \"k\"\n\ndef main():\n    print(F().over(), K().speak())\n    Shape()\n"),
        ("event", OutsideClass, "from system import EventArgs\nfrom ext import E\n\ndef on(sender: object, args: EventArgs) -> None:\n    print(1)\n\nclass F(E):\n    def go2(self) -> None:\n        self.changed += on\n        self.changd += on\n\ndef main():\n    e = E()\n    e.changed += on\n    e.changed += print\n    e.changed = on\n    F().changed -= on\n    e.changed(1)\n"),
        ("narrowing", OutsideClass, "from ext import E, Color, U, Speaks, Shape\n\ndef f(e: E | None, s: Speaks, u: U, c: Color) -> int:\n    if e is None:\n        return 0\n    if isinstance(s, Shape):\n        print(s.area(), s.speak())\n    match u:\n        case U.A(n):\n            print(n)\n    match c:\n        case Color.RED:\n            return e.y\n    return e.y\n\ndef main():\n    print(1)\n"),
        ("module", OutsideClass, "import ext\nimport ext as other\n\ndef main():\n    e: ext.E = ext.E()\n    print(e.y, ext.LIMIT, other.helper(e).y, ext.missing, ext.Color.RED)\n    ext.LIMIT = 3\n    d = other.D(1)\n    print(d.b)\n"),
        ("star", OutsideClass, "from ext import *\n\ndef main():\n    print(E().y, LIMIT, D(1).b, Missing())\n"),
        ("missing-name", OutsideClass, "from ext import E, Nope, helpr\n\ndef main():\n    print(E().y, Nope, helpr(1))\n"),
        ("sharpy-enum-base", "enum Raw:\n    monday = 1\n\nclass E(Raw):\n    class monday:\n        x: int = 1\n    y: int = 2\n", "from ext import E\n\ndef f(e: E) -> None:\n    s: str = e.monday\n    print(s, e.y, e.mondy)\n\ndef main():\n    f(E())\n"),
        ("enum-field-nested", "from Shapes.Enums import Raw\n\nclass E(Raw):\n    class monday:\n        x: int = 1\n    y: int = 2\n", "from ext import E\n\ndef f(e: E) -> None:\n    s: str = e.`monday`\n    print(s)\n\ndef main():\n    f(E())\n"),
        ("two-raws", "from Shapes.Aa import Raw\n\nclass E(Raw):\n    y: int = 2\n", "from Shapes.Enums import Raw\nfrom system import EventArgs\nfrom ext import E\n\n" + string.Concat(BaseReaders.Where(r => r.Reader is "field" or "method" or "suggest" or "assign").Select(r => string.Format(r.Text, "E").Replace("def f(", $"def read_{r.Reader}(", StringComparison.Ordinal) + "\n")) + NothingYet),
        ("clr-base", "from Shapes.Aa import Raw\n\nclass E(Raw):\n    y: int = 2\n", "from system import EventArgs\nfrom ext import E\n\n" + string.Concat(BaseReaders.Where(r => r.Reader is "field" or "property" or "method" or "event" or "suggest").Select(r => string.Format(r.Text, "E").Replace("def f(", $"def read_{r.Reader}(", StringComparison.Ordinal) + "\n")) + NothingYet),
        ("broken", "class E(Missing):\n    y: int = \"s\"\n\n    def go(self) -> Nope:\n        return undefined_name\n\ndef f(x: Gone) -> int:\n    return x.y\n", "from ext import E, f\n\ndef main():\n    e = E()\n    print(e.y, e.go(), e.absent, f(1), f())\n"),
        ("unparsed", "class E(:\n    y int\n", "from ext import E\n\ndef main():\n    print(E().y)\n"),
        ("of-lib", "from lib import L\n\nclass E(L):\n    y: int = 2\n", "from ext import E\nfrom lib import L\n\ndef main():\n    e = E()\n    l: L = e\n    print(e.y, e.a, e.b, l.a, e.aa)\n"),
        ("duplicate", "class L:\n    b: str = \"b\"\n\nclass E(L):\n    y: int = 2\n", "from ext import E\nfrom lib import L\n\ndef main():\n    e = E()\n    print(e.a, e.b)\n    l: L = e\n"),
        ("generic-base", "class Base[T]:\n    item: T\n\n    def get(self) -> T:\n        return self.item\n\n    def put(self, item: T) -> None:\n        self.item = item\n\nclass E(Base[int]):\n    y: int = 2\n", "from ext import E, Base\n\nclass F(Base[str]):\n    pass\n\ndef main():\n    s: str = E().get()\n    n: int = E().get()\n    F().put(1)\n    F().put(\"s\")\n    b: Base[int] = E()\n    c: Base[str] = E()\n    print(E().gett())\n"),
        ("bases-in-rounds", "class Fern(Moss, IGrow):\n    f: int = 1\n\n    def grow(self) -> int:\n        return 1\n\nclass Moss:\n    m: int = 1\n\ninterface IGrow:\n    def grow(self) -> int: ...\n\nclass Elm(Ash):\n    e: int = 1\n\nclass Ash(Zinnia):\n    a: int = 1\n\nclass Zinnia:\n    z: int = 1\n", "from ext import Elm\nimport ext\n\ndef main():\n    print(Elm().e, Elm().z, ext.Fern().m)\n"),
        ("base-named-like-a-builtin", "class len:\n    v: int = 1\n\nclass Elm(len):\n    e: int = 1\n", "from ext import Elm\n\ndef main():\n    print(Elm().e, Elm().v)\n"),
        ("const-beside-its-property", "class Base:\n    property x: int = 1\n    const x: int = 2\n", "from ext import Base\n\nclass Sub(Base):\n    def read(self) -> int:\n        return x\n\ndef main():\n    print(Sub().read())\n"),
    ];

    /// <summary>What <c>lib.spy</c> holds where only <c>ext.spy</c> matters.</summary>
    private const string PlainLib = "class L:\n    a: int = 1\n";

    /// <summary>
    /// Readers that hang in a ring as <c>field</c> does. A hang shows nothing of the compiler and takes a processor for
    /// the rest of the run, so one of a kind is enough.
    /// </summary>
    private static readonly string[] SameRingWalk = ["property", "method", "event", "operators"];

    private static IEnumerable<Shape> OutsideShapes()
    {
        foreach (var (id, outside, main) in OutsidePrograms)
        {
            yield return new Shape("outside-" + id, PlainLib, main)
            { Before = NothingYet, Outside = new Dictionary<string, string> { ["ext.spy"] = outside }, Phases = [Cold, Edited, Limited] };
        }

        const string ring = "from system import EventHandler\n\nclass Raw(E):\n    z: int = 3\n\nclass E(Raw):\n    y: int = 2\n";
        foreach (var (reader, text) in BaseReaders.Where(r => !SameRingWalk.Contains(r.Reader)))
        {
            yield return new Shape("outside-ring-" + reader, PlainLib, "from system import EventArgs\nfrom ext import E, Raw\n\n" + string.Format(text, "E") + "\n" + NothingYet)
            {
                Before = NothingYet,
                Outside = new Dictionary<string, string> { ["ext.spy"] = ring },
                Phases = [Cold],
                Hangs = reader is "field" or "init" or "suggest" ? [Cold] : [],
            };
        }

        yield return new Shape("outside-self-base", PlainLib, "from ext import E\n\ndef main():\n    print(E().missing, E().y)\n")
        { Before = NothingYet, Outside = new Dictionary<string, string> { ["ext.spy"] = "class E(E):\n    y: int = 2\n" }, Phases = [Cold], Hangs = [Cold] };
        // No outside module imports another here but this one, which hangs: which of the copies of the second one's symbols a
        // base class is bound to goes by hash, so the facts of such a program are not the same in two runs.
        yield return new Shape("outside-import-ring", PlainLib, "from ext import E\n\ndef main():\n    e = E()\n    print(e.y, e.far, e.farr)\n")
        {
            Before = NothingYet,
            Outside = new Dictionary<string, string>
            {
                ["ext.spy"] = "from beyond import Far\n\nclass E(Far):\n    y: int = 2\n",
                ["beyond.spy"] = "from ext import E\n\nclass Far(E):\n    far: str = \"far\"\n",
            },
            Phases = [Cold],
            Hangs = [Cold],
        };
        yield return new Shape("outside-module-path", PlainLib, "from ext import E, helper\n\ndef main():\n    print(E().y, E().yy, helper(E()).go(1))\n")
        { Before = NothingYet, Outside = new Dictionary<string, string> { ["elsewhere/ext.spy"] = OutsideClass } };
        yield return new Shape("outside-package", PlainLib, "from pack.ext import E\nimport pack\n\ndef main():\n    print(E().y, E().yy, pack.ext.LIMIT)\n")
        { Before = NothingYet, Outside = new Dictionary<string, string> { ["pack/__init__.spy"] = "", ["pack/ext.spy"] = OutsideClass } };
    }

    // ---- a referenced assembly ----

    private const string ShapeSource = RawTypes + """

        namespace Shapes.Lib
        {
            using System;
            using System.Collections;
            using System.Collections.Generic;
            using System.Threading.Tasks;

            public class Host : IDisposable, IEnumerable<int>
            {
                public const string Limit = "five";
                public static readonly string Name = "host";
                public static int Shared { get; set; }
                public static event EventHandler? Started;
                public event EventHandler<int>? Changed;
                public event Func<int, string>? Asked;
                public Func<int, string>? Ask;
                public string? Nothing => null;
                public string this[int index] { get => ""; set { } }
                public int this[string key] => key.Length;
                public string Put(int one) => "int";
                public string Put(string one) => "string";
                public string Put(params double[] many) => "params";
                public string Put(int one, string two = "x", bool three = false) => two;
                public static int Sum(params int[] many) => many.Length;
                public void Take(int self) { }
                public int Fill(out int one, ref string two) { one = 1; return 2; }
                public T Same<T>(T one) => one;
                public T New<T>() where T : new() => new T();
                public void Only<T>(T one) where T : struct, IComparable<T> { }
                public Task<int> LaterAsync() => Task.FromResult(1);
                public ValueTask RunAsync() => default;
                public (int Count, string Name) Pair() => (1, "");
                public dynamic Any() => 1;
                public Span<int> Part() => default;
                public unsafe int* Pointer() => null;
                public IEnumerator<int> GetEnumerator() => new List<int>().GetEnumerator();
                IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                public void Dispose() => Started?.Invoke(Changed, EventArgs.Empty);
                public static Host operator +(Host one, Host two) => one;
                public static bool operator true(Host one) => true;
                public static bool operator false(Host one) => false;
                public static implicit operator int(Host one) => 1;
                public static explicit operator string(Host one) => "";
                [Obsolete("old")] public void Old() { }
                public class Nested { public int Deep = 1; public enum Level { Low, High } }
                protected int Hidden = 1;
                protected virtual void OnChanged(int value) { Asked?.Invoke(value); }
            }

            public abstract class Partial
            {
                protected Partial(int count) { }
                public abstract int Area(int side);
                public virtual int Side { get; protected set; }
                public int Once { get; init; }
            }

            public sealed class Closed { private Closed() { } public static Closed Of() => new Closed(); }
            public interface ISpeaks { string Speak(bool loud = false); int Volume { get; set; } string Shout() => "!"; }
            public interface ISpeaks<out T> : ISpeaks { T Say(); }
            public class Repo<TKey, TValue> where TKey : notnull { public TValue? Find(TKey key) => default; public Dictionary<TKey, List<TValue>> All = new(); }
            public class IntRepo : Repo<int, string> { public IntRepo(string? name = null, int size = 3) { } }
            public struct Point { public int X; public int Y; public Point(int x, int y) { X = x; Y = y; } public static Point operator -(Point p) => p; public void Deconstruct(out int x, out int y) { x = X; y = Y; } }
            public record Row(int Id, string Name);
            [Flags] public enum Marks : byte { None = 0, One = 1, Two = 2, All = 3 }
            public delegate TResult Maker<in TArg, out TResult>(TArg arg, params int[] more);
            public class Ring : Repo<string, Ring> { public Ring? Next; }
            public static class Extra { public static int Twice(this int n) => n * 2; public static int Width(this Host host, int by = 1) => by; }
            public class Shadow : Shapes.Aa.Raw { public new int monday = 1; public new int wednesday(int count) => 1; public string Self(string self, int cls) => self; }
        }
        """;

    /// <summary>Uses of the assembly: from <c>main.spy</c> directly, and through the cached <c>lib.spy</c>.</summary>
    private static readonly (string Id, string Main)[] AssemblyPrograms =
    [
        ("calls", "from Shapes.Lib import Host\n\ndef main():\n    h = Host()\n    print(h.put(1), h.put(\"s\"), h.put(1.0, 2.0), h.put(1, two=\"y\"), h.put(1, \"y\", three=True))\n    print(Host.sum(1, 2, 3), Host.sum(), h.same(1), h.same[str](\"s\"), h.new[Host]())\n    h.take(1)\n    h.take(self=1)\n"),
        ("wrong-calls", "from Shapes.Lib import Host\n\ndef main():\n    h = Host(1)\n    h.put()\n    h.put(None, None)\n    h.put(two=\"y\")\n    h.put(1, four=2)\n    Host.sum(\"s\")\n    h.take()\n    h.take(\"s\")\n    h.only(\"s\")\n    h.only[Host](h)\n    h.same[int](\"s\")\n    n: int = h.put(1)\n    h.old()\n    h.gone()\n    Host.put(1)\n"),
        ("members", "from Shapes.Lib import Host, Marks, Row\n\ndef main():\n    h = Host()\n    print(Host.limit, Host.name, Host.shared, h.nothing, h[0], h[\"k\"], Host.Nested().deep, h.pair())\n    Host.shared = 3\n    h[0] = \"s\"\n    m: Marks = Marks.one | Marks.two\n    print(m, Marks.all & Marks.one, Row(1, \"n\").name)\n    for x in h:\n        print(x + 1)\n    with h:\n        pass\n"),
        ("wrong-members", "from Shapes.Lib import Host, Marks, Row, Closed, Partial\n\ndef main():\n    h = Host()\n    print(h.limt, h.hidden, Host.nme, h.nothing.length, h[1.5], Marks.three)\n    Host.limit = \"six\"\n    Host.name = \"n\"\n    h.nothing = \"s\"\n    h[\"k\"] = 1\n    h.shared = \"s\"\n    Closed()\n    Partial(1)\n    Row(1).id\n"),
        ("events", "from system import EventArgs\nfrom Shapes.Lib import Host\n\ndef on(sender: object, n: int) -> None:\n    print(n)\n\ndef started(sender: object, args: EventArgs) -> None:\n    print(1)\n\ndef main():\n    h = Host()\n    h.changed += on\n    h.changed -= on\n    h.changed += started\n    h.changed += print\n    h.changed = on\n    Host.started += started\n    h.asked += lambda n: str(n)\n    h.ask = lambda n: str(n)\n    h.chnged += on\n    h.changed(h, 1)\n"),
        ("subclass", "from Shapes.Lib import Host, Partial, ISpeaks, IntRepo, Closed\n\nclass P(Partial):\n    def __init__(self):\n        super().__init__(1)\n\n    @override\n    def area(self, side: int) -> int:\n        return side\n\nclass Q(Partial):\n    pass\n\nclass S(ISpeaks):\n    property volume: int = 1\n\n    def speak(self, loud: bool = False) -> str:\n        return \"s\"\n\nclass T(ISpeaks):\n    pass\n\nclass H(Host):\n    @override\n    def on_changed(self, value: int) -> None:\n        super().on_changed(value)\n        print(self.hidden)\n\nclass R(IntRepo):\n    def __init__(self):\n        super().__init__(size=2)\n\nclass C(Closed):\n    pass\n\ndef main():\n    print(P().area(1), S().speak(), S().shout(), R().find(1))\n"),
        ("generics", "from Shapes.Lib import Repo, IntRepo, Ring, Maker, ISpeaks\n\ndef main():\n    r = Repo[str, int]()\n    print(r.find(\"k\"), r.all[\"k\"][0] + 1)\n    s: str = IntRepo().find(1)\n    base: Repo[int, str] = IntRepo()\n    wrong: Repo[str, str] = IntRepo()\n    r.find(1)\n    Repo[int]()\n    ring = Ring()\n    print(ring.next.next.next, ring.find(\"k\").next)\n    m: Maker[int, str] = lambda n, more: str(n)\n    print(m(1), m(1, 2, 3))\n"),
        ("operators", "from Shapes.Lib import Host, Point\n\ndef main():\n    a, b = Host(), Host()\n    print(a + b, a - b, a == b, a < b, -Point(1, 2), Point(1, 2) + Point(1, 2))\n    n: int = a\n    s: str = a as! str\n    if a:\n        print(1)\n    x, y = Point(1, 2)\n    print(x, y, a.fill(), a.width(), 1.twice() if False else 0)\n"),
        ("async", "from Shapes.Lib import Host\n\nasync def go() -> int:\n    h = Host()\n    await h.run_async()\n    n: int = await h.later_async()\n    s: str = await h.later_async()\n    return n\n\ndef main():\n    print(Host().any(), Host().part(), Host().pointer())\n"),
        ("narrowing", "from Shapes.Lib import Host, ISpeaks, Row, Marks\n\ndef f(o: object, h: Host | None, m: Marks) -> None:\n    if isinstance(o, Row):\n        print(o.name)\n    if h is not None and h.nothing is not None:\n        print(h.nothing.length)\n    match o:\n        case Row(id=1):\n            print(o)\n        case Host():\n            print(o.put(1))\n        case ISpeaks() as s:\n            print(s.speak())\n    match m:\n        case Marks.One:\n            print(1)\n\ndef main():\n    print(1)\n"),
        ("shadow", "from Shapes.Lib import Shadow\n\ndef main():\n    s = Shadow()\n    n: int = s.`monday`\n    t: str = s.`tuesday`\n    print(s.`wednesday`(1) + 1, s.self(\"a\", 1), s.self(self=\"a\", cls=1), s.`friday`())\n"),
        ("cached", "from lib import repo, host, keep, Sub, call\n\ndef main():\n    s: str = repo.find(1)\n    print(host.put(1), host.pair(), keep(host, 1).put(\"s\"), Sub().put(1), Sub().z, Sub().putt)\n    host.changed += call\n    Sub().changed -= call\n    print(Sub()[0], Sub() + host, len(Sub().pair()))\n"),
    ];

    private const string AssemblyLib = "from Shapes.Lib import Host, IntRepo\n\nrepo: IntRepo = IntRepo()\nhost: Host = Host()\n\ndef keep(h: Host, n: int = 1, *more: Host) -> Host:\n    return h\n\ndef call(sender: object, n: int) -> None:\n    print(n)\n\nclass Sub(Host):\n    z: int = 1\n";

    private static IEnumerable<Shape> AssemblyShapes() =>
        AssemblyPrograms.Select(p => new Shape("built-" + p.Id, AssemblyLib, p.Main) { Before = NothingYet });
}
