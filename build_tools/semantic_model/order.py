"""Piece 7 of the semantic model, slice 4: the order a call evaluates its arguments in.

expressions.md answers this in two rules: expressions are evaluated left to right, and the arguments of a call
before the call. So the model is not one claim for each answer, as in the other slices, but one for each pair of
things that happen: a sentence says that one is before the other. An order that the sentences do not settle is then
a gap, found by counting, and two that disagree are a clash.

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
from typing import Callable, Dict, FrozenSet, Iterator, List, Mapping, Optional, Tuple

from . import calls
from .binding import RY, Claim, Verdict, fire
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
# --------------------------------------------------------------------------------------------
ROUTES: Dict[str, Dict[str, bool]] = {
    **{r: {"says": False, "there": True} for r in ("function", "nested", "self", "static", "constructor", "super",
                                                   "super-init", "pipe", "print")},
    **{r: {"says": True, "there": True} for r in ("method", "value", "call", "maybe")},
    "gone": {"says": True, "there": False},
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


def bound_call(s: Shape) -> calls.Shape:
    """The call as slice 1 has it."""
    return calls.Shape("function", s.params, tuple(str(ARGS[a.does]["gives"]) for a in s.args if not a.name),
                       tuple(a.name for a in s.args if a.name))  # fmt: skip


@lru_cache(maxsize=None)
def right(s: calls.Shape) -> bool:
    return not calls.facts(s).wrong and not calls.facts(s).miscounted


# The values two arguments are asked with: where one of them could show, or change, what the other does.
PAIRS = (*itertools.product(("say", "step"), repeat=2),
         *(p for two in (("say", "boom"), ("step", "boom"), ("read", "set"), ("read", "set-step"))
           for p in (two, two[::-1])))  # fmt: skip
TRIPLES = (("say",) * 3, ("step", "say", "say"), ("say", "step", "say"), ("say", "say", "step"), ("step",) * 3,
           ("read", "set-step", "say"), ("say", "read", "set-step"))  # fmt: skip
FORMS = {0: ((),), 1: (("say",), ("step",), ("read",), ("set",), ("set-step",), ("boom",), ("grow",)), 2: PAIRS, 3: TRIPLES}
SPREADS = tuple(a for a, row in ARGS.items() if row["gives"] != "v")
WITHOUT_LOCALS = ("say", "step", "boom", "pair", "two", "gen")  # nothing may stand before `super().__init__` (SPY0292)


def _ways(params: Tuple[Param, ...], longest: int) -> Iterator[Tuple[int, Tuple[str, ...]]]:
    """The right calls with values alone: how many by position, and the keywords in each order."""
    names = [p.name for p in params if p.kind != "rest"]
    for n in range(longest + 1):
        for k in range(min(len(names), longest - n) + 1):
            for keys in itertools.permutations(names, k):
                if right(calls.Shape("function", params, ("v",) * n, keys)):
                    yield n, keys


def _filled(n: int, keys: Tuple[str, ...], forms: Tuple[str, ...]) -> Tuple[Arg, ...]:
    return tuple(Arg(f, "" if i < n else keys[i - n]) for i, f in enumerate(forms))


def _spread_ways(params: Tuple[Param, ...], others: Tuple[str, ...]) -> Iterator[Tuple[Arg, ...]]:
    """The right calls with one spread: alone, and beside one other argument, by position or by name."""
    names = [p.name for p in params if p.kind != "rest"]
    for spread in SPREADS:
        yield (Arg(spread),)
        for f in others:
            yield from ((Arg(spread), Arg(f)), (Arg(f), Arg(spread)), *((Arg(spread), Arg(f, n)) for n in names))


def _kept(route: str, args: Tuple[Arg, ...]) -> bool:
    """What the route can be asked: a delegate's parameters have no names (SPY0279, calls.LEFT_OUT)."""
    if route == "value":
        return not any(a.name for a in args)
    return route != "super-init" or {a.does for a in args} <= set(WITHOUT_LOCALS)


def _plain(*names: str, rest: bool = False) -> Tuple[Param, ...]:
    return tuple([*(Param("plain", n) for n in names), *([Param("rest", "rest")] if rest else [])])


KEYWORD = (Param("plain", "a"), Param("named", "b"))
BETWEEN = (Param("plain", "a"), Param("plain", "b", True), Param("named", "c"))
USUAL = (_plain("a", "b"), _plain("a", rest=True), KEYWORD, BETWEEN)
FEW: Dict[str, Tuple[Tuple[Param, ...], ...]] = {
    "pipe": (*USUAL, _plain(rest=True), (Param("rest", "rest"), Param("named", "b"))),
    "value": (_plain("a", "b"),),  # a function type has no names, no defaults and no markers
    "print": (_plain(rest=True),),
}


