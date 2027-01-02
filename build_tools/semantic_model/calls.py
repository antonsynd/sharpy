"""Piece 7 of the semantic model, slice 1: which argument of a call fills which parameter.

The specification answers this in four documents: function_parameters.md (named arguments), flexible_arguments.md
(the markers `/` and `*`), function_variadic_arguments.md (`*rest`) and spread_operator.md (`f(*xs)`); and
overload_resolution.md gives the codes of the refusals. This slice has one callee and one type, `int`: which of
several overloads is called, and what a type parameter stands for, are later slices.

    KINDS     the definitions of the kinds of parameter: may a position fill it, may its name, does it take many.
    GIVES     the definitions of a positional argument: a value, or a spread of a list or of a tuple.
    ROUTES    the callees: a function, a method through each receiver, a constructor, ... But for one property of
              a struct, the claim is that the route changes nothing.
    CLAIMS    one record per sentence, a guard over the facts and a verdict (binding.py's types).

A shape is a route, a parameter list and an argument list. Its facts are one walk over the argument list. CPython
binds the same program, and Roslyn the parameter lists that need no marker. What the compiler does instead is in
calls_today.py.
"""

from __future__ import annotations

import itertools
from dataclasses import dataclass, field
from functools import cached_property
from typing import Dict, Iterator, List, Mapping, Optional, Sequence, Tuple

from .binding import Claim, Resolution, Verdict, fire, refuse, run
from .csharp import _ind

PYTHON = True
OPTIONS = ()

# --------------------------------------------------------------------------------------------
# Definitions: a kind of parameter (flexible_arguments.md, Tier 0; function_variadic_arguments.md).
#
#   position  a positional argument may fill it
#   keyword   an argument that names it may fill it. `*rest` has a name like any other parameter, no sentence
#             exempts it, and C#'s `params` is filled by name; python has no such name to give
#   many      it takes every positional argument that is left, and none at all
# --------------------------------------------------------------------------------------------
KINDS: Dict[str, Dict[str, bool]] = {
    "only": {"position": True, "keyword": False, "many": False},  # before `/`
    "plain": {"position": True, "keyword": True, "many": False},
    "rest": {"position": True, "keyword": True, "many": True},  # `*rest`
    "named": {"position": False, "keyword": True, "many": False},  # after `*` or `*rest`
}
ORDER = list(KINDS)

# --------------------------------------------------------------------------------------------
# Definitions: a positional argument.
#
#   count   how many values it stands for, None where the compiler cannot know it
# --------------------------------------------------------------------------------------------
GIVES: Dict[str, Dict[str, object]] = {
    "v": {"count": 1},  # f(1)
    "*t": {"count": 2},  # f(*t), t: tuple[int, int]
    "*l": {"count": None},  # f(*l), l: list[int], of two items at run time
}
SPREAD = 2  # the items of `t` and of `l`

# --------------------------------------------------------------------------------------------
# Definitions: what is called.
#
#   empty   it may be called with nothing at all where its `__init__` cannot be, and then runs no `__init__`
#           (structs.md: the implicit parameterless constructor still exists beside a written one)
# --------------------------------------------------------------------------------------------
ROUTES: Dict[str, Dict[str, bool]] = {
    **{r: {"empty": False} for r in ("function", "nested", "method", "self", "inherited", "super", "static", "interface",
                                     "constructor", "super-init", "call")},
    "struct": {"empty": True},
}  # fmt: skip

LEFT_OUT: Dict[str, str] = {
    "`self.__init__`": "its callee is one of several constructors: overloads.py",
    "a value of function type": "function_types.md: a delegate has no parameter names, so a keyword is refused there "
    "(SPY0279), a rule of its own; its parameters are all positional",
    "a CLR member and a builtin": "the signature is C#'s, and the values it is called with are the library's",
    "the type of an argument": "slice 1 of piece 6, at its position `arg`",
    "a second candidate": "overloads.py; but an `empty` route has one, `()`, and the facts here make an exception for it",
    "the order the arguments are evaluated in": "slice 4: order.py",
    "two spreads of a kind, and three fixed parameters beside a `*rest`": "the bound",
    "`**kwargs`": "refused at every call (spread_operator.md)",
    "a positional argument after a keyword one": "the parser refuses it (SPY0109); no shape is written with one",
    "a pipe and a partial application": "each rewrites a call into one of these first",
}


