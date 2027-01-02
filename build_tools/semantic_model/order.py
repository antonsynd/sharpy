"""Piece 7 of the semantic model, slice 4: the order a call evaluates its arguments in.

expressions.md says what runs before what: an expression before the one to its right, the arguments of a call before
the call, a default after the arguments. So the model is not one claim for each answer, as in the other slices, but
one for each pair of things that happen: a sentence says that one is before the other. An order that the sentences
do not settle is then a gap, found by counting, and two that disagree are a clash.

    ARGS      what an argument does when it is evaluated, and what taking the items of a spread does.
    ROUTES    the callees: whether the callee is itself an expression with an effect, and whether it is there.
    CLAIMS    one record per sentence, a guard over the facts and the pairs it puts in order.

A shape is a route, a parameter list and the arguments as they are written. Only right calls are asked: which
argument fills which parameter is slice 1 (calls.py), and the facts here place the values by its rules. CPython and
Roslyn evaluate the same program. What the compiler does instead is in order_today.py.
"""

from __future__ import annotations

import itertools
import re
from dataclasses import dataclass, field
from functools import cached_property, lru_cache
from typing import Callable, Dict, FrozenSet, Iterator, List, Mapping, Optional, Set, Tuple

from . import calls
from .binding import Claim, Verdict, fire
from .calls import BY_NAME, Param
from .csharp import _ind

PYTHON = True

# --------------------------------------------------------------------------------------------
# Definitions: an argument, `#` for its label and `@` for its value.
#
#   call    what evaluating it does, in this order
#   take    what taking the items of a spread does
#   gives   how it fills parameters (calls.GIVES)
#
# The effects: `say` prints the label, `read` takes the value of the variable `x`, `write` gives `x` its value,
# `raise` ends the program, `grow` appends to the list `l`, `list` takes the items `l` has, `each` prints a line for
# each item. `say` and `step` are one row written twice: the second needs statements in C#, and the claim is that it
# changes nothing. So are `set` and `set-step`.
# --------------------------------------------------------------------------------------------
ARGS: Dict[str, Dict[str, object]] = {
    "say": {"call": ("say",), "take": (), "gives": "v"},
    "step": {"call": ("say",), "take": (), "gives": "v"},
    "read": {"call": ("read",), "take": (), "gives": "v"},
    "set": {"call": ("say", "write"), "take": (), "gives": "v"},
    "set-step": {"call": ("say", "write"), "take": (), "gives": "v"},
    "boom": {"call": ("say", "raise"), "take": (), "gives": "v"},
    "grow": {"call": ("say", "grow"), "take": (), "gives": "v"},
    "pair": {"call": ("say",), "take": (), "gives": "*t"},
    "two": {"call": ("say",), "take": (), "gives": "*l"},
    "gen": {"call": (), "take": ("each",), "gives": "*l"},
    "held": {"call": (), "take": ("list",), "gives": "*l"},
}
TEXT = {
    "say": 't("#", @)', "step": '[t("#", @) for _ in [0]][0]', "read": "x", "set": '(x := t("#", @))',
    "set-step": 'keep((x := t("#", @)), [*[@]])', "boom": 'boom("#")', "grow": 'grow("#", @, l)',
    "pair": '*pair("#", @)', "two": '*two("#", @)', "gen": '*gen("#", @)', "held": "*l",
}  # fmt: skip
X, L, GROWN = 50, (60, 61), 62  # `x` and `l` before the call, and what `grow` appends

# --------------------------------------------------------------------------------------------
# Definitions: what is called.
#
#   says    the callee is an expression that prints `o`: `o().m(...)`
#   there   it has a value. Where it has none, `o()?.m(...)` calls nothing
#   ours    the program defines it: it prints `body` and its parameters, where `print` prints what it gets
# --------------------------------------------------------------------------------------------
ROUTES: Dict[str, Dict[str, bool]] = {
    **{r: {"says": False, "there": True, "ours": True} for r in ("function", "nested", "self", "static", "constructor",
                                                                 "super", "super-init", "pipe")},
    "print": {"says": False, "there": True, "ours": False},
    **{r: {"says": True, "there": True, "ours": True} for r in ("method", "value", "call", "maybe")},
    "gone": {"says": True, "there": False, "ours": True},
}  # fmt: skip

