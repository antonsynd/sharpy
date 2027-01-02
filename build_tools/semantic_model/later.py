"""Piece 3 of the semantic model, slice 1: a body that runs later, and the variable it reads.

A nested function, a lambda and a generator are written in one place and run in another, and a `defer` runs where its
block is left. So what such a body reads depends on what has happened by then, and two questions follow: which value it
sees, and whether there is one.

    BODIES    the bodies, by what makes each run: a call, an iteration, the end of its block, or nothing (where it stands).
    HOMES     the variable: has it a value from the start, and is there one for each pass of a loop.
    CLAIMS    one record per sentence. Each answers one QUESTION about a shape; two answers are a clash, none is a gap.

A shape is a body, a home, and what the function around them does, in order: make the body, run it, store to the variable,
leave. `execute` runs a shape by the answers. "On every path" is asked by running every path (`paths`), so the analysis
and the run are one piece of code. What the compiler does instead is in later_today.py.
"""

from __future__ import annotations

import itertools
from dataclasses import dataclass, field, replace
from functools import cached_property, lru_cache
from typing import Callable, Dict, FrozenSet, Iterator, List, Mapping, Optional, Set, Tuple

from .binding import Claim, Verdict, fire
from .csharp import _ind

PYTHON = True
OPTIONS = ("--enable-feature=defer",)

# --------------------------------------------------------------------------------------------
# Definitions: a body.
#
#   called    it is a function: a call runs it
#   lazy      it is a generator: an iteration runs it
#   yields    it is a nested function with a `yield`, where other generators are expressions
#   deferred  it is the body of a `defer`
#   first     the read stands in the first iterable of a generator expression
#   writes    it stores to the variable, where the others read it
# --------------------------------------------------------------------------------------------
def _b(*props: str) -> Dict[str, bool]:
    return {p: p in props for p in ("called", "lazy", "yields", "deferred", "first", "writes")}


BODIES: Dict[str, Dict[str, bool]] = {
    "def": _b("called"),
    "lambda": _b("called"),
    "gen-def": _b("lazy", "yields"),
    "gen": _b("lazy"),
    "gen-if": _b("lazy"),
    "gen-inner": _b("lazy"),
    "gen-first": _b("lazy", "first"),
    "comp": _b(),
    "defer": _b("deferred"),
    "def-set": _b("called", "writes"),
    "defer-set": _b("deferred", "writes"),
}

# --------------------------------------------------------------------------------------------
# Definitions: the variable `x`.
#
#   value   it has one from its declaration on
#   inside  it is declared in the body of the loop, or is its target
# --------------------------------------------------------------------------------------------
HOMES: Dict[str, Dict[str, bool]] = {
    "bare": {"value": False, "inside": False},
    "set": {"value": True, "inside": False},
    "own-bare": {"value": False, "inside": True},
    "own-set": {"value": True, "inside": True},
    "target": {"value": True, "inside": True},
}

# What the function does: `m` makes the body, `c` runs it, `s` stores to `x`, `d` is a second `defer` (a store where the body
# reads, a read where it stores), `{` and `}` are the ends of an `if k < 5:`, which both calls take. These others are under
# `if k == 1:` (in a loop, in the pass `k`). A path of the text may do each of them, and the block, or not.
WAYS = {"?s": "", "?c": "", "?r": "return", "?x": "raise", "?b": "break", "?n": "continue", "?!": "call", "{": ""}
# (`?!` is a call that raises. Nothing in the text says so, where `?x` is a `raise` statement.)
PASSES = 2

LEFT_OUT: Dict[str, str] = {
    "a value of a module or a class, and in what order those get theirs": "rule N3, which "
    "InitializerDependencyDifferentialTests holds (its four axes are the compiler's own enumerations)",
    "the fields of an object while its `__init__` runs": "R-RM to R-RU, ruled and not built (#2788, #2789): the next slice's",
    "a narrowing that a body relies on": "no sentence says whether one holds in a body that runs later; the next slice's",
    "a name bound below the body, with no declaration above": "which binding it means is piece 2's (`late`); it is SPY0200",
    "a default of a parameter": "a constant (SPY0401); `=>` is order.py's",
    "`async`, and a `yield` beside a `defer`": "a coroutine and a generator may be dropped and never end",
    "two threads": "the order is theirs",
    "a type with no zero": "the same paths; `len(x)` of a `str` that got no value is a NullReferenceException where an "
    "`int` prints 0, and R-RT refuses the declaration",
    "`functools.partial`": "refused by R-UV",
}


