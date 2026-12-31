using Sharpy.Compiler.Project;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The shapes that are made of several modules: re-exporters and aliases whose file sorts before (<c>aaa.spy</c>) and behind
/// (<c>zzz.spy</c>) what they import, packages, import cycles, and modules that are no sources of the project.
/// </summary>
/// <remarks>
/// A warm shape is right in its first build, which compiles for real. Some are refused in the second: what a cached module
/// gives back is not all that it declared. That answer is the record, and a change that gives another one is seen.
/// </remarks>
public partial class EmittedCodeIdentityTests
{
    private static IEnumerable<Shape> ModuleShapes()
    {
        yield return new Shape("module-modules-right", """
            class P:
                x: int = 1

                def make() -> P:
                    return P()

                class Inner:
                    deep: int = 2

            class Box[T]:
                item: T

                def __init__(self, item: T):
                    self.item = item

                def get(self) -> T:
                    return self.item

            enum Color:
                RED = 1
                GREEN = 2

            interface Speaks:
                def speak(self, loud: bool = False) -> str: ...

            union U:
                case A(n: int)
                case B

            struct S:
                a: int

            type Pairs = list[tuple[P, int]]
            type Maybe[T] = T | None

            delegate Change(n: int) -> str

            const LIMIT: int = 5
            count: int = 0
            _hidden: int = 9

            @dataclass
            class D:
                a: int
                b: str = "b"

            def make(n: int = 1, *more: int, flag: bool = False) -> P:
                return P()

            def over(n: int) -> int:
                return n

            def over(s: str) -> str:
                return s

            def same[T](one: T) -> T:
                return one

            async def later(p: P) -> int:
                return p.x

            def _private() -> int:
                return 1

            """,
            """
            import aaa
            import zzz as z
            import lib
            from aaa import P, Case, Q, first, Color, U, Maybe, pairs
            from zzz import Z, last, S, D, Box
            from lib import make as build, over as pick, LIMIT as MOST, same

            def f(c: Color, u: U, m: Maybe[int]) -> int:
                match c:
                    case Color.RED:
                        print(1)
                    case lib.Color.GREEN:
                        print(2)
                match u:
                    case U.A(n):
                        return n
                    case aaa.U.B:
                        return 0
                return 1 if m is None else m

            def main():
                q = Q()
                b = Case[int](1)
                print(first(b), q.x, q.qq, build(1, 2, flag=True).x, f(Color.RED, U.A(1), 3))
                print(pick(1), pick("s"), MOST, same(1), S(1).a, D(1).b, Box[str]("s").get())
                print(Z().speak(), Z().x, last(lib.Color.RED).x, P.make().x, P.Inner().deep)
                for p, n in pairs:
                    print(p.x, n)
                p: aaa.P = aaa.P()
                r: aaa.Case[aaa.P] = Case(p)
                print(r.item.x, aaa.Q().qq)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["aaa.spy"] = """
                    import lib
                    from lib import P, Box as Case, Color, Speaks, U, S, Pairs, Maybe, LIMIT, D, make as build, over, same, Change, later

                    class Q(P):
                        qq: int = 3

                    def first(b: Case[int]) -> int:
                        return b.get()

                    pairs: Pairs = [(P(), 1)]

                    """,
                ["zzz.spy"] = """
                    from lib import *
                    import lib as l

                    class Z(P, Speaks):
                        zz: int = 4

                        def speak(self, loud: bool = False) -> str:
                            return "z"

                    def last(c: l.Color) -> l.P:
                        return P()

                    """,
            },
            Phases = [Cold, Untouched, Edited],
            Edits = [new("aaa.spy", null, "lib.spy", "zzz.spy"), new("zzz.spy", null, "aaa.spy", "lib.spy"), new("lib.spy", null)],
        };

        yield return new Shape("module-modules-wrong", """
            class P:
                x: int = 1

                def make() -> P:
                    return P()

                class Inner:
                    deep: int = 2

            class Box[T]:
                item: T

                def __init__(self, item: T):
                    self.item = item

                def get(self) -> T:
                    return self.item

            enum Color:
                RED = 1
                GREEN = 2

            interface Speaks:
                def speak(self, loud: bool = False) -> str: ...

            union U:
                case A(n: int)
                case B

            struct S:
                a: int

            type Pairs = list[tuple[P, int]]
            type Maybe[T] = T | None

            delegate Change(n: int) -> str

            const LIMIT: int = 5
            count: int = 0
            _hidden: int = 9

            @dataclass
            class D:
                a: int
                b: str = "b"

            def make(n: int = 1, *more: int, flag: bool = False) -> P:
                return P()

            def over(n: int) -> int:
                return n

            def over(s: str) -> str:
                return s

            def same[T](one: T) -> T:
                return one

            async def later(p: P) -> int:
                return p.x

            def _private() -> int:
                return 1

            """,
            """
            import aaa
            import zzz as z
            from aaa import P, Case, Nothing, _private, Q as R, buildd
            from zzz import Z, Missing as M, colr, last
            from lib import _hidden, _private as mine, Boxx

            def f(c: aaa.Colour, b: Case[int, int], q: z.Nope, r: R[int]) -> z.lost:
                match c:
                    case aaa.Color.BLUE:
                        print(1)
                return c

            class W(z.Speaks, aaa.P):
                pass

            class V(R):
                def __init__(self):
                    super().__init__(1)

            def main():
                s: str = P().x
                n: str = R().qq
                Case[int]("s")
                last(1)
                k: z.Box[aaa.P] = Case(aaa.P())
                print(aaa.lib.P().x, z.l.LIMIT)
                print(aaa.missing, z.maek(), aaa.build("s"), z.Z().zzz, Z().speek(), z.LIMITT)
                z.LIMIT = 3
                aaa.count = 1
                aaa.P = 1

            """)
        {
            Before = NothingYet,
            Beside = new Dictionary<string, string>
            {
                ["aaa.spy"] = """
                    import lib
                    from lib import P, Box as Case, Color, Speaks, U, S, Pairs, Maybe, LIMIT, D, make as build, over, same, Change, later

                    class Q(P):
                        qq: int = 3

                    def first(b: Case[int]) -> int:
                        return b.get()

                    pairs: Pairs = [(P(), 1)]

                    """,
                ["zzz.spy"] = """
                    from lib import *
                    import lib as l

                    class Z(P, Speaks):
                        zz: int = 4

                        def speak(self, loud: bool = False) -> str:
                            return "z"

                    def last(c: l.Color) -> l.P:
                        return P()

                    """,
            },
            Phases = [Cold, Edited, Limited],
        };

        yield return new Shape("module-outside-members", "class L:\n    a: int = 1\n",
            """
            from ext import Host, Sub, Tree, Pick, Quiet, NEXT, LONGER, level, width, later, numbers, gen, total
            import ext

            const MINE: int = NEXT + 1
            const TEXT: str = LONGER

            def f(h: Host, s: Sub, t: Tree[int], c: Host.Color, u: Host.U, n: Host.Names, d: Host.Change, i: Host.Face) -> None:
                print(h.a, h.b, h.c, h.d, h.e, h.size, h._kept, Host.count, h.soft, h.last, s.soft)
                h.size = 1
                h._kept = 2
                print(t.depth(), t.depth(more=2), n[0], d(1, "a", "b"), i.f(), Host.Inner().x, Host.Inner().w, Host.S(1).a)
                match t:
                    case Tree.Leaf(item):
                        print(item + 1)
                    case Tree.Empty:
                        print(0)
                match u:
                    case Host.U.A(k):
                        print(k)
                    case Host.U.B:
                        print(0)
                match c:
                    case Host.Color.RED:
                        print(1)
                h.changed += lambda a, b: print(1)
                s.ended -= lambda a, b: print(1)

            async def go() -> None:
                x: double = await later(1)
                print(x)

            def main():
                p: Pick[int] = lambda one, two, three, flag: one
                q: Quiet = lambda n: print(n)
                q(1)
                print(p(1, three=2), level, width, total, ext.width, ext.NEXT, numbers(1, 1.0, 1.0, 1.0, 1, None(), Ok(1))(1, "s"))
                ext.width = 3
                for g in gen(1):
                    print(g)
                Tree.make()

            """)
        {
            Before = NothingYet,
            Outside = new Dictionary<string, string>
            {
                ["ext.spy"] = """
                    from system import EventHandler

                    const BASE: int = 5
                    const NEXT: int = BASE + 1
                    const NAME: str = "n"
                    const LONGER: str = NAME
                    total: int = NEXT


                    class Host:
                        interface Face:
                            def f(self) -> int: ...

                        union U:
                            case A(n: int)
                            case B

                        delegate Change(n: int, *more: str) -> str

                        type Names = list[str]

                        enum Color:
                            RED = 1

                        struct S:
                            a: int

                        class Inner:
                            x: long = 1
                            y: double = 1.0
                            z: float32 = 1.0
                            w: decimal = 1.0

                        a: Optional[int] = None()
                        b: Result[int, ValueError] = Ok(1)
                        c: long? = None()
                        d: int !ValueError = Ok(1)
                        e: Self | None = None

                        property get size(self) -> int:
                            return 1

                        property set size(self, value: int):
                            pass

                        property get _kept(self) -> int:
                            return 1

                        property init _kept(self, value: int):
                            pass

                        @static
                        property count: int = 1

                        @virtual
                        property soft: int = 1

                        @final
                        property last: int = 1

                        event add changed(self, handler: EventHandler):
                            pass

                        event remove changed(self, handler: EventHandler):
                            pass

                        @static
                        event started: EventHandler

                        @virtual
                        event ended: EventHandler


                    class Sub(Host):
                        @override
                        property soft: int = 2

                        @override
                        event ended: EventHandler


                    union Tree[T]:
                        case Leaf(item: T)
                        case Empty

                        def depth(self, more: int = 1) -> int:
                            return more

                        @static
                        def make() -> Tree[int]:
                            return Tree.Leaf(1)


                    delegate Pick[T](one: T, /, two: int = 1, *, three: T, flag: bool = False) -> T
                    delegate Quiet(n: int)

                    property level: int = 1

                    property get width() -> int:
                        return 1

                    property set width(value: int):
                        pass

                    property set only(value: int):
                        pass

                    async def later(n: long) -> double:
                        return 1.0

                    def numbers(a: long, b: double, c: float32, d: decimal, e: object, f: Optional[str], g: Result[int, str]) -> (int, str) -> bool:
                        return lambda x, y: True

                    def gen(n: int) -> int:
                        yield n

                    @deprecated("old")
                    def old() -> None:
                        pass

                    """,
            },
        };

        yield return new Shape("module-outside-reexporter", "class L:\n    a: int = 1\n",
            """
            from aaa import P as Q, helper as h, Missing as M, Box
            from zzz import *
            import aaa
            import zzz as z

            def main():
                print(Q().x, h(Q()).x, M, Box(1).item, aaa.P().x, z.helper(z.P()).x, LIMIT, Color.RED, aaa.nothing)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["aaa.spy"] = "from ext import P, helper, Box\nfrom lib import *\n",
                ["zzz.spy"] = "from ext import *\nimport lib\n",
            },
            Outside = new Dictionary<string, string>
            {
                ["ext.spy"] = """
                    class P:
                        x: int = 1

                    class Box[T]:
                        item: T

                        def __init__(self, item: T):
                            self.item = item

                    enum Color:
                        RED = 1

                    const LIMIT: int = 5

                    def helper(p: P) -> P:
                        return p

                    def helper(p: int) -> int:
                        return p

                    """,
            },
            Phases = [Cold],
        };