LEFT_OUT: Dict[str, str] = {
    "a parameter before `/`, and the codes of a wrong call": "slice 1, calls.py: a position fills it as it fills a plain one",
    "the operands of an operator, a display, an index, a slice, an f-string": "expressions of their own, which the "
    "compiler's operand-order tests hold (#1739, #2645); `and`, `or` and `??` (#2686)",
    "an argument that may not be evaluated at all: a conditional expression, a lambda": "piece 5 and piece 3",
    "the other expressions that need statements in C#": "a spread in a display, `?`, a nested comprehension: `step` stands "
    "for them",
    "what is between the arguments and the body of an `__init__`": "the field defaults, piece 3",
    "a callee that an argument rebinds": "`o.m((o := other), 1)`: the callee is a name read first, as `read` is",
    "`out` and `ref` arguments, `await`, a decorator": "no python twin",
    "a CLR member and a builtin but `print`": "the arguments go the same way as a function's without markers",
    "a spread in a call that is piped into": "slice 1 asks no pipe; random ones are refused, or lose a value",
    "a spread into a function value": "one right call is left, of a tuple; slice 1 has no function value",
    "a default that is evaluated at each call, in `super().m(...)`": "the override has to repeat it, and runs its own first",
    "a pipe into a method of an expression with an effect": "`x |> o().m(y)`: left to right `x` is first, and pipe_operator.md "
    "lowers it to a call with `o()` first; no sentence decides",
    "a pipe into a lambda": "a rewriting of its own (#2995)",
}


@dataclass(frozen=True)
class Arg:
    does: str  # a row of ARGS
    name: str = ""  # the keyword, "" for none


@dataclass(frozen=True)
class Shape:
    route: str
    params: Tuple[Param, ...]
    args: Tuple[Arg, ...]
    late: Tuple[str, ...] = ()  # the parameters whose default is an expression with an effect

    def key(self) -> str:
        names = calls.signature(self.params, short=True).split(", ")
        sig = ", ".join(n + ">" if n.rstrip("=") in self.late else n for n in names)
        return f"{self.route} ({sig}) <- ({', '.join((a.name and a.name + '=') + a.does for a in self.args)})"


def label(i: int, a: Arg) -> str:
    return a.name or str(i + 1)


def value(i: int, a: Arg) -> int:
    return BY_NAME[a.name] if a.name else i + 1


def items(i: int) -> Tuple[int, int]:
    """What a spread in the place `i` gives."""
    return 10 * (i + 1) + 100, 10 * (i + 1) + 101


# The callees slice 1 has not, and the one of its own that the compiler lowers each as.
SLICE_1 = {"maybe": "method", "gone": "method", "pipe": "function", "value": "function", "print": "function"}


@lru_cache(maxsize=None)
def bound_call(s: Shape, without: int = 0) -> calls.Shape:
    """The call as slice 1 has it; `without` the first arguments, where the compiler loses them."""
    args = s.args[without:]
    return calls.Shape(SLICE_1.get(s.route, s.route), s.params, tuple(str(ARGS[a.does]["gives"]) for a in args if not a.name),
                       tuple(a.name for a in args if a.name))  # fmt: skip


@lru_cache(maxsize=None)
def right(s: calls.Shape) -> bool:
    return not calls.facts(s).wrong


# The values two arguments are asked with: where one of them could show, or change, what the other does.
PAIRS = (*itertools.product(("say", "step"), repeat=2),
         *(p for two in (("say", "boom"), ("step", "boom"), ("read", "set"), ("read", "set-step"))
           for p in (two, two[::-1])))  # fmt: skip
TRIPLES = (("say",) * 3, ("step", "say", "say"), ("say", "step", "say"), ("say", "say", "step"), ("step",) * 3,
           ("read", "set-step", "say"), ("say", "read", "set-step"))  # fmt: skip
FORMS = {0: ((),), 1: (("say",), ("step",), ("read",), ("set",), ("set-step",), ("boom",), ("grow",)), 2: PAIRS, 3: TRIPLES}
SPREADS = tuple(a for a, row in ARGS.items() if row["gives"] != "v")


def _with(*effects: str) -> Set[str]:
    return {a for a, row in ARGS.items() if set(effects) & {*row["call"], *row["take"]}}  # type: ignore[misc]


USE_X, USE_L = _with("read", "write"), _with("grow", "list")  # what needs the variable `x`, and the list `l`