@dataclass(frozen=True)
class Shape:
    body: str  # a row of BODIES
    home: str  # a row of HOMES
    events: Tuple[str, ...]
    loop: bool = False  # the events stand in a loop of two passes, and the bodies made are run after it too
    falls: bool = False  # the function returns nothing: it ends after its last statement, where others have a `return` there

    def key(self) -> str:
        where = f"{' loop' if self.loop else ''}{' falls' if self.falls else ''}"
        return f"{self.body} {self.home}{where}: {' '.join(self.events)}"


def _orders(fixed: Tuple[str, ...], others: Tuple[str, ...]) -> Iterator[Tuple[str, ...]]:
    """`fixed` in its order, with `others` in theirs put anywhere between."""
    for at in itertools.combinations(range(len(fixed) + len(others)), len(others)):
        left, right = iter(others), iter(fixed)
        yield tuple(next(left) if i in at else next(right) for i in range(len(fixed) + len(others)))


def _mixed(fixed: Tuple[str, ...], alphabet: Tuple[str, ...], longest: int) -> Iterator[Tuple[str, ...]]:
    for n in range(longest + 1):
        for others in itertools.product(alphabet, repeat=n):
            yield from _orders(fixed, others)


ALIKE = ("gen-if", "gen-inner", "gen-first")  # asked in short programs: `gen` stands for them in the long ones


def _kept(s: Shape) -> bool:
    """Where `x` is the target of the loop it also says which pass it is, so nothing may ask that after a store."""
    stores = [at for at, e in enumerate(s.events) if "s" in e]
    return s.home != "target" or not any(e[0] == "?" for e in s.events[min(stores, default=len(s.events)) + 1 :])


def shapes() -> Iterator[Shape]:
    yield from (s for s in dict.fromkeys(_shapes()) if _kept(s))


def _shapes() -> Iterator[Shape]:
    for body, row in BODIES.items():
        longest = 1 if body in ALIKE else 2
        if row["deferred"]:
            yield from _deferred(body)
            continue
        calls = [("m", "c"), ("m", "c", "c"), *([("m", "?c"), ("m", "?c", "c")] if row["writes"] else [])]
        for fixed in calls:
            for events in _mixed(fixed, ("s", "?s", *(() if row["writes"] else ("?r",))), longest):
                yield from (Shape(body, home, events) for home in ("bare", "set"))
        for fixed in () if row["writes"] else (("m",), ("m", "c")):
            for events in _mixed(fixed, ("s", "?s"), longest):
                yield from (Shape(body, home, events, True) for home in HOMES)


def _deferred(body: str) -> Iterator[Shape]:
    """A body that reads is asked in a function that returns nothing, and in short programs in one that returns a value."""
    for s in _deferred_in(body):
        stays = BODIES[body]["writes"] or sum(e not in "md{}" for e in s.events) < 2
        yield from (replace(s, falls=falls) for falls in (False, True) if (stays, not BODIES[body]["writes"])[falls])


def _deferred_in(body: str) -> Iterator[Shape]:
    writes = BODIES[body]["writes"]
    leave = () if writes else ("?r", "?x", "?!")
    for home in ("bare", "set"):
        for fixed in (("m",), ("m", "d"), ("d", "m")):
            for events in _mixed(fixed, ("s", "?s", *leave), 2):
                yield Shape(body, home, events)
        for before, first, after in itertools.product((False, True), repeat=3):
            for inside in _mixed(("m",), ("s", "?s", *leave), 1):
                yield Shape(body, home, (*["s"] * before, "{", *["s"] * first, *inside, "}", *["s"] * after))
    if not writes:
        for home in HOMES:
            yield from (Shape(body, home, e, True) for e in _mixed(("m",), ("s", "?s", "?b", "?n"), 2))


# --------------------------------------------------------------------------------------------
# The program a shape is: a function `f(k)`, run for k = 0 and 1. A store gives `x` the next of 10, 20, ... and in a loop
# the number of the pass on top, so what is printed names the store it comes from.
# --------------------------------------------------------------------------------------------
START, WRITTEN = 1, 90  # `x` where it has a value from the start, and what a body that writes stores