        yield return new Shape("module-outside-of-broken", "class L:\n    a: int = 1\n",
            """
            from good import P, Q, f
            from bad import R

            def main():
                print(P().x, Q().y, f(1), R().z)

            """)
        {
            Before = NothingYet,
            Outside = new Dictionary<string, string>
            {
                ["good.spy"] = """
                    from bad import R, S as T
                    from nowhere import Z
                    from ext import *
                    import nothing

                    class P(R):
                        x: int = 1

                    class Q(T):
                        y: int = 1

                    def f(z: Z) -> Z:
                        return z

                    """,
                ["bad.spy"] = "class R(:\n",
                ["ext.spy"] = "_hidden: int = 1\n__secret: int = 2\n",
            },
        };

        yield return new Shape("module-outside-relative", "class L:\n    a: int = 1\n",
            """
            from pack.inner import Deep, Near
            from pack.sub.low import Low, up
            import pack.sub.low as low

            def main():
                print(Deep().x, Near().y, Low().z, up().x, low.Low().z)

            """)
        {
            Outside = new Dictionary<string, string>
            {
                ["pack/__init__.spy"] = "from .inner import Deep\n",
                ["pack/inner.spy"] = """
                    from .close import Near

                    class Deep:
                        x: int = 1

                    """,
                ["pack/close.spy"] = "class Near:\n    y: int = 1\n",
                ["pack/sub/__init__.spy"] = "",
                ["pack/sub/low.spy"] = """
                    from ..inner import Deep
                    from ..close import *
                    from . import nothing
                    from .. import Deep as D
                    from ..absent import far
                    from .absent import x

                    class Low:
                        z: int = 1

                    def up() -> Deep:
                        return Deep()

                    """,
            },
            Phases = [Cold],
        };