@dataclass(frozen=True)
class Param:
    kind: str
    name: str
    optional: bool = False


@dataclass(frozen=True)
class Shape:
    route: str
    params: Tuple[Param, ...]
    gives: Tuple[str, ...]  # rows of GIVES
    names: Tuple[str, ...]  # the keywords

    def key(self) -> str:
        return f"{self.route} ({signature(self.params, short=True)}) <- ({', '.join([*self.gives, *(n + '=' for n in self.names)])})"


DEFAULTS = {"a": -1, "b": -2, "c": -3}
BY_NAME = {"a": 11, "b": 12, "c": 13, "z": 99, "rest": 88}


def signature(params: Tuple[Param, ...], short: bool = False) -> str:
    """The parameter list as written, markers and all."""
    out: List[str] = []
    for i, p in enumerate(params):
        before = params[i - 1].kind if i else ""
        if before == "only" and p.kind != "only":
            out.append("/")
        if p.kind == "named" and before not in ("named", "rest"):
            out.append("*")
        if short:
            out.append(("*" if p.kind == "rest" else "") + p.name + ("=" if p.optional else ""))
        else:
            out.append(("*" if p.kind == "rest" else "") + f"{p.name}: int" + (f" = {DEFAULTS[p.name]}" if p.optional else ""))
    if params and params[-1].kind == "only":
        out.append("/")
    return ", ".join(out)


def parameter_lists(fixed: int, rest: bool = True, kinds: Tuple[str, ...] = ("only", "plain", "named")) -> Iterator[Tuple[Param, ...]]:
    """The parameter lists of `fixed` parameters, without a `*rest` and, if `rest`, with one, in the order the markers allow.
    A positional parameter without a default does not follow one with (SPY0104, and SyntaxError in python)."""
    for zones in itertools.combinations_with_replacement(kinds, fixed):
        for optional in itertools.product((False, True), repeat=fixed):
            positional = [o for z, o in zip(zones, optional) if z != "named"]
            if positional != sorted(positional):
                continue
            made = [Param(z, n, o) for z, n, o in zip(zones, "abc", optional)]
            at = sum(z != "named" for z in zones)
            yield tuple(made)
            if rest:
                yield tuple([*made[:at], Param("rest", "rest"), *made[at:]])


def argument_lists(names: str, longest: int) -> Iterator[Tuple[Tuple[str, ...], Tuple[str, ...]]]:
    subsets = [k for n in range(len(names) + 1) for k in itertools.combinations(names, n)]
    for n in range(longest + 1):
        for keys in subsets:
            yield ("v",) * n, keys


SPREADS = (("*t",), ("v", "*t"), ("*t", "v"), ("*l",), ("v", "*l"), ("*l", "v"))
BOTH = (("*t", "*l"), ("*l", "*t"))
ODD = (("z",), ("a", "a"), ("b", "a"), ("rest",))  # a name no parameter has, one twice, out of order, the name of `*rest`


def _has(params: Tuple[Param, ...], keys: Tuple[str, ...]) -> bool:
    return set(keys) - {"z"} <= {p.name for p in params}


def _few(params: Tuple[Param, ...]) -> bool:
    """The parameter lists every route is asked with: none, one, or a required parameter beside another one; the last
    two without a positional-only one."""
    fixed = [p for p in params if p.kind != "rest"]
    return len(params) <= 2 and (len(params) < 2 or fixed[0].kind != "only") and (len(fixed) < 2 or not fixed[0].optional)