def _returns(s: Shape) -> bool:
    """A body that writes is seen in what the function returns."""
    return BODIES[s.body]["writes"]


class _Writer:
    """The Sharpy or python text of a shape."""

    lines = {"?r": "return -1", "?x": 'raise ValueError("a")', "?b": "break", "?n": "continue"}
    made = {
        "lambda": "b: () -> int = lambda: x",
        "gen": "b = (x + j for j in [0])",
        "gen-if": "b = (j for j in range(100) if j == x)",
        "gen-inner": "b = (j for _ in [0] for j in [x])",
        "gen-first": "b = (j for j in [x])",
        "comp": "b = [x + j for j in [0]]",
    }
    lists = {"called": "() -> int", "yields": "IEnumerable[int]", "lazy": "Iterator[int]", "": "list[int]"}

    def __init__(self, s: Shape, py: bool = False):
        self.s, self.py, self.stores = s, py, 0
        self.last = [] if s.falls else [self.end("return x" if _returns(s) else "return 0")]
        self.when = "if i == k:" if s.loop else "if k == 1:"

    def store(self) -> List[str]:
        self.stores += 1
        return [f"x = {10 * self.stores}{' + i' if self.s.loop else ''}"]

    def nonlocal_(self) -> List[str]:
        return ["nonlocal x"]

    def make(self) -> List[str]:
        b = self.s.body
        if b == "def-set":
            return ["def b() -> None:", *_ind([*self.nonlocal_(), f"x = {WRITTEN}"])]
        if b == "def":
            return ["def b() -> int:", "    return x"]
        if b == "gen-def":
            return [f"def g(){'' if self.py else ' -> int'}:", "    yield x", "b = g()"]
        text = self.made[b]
        return [text.replace(": () -> int", "") if self.py else text]

    def value(self, b: str) -> str:
        row = BODIES[self.s.body]
        return f"{b}()" if row["called"] else f"list({b})" if row["lazy"] else b

    def ask(self) -> List[str]:
        return ["b()"] if BODIES[self.s.body]["writes"] else [f'print("b", {self.value("b")})']

    def cleanup(self, token: str) -> List[str]:
        reads = BODIES[self.s.body]["writes"] == (token == "d")
        return ['print("d", x)'] if reads else [f"x = {WRITTEN}"]

    def guarded(self, cleanup: List[str], rest: List[str]) -> List[str]:
        """A cleanup for what follows it in its block. Python has no `defer`: its twin is written by hand."""
        return ["try:", *_ind(rest or ["pass"]), "finally:", *_ind(cleanup)] if self.py else ["defer:", *_ind(cleanup), *rest]

    def sequence(self, events: List[str]) -> List[str]:
        """The statements up to the end of the block, which is taken off `events`."""
        if not events:
            return [] if self.s.loop else self.last  # the `return` at the end stands in the block, before what it deferred
        token = events.pop(0)
        if token == "}":
            return []
        if token == "{":
            inside = self.sequence(events)
            return [*self.block("if k < 5:", inside), *self.sequence(events)]
        if token == "d" or (token == "m" and BODIES[self.s.body]["deferred"]):
            cleanup = self.cleanup(token)
            return self.guarded(cleanup, self.sequence(events))
        if token == "m":
            here = [*self.make(), *([self.keep()] if self.s.loop else [])]
        elif token == "c":
            here = self.ask()
        elif token == "s":
            here = self.store()
        elif token == "?!":
            here = [self.call("boom(k)")]
        else:
            leave = "return" if token == "?r" and self.s.falls else self.lines.get(token, "")
            then = self.store() if token == "?s" else self.ask() if token == "?c" else [self.end(leave)]
            here = self.block(self.when, then)
        return [*here, *self.sequence(events)]

    def keep(self) -> str:
        return "bs.append(b)"

    def call(self, text: str) -> str:
        return text

    def end(self, text: str) -> str:
        return text

    def block(self, head: str, lines: List[str]) -> List[str]:
        return [head, *_ind(lines)]

    def text(self) -> str:
        s, row, home = self.s, BODIES[self.s.body], HOMES[self.s.home]
        declare = [f"x: int = {START}" if home["value"] else "x: int"] if s.home != "target" else []
        out = [] if home["inside"] else declare
        events = list(s.events)
        if s.loop:
            kind = next(v for p, v in self.lists.items() if not p or row[p])
            bodies = not row["deferred"]
            out += [f"bs{'' if self.py else f': list[{kind}]'} = []"] * bodies
            inside = [*(declare if home["inside"] else []), *self.sequence(events)]
            out += [f"for {'x' if s.home == 'target' else 'i'} in range({PASSES}):", *_ind(inside)]
            out += ["for h in bs:", f'    print("b", {self.value("h")})'] * bodies
            if s.home == "target":
                out = [line.replace("i == k", "x == k").replace(" + i", "") for line in out]
            out += self.last
        else:
            out += self.sequence(events)
        boom = ["def boom(k: int) -> None:", "    if k == 1:", '        raise ValueError("a")'] * ("?!" in s.events)
        call = ["f(k)", 'print("f")'] if s.falls else ['print("f", f(k))']
        main = ["def main() -> None:", "    for k in range(2):", "        try:", *_ind(_ind(_ind(call))),
                "        except ValueError:", '            print("caught")']  # fmt: skip
        main += ["main()"] * self.py
        return "\n".join([*boom, f"def f(k: int) -> {'None' if s.falls else 'int'}:", *_ind(out), *main]) + "\n"