def _ways(params: Tuple[Param, ...], longest: int) -> Iterator[Tuple[int, Tuple[str, ...]]]:
    """The calls with values alone: how many by position, and the keywords in each order."""
    names = [p.name for p in params if p.kind != "rest"]
    for n in range(longest + 1):
        for k in range(min(len(names), longest - n) + 1):
            for keys in itertools.permutations(names, k):
                yield n, keys


def _filled(n: int, keys: Tuple[str, ...], forms: Tuple[str, ...]) -> Tuple[Arg, ...]:
    return tuple(Arg(f, "" if i < n else keys[i - n]) for i, f in enumerate(forms))


def _spread_ways(params: Tuple[Param, ...], others: Tuple[str, ...]) -> Iterator[Tuple[Arg, ...]]:
    """The calls with one spread: alone, and beside one other argument, by position or by name."""
    names = [p.name for p in params if p.kind != "rest"]
    for spread in SPREADS:
        yield (Arg(spread),)
        for f in others:
            yield from ((Arg(spread), Arg(f)), (Arg(f), Arg(spread)), *((Arg(spread), Arg(f, n)) for n in names))


def _kept(s: Shape) -> bool:
    """What the route can be asked."""
    does = {a.does for a in s.args}
    if s.late and s.route in ("value", "print", "super"):  # two have no default to write; `super`: LEFT_OUT
        return False
    if s.route == "value":  # a delegate's parameters have no names (SPY0279, calls.LEFT_OUT)
        return not any(a.name for a in s.args) and not does & set(SPREADS)
    if s.route == "pipe":  # something is piped, and no spread (LEFT_OUT)
        return bool(s.args) and not s.args[0].name and not does & set(SPREADS)
    if s.route == "super-init":  # nothing may stand before the call (SPY0292)
        return not does & (USE_X | USE_L)
    return True


def _plain(*names: str, rest: bool = False) -> Tuple[Param, ...]:
    return tuple([*(Param("plain", n) for n in names), *([Param("rest", "rest")] if rest else [])])


KEYWORD = (Param("plain", "a"), Param("named", "b"))
BETWEEN = (Param("plain", "a"), Param("plain", "b", True), Param("named", "c"))
LATE = ((Param("plain", "a"), Param("plain", "b", True)), (Param("plain", "a"), Param("named", "b", True)))
USUAL = (_plain("a", "b"), _plain("a", rest=True), KEYWORD, BETWEEN)
FEW: Dict[str, Tuple[Tuple[Param, ...], ...]] = {
    "pipe": (*USUAL, _plain(rest=True), (Param("rest", "rest"), Param("named", "b"))),
    "value": (_plain("a", "b"),),  # a function type has no names, no defaults and no markers
    "print": (_plain(rest=True),),
}


def shapes() -> Iterator[Shape]:
    seen = set()
    for s in _shapes():
        if s not in seen and _kept(s) and right(bound_call(s)):
            seen.add(s)
            yield s


def _shapes() -> Iterator[Shape]:
    small = [p for n in (0, 1, 2) for p in calls.parameter_lists(n, kinds=("plain", "named"))]
    three = list(calls.parameter_lists(3, False, ("plain", "named")))
    for params in [*small, *three]:
        for n, keys in _ways(params, 3):
            yield from (Shape("function", params, _filled(n, keys, forms)) for forms in FORMS[n + len(keys)])
    for params in small:
        for args in _spread_ways(params, ("say", "step", "grow", "boom")):
            yield Shape("function", params, args)
    for route in ROUTES:
        if route == "function":
            continue
        for params in FEW.get(route, USUAL):
            for n, keys in _ways(params, 3):
                yield from (Shape(route, params, _filled(n, keys, forms)) for forms in FORMS[n + len(keys)])
            for args in _spread_ways(params, ("say", "step", "grow")):
                yield Shape(route, params, args)
    for route in ROUTES:
        for params in small if route == "function" else LATE:
            optional = [p.name for p in params if p.optional]
            for late in (c for k in range(1, len(optional) + 1) for c in itertools.combinations(optional, k)):
                for n, keys in _ways(params, 2):
                    for forms in itertools.product(("say", "step"), repeat=n + len(keys)):
                        yield Shape(route, params, _filled(n, keys, forms), late)
                for args in _spread_ways(params, ("say", "step")):
                    yield Shape(route, params, args, late)