def shapes() -> Iterator[Shape]:
    small = [p for n in (0, 1, 2) for p in parameter_lists(n)]
    for params in small:
        names = "".join(p.name for p in params if p.kind != "rest")
        for gives, keys in argument_lists(names, 3):
            yield Shape("function", params, gives, keys)
        for gives, keys in [*itertools.product(SPREADS, [(), *((n,) for n in names)]), *((g, ()) for g in BOTH)]:
            yield Shape("function", params, gives, keys)
        for gives, keys in itertools.product(((), ("v",)), ODD):
            if _has(params, keys):
                yield Shape("function", params, gives, keys)
    for params in parameter_lists(3, False, ("plain", "named")):
        for gives, keys in [*argument_lists("abc", 4), *itertools.product(SPREADS, [(), *((n,) for n in "abc")])]:
            yield Shape("function", params, gives, keys)
    three = tuple(Param("plain", n) for n in "abc")
    for route, params in itertools.product([r for r in ROUTES if r != "function"], filter(_few, small)):
        names = "".join(p.name for p in params if p.kind != "rest")
        for gives, keys in argument_lists(names, 2):
            yield Shape(route, params, gives, keys)
        for gives, keys in [*itertools.product(SPREADS, [(), *((n,) for n in names)]), *((g, ()) for g in BOTH),
                            (("v",), ("z",)), ((), ("a", "a")), ((), ("rest",)), (("v",), ("rest",))]:  # fmt: skip
            if "rest" not in keys or _has(params, keys):
                yield Shape(route, params, gives, keys)
    for route, gives in itertools.product([r for r in ROUTES if r != "function"], SPREADS):
        yield Shape(route, three, gives, ())
    two = (Param("plain", "a"), Param("plain", "b"), Param("rest", "rest"))
    for route in ROUTES:
        if route != "function":  # it has these already
            yield from (Shape(route, two, ("*t",), (n,)) for n in "ab")
        yield from (Shape(route, two[:1], (g,), ("a", "a")) for g in ("*t", "*l"))


# --------------------------------------------------------------------------------------------
# The program a shape is.
# --------------------------------------------------------------------------------------------
def passed(s: Shape) -> List[Tuple[str, Tuple[int, ...]]]:
    """Each positional argument with the values it stands for at run time: 1, 2, ... in the order written."""
    out: List[Tuple[str, Tuple[int, ...]]] = []
    at = 1
    for g in s.gives:
        out.append((g, tuple(range(at, at + (1 if g == "v" else SPREAD)))))
        at += len(out[-1][1])
    return out


def arguments(s: Shape) -> str:
    return ", ".join([str(v[0]) if g == "v" else g for g, v in passed(s)] + [f"{n}={BY_NAME[n]}" for n in s.names])


def least(params: Sequence[Param]) -> str:
    """The arguments a signature requires."""
    return ", ".join(f"{p.name}=0" if p.kind == "named" else "0" for p in params if not p.optional and p.kind != "rest")


def render(s: Shape, py: bool = False) -> str:
    """One program, in both languages: only `@static`, an interface and the spelling of `*rest` differ."""
    sig, args = signature(s.params), arguments(s)
    shown = ", ".join("[x for x in rest]" if p.kind == "rest" else p.name for p in s.params)
    body = f"print({shown or repr('none')})"
    spread = {g: str(v if g == "*t" else list(v)) for g, v in passed(s) if g != "v"}  # what a spread spreads
    local = [("t: tuple[int, int] = " if g == "*t" else "l: list[int] = ") + items for g, items in spread.items()]

    def define(name: str, this: bool = True, by: str = body) -> List[str]:
        return [f"def {name}({', '.join(x for x in ('self' if this else '', sig) if x)}) -> None:", f"    {by}"]

    def go(call: str) -> List[str]:
        return ["def go(self) -> None:", *_ind([*local, call])]

    def marked(name: str, lines: List[str]) -> List[str]:
        return lines if py else ["@" + name, *lines]

    before: List[str] = []
    main: List[str] = []
    r = s.route
    if r == "function":
        before, main = define("f", False), [*local, f"f({args})"]
    elif r == "nested":
        main = [*define("f", False), *local, f"f({args})"]
    elif r == "method":
        before, main = ["class C:", *_ind(define("m"))], ["o: C = C()", *local, f"o.m({args})"]
    elif r == "self":
        before, main = ["class C:", *_ind(define("m") + go(f"self.m({args})"))], ["C().go()"]
    elif r == "inherited":
        before = ["class B:", *_ind(define("m")), "class C(B):", "    pass"]
        main = ["o: C = C()", *local, f"o.m({args})"]
    elif r == "super":
        # `super()` may call only the method that is overridden (SPY0287), so the call stands in an override of
        # `m`, which `main` calls with what it requires
        over = [define("m")[0], *_ind([*local, f"super().m({args})"])]
        before = ["class B:", *_ind(marked("virtual", define("m"))), "class C(B):", *_ind(marked("override", over))]
        main = [f"C().m({least(s.params)})"]
    elif r == "static":
        before = ["class C:", "    @staticmethod" if py else "    @static", *_ind(define("m", False))]
        main = [*local, f"C.m({args})"]
    elif r == "interface":
        before = ["class I:" if py else "interface I:", *_ind(define("m", by="..."))]
        before += ["class C(I):", *_ind(define("m"))]
        main = ["o: I = C()", *local, f"o.m({args})"]
    elif r in ("constructor", "struct"):
        host = "struct" if r == "struct" and not py else "class"
        before, main = [f"{host} C:", *_ind(define("__init__"))], [*local, f"C({args})"]
    elif r == "super-init":
        before = ["class B:", *_ind(define("__init__"))]
        for name, items in spread.items():  # nothing may stand before the call (SPY0292)
            args = args.replace(name, "*" + items)
        before += ["class C(B):", *_ind(["def __init__(self) -> None:", f"    super().__init__({args})"])]
        main = ["C()"]
    elif r == "call":
        before, main = ["class C:", *_ind(define("__call__"))], ["o: C = C()", *local, f"o({args})"]
    return "\n".join([*before, "def main() -> None:", *_ind(main)]) + ("\nmain()" if py else "") + "\n"