def render(s: Shape, py: bool = False) -> str:
    return _Writer(s, py).text()


def no_csharp(s: Shape) -> Optional[str]:
    """None where C# has the same program; else why not."""
    if s.body in ("gen", "gen-if", "gen-inner", "gen-first") and s.events.count("c") + s.loop > 1:
        return "a LINQ sequence may be iterated again"
    if s.home == "target" and any("s" in e for e in s.events):
        return "the variable of a `foreach` is read-only (CS1656)"
    return None


class _CSharp(_Writer):
    lines = {**_Writer.lines, "?x": 'throw new ArgumentException("a")'}
    made = {
        "lambda": "Func<int> b = () => x;",
        "gen": "var b = new[] { 0 }.Select(j => x + j);",
        "gen-if": "var b = Enumerable.Range(0, 100).Where(j => j == x);",
        "gen-inner": "var b = new[] { 0 }.SelectMany(_ => new[] { x });",
        "gen-first": "var b = new[] { x }.Select(j => j);",
        "comp": "var b = new[] { 0 }.Select(j => x + j).ToList();",
    }
    lists = {"called": "Func<int>", "yields": "IEnumerable<int>", "lazy": "IEnumerable<int>", "": "List<int>"}

    def store(self) -> List[str]:
        return [super().store()[0] + ";"]

    def make(self) -> List[str]:
        b = self.s.body
        if b == "def-set":
            return [f"void b() {{ x = {WRITTEN}; }}"]
        if b == "def":
            return ["int b() { return x; }"]
        if b == "gen-def":
            return ["IEnumerable<int> g() { yield return x; }", "var b = g();"]
        return [self.made[b]]

    def value(self, b: str) -> str:
        return f"{b}()" if BODIES[self.s.body]["called"] else f"L({b})"

    def ask(self) -> List[str]:
        return ["b();"] if BODIES[self.s.body]["writes"] else [f'Console.WriteLine("b " + {self.value("b")});']

    def cleanup(self, token: str) -> List[str]:
        reads = BODIES[self.s.body]["writes"] == (token == "d")
        return ['Console.WriteLine("d " + x);'] if reads else [f"x = {WRITTEN};"]

    def guarded(self, cleanup: List[str], rest: List[str]) -> List[str]:
        return ["try {", *_ind(rest), "} finally {", *_ind(cleanup), "}"]

    def keep(self) -> str:
        return "bs.Add(b);"

    def call(self, text: str) -> str:
        return "Boom(k);"

    def end(self, text: str) -> str:
        return text + ";"

    def block(self, head: str, lines: List[str]) -> List[str]:
        return [f"if ({head[3:-1]}) {{", *_ind(lines), "}"]

    def text(self) -> str:
        s, row, home = self.s, BODIES[self.s.body], HOMES[self.s.home]
        declare = [f"int x = {START};" if home["value"] else "int x;"] if s.home != "target" else []
        out = [] if home["inside"] else declare
        events = list(s.events)
        if s.loop:
            bodies = not row["deferred"]
            kind = next(v for p, v in self.lists.items() if not p or row[p])
            out += [f"var bs = new List<{kind}>();"] * bodies
            inside = [*(declare if home["inside"] else []), *self.sequence(events)]
            out += [f"foreach (var {'x' if s.home == 'target' else 'i'} in Enumerable.Range(0, {PASSES})) {{", *_ind(inside), "}"]
            out += [f'foreach (var h in bs) Console.WriteLine("b " + {self.value("h")});'] * bodies
            if s.home == "target":
                out = [line.replace("i == k", "x == k") for line in out]
            out += self.last
        else:
            out += self.sequence(events)
        call = 'F(k); Console.WriteLine("f");' if s.falls else 'Console.WriteLine("f " + F(k));'
        return "\n".join([
            "using System;", "using System.Collections.Generic;", "using System.Linq;", "static class P {",
            '  static string L(IEnumerable<int> l) { return "[" + string.Join(", ", l) + "]"; }',
            '  static void Boom(int k) { if (k == 1) { throw new ArgumentException("a"); } }',
            f"  static {'void' if s.falls else 'int'} F(int k) {{", *_ind(_ind(out)), "  }",
            "  static void Main() { foreach (var k in new[] { 0, 1 }) {",
            f'    try {{ {call} }} catch (ArgumentException) {{ Console.WriteLine("caught"); }} }} }}', "}",
        ]) + "\n"  # fmt: skip