# --------------------------------------------------------------------------------------------
# The program a shape is.
# --------------------------------------------------------------------------------------------
HELPERS = {
    "t": ["def t(n: str, v: int) -> int:", "    print(n)", "    return v"],
    "keep": ["def keep(v: int, l: list[int]) -> int:", "    return v"],
    "boom": ["def boom(n: str) -> int:", "    print(n)", "    raise ValueError(n)"],
    "grow": ["def grow(n: str, v: int, l: list[int]) -> int:", "    print(n)", f"    l.append({GROWN})", "    return v"],
    "pair": ["def pair(n: str, v: int) -> tuple[int, int]:", "    print(n)", "    return (v, v + 1)"],
    "two": ["def two(n: str, v: int) -> list[int]:", "    print(n)", "    return [v, v + 1]"],
    "gen": ["def gen(n: str, v: int) -> int:", '    print(n + "a")', "    yield v", '    print(n + "b")', "    yield v + 1"],
}


def written(i: int, a: Arg) -> str:
    what = items(i)[0] if a.does in SPREADS else value(i, a)
    return (a.name and a.name + "=") + TEXT[a.does].replace("#", label(i, a)).replace("@", str(what))


def signature(s: Shape, py: bool) -> str:
    """The parameter list; a default with an effect is `=>`. Python has none: its twin is the usual `None` and a test."""
    out = calls.signature(s.params)
    for name in s.late:
        constant = f"{name}: int = {calls.DEFAULTS[name]}"
        out = out.replace(constant, f"{name}=None" if py else f'{name}: int => t("{name}=", {calls.DEFAULTS[name]})')
    return out


def render(s: Shape, py: bool = False) -> str:
    sig, args = signature(s, py), [written(i, a) for i, a in enumerate(s.args)]
    shown = ['"body"', *("[v for v in rest]" if p.kind == "rest" else p.name for p in s.params)]
    by = [f"{n} = t(\"{n}=\", {calls.DEFAULTS[n]}) if {n} is None else {n}" for n in s.late if py]
    by.append(f"print({', '.join(shown)})")
    does = {a.does for a in s.args}
    local = [f"x: int = {X}"] * bool(does & USE_X)
    local += [f"l: list[int] = [{L[0]}, {L[1]}]"] * bool(does & USE_L)

    def define(name: str, this: bool = True, init: bool = False) -> List[str]:
        head = f"def {name}({', '.join(x for x in ('self' if this else '', sig) if x)}) -> {'None' if init else 'int'}:"
        return [head, *_ind([*by, *([] if init else ["return 0"])])]

    def marked(name: str, lines: List[str]) -> List[str]:
        return lines if py else ["@" + name, *lines]

    def callee(kind: str, gives: str) -> List[str]:
        return [f"def o(){'' if py else f' -> {kind}'}:", '    print("o")', f"    return {gives}"]

    joined, before, inner, r = ", ".join(args), [], [], s.route
    if r == "function":
        before, main = define("f", False), [f"f({joined})"]
    elif r == "nested":
        inner, main = define("f", False), [f"f({joined})"]
    elif r == "print":
        main = [f"print({joined})"]
    elif r == "pipe":
        before = define("f", False)
        main = [f"f({joined})" if py else f"{args[0]} |> f({', '.join(args[1:])})"]
    elif r == "value":
        kind = f"({', '.join('int' for _ in s.params)}) -> int"
        before, main = [*define("f", False), *callee(kind, "f")], [f"o()({joined})"]
    elif r == "method":
        before, main = ["class C:", *_ind(define("m")), *callee("C", "C()")], [f"o().m({joined})"]
    elif r in ("maybe", "gone"):
        before = ["class C:", *_ind(define("m")), *callee("C | None", "C()" if r == "maybe" else "None")]
        main = [f"c.m({joined}) if (c := o()) is not None else None" if py else f"o()?.m({joined})"]
    elif r == "call":
        before, main = ["class C:", *_ind(define("__call__")), *callee("C", "C()")], [f"o()({joined})"]
    elif r == "static":
        before = ["class C:", "    @staticmethod" if py else "    @static", *_ind(define("m", False))]
        main = [f"C.m({joined})"]
    elif r == "constructor":
        before, main = ["class C:", *_ind(define("__init__", init=True))], [f"C({joined})"]
    elif r == "self":
        go = ["def go(self) -> None:", *_ind([*local, f"self.m({joined})"])]
        before, main, local = ["class C:", *_ind([*define("m"), *go])], ["C().go()"], []
    elif r == "super":
        over = [define("m")[0], *_ind([*local, f"return super().m({joined})"])]
        before = ["class B:", *_ind(marked("virtual", define("m"))), "class C(B):", *_ind(marked("override", over))]
        main, local = [f"C().m({calls.least(s.params)})"], []
    elif r == "super-init":
        before = ["class B:", *_ind(define("__init__", init=True)), "class C(B):"]
        before += _ind(["def __init__(self) -> None:", f"    super().__init__({joined})"])
        main = ["C()"]
    if "boom" in does:
        main = ["try:", *_ind(main), "except ValueError as e:", '    print("caught")']
    text = "\n".join([*before, "def main() -> None:", *_ind([*inner, *local, *main])])
    called = set(re.findall(r"\w+(?=\()", text))
    used = [line for name, lines in HELPERS.items() if name in called for line in lines]
    return "\n".join([*used, text, *(["main()"] if py else [])]) + "\n"