def shapes() -> Iterator[Shape]:
    seen = set()
    for s in _shapes():
        if s not in seen and _kept(s.route, s.args) and right(bound_call(s)):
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
        lists = FEW.get(route, USUAL)
        for params in lists:
            for n, keys in _ways(params, 3):
                if route == "pipe" and not n:
                    continue
                yield from (Shape(route, params, _filled(n, keys, forms)) for forms in FORMS[n + len(keys)])
            for args in _spread_ways(params, ("say", "step", "grow")):
                if route not in ("pipe", "value"):
                    yield Shape(route, params, args)
    for params in small:
        optional = [p.name for p in params if p.optional]
        for n, keys in _ways(params, 2):
            for late in (c for k in range(1, len(optional) + 1) for c in itertools.combinations(optional, k)):
                for forms in itertools.product(("say", "step"), repeat=n + len(keys)):
                    yield Shape("function", params, _filled(n, keys, forms), late)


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
    shown = ", ".join("[v for v in rest]" if p.kind == "rest" else p.name for p in s.params)
    by = [f"{n} = t(\"{n}=\", {calls.DEFAULTS[n]}) if {n} is None else {n}" for n in s.late if py]
    by.append(f"print({', '.join(x for x in ('\"body\"', shown) if x)})")
    does = {a.does for a in s.args}
    local = [f"x: int = {X}"] * bool(does & {"read", "set", "set-step"})
    local += [f"l: list[int] = [{L[0]}, {L[1]}]"] * bool(does & {"held", "grow"})

    def define(name: str, this: bool = True, init: bool = False) -> List[str]:
        head = f"def {name}({', '.join(x for x in ('self' if this else '', sig) if x)}) -> {'None' if init else 'int'}:"
        return [head, *_ind([*by, *([] if init else ["return 0"])])]

    def marked(name: str, lines: List[str]) -> List[str]:
        return lines if py else ["@" + name, *lines]

    def callee(kind: str, gives: str) -> List[str]:
        return [f"def o(){'' if py else f' -> {kind}'}:", '    print("o")', f"    return {gives}"]

    joined, before, main, r = ", ".join(args), [], [], s.route
    if r == "function":
        before, main = define("f", False), [f"f({joined})"]
    elif r == "nested":
        main = [*define("f", False), f"f({joined})"]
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
        main = [f"(c := o()) is not None and c.m({joined})" if py else f"o()?.m({joined})"]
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
        needs = [p for p in s.params if not p.optional and p.kind != "rest"]
        main, local = [f"C().m({', '.join(f'{p.name}=0' if p.kind == 'named' else '0' for p in needs)})"], []
    elif r == "super-init":
        before = ["class B:", *_ind(define("__init__", init=True)), "class C(B):"]
        before += _ind(["def __init__(self) -> None:", f"    super().__init__({joined})"])
        main = ["C()"]
    if "boom" in does:
        main[-1:] = ["try:", *_ind(main[-1:]), "except ValueError as e:", '    print("caught")']
    at = next(i for i, line in enumerate(main) if not line.startswith(("def ", " ")))
    main[at:at] = local
    text = "\n".join([*before, "def main() -> None:", *_ind(main)])
    used = [line for name, lines in HELPERS.items() if re.search(rf"\b{name}\(", text) for line in lines]
    return "\n".join([*used, text, *(["main()"] if py else [])]) + "\n"


def no_csharp(s: Shape) -> Optional[str]:
    """None where C# evaluates the same call; else why not. A parameter after `*` is a plain one there."""
    if s.route not in ("function", "method", "value", "maybe", "gone", "constructor"):
        return "C# is asked of five callees"
    if s.late:
        return "a C# default is a constant"
    if not {a.does for a in s.args} <= {"say", "read", "set", "boom"}:
        return "the argument has no C# expression of its own"
    fixed = [p for p in s.params if p.kind != "rest"]
    if [p.optional for p in fixed] != sorted(p.optional for p in fixed) or len(fixed) < len(s.params) and any(
            p.kind == "named" for p in fixed):  # fmt: skip
        return "a C# signature has another order"
    if len(fixed) < len(s.params) and any(a.name for a in s.args):
        return "C# takes no `params` beside a name"
    return None