def render_cs(s: Shape) -> str:
    return _CSharp(s).text()


# --------------------------------------------------------------------------------------------
# What a shape does, given the answers to the questions.
# --------------------------------------------------------------------------------------------
QUESTIONS = (
    "when",  # what runs the body: "made" (nothing), "asked" (a call, an iteration) or "left" (the end of its block)
    "sees",  # "variable": what it holds when the body runs; "copy": what it held when the body was made
    "pass",  # has each pass of the loop its own variable: "fresh" or "one"
    "again",  # what a second iteration of a generator does: "runs" its body, or finds "nothing"
    "first",  # which of two deferred bodies: the "last" or the "first" in the text
    "unset",  # a read that finds no value: "never" (there is none), "refused", "raises" or "default"
)
Answers = Mapping[str, str]
DEFAULT = 0


class _Leave(Exception):
    """A `return`, a `raise`, a `break`, a `continue`, a call that raised, or a read that found no value ("unset")."""


@dataclass
class _Var:
    v: Optional[int] = None


@dataclass
class _Run:
    """One run of the function: `choose` says whether an event under its `if` happens (`i` the pass)."""

    shape: Shape
    answers: Answers
    choose: Callable[[str, int], bool]
    bodies: Mapping[str, Mapping[str, bool]]
    homes: Mapping[str, Mapping[str, bool]]
    out: List[str] = field(default_factory=list)
    missed: Set[Tuple[str, str]] = field(default_factory=set)  # (what ran the read, how its block was left)
    made: List[Callable[[], object]] = field(default_factory=list)  # in a loop, what is run after it
    left: str = ""
    result: str = ""

    def read(self, x: _Var, how: str) -> int:
        if x.v is not None:
            return x.v
        self.missed.add((how, self.left if how == "left" else ""))
        if self.answers["unset"] == "default":
            return DEFAULT
        raise _Leave("unset")

    def make(self, x: _Var) -> Callable[[], object]:
        """The body made here: what running it gives."""
        row, when = self.bodies[self.shape.body], self.answers["when"]
        held = _Var(x.v) if self.answers["sees"] == "copy" else x
        if row["writes"]:
            return lambda: setattr(x, "v", WRITTEN)
        if row["called"]:
            return lambda: self.read(held, when)
        kept = [self.read(held, when)] if when == "made" else None
        if not row["lazy"]:
            return lambda: kept
        spent: List[bool] = []

        def iterate() -> List[int]:
            if spent and self.answers["again"] == "nothing":
                return []
            spent.append(True)
            return kept if kept is not None else [self.read(held, when)]

        return iterate

    def clean(self, token: str, x: _Var) -> None:
        if self.bodies[self.shape.body]["writes"] == (token == "d"):
            self.out.append(f"d {self.read(x, self.answers['when'])}")
        else:
            x.v = WRITTEN

    def ask(self, b: Callable[[], object]) -> None:
        got = b()
        if not self.bodies[self.shape.body]["writes"]:
            self.out.append(f"b {got}")

    def last(self, x: _Var) -> None:
        """The `return` at the end of the function takes its value."""
        self.result = "f" if self.shape.falls else f"f {self.read(x, 'made') if _returns(self.shape) else 0}"

    def block(self, events: List[Tuple[int, str]], x: _Var, i: int = 0, whole: bool = False) -> None:
        """The events up to the end of the block, and then what it deferred, however it is left. In the `whole` function
        the `return` at the end is one of its statements."""
        cleanups: List[str] = []
        b: Callable[[], object] = lambda: None
        leaving: Optional[_Leave] = None
        try:
            while events:
                nth, token = events.pop(0)
                if token == "}":
                    break
                if token in WAYS and not self.choose(token, i):
                    while token == "{" and events.pop(0)[1] != "}":
                        pass
                    continue
                if token == "{":
                    self.block(events, x, i)
                elif token == "d" or (token == "m" and self.bodies[self.shape.body]["deferred"]):
                    if self.answers["when"] == "made":
                        self.clean(token, x)
                    else:
                        cleanups.append(token)
                elif token == "m":
                    b = self.make(x)
                    self.made += [b] * self.shape.loop
                elif token in ("c", "?c"):
                    self.ask(b)
                elif token in ("s", "?s"):
                    x.v = 10 * nth + (i if self.shape.loop and self.shape.home != "target" else 0)
                else:
                    raise _Leave(WAYS[token])
            if whole:
                self.last(x)
        except _Leave as how:
            leaving = how
        for token in cleanups[::-1] if self.answers["first"] == "last" else cleanups:
            outer, self.left = self.left, str(leaving or "")
            try:
                self.clean(token, x)
            except _Leave as how:
                leaving = how
            self.left = outer
        if leaving is not None:
            raise leaving

    def numbered(self) -> List[Tuple[int, str]]:
        """The events, each store with its number."""
        stores = itertools.accumulate(e in ("s", "?s") for e in self.shape.events)
        return list(zip(stores, self.shape.events))

    def start(self, x: _Var, i: int) -> None:
        if self.homes[self.shape.home]["value"]:
            x.v = i if self.shape.home == "target" else START

    def function(self) -> None:
        """What a call prints, and then `f` and what it returns; it may raise."""
        s, x = self.shape, _Var()
        inside = self.homes[s.home]["inside"]
        if not inside:
            self.start(x, 0)
        try:
            if not s.loop:
                self.block(self.numbered(), x, whole=True)
            for i in range(PASSES) if s.loop else ():
                if inside:
                    x = _Var() if self.answers["pass"] == "fresh" else x
                    self.start(x, i)
                try:
                    self.block(self.numbered(), x, i)
                except _Leave as how:
                    if str(how) == "break":
                        break
                    if str(how) != "continue":
                        raise
            for b in self.made:
                self.ask(b)
            if s.loop:
                self.last(x)
            self.out.append(self.result)
        except _Leave as how:
            if str(how) != "return":
                raise
            self.out.append("f" if s.falls else "f -1")