def no_csharp(s: Shape) -> Optional[str]:
    """None where C# binds the same program; else why not."""
    if s.route != "function":
        return "C# is asked of a static method"
    if any(p.kind in ("only", "named") for p in s.params):
        return "C# has no `/` and no `*`"
    if any(g != "v" for g in s.gives):
        return "C# has no spread in an argument list"
    return None


def csharp_signature(params: Sequence[Param]) -> str:
    return ", ".join("params int[] rest" if p.kind == "rest" else f"int {p.name}" + (f" = {DEFAULTS[p.name]}" if p.optional else "")
                     for p in params)  # fmt: skip


def render_cs(s: Shape) -> str:
    shown = ' + " " + '.join('"[" + string.Join(", ", rest) + "]"' if p.kind == "rest" else p.name for p in s.params) or '"none"'
    args = ", ".join([str(i + 1) for i in range(len(s.gives))] + [f"{n}: {BY_NAME[n]}" for n in s.names])
    return f'using System;\nstatic class P {{ static void F({csharp_signature(s.params)}) {{ Console.WriteLine("" + {shown}); }} static void Main() {{ F({args}); }} }}\n'


# --------------------------------------------------------------------------------------------
# Facts: one walk over the argument list. A positional argument goes to the next parameter a position may
# fill, one that takes many keeps the rest, and a keyword goes to the parameter it names.
# --------------------------------------------------------------------------------------------
@dataclass(frozen=True)
class Model:
    kinds: Mapping[str, Mapping[str, object]]
    gives: Mapping[str, Mapping[str, object]]
    routes: Mapping[str, Mapping[str, object]]
    claims: Tuple[Claim, ...] = ()
    resolutions: Tuple[Resolution, ...] = ()