def render_cs(s: Shape) -> str:
    default = {p.name: f" = {calls.DEFAULTS[p.name]}" if p.optional else "" for p in s.params if p.kind != "rest"}
    sig = ", ".join("params int[] rest" if p.kind == "rest" else f"int {p.name}{default[p.name]}" for p in s.params)
    shown = "".join(' + " [" + string.Join(", ", rest) + "]"' if p.kind == "rest" else f' + " " + {p.name}' for p in s.params)
    forms = {"say": 'T("#", @)', "read": "x", "set": '(x = T("#", @))', "boom": 'Boom("#")'}
    args = ", ".join((a.name and a.name + ": ") + forms[a.does].replace("#", label(i, a)).replace("@", str(value(i, a)))
                     for i, a in enumerate(s.args))  # fmt: skip
    body = f'{{ Console.WriteLine("body"{shown}); return 0; }}'
    callee = {"function": "F", "method": "O().M", "value": "O()", "constructor": "new C"}.get(s.route, "O()?.M")
    kind = f"Func<{', '.join(['int'] * (len(s.params) + 1))}>" if s.route == "value" else "C"
    gives = {"value": "F", "method": "new C()", "maybe": "new C()"}.get(s.route, "null")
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

    @property
    def evaluated(self) -> List[Event]:
        return [("arg", i) for i in range(len(self.shape.args))]

    @property
    def taken(self) -> List[Event]:
        return [("items", i) for i in range(len(self.shape.args)) if self.spread(i)]

    @cached_property
    def defaults(self) -> List[Event]:
        """The defaults with an effect whose parameter got nothing."""
        given = {a.name for a in self.shape.args} | set(calls.facts(bound_call(self.shape)).walk[0])
        return [("default", i) for i, p in enumerate(self.shape.params) if p.name in self.shape.late and p.name not in given]

    @property
    def events(self) -> List[Event]:
        """All that may happen, in no order."""
        return [*([CALLEE] if self.has("says") else []), *self.evaluated, *self.taken, *self.defaults, BODY]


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
          lambda s, f: before(frozenset((e, BODY) for e in [*f.evaluated, *f.taken, *f.defaults]))),
    Claim("items-are-taken-at-their-place", "A3",
          "no sentence; python, and a spread in a display: the items of `*xs` are what it has when it is evaluated",
          CALL, lambda s, f: bool(f.taken),
          lambda s, f: before(frozenset(p for _, i in f.taken for p in [
              (("arg", i), ("items", i)), *((("items", i), e) for e in f.evaluated if e[1] > i),
              *((e, ("items", i)) for e in f.evaluated if e[1] < i)])), unwritten=True),
    Claim("a-default-after-the-arguments", "A3",
          f"{RY}: R-RG, evaluated at each call, and it may read earlier parameters; of two defaults no sentence speaks: in the "
          "order of the parameters, as the second may read the first",
          CALL, lambda s, f: bool(f.defaults),
          lambda s, f: before(chain(*f.defaults) | {(e, d) for e in [*f.evaluated, *f.taken] for d in f.defaults}),
          unwritten=True),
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
        pairs = frozenset(p for _, v in self.fired if v[0] == "before" for p in v[1])

        def after(done: Tuple[Event, ...], left: FrozenSet[Event]) -> Iterator[Tuple[Event, ...]]:
            if not left:
                yield done
            for e in sorted(left):
                if not any(b == e and a in left for a, b in pairs):
                    yield from after((*done, e), left - {e})

        return list(itertools.islice(after((), frozenset(self.happens)), 2))

    @property
    def status(self) -> str:
        return {0: "clash", 1: "derived"}.get(len(self.orders), "gap")


def judge(s: Shape, stage: str = "today", model: Model = BASE) -> Judgement:
    f = facts(s, model)
    return Judgement(fire(model.claims, stage, "call", s, f), f)


# --------------------------------------------------------------------------------------------
# What an order prints: the events run one after another over `x` and `l`.
# --------------------------------------------------------------------------------------------
def body(s: Shape, got: Dict[int, List[int]], default: Dict[str, int]) -> str:
    """What the callee prints: the values where slice 1 puts them."""
    by_place = [v for i, a in enumerate(s.args) if not a.name for v in got.get(i, ())]  # the compiler loses one
    by_name = {a.name: got[i][0] for i, a in enumerate(s.args) if a.name}
    if s.route == "print":
        return " ".join(map(str, by_place))
    out: List[str] = []
    for p in s.params:
        if p.kind == "rest":
            out.append(str(by_place))
            by_place = []
        elif p.name in by_name:
            out.append(str(by_name[p.name]))
        elif p.kind != "named" and by_place:
            out.append(str(by_place.pop(0)))
        else:
            out.append(str(default.get(p.name, calls.DEFAULTS[p.name])))
    return " ".join(["body", *out])


def run(f: Facts, order: Tuple[Event, ...], body: Callable[..., str] = body) -> str:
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
            out.append(body(s, got, default))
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