def paths(s: Shape, model: "Model", answers: Answers) -> FrozenSet[Tuple[str, str]]:
    """The reads that find no value on some path: what ran the read, and how its block was left. A path does each thing
    that stands under an `if` or does not, whatever it did before; it ends at such a read, as a run does."""
    missed: Set[Tuple[str, str]] = set()
    for left_out in itertools.product((True, False), repeat=sum(e in WAYS for e in s.events) * (PASSES if s.loop else 1)):
        does = iter(left_out)
        r = _Run(s, {**answers, "unset": "default"}, lambda token, i: next(does, True), model.bodies, model.homes)
        try:
            r.function()
        except _Leave:
            pass
        missed |= r.missed
    return frozenset(missed)


def execute(s: Shape, model: "Model", answers: Answers) -> str:
    """What the program does, where it is not refused."""
    out: List[str] = []
    for k in range(2):
        r = _Run(s, answers, lambda token, i: token == "{" or (i if s.loop else 1) == k, model.bodies, model.homes)
        try:
            r.function()
        except _Leave as how:
            if str(how) == "unset":
                printed = "".join(line + "\n" for line in [*out, *r.out])
                return "raises:UnboundLocalError" + ("\n" + printed if printed else "")
            r.out.append("caught")
        out += r.out
    return "runs:" + "".join(line + "\n" for line in out)