CS_TEXT = {"say": 'T("#", @)', "read": "x", "set": '(x = T("#", @))', "boom": 'Boom("#")'}
CS_ROUTES = {  # the callee, and what `O()` gives
    "function": ("F", "null"), "method": ("O().M", "new C()"), "value": ("O()", "F"), "constructor": ("new C", "null"),
    "maybe": ("O()?.M", "new C()"), "gone": ("O()?.M", "null"),
}  # fmt: skip


def no_csharp(s: Shape) -> Optional[str]:
    """None where C# evaluates the same call; else why not. A parameter after `*` is a plain one there."""
    if s.route not in CS_ROUTES:
        return "C# is asked of six callees"
    if s.late:
        return "a C# default is a constant"
    if any(a.does not in CS_TEXT for a in s.args):
        return "the argument has no C# expression of its own"
    kinds, optional = {p.kind for p in s.params}, [p.optional for p in s.params if p.kind != "rest"]
    if optional != sorted(optional) or {"rest", "named"} <= kinds:
        return "a C# signature has another order"
    if any(a.name for a in s.args) and filled(bound_call(s)).get("rest"):
        return "C# takes nothing for `params` beside a name"
    return None


def render_cs(s: Shape) -> str:
    sig = calls.csharp_signature(s.params)
    shown = "".join(' + " [" + string.Join(", ", rest) + "]"' if p.kind == "rest" else f' + " " + {p.name}' for p in s.params)
    args = ", ".join((a.name and a.name + ": ") + CS_TEXT[a.does].replace("#", label(i, a)).replace("@", str(value(i, a)))
                     for i, a in enumerate(s.args))  # fmt: skip
    body = f'{{ Console.WriteLine("body"{shown}); return 0; }}'
    callee, gives = CS_ROUTES[s.route]
    kind = f"Func<{', '.join(['int'] * (len(s.params) + 1))}>" if s.route == "value" else "C"
    host = f"class C {{ public int M({sig}) {body} }}"
    if s.route == "constructor":
        host = f'class C {{ public C({sig}) {{ Console.WriteLine("body"{shown}); }} }}'
    return (
        f"using System;\n{host}\nstatic class P {{\n"
        "  static int T(string n, int v) { Console.WriteLine(n); return v; }\n"
        "  static int Boom(string n) { Console.WriteLine(n); throw new ArgumentException(n); }\n"
        f"  static int F({sig}) {body}\n"
        f'  static {kind} O() {{ Console.WriteLine("o"); return {gives}; }}\n'
        f"  static void Main() {{ int x = {X}; try {{ {callee}({args}); }} "
        'catch (ArgumentException) { Console.WriteLine("caught"); } }\n}\n'
    )


# --------------------------------------------------------------------------------------------
# Facts: what happens in a call. An event is a kind and a place: the callee, the evaluation of an argument, the taking
# of its items, a default, the body.
# --------------------------------------------------------------------------------------------
Event = Tuple[str, int]
Pairs = FrozenSet[Tuple[Event, Event]]
CALLEE, BODY = ("callee", 0), ("body", 0)


@dataclass(frozen=True)
class Model:
    args: Mapping[str, Mapping[str, object]]
    routes: Mapping[str, Mapping[str, object]]
    claims: Tuple[Claim, ...] = ()