        yield return new Shape("module-package-relative", "class L:\n    a: int = 1\n",
            """
            import pack
            import pack.inner
            import pack.sub.low as low
            from pack.sub.low import Low, up
            from pack.inner import Deep

            def main():
                d: Deep = Low()
                print(d.x, up().y, low.Low().z, pack.inner.Deep().x, pack.inner.make().y)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["pack/__init__.spy"] = "from pack.inner import Deep\nimport pack.close\n",
                ["pack/inner.spy"] = """
                    from .close import Near

                    class Deep:
                        x: int = 1

                    def make() -> Near:
                        return Near()

                    """,
                ["pack/close.spy"] = "class Near:\n    y: int = 1\n",
                ["pack/sub/__init__.spy"] = "",
                ["pack/sub/low.spy"] = """
                    from ..inner import Deep
                    from ..close import *

                    class Low(Deep):
                        z: int = 1

                    def up() -> Near:
                        return Near()

                    """,
            },
            Phases = [Cold, Untouched, Edited],
            Edits = [new("pack/close.spy", null, "lib.spy", "pack/sub/__init__.spy"), new("pack/sub/low.spy", null, "lib.spy", "pack/__init__.spy", "pack/inner.spy", "pack/close.spy", "pack/sub/__init__.spy"), new("pack/__init__.spy", null, "lib.spy", "pack/inner.spy", "pack/close.spy", "pack/sub/__init__.spy", "pack/sub/low.spy")],
        };

        yield return new Shape("module-circle-aaa", """
            from aaa import Q, Tone, Heard, Shade, Turn, Dot, Many

            class P:
                x: int = 1

                def other(self, tones: list[Tone]) -> Q | None:
                    return None

                def heard(self, h: Heard, s: Shade, t: Turn, d: Dot, m: Many[int]) -> dict[str, Q]:
                    return {}

            def there(n: int, q: Q | None) -> int:
                return n

            shades: list[Shade] = []

            """,
            """
            from lib import P, there, shades
            from aaa import Q, Tone, Shade, Dot, Many, Tones, LIMIT, Turn

            def main():
                p = P()
                tones: Tones = [Tone.LOW]
                t: Turn = lambda n: n + 1
                print(p.x, p.other(tones) is None, there(1, Q()), len(Q().other()), len(shades), LIMIT, t(1))
                print(Dot(1).a, Many[int](2).item)
                s: Shade | None = None
                print(s is None)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["aaa.spy"] = """
                    from lib import P

                    class Q:
                        y: int = 3

                        def other(self) -> list[P]:
                            return []

                    enum Tone:
                        LOW = 1

                    interface Heard:
                        def heard(self) -> P | None: ...

                    union Shade:
                        case Dark(n: int)
                        case Light

                    delegate Turn(n: int) -> int

                    struct Dot:
                        a: int

                    class Many[T]:
                        item: T

                        def __init__(self, item: T):
                            self.item = item

                    type Tones = list[Tone]
                    const LIMIT: int = 2

                    """,
            },
            Phases = [Cold, Untouched, Edited],
            Edits = [new("aaa.spy", null), new("lib.spy", null)],
        };

        yield return new Shape("module-outside-circle-aaa", "class L:\n    a: int = 1\n",
            """
            from one import P, there, shades
            from aaa import Q, Tone, Shade, Dot, Many, Tones, LIMIT, Turn

            def main():
                p = P()
                tones: Tones = [Tone.LOW]
                t: Turn = lambda n: n + 1
                print(p.x, p.other(tones) is None, there(1, Q()), len(Q().other()), len(shades), LIMIT, t(1))
                print(Dot(1).a, Many[int](2).item)
                s: Shade | None = None
                print(s is None)


            class N(aaa.Missing):
                pass

            def late(a: aaa.Nope, s: Shade, d: Dot) -> None:
                print(a, d.b, d.a.c)
                shades.append(Shade.Dark(1))
                match s:
                    case Shade.Dark(n):
                        print(n)
                    case Shade.Light:
                        print(0)

            """)
        {
            Outside = new Dictionary<string, string>
            {
                ["one.spy"] = """
                    from aaa import Q, Tone, Heard, Shade, Turn, Dot, Many

                    class P:
                        x: int = 1

                        def other(self, tones: list[Tone]) -> Q | None:
                            return None

                        def heard(self, h: Heard, s: Shade, t: Turn, d: Dot, m: Many[int]) -> dict[str, Q]:
                            return {}

                    def there(n: int, q: Q | None) -> int:
                        return n

                    shades: list[Shade] = []

                    """,
                ["aaa.spy"] = """
                    from one import P

                    class Q:
                        y: int = 3

                        def other(self) -> list[P]:
                            return []

                    enum Tone:
                        LOW = 1

                    interface Heard:
                        def heard(self) -> P | None: ...

                    union Shade:
                        case Dark(n: int)
                        case Light

                    delegate Turn(n: int) -> int

                    struct Dot:
                        a: int

                    class Many[T]:
                        item: T

                        def __init__(self, item: T):
                            self.item = item

                    type Tones = list[Tone]
                    const LIMIT: int = 2

                    """,
            },
            Phases = [Cold],
        };

        yield return new Shape("module-base-ring-aaa", """
            from aaa import B

            class A(B):
                a: int = 1

            """,
            """
            from lib import A
            from aaa import B, C

            class D(B):
                d: int = 1

            def main():
                print(A().a, B().b, D().a, D().d, C().missing, A().a.b)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["aaa.spy"] = """
                    from lib import A

                    class B(A):
                        b: int = 1

                    class C(C):
                        c: int = 1

                    """,
            },
            Phases = [Cold],
        };

        yield return new Shape("module-restored-order-aaa", """
            from system import IDisposable

            class P(IDisposable):
                x: int = 1

                @virtual
                def go(self) -> int:
                    return 1

                def dispose(self) -> None:
                    pass

            interface Speaks:
                def speak(self) -> str: ...

            enum Color:
                RED = 1
                GREEN = 2

            class Box[T]:
                item: T

                def __init__(self, item: T):
                    self.item = item

                def get(self) -> T:
                    return self.item

            def over(n: int) -> int:
                return n

            def over(s: str) -> str:
                return s

            """,
            """
            from aaa import Q, K, spoken, held
            from lib import over, Color
            import lib
            import aaa as m

            def f(c: Color, k: m.K) -> int:
                match c:
                    case Color.RED:
                        return 1
                    case lib.Color.GREEN:
                        return k.x
                return 0

            def main():
                q = Q()
                print(q.x, q.y, q.go(), over(1), over("s"), f(Color.RED, K()), spoken(q), held.get().x, m.Q().x)
                p: lib.P = q
                print(p.x)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["aaa.spy"] = """
                    from lib import P, Speaks, Box

                    class Q(P, Speaks):
                        y: int = 3

                        @override
                        def go(self) -> int:
                            return super().go() + self.y

                        def speak(self) -> str:
                            return "q"

                    class K(Q):
                        kk: int = 4

                    class Kept(Box[P]):
                        def __init__(self):
                            super().__init__(P())

                    held: Box[P] = Kept()

                    def spoken(s: Speaks) -> str:
                        return s.speak()

                    """,
            },
            Phases = [Cold, Untouched, Edited],
        };

        yield return new Shape("module-circle-zzz", """
            from zzz import Q, Tone, Heard, Shade, Turn, Dot, Many

            class P:
                x: int = 1

                def other(self, tones: list[Tone]) -> Q | None:
                    return None

                def heard(self, h: Heard, s: Shade, t: Turn, d: Dot, m: Many[int]) -> dict[str, Q]:
                    return {}

            def there(n: int, q: Q | None) -> int:
                return n

            shades: list[Shade] = []

            """,
            """
            from lib import P, there, shades
            from zzz import Q, Tone, Shade, Dot, Many, Tones, LIMIT, Turn

            def main():
                p = P()
                tones: Tones = [Tone.LOW]
                t: Turn = lambda n: n + 1
                print(p.x, p.other(tones) is None, there(1, Q()), len(Q().other()), len(shades), LIMIT, t(1))
                print(Dot(1).a, Many[int](2).item)
                s: Shade | None = None
                print(s is None)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["zzz.spy"] = """
                    from lib import P

                    class Q:
                        y: int = 3

                        def other(self) -> list[P]:
                            return []

                    enum Tone:
                        LOW = 1

                    interface Heard:
                        def heard(self) -> P | None: ...

                    union Shade:
                        case Dark(n: int)
                        case Light

                    delegate Turn(n: int) -> int

                    struct Dot:
                        a: int

                    class Many[T]:
                        item: T

                        def __init__(self, item: T):
                            self.item = item

                    type Tones = list[Tone]
                    const LIMIT: int = 2

                    """,
            },
            Phases = [Cold, Untouched, Edited],
            Edits = [new("zzz.spy", null), new("lib.spy", null)],
        };

        yield return new Shape("module-outside-circle-zzz", "class L:\n    a: int = 1\n",
            """
            from one import P, there, shades
            from zzz import Q, Tone, Shade, Dot, Many, Tones, LIMIT, Turn

            def main():
                p = P()
                tones: Tones = [Tone.LOW]
                t: Turn = lambda n: n + 1
                print(p.x, p.other(tones) is None, there(1, Q()), len(Q().other()), len(shades), LIMIT, t(1))
                print(Dot(1).a, Many[int](2).item)
                s: Shade | None = None
                print(s is None)


            class N(zzz.Missing):
                pass

            def late(a: zzz.Nope, s: Shade, d: Dot) -> None:
                print(a, d.b, d.a.c)
                shades.append(Shade.Dark(1))
                match s:
                    case Shade.Dark(n):
                        print(n)
                    case Shade.Light:
                        print(0)

            """)
        {
            Outside = new Dictionary<string, string>
            {
                ["one.spy"] = """
                    from zzz import Q, Tone, Heard, Shade, Turn, Dot, Many

                    class P:
                        x: int = 1

                        def other(self, tones: list[Tone]) -> Q | None:
                            return None

                        def heard(self, h: Heard, s: Shade, t: Turn, d: Dot, m: Many[int]) -> dict[str, Q]:
                            return {}

                    def there(n: int, q: Q | None) -> int:
                        return n

                    shades: list[Shade] = []

                    """,
                ["zzz.spy"] = """
                    from one import P

                    class Q:
                        y: int = 3

                        def other(self) -> list[P]:
                            return []

                    enum Tone:
                        LOW = 1

                    interface Heard:
                        def heard(self) -> P | None: ...

                    union Shade:
                        case Dark(n: int)
                        case Light

                    delegate Turn(n: int) -> int

                    struct Dot:
                        a: int

                    class Many[T]:
                        item: T

                        def __init__(self, item: T):
                            self.item = item

                    type Tones = list[Tone]
                    const LIMIT: int = 2

                    """,
            },
            Phases = [Cold],
        };

        yield return new Shape("module-base-ring-zzz", """
            from zzz import B

            class A(B):
                a: int = 1

            """,
            """
            from lib import A
            from zzz import B, C

            class D(B):
                d: int = 1

            def main():
                print(A().a, B().b, D().a, D().d, C().missing, A().a.b)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["zzz.spy"] = """
                    from lib import A

                    class B(A):
                        b: int = 1

                    class C(C):
                        c: int = 1

                    """,
            },
            Phases = [Cold],
        };

        yield return new Shape("module-restored-order-zzz", """
            from system import IDisposable

            class P(IDisposable):
                x: int = 1

                @virtual
                def go(self) -> int:
                    return 1

                def dispose(self) -> None:
                    pass

            interface Speaks:
                def speak(self) -> str: ...

            enum Color:
                RED = 1
                GREEN = 2

            class Box[T]:
                item: T

                def __init__(self, item: T):
                    self.item = item

                def get(self) -> T:
                    return self.item

            def over(n: int) -> int:
                return n

            def over(s: str) -> str:
                return s

            """,
            """
            from zzz import Q, K, spoken, held
            from lib import over, Color
            import lib
            import zzz as m

            def f(c: Color, k: m.K) -> int:
                match c:
                    case Color.RED:
                        return 1
                    case lib.Color.GREEN:
                        return k.x
                return 0

            def main():
                q = Q()
                print(q.x, q.y, q.go(), over(1), over("s"), f(Color.RED, K()), spoken(q), held.get().x, m.Q().x)
                p: lib.P = q
                print(p.x)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["zzz.spy"] = """
                    from lib import P, Speaks, Box

                    class Q(P, Speaks):
                        y: int = 3

                        @override
                        def go(self) -> int:
                            return super().go() + self.y

                        def speak(self) -> str:
                            return "q"

                    class K(Q):
                        kk: int = 4

                    class Kept(Box[P]):
                        def __init__(self):
                            super().__init__(P())

                    held: Box[P] = Kept()

                    def spoken(s: Speaks) -> str:
                        return s.speak()

                    """,
            },
            Phases = [Cold, Untouched, Edited],
        };

        yield return new Shape("module-warm-overloads", """
            def over(n: int) -> int:
                return n

            def over(s: str) -> str:
                return s

            """,
            """
            from lib import over

            def main():
                print(over(1), over("s"))

            """)
        {
        };

        yield return new Shape("module-warm-overloads-alias", """
            def over(n: int) -> int:
                return n

            def over(s: str) -> str:
                return s

            """,
            """
            from lib import over as pick

            def main():
                print(pick(1), pick("s"))

            """)
        {
        };

        yield return new Shape("module-warm-enum-qualified", "enum Color:\n    RED = 1\n    GREEN = 2\n",
            """
            import lib
            from lib import Color

            def f(c: Color):
                match c:
                    case Color.RED:
                        print(1)
                    case lib.Color.GREEN:
                        print(2)

            def main():
                f(Color.RED)

            """)
        {
        };

        yield return new Shape("module-warm-enum-reexport", "enum Color:\n    RED = 1\n    GREEN = 2\n",
            """
            import lib
            from aaa import Color

            def f(c: Color):
                match c:
                    case Color.RED:
                        print(1)
                    case lib.Color.GREEN:
                        print(2)

            def main():
                f(Color.RED)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["aaa.spy"] = "from lib import Color\n",
            },
        };

        yield return new Shape("module-warm-base-before", "class P:\n    x: int = 1\n",
            """
            from aaa import Q

            def main():
                print(Q().x)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["aaa.spy"] = """
                    from lib import P

                    class Q(P):
                        y: int = 3

                    """,
            },
        };

        yield return new Shape("module-warm-base-before-both", "class P:\n    x: int = 1\n",
            """
            import aaa
            from aaa import P, Q

            def main():
                print(Q().x, P().x)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["aaa.spy"] = """
                    from lib import P

                    class Q(P):
                        y: int = 3

                    """,
            },
        };

        yield return new Shape("module-warm-base-behind", "class P:\n    x: int = 1\n",
            """
            from zzz import Q

            def main():
                print(Q().x)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["zzz.spy"] = """
                    from lib import P

                    class Q(P):
                        y: int = 3

                    """,
            },
        };

        yield return new Shape("module-bases-renamed", """
            interface IHas[T]:
                def get(self) -> T: ...


            interface IPut[K, V]:
                def put(self, k: K, v: V) -> V: ...


            class Root:
                r: int = 1


            class Two(Root, IHas[int], IPut[str, list[int]]):
                def get(self) -> int:
                    return 1

                def put(self, k: str, v: list[int]) -> list[int]:
                    return v


            struct Cell(IHas[str]):
                a: int

                def get(self) -> str:
                    return "a"


            interface ISub(IHas[bool]):
                def more(self) -> int: ...

            """,
            """
            from lib import Two as Pair, Cell as One, ISub as ILow, IHas as IAny
            from zzz import late


            class Low(ILow):
                def get(self) -> bool:
                    return True

                def more(self) -> int:
                    return 3


            def main():
                print(Pair().get() + 1, One(1).get().upper(), Pair().put("a", [1])[0], Low().get(), late().r)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["aaa.spy"] = """
                    from lib import Two as Early, Cell as Small, ISub as IEarly


                    class Own(Early):
                        def more(self, s: Small) -> str:
                            return s.get()


                    class Flag(IEarly):
                        def get(self) -> bool:
                            return False

                        def more(self) -> int:
                            return 2

                    """,
                ["zzz.spy"] = """
                    from lib import Two as Late, Cell


                    def late() -> Late:
                        return Late()

                    """,
            },
            Phases = [Cold, Untouched, Edited],
            Edits = [new("lib.spy", null), new("zzz.spy", null, "aaa.spy", "lib.spy")],
        };

        // Sources of the project that lie outside its source root: below a folder of module paths, and below neither.
        // Their namespaces name the number of the folder (ModuleRoots).
        yield return new Shape("module-far-folders", null, """
            import pack.thing as t
            from climb import Kept, Lone as Alone
            from pack import Thing
            from pack.thing import first
            from pack import *

            class Near(Kept):
                z: int = 4

            def main():
                print(Thing().x, first(), Near().y, t.first(), t.Thing().x, Alone().y, LIMIT)

            """)
        {
            Beside = new Dictionary<string, string>
            {
                ["../more/climb.spy"] = "from ..stray.lone import Lone\n\nclass Kept(Lone):\n    pass\n",
                ["../more/pack/__init__.spy"] = "from .thing import Thing, LIMIT\n",
                ["../more/pack/thing.spy"] = """
                    const LIMIT: int = 5

                    class Thing:
                        x: int = 1

                    def first() -> int:
                        return 2

                    """,
                ["../stray/lone.spy"] = "class Lone:\n    y: int = 3\n",
            },
            ModulePaths = ["../more"],
            Phases = [Cold, Untouched, Edited],
            Edits = [new("../more/pack/thing.spy", null, "climb.spy", "lone.spy")],
        };
    }

    // ---- programs of ReportProbes/ on the routes that the leg `wrong` does not take ----

    /// <summary>
    /// Programs of <c>ReportProbes/</c> whose symbols must also be seen when they are restored from the cache, or read from
    /// modules that are no sources of the project. The files there are the text; the cold build is the leg <c>wrong</c>'s.
    /// </summary>
    private static IEnumerable<Shape> ProbeShapes()
    {
        yield return ProbeShape("r960_enum_through_a_reexport") with { Phases = [Untouched, Edited], Edits = [new("reexp.spy", null, "lib.spy"), new("lib.spy", null)] };
        yield return ProbeShape("r975_a_package_that_imports") with { Phases = [Untouched, Edited], Edits = [new("zee.spy", null, "main.spy", "sub.spy", "zef.spy")] };
        yield return ProbeShape("r980_dataclass_members") with { Phases = [Untouched, Edited] };
        // The C# of main.spy does not compile (#2406), and a first build has to.
        yield return ProbeShape("r994_one_declaration_by_two_ways") with { Before = NothingYet, Phases = [Edited] };
        yield return ProbeShape("r996_packages_that_import_upwards") with { Phases = [Untouched, Edited], Edits = [new("pack/two.spy", null, "leaf.spy")] };
        yield return ProbeShape("r1001_ring_that_needs_every_kind_of_type") with { Phases = [Untouched, Edited], Edits = [new("b.spy", null)] };
        yield return ProbeShape("r1010_every_declaration_through_an_import") with { Phases = [Untouched, Edited], Edits = [new("lib.spy", null)] };
        yield return ProbeShape("r1011_facts_that_an_import_keeps") with { Before = NothingYet, Phases = [Edited, Limited] };
        yield return ProbeShape("r1020_generator_that_takes_over_a_builtin") with { Phases = [Untouched, Edited] };
        yield return ProbeShape("r1049_bases_of_an_imported_module") with { Phases = [Untouched, Edited], Edits = [new("lib.spy", null)] };
        yield return ProbeShape("r1095_an_imported_body_written_the_other_way") with { Phases = [Untouched, Edited], Edits = [new("lib.spy", null)] };
        yield return ProbeShape("r1118_halves_of_a_module_property_that_differ_in_access") with { Before = NothingYet, Phases = [Edited, Limited] };

        // Its classes come from the cache here: those of an unedited lib.spy, and a class of main.spy derives from one.
        var single = ProbeShape("r1054_members_by_their_decorators");
        var cut = single.Main.IndexOf("def main():", StringComparison.Ordinal);
        var taken = single with
        {
            Lib = single.Main[..cut],
            Main = """
                from lib import Bag, Sack, IMeasured

                class Crate(Sack):
                    @override
                    def weigh(self) -> int:
                        return self._count

                    def add(self, x: bool) -> int:
                        return 3


                """.ReplaceLineEndings("\n") + single.Main[cut..] + "    m: IMeasured = Crate()\n    print(m.size(), len(Crate()), Crate().weigh(), Crate().add(True))\n",
            Phases = [Cold, Untouched, Edited],
        };
        yield return taken;
        // The bare name of an inherited attribute is refused, with the class that declares it.
        yield return taken with
        {
            Id = taken.Id + "-by-a-bare-name",
            Main = taken.Main.Replace("self._count", "_count", StringComparison.Ordinal),
            Before = NothingYet,
            Phases = [Cold, Edited, Limited],
        };

        yield return OutsideProbe("r1010_every_declaration_through_an_import");
        yield return OutsideProbe("r1011_facts_that_an_import_keeps");
        yield return OutsideProbe("r1016_parameters_named_self_and_by_reference");
        yield return OutsideProbe("r1052_cycles_of_an_imported_module");
        // Only so: a refused lib.spy is in no cache.
        yield return OutsideProbe("r1094_a_setter_written_twice");
        yield return OutsideProbe("r1095_an_imported_body_written_the_other_way");
        yield return OutsideProbe("r1118_halves_of_a_module_property_that_differ_in_access");
    }

    /// <summary>The probe's project, every file of it a source.</summary>
    private static Shape ProbeShape(string name)
    {
        var probe = ReadProbe(Path.Combine(WrongProbeDirectory, Directory.Exists(Path.Combine(WrongProbeDirectory, name)) ? name : name + ".spy"));
        var files = probe.IsProject
            ? SourceGlob.EnumerateSourceFiles(probe.Path, "*.spy", SearchOption.AllDirectories)
                .ToDictionary(f => Path.GetRelativePath(probe.Path, f).Replace('\\', '/'), File.ReadAllText)
            : new Dictionary<string, string> { [ProbeEntryFile] = File.ReadAllText(probe.Path) };
        files.Remove(ProbeEntryFile, out var main);
        return new Shape(name.Replace('_', '-'), null, main!) { Beside = files };
    }

    /// <summary>The probe's project with <c>main.spy</c> as its one source.</summary>
    private static Shape OutsideProbe(string name)
    {
        var shape = ProbeShape(name);
        return shape with { Id = "outside-" + shape.Id, Before = NothingYet, Outside = shape.Beside, Beside = new Dictionary<string, string>(), Phases = [Cold, Edited, Limited] };
    }
}