@dataclass
class Facts:
    shape: Shape
    model: Model = field(repr=False)

    def has(self, p: Param, prop: str) -> bool:
        return bool(self.model.kinds[p.kind][prop])

    @property
    def empty(self) -> bool:
        """Nothing is passed, to a callee that may be called so though a parameter is required."""
        nothing = not self.shape.gives and not self.shape.names
        return nothing and bool(self.model.routes[self.shape.route]["empty"]) and any(map(self.required, self.shape.params))

    @cached_property
    def walk(self) -> Tuple[Dict[str, List[int]], bool, bool]:
        """(what each parameter got by position, a value has no parameter left, a spread of unknown length
        stands where no parameter takes many). Which parameters such a spread fills is not known, so the
        walk ends there."""
        open_ = [p for p in self.shape.params if self.has(p, "position")]
        filled: Dict[str, List[int]] = {}
        value, surplus = 1, False
        for g in self.shape.gives:
            count = self.model.gives[g]["count"]
            if count is None and not (open_ and self.has(open_[0], "many")):
                return filled, surplus, True
            for _ in range(SPREAD if count is None else int(count)):
                if not open_:
                    surplus = True
                    continue
                filled.setdefault(open_[0].name, []).append(value)
                value += 1
                if not self.has(open_[0], "many"):
                    open_.pop(0)
        return filled, surplus, False

    def named(self, name: str) -> Optional[Param]:
        return next((p for p in self.shape.params if p.name == name), None)

    @property
    def miscounted(self) -> bool:
        """Fewer arguments than required parameters, or more than parameters. A spread of unknown length may be of
        any: with it there are never too few. A name written twice is one argument: a mistake of the list itself, as in python
        (a SyntaxError), and no sentence counts it."""
        params = self.shape.params
        counts = [self.model.gives[g]["count"] for g in self.shape.gives] + [1] * len(set(self.shape.names))
        least = sum(int(n or 0) for n in counts)
        few = None not in counts and least < len([p for p in params if self.required(p)]) and not self.empty
        return few or least > len(params) and not any(self.has(p, "many") for p in params)

    def required(self, p: Param) -> bool:
        return not p.optional and not self.has(p, "many")

    @property
    def surplus(self) -> bool:
        """A value is passed by position and no parameter is left that a position may fill."""
        return self.walk[1]

    @property
    def uncounted(self) -> bool:
        """A spread whose length is not known stands where no parameter takes many."""
        return self.walk[2]

    @property
    def nameless(self) -> bool:
        """A keyword names no parameter."""
        return any(self.named(n) is None for n in self.shape.names)

    @property
    def barred(self) -> bool:
        """A keyword names a parameter that no keyword may fill."""
        return any(p is not None and not self.has(p, "keyword") for p in map(self.named, self.shape.names))

    @property
    def twice(self) -> bool:
        """A parameter a keyword may fill is filled by two arguments."""
        return any(n in self.walk[0] and self.has(p, "keyword")
                   for n in self.shape.names if (p := self.named(n)) is not None)  # fmt: skip

    @property
    def repeated(self) -> bool:
        """One name is written twice."""
        return len(set(self.shape.names)) < len(self.shape.names)

    @property
    def missing(self) -> bool:
        """A required parameter got nothing (behind a spread of unknown length, one a position cannot fill)."""
        return not self.empty and any(
            self.required(p) and p.name not in self.walk[0] and p.name not in self.shape.names
            and not (self.uncounted and self.has(p, "position")) for p in self.shape.params)  # fmt: skip

    @property
    def wrong(self) -> bool:
        return self.surplus or self.uncounted or self.nameless or self.barred or self.twice or self.repeated or self.missing

    @property
    def bound(self) -> Tuple[object, ...]:
        """What each parameter holds: its value, its default, or the list of a `*rest`."""
        out: List[object] = []
        for p in self.shape.params:
            got = [BY_NAME[p.name]] if p.name in self.shape.names else self.walk[0].get(p.name, [])
            out.append(tuple(got) if self.has(p, "many") else got[0] if got else DEFAULTS[p.name])
        return tuple(out)


DOC = "docs/language_specification/"
OR = DOC + "overload_resolution.md"
FP = DOC + "function_parameters.md"
FA = DOC + "flexible_arguments.md"
FV = DOC + "function_variadic_arguments.md"
SO = DOC + "spread_operator.md"
MEASURED = "no sentence; measured"
COUNT, UNKNOWN, BARRED, TWICE, OPEN = "SPY0224", "SPY0234", "SPY0370", "SPY0235", "SPY0357"