@dataclass
class Facts:
    shape: Shape
    model: Model = field(repr=False)

    def has(self, prop: str) -> bool:
        return bool(self.model.routes[self.shape.route][prop])

    def spread(self, i: int) -> bool:
        return self.model.args[self.shape.args[i].does]["gives"] != "v"

    @property
    def called(self) -> bool:
        return self.has("there")

    @cached_property
    def evaluated(self) -> List[Event]:
        return [("arg", i) for i in range(len(self.shape.args))]

    @cached_property
    def taken(self) -> List[Event]:
        return [("items", i) for i in range(len(self.shape.args)) if self.spread(i)]

    @cached_property
    def written(self) -> List[Event]:
        """The evaluation of each argument, and the taking of its items where it stands."""
        return sorted([*self.evaluated, *self.taken], key=lambda e: e[1])

    @cached_property
    def defaults(self) -> List[Event]:
        """The defaults with an effect whose parameter got nothing."""
        if not self.shape.late:
            return []
        given = {a.name for a in self.shape.args} | set(calls.facts(bound_call(self.shape)).walk[0])
        return [("default", i) for i, p in enumerate(self.shape.params) if p.name in self.shape.late and p.name not in given]

    @property
    def events(self) -> List[Event]:
        """All that may happen, in no order."""
        return [*([CALLEE] if self.has("says") else []), *self.written, *self.defaults, BODY]


def chain(*events: Event) -> Pairs:
    return frozenset(zip(events, events[1:]))


def before(pairs: Pairs) -> Verdict:
    return ("before", pairs)  # type: ignore[return-value]


DOC = "docs/language_specification/"
EX = DOC + "expressions.md"
CALL = ("call",)
CLAIMS: List[Claim] = [
    Claim("the-callee-is-first", "A3", f"{EX}: expressions are evaluated left-to-right; `o()` is left of the arguments",
          CALL, lambda s, f: f.has("says"), lambda s, f: before(frozenset((CALLEE, e) for e in f.events if e != CALLEE))),
    Claim("arguments-left-to-right", "A3",
          f"{EX}: function arguments evaluated left-to-right before call; so as written, keywords too",
          CALL, lambda s, f: len(f.evaluated) > 1, lambda s, f: before(chain(*f.evaluated))),
    Claim("before-the-call", "A3", f"{EX}: `func(first(), second(), third())`, then func() called",
          CALL, lambda s, f: True,
          lambda s, f: before(frozenset((e, BODY) for e in f.written))),
    Claim("items-are-taken-at-their-place", "A3",
          f"{EX}: the items of a spread argument are taken where the spread stands",
          CALL, lambda s, f: bool(f.taken),
          lambda s, f: before(chain(*f.written))),
    Claim("a-default-after-the-arguments", "A3",
          f"{EX}: a default that is evaluated at each call runs after all the arguments and before the body; several in the "
          "order of the parameters",
          CALL, lambda s, f: bool(f.defaults),
          lambda s, f: before(chain(*f.defaults, BODY) | {(e, d) for e in f.written for d in f.defaults})),
    Claim("nothing-is-called", "A3",
          f"{EX}: short-circuit operators, `?.` among them, stop early: where `o()` is None, no argument is evaluated",
          CALL, lambda s, f: not f.called, lambda s, f: ("only", frozenset({CALLEE}))),
]  # fmt: skip
BASE = Model(ARGS, ROUTES, tuple(CLAIMS))


def facts(s: Shape, model: Model = BASE) -> Facts:
    return Facts(s, model)


@dataclass
class Judgement:
    fired: List[Tuple[Claim, Verdict]]
    facts: Facts

    @cached_property
    def happens(self) -> List[Event]:
        """The events that are left once a claim says that only these happen."""
        kept = [v[1] for _, v in self.fired if v[0] == "only"]
        return [e for e in self.facts.events if all(e in only for only in kept)]

    @cached_property
    def orders(self) -> List[Tuple[Event, ...]]:
        """The orders the claims allow, two at most: none is a clash, two a gap."""
        if len({v[1] for _, v in self.fired if v[0] == "only"}) > 1:
            return []
        needs: Dict[Event, Set[Event]] = {e: set() for e in self.happens}
        for a, b in (p for _, v in self.fired if v[0] == "before" for p in v[1]):
            needs.setdefault(b, set()).add(a)

        def after(done: Tuple[Event, ...], left: List[Event]) -> Iterator[Tuple[Event, ...]]:
            if not left:
                yield done
            for e in left:
                if needs[e].isdisjoint(left):
                    yield from after((*done, e), [x for x in left if x != e])

        return list(itertools.islice(after((), sorted(self.happens)), 2))

    @property
    def status(self) -> str:
        return {0: "clash", 1: "derived"}.get(len(self.orders), "gap")