# --------------------------------------------------------------------------------------------
# Facts and claims.
# --------------------------------------------------------------------------------------------
@dataclass(frozen=True, eq=False)  # one is itself: `judge` keeps what it has judged by
class Model:
    bodies: Mapping[str, Mapping[str, bool]]
    homes: Mapping[str, Mapping[str, bool]]
    claims: Tuple[Claim, ...] = ()


@dataclass
class Facts:
    shape: Shape
    model: Model = field(repr=False)
    answers: Answers = field(default_factory=dict)  # to the questions before `unset`, which is asked of the paths they give

    def body(self, prop: str) -> bool:
        return bool(self.model.bodies[self.shape.body][prop])

    def home(self, prop: str) -> bool:
        return bool(self.model.homes[self.shape.home][prop])

    @property
    def reads(self) -> bool:
        return not self.body("writes")

    @property
    def two(self) -> bool:
        return "d" in self.shape.events

    @property
    def iterated_again(self) -> bool:
        return self.body("lazy") and sum("c" in e for e in self.shape.events) + self.shape.loop > 1

    @property
    def stored(self) -> bool:
        """The function stores to the variable, in some place."""
        return bool({"s", "?s"} & set(self.shape.events))

    @cached_property
    def missed(self) -> FrozenSet[Tuple[str, str]]:
        return paths(self.shape, self.model, self.answers)

    @property
    def misses(self) -> bool:
        return bool(self.missed)

    @property
    def misses_by_text(self) -> bool:
        """A read where the text stands, or at the end of a block, finds no value on a path that the text shows."""
        return any(how != "asked" and left != "call" for how, left in self.missed)

    @property
    def misses_asked(self) -> bool:
        return any(how == "asked" for how, _ in self.missed)


def says(question: str, answer: str) -> Callable[[Shape, Facts], Verdict]:
    return lambda s, f: (question, answer)  # type: ignore[return-value]