# --------------------------------------------------------------------------------------------
# Claims. A guard reads the facts, never the name of a kind, an argument or a route.
# --------------------------------------------------------------------------------------------
BIND = ("bind",)
CLAIMS: List[Claim] = [
    Claim("arguments-fill-parameters", "A3",
          f"{FP}: positional arguments first, then named, in any order; {OR}: every keyword argument is bound to the "
          f"parameter it names; {FV}: `*rest` takes what is left, or nothing; {SO}: a tuple is expanded to its items",
          BIND, lambda s, f: not f.wrong and not f.empty, lambda s, f: run(*f.bound)),
    Claim("a-struct-may-be-made-of-nothing", "A1",
          f"{DOC}structs.md: `v2 = Vector()`, the implicit parameterless constructor still exists beside an explicit one; "
          "the owner, 2027-01-01: where every parameter has a default, the written one runs",
          BIND, lambda s, f: f.empty, lambda s, f: run()),
    Claim("the-count-is-checked-first", "A2",
          f"{OR}: a call is arity-applicable when required <= argCount <= total, and the arity check runs before binding "
          "(SPY0224 for a single candidate)",
          BIND, lambda s, f: f.miscounted, lambda s, f: refuse(COUNT)),
    Claim("no-place-left", "A2",
          f"{FA}: `configure(\"localhost\")` is an error, `host` is keyword-only; the code: {MEASURED}",
          BIND, lambda s, f: f.surplus, lambda s, f: refuse(COUNT)),
    Claim("required-is-given", "A2", f"{FP}: a required parameter must be provided by the caller; the code: {MEASURED}",
          BIND, lambda s, f: f.missing, lambda s, f: refuse(COUNT)),
    Claim("keyword-names-a-parameter", "A2", f"{OR}: no candidate declares a parameter of that name: SPY0234",
          BIND, lambda s, f: f.nameless, lambda s, f: refuse(UNKNOWN)),
    Claim("positional-only", "A2", f"{FA}: `set_position(x=10, y=20)` is an error, `x` is positional-only (SPY0370)",
          BIND, lambda s, f: f.barred, lambda s, f: refuse(BARRED)),
    Claim("filled-once", "A2", f"{FP}: a parameter cannot be specified both positionally and by name; {OR}: SPY0235",
          BIND, lambda s, f: f.twice, lambda s, f: refuse(TWICE)),
    Claim("a-keyword-is-written-once", "A3",
          f"{MEASURED}: a keyword is written twice; python refuses it too, as a SyntaxError",
          BIND, lambda s, f: f.repeated, lambda s, f: refuse(TWICE), unwritten=True),
    Claim("a-list-has-no-length", "A2",
          f"{OR} names a check of a \"spread-into-non-variadic\", and its code is measured. A fixed parameter before "
          "`*rest` does not take from a list either: the owner, 2027-01-01 (item 27)",
          BIND, lambda s, f: f.uncounted, lambda s, f: refuse(OPEN), unwritten=True),
]  # fmt: skip
RESOLUTIONS: List[Resolution] = [
    Resolution(loser, ("the-count-is-checked-first",), "text",
               f"{OR}: \"a call that passes more arguments than any candidate declares reports the arity failure ... rather "
               "than a keyword code, even when a keyword is also unbindable\"")
    for loser in ("keyword-names-a-parameter", "positional-only", "filled-once")
]  # fmt: skip
BASE = Model(KINDS, GIVES, ROUTES, tuple(CLAIMS), tuple(RESOLUTIONS))


def facts(s: Shape, model: Model = BASE) -> Facts:
    return Facts(s, model)


@dataclass
class Judgement:
    fired: List[Tuple[Claim, Verdict]]
    facts: Facts

    @property
    def status(self) -> str:
        """Two refusals never clash: a call can be wrong twice, and the compiler reports the one it reaches first."""
        return {0: "gap", 1: "derived"}.get(len({v[0] for _, v in self.fired}), "clash")

    @property
    def codes(self) -> Tuple[str, ...]:
        return tuple(dict.fromkeys(str(v[1]) for _, v in self.fired if v[0] == "refuse"))


def judge(s: Shape, stage: str = "today", model: Model = BASE) -> Judgement:
    f = facts(s, model)
    return Judgement(fire(model.claims, stage, "bind", s, f, model.resolutions), f)


def shown(bound: Tuple[object, ...]) -> str:
    return " ".join(f"[{', '.join(map(str, v))}]" if isinstance(v, tuple) else str(v) for v in bound) or "none"


def ran(f: Facts) -> str:
    """What a call that is right prints."""
    return "runs:" + ("" if f.empty else shown(f.bound) + "\n")


def predict(j: Judgement) -> Tuple[str, ...]:
    """The observations a derived judgement allows: what a run prints, or a refusal by any of the codes."""
    return tuple(f"refused:{c}" for c in j.codes) or (ran(j.facts),)


def probe(s: Shape) -> None:
    """No shape asks the compiler a second question."""