def judge(s: Shape, stage: str = "today", model: Model = BASE) -> Judgement:
    f = facts(s, model)
    return Judgement(fire(model.claims, stage, "call", s, f), f)


# --------------------------------------------------------------------------------------------
# What an order prints: the events run one after another over `x` and `l`.
# --------------------------------------------------------------------------------------------
@lru_cache(maxsize=None)
def places(s: Shape, without: int = 0) -> Dict[int, Tuple[int, int]]:
    """The argument each of slice 1's values stands for, and which of its items."""
    out = {BY_NAME[a.name]: (i, 0) for i, a in enumerate(s.args) if a.name}
    unnamed = [i for i, a in enumerate(s.args) if not a.name and i >= without]
    for i, (_, values) in zip(unnamed, calls.passed(bound_call(s, without))):
        out.update({v: (i, nth) for nth, v in enumerate(values)})
    return out


@lru_cache(maxsize=None)
def filled(s: calls.Shape) -> Dict[str, object]:
    """What each parameter gets."""
    return dict(zip((p.name for p in s.params), calls.facts(s).bound))


def body(f: Facts, fills: Mapping[str, object], got: Dict[int, List[int]], default: Dict[str, int], without: int = 0) -> str:
    """What the callee prints, where its parameters get these values of slice 1."""
    s, place = f.shape, places(f.shape, without)

    def real(v: int) -> List[int]:
        """What slice 1's value `v` is here: an item of its argument, and of `l` as many as it has by then."""
        if v < 0:
            return [v]
        i, nth = place[v]
        if s.args[i].does == "held":
            return got[i] if nth == 0 else []
        return got[i][nth : nth + 1]

    out: List[str] = []
    for p in s.params:
        v = fills[p.name]
        if p.kind != "rest":
            out.append(str(default.get(p.name, real(v)[0])))  # type: ignore[arg-type]
            continue
        many = [x for one in v for x in real(one)]  # type: ignore[attr-defined]
        out.append(str(many) if f.has("ours") else " ".join(map(str, many)))
    return " ".join([*(["body"] if f.has("ours") else []), *out])


def run(f: Facts, order: Tuple[Event, ...], prints: Optional[Callable[..., str]] = None) -> str:
    """What is printed; `prints` says what the callee does with the values, where that is not the model's."""
    s, out = f.shape, []  # type: ignore[var-annotated]
    x, held = X, list(L)
    got: Dict[int, List[int]] = {}
    default: Dict[str, int] = {}
    for kind, i in order:
        if kind == "callee":
            out.append("o")
        elif kind == "default":
            name = s.params[i].name
            out.append(name + "=")
            default[name] = calls.DEFAULTS[name]
        elif kind == "body":
            out.append(prints(got, default) if prints else body(f, filled(bound_call(s)), got, default))
        else:
            a = s.args[i]
            says = label(i, a)
            if kind == "arg":
                got[i] = list(items(i)) if f.spread(i) else [value(i, a)]
            for effect in f.model.args[a.does]["call" if kind == "arg" else "take"]:  # type: ignore[attr-defined]
                if effect == "say":
                    out.append(says)
                elif effect == "each":
                    out += [says + "a", says + "b"]
                elif effect == "read":
                    got[i] = [x]
                elif effect == "write":
                    x = value(i, a)
                elif effect == "grow":
                    held.append(GROWN)
                elif effect == "list":
                    got[i] = list(held)
                elif effect == "raise":
                    return "runs:" + "\n".join([*out, "caught"]) + "\n"
    return "runs:" + "\n".join(out) + "\n"


def predict(j: Judgement) -> Tuple[str, ...]:
    return tuple(dict.fromkeys(run(j.facts, o) for o in j.orders))


def probe(s: Shape) -> None:
    """No shape asks the compiler a second question."""