DOC = "docs/language_specification/"
VD, VS, LA, CO = DOC + "variable_declaration.md", DOC + "variable_scoping.md", DOC + "lambdas.md", DOC + "comprehensions.md"
CM, IN, RY = DOC + "context_managers.md", DOC + "introduction.md", "docs/process/rulings/rulings.yaml"
WHEN, VALUE, UNSET = ("when",), ("value",), ("unset",)
CLAIMS: List[Claim] = [
    Claim("a-function-runs-when-called", "A1",
          f"{VD}: lambda and nested `def` bodies run when the closure is called, not where it is written",
          WHEN, lambda s, f: f.body("called"), says("when", "asked")),
    Claim("a-generator-runs-when-iterated", "A2",
          f"{VS}: a generator expression's element, its conditions and every iterable after the first run when the generator "
          f"is iterated; {DOC}generators.md: a generator function produces its values lazily",
          WHEN, lambda s, f: f.body("lazy") and not f.body("first"), says("when", "asked")),
    Claim("the-first-iterable-runs-where-it-stands", "A2",
          f"{VS}: a comprehension and a generator expression's first iterable run where they are written",
          WHEN, lambda s, f: f.body("first") or not (f.body("called") or f.body("lazy") or f.body("deferred")),
          says("when", "made")),
    Claim("a-deferred-body-runs-at-the-end", "A1",
          f"{VD}: `defer` bodies run at scope exit, after every statement of the enclosing scope",
          WHEN, lambda s, f: f.body("deferred"), says("when", "left")),
    Claim("a-generator-function-runs-again", "A1",
          f"{DOC}generators.md: every `for` loop over the same object runs the body again from the start "
          "(deviations.yaml, generator-multi-pass)",
          WHEN, lambda s, f: f.iterated_again and f.body("yields"), says("again", "runs")),
    Claim("a-generator-expression-is-consumed-once", "A2",
          f"{CO}: a generator expression is evaluated lazily and consumed once: it is single-pass",
          WHEN, lambda s, f: f.iterated_again and not f.body("yields"), says("again", "nothing")),
    Claim("the-last-deferred-is-first", "A1", f"{VD}: bodies run in LIFO order",
          WHEN, lambda s, f: f.two, says("first", "last")),
    Claim("captured-by-reference", "A1", f"{LA}: variables are captured by reference, not by value; {IN}: by reference",
          VALUE, lambda s, f: True, says("sees", "variable")),
    Claim("one-for-each-pass", "R-LG", f"{RY} R-LG: every binding made inside a loop body is fresh per iteration; {VS} N5: "
          "targets are fresh per iteration",
          VALUE, lambda s, f: s.loop and f.home("inside"), says("pass", "fresh")),
    Claim("one-for-the-loop", "N5", f"{VS} N5: a local is visible from its declaration to the end of its block, so one that is "
          "declared before the loop is one variable",
          VALUE, lambda s, f: s.loop and not f.home("inside"), says("pass", "one")),
    Claim("assigned-on-every-path", "B7", f"{VD}: the variable must be assigned on all control-flow paths before it is read",
          UNSET, lambda s, f: not f.misses, says("unset", "never")),
    Claim("unassigned-where-it-is-read", "B7",
          f"{VD}: use-before-assign is a compile-time error (SPY0600), and follows the emitted control flow: a `defer` is a "
          "`finally`, which every way out of its block runs",
          UNSET, lambda s, f: f.misses_by_text, says("unset", "refused"), stage="now", issue="#2788"),
    Claim("assigned-nowhere", "B7", f"{VD}: a local assigned nowhere in the enclosing function is refused (SPY0600)",
          UNSET, lambda s, f: f.misses_asked and not f.stored, says("unset", "refused"), stage="now", issue="#2788"),
    Claim("run-too-early", "A3",
          f"{VD}: a read of a local assigned later in the enclosing scope is definitely assigned, so it is accepted; {IN}: a "
          f"read before the value is there gives never a default, it is an error; {CM}: and what is not refused raises "
          "`UnboundLocalError`",
          UNSET, lambda s, f: f.misses and not f.misses_by_text and (f.stored or not f.misses_asked),
          says("unset", "raises"), stage="now", issue="#2788"),
    Claim("reads-the-default", "R-RT",
          f"{RY} R-RT: a `var` local whose type has a default may be declared without an initializer and reads as that default",
          UNSET, lambda s, f: f.misses, says("unset", "default"), stage="pending", issue="#2788"),
]  # fmt: skip
BASE = Model(BODIES, HOMES, tuple(CLAIMS))


@dataclass
class Judgement:
    shape: Shape
    facts: Facts
    fired: List[Tuple[Claim, Verdict]]

    @property
    def asked(self) -> List[str]:
        """The questions the shape raises."""
        raised = {"pass": self.shape.loop, "again": self.facts.iterated_again, "first": self.facts.two}
        return [q for q in QUESTIONS if raised.get(q, True)]

    @property
    def answers(self) -> Dict[str, Set[str]]:
        out: Dict[str, Set[str]] = {q: set() for q in self.asked}
        for _, (question, answer) in self.fired:  # type: ignore[misc]
            out.setdefault(question, set()).add(answer)
        return out

    @property
    def status(self) -> str:
        many = [len(a) for a in self.answers.values()]
        return "gap" if 0 in many else "derived" if set(many) == {1} else "clash"


NO_ANSWER = {"when": "made", "sees": "variable", "pass": "one", "again": "runs", "first": "last", "unset": "raises"}


@lru_cache(maxsize=None)
def judge(s: Shape, stage: str = "today", model: Model = BASE) -> Judgement:
    f = Facts(s, model)
    fired = [x for use in ("when", "value") for x in fire(model.claims, stage, use, s, f)]
    f = Facts(s, model, settled(Judgement(s, f, fired)))
    return Judgement(s, f, fired + fire(model.claims, stage, "unset", s, f))


def settled(j: Judgement) -> Dict[str, str]:
    """The answers; for a question that has none, or two, one of them."""
    return {**NO_ANSWER, **{q: min(a) for q, a in j.answers.items() if a}}


def predict(j: Judgement) -> str:
    answers = settled(j)
    return "refused:SPY0600" if answers["unset"] == "refused" else execute(j.shape, j.facts.model, answers)


def probe(s: Shape) -> None:
    """No shape asks the compiler a second question."""
