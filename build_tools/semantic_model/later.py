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

from build_tools import ruling_evidence as evidence

from .binding import Claim, Verdict, fire
from .csharp import _ind
from .flow import _Leave

PYTHON = True
OPTIONS = ("--enable-feature=defer",)

# --------------------------------------------------------------------------------------------
# Definitions: a body.
#
#   runs    what runs it: a "call", an "iteration", the end of its "block", or nothing, as it runs in its "place"
#   gives   what making it gives: a "function", a "sequence" (a call of a generator function), a "generator" (the expression),
#           a "list", or "nothing"
#   writes  it stores to the variable, where the others read it
# --------------------------------------------------------------------------------------------
def _b(runs: str, gives: str = "nothing", writes: bool = False) -> Dict[str, object]:
    return {"runs": runs, "gives": gives, "writes": writes}


BODIES: Dict[str, Dict[str, object]] = {
    "def": _b("call", "function"),
    "lambda": _b("call", "function"),
    "gen-def": _b("iteration", "sequence"),
    "gen": _b("iteration", "generator"),
    "gen-if": _b("iteration", "generator"),
    "gen-inner": _b("iteration", "generator"),
    "gen-first": _b("place", "generator"),  # the first iterable
    "comp": _b("place", "list"),
    "defer": _b("block"),
    "def-set": _b("call", "function", writes=True),
    "defer-set": _b("block", writes=True),
}

# --------------------------------------------------------------------------------------------
# Definitions: the variable `x`.
#
#   value   it has one from its declaration on
#   inside  it is declared in the body of the loop, or is its target
#   counts  it is the target, so it has the number of the pass
# --------------------------------------------------------------------------------------------
HOMES: Dict[str, Dict[str, bool]] = {
    "bare": {"value": False, "inside": False, "counts": False},
    "set": {"value": True, "inside": False, "counts": False},
    "own-bare": {"value": False, "inside": True, "counts": False},
    "own-set": {"value": True, "inside": True, "counts": False},
    "target": {"value": True, "inside": True, "counts": True},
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
    "the spelling `var x: int`": "what the stage `ruled` is about: R-RT gives a default to a `var` local, and `x: int` alone is "
    "refused (R-RH). The programs here are written in today's spelling",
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
    return not HOMES[s.home]["counts"] or not any("s" in e and then[0] == "?" for e, then in itertools.combinations(s.events, 2))


def shapes() -> Iterator[Shape]:
    yield from (s for s in dict.fromkeys(_shapes()) if _kept(s))


def _shapes() -> Iterator[Shape]:
    for body, row in BODIES.items():
        longest = 1 if body in ALIKE else 2
        if row["runs"] == "block":
            yield from _deferred(body)
            continue
        calls = [("m",), ("m", "c"), ("m", "c", "c"), *([("m", "?c"), ("m", "?c", "c")] if row["writes"] else [])]
        for fixed in calls:
            for events in _mixed(fixed, ("s", "?s", *(() if row["writes"] else ("?r",))), longest):
                yield from (Shape(body, home, events) for home in ("bare", "set"))
        for fixed in () if row["writes"] else (("m",), ("m", "c")):
            for events in _mixed(fixed, ("s", "?s"), longest):
                yield from (Shape(body, home, events, True) for home in HOMES)


def _deferred(body: str) -> Iterator[Shape]:
    """A `defer` that reads is asked in a function that returns nothing, and in short programs in one that returns a value."""
    reads = not BODIES[body]["writes"]
    for s in _deferred_in(body):
        if not reads or sum(e not in "md{}" for e in s.events) < 2:
            yield s
        if reads or "d" in s.events:
            yield replace(s, falls=True)


def _deferred_in(body: str) -> Iterator[Shape]:
    writes = BODIES[body]["writes"]
    leave = () if writes else ("?r", "?x", "?!")
    for home in ("bare", "set"):
        for fixed in (("m",), ("m", "d"), ("d", "m")):
            for events in _mixed(fixed, ("s", "?s", *leave), 2):
                yield Shape(body, home, events)
        for before, first, after in itertools.product((False, True), repeat=3):
            for inside in (*_mixed(("m",), ("s", "?s", *leave), 1), ("m", "d"), ("d", "m")):
                yield Shape(body, home, (*["s"] * before, "{", *["s"] * first, *inside, "}", *["s"] * after))
    if not writes:
        for home in HOMES:
            yield from (Shape(body, home, e, True) for e in _mixed(("m",), ("s", "?s", "?b", "?n"), 2))


# --------------------------------------------------------------------------------------------
# The program a shape is: a function `f(k)`, run for k = 0 and 1. A store gives `x` the next of 10, 20, ... and in a loop
# the number of the pass on top, so what is printed names the store it comes from.
# --------------------------------------------------------------------------------------------
START, WRITTEN = 1, 90  # `x` where it has a value from the start, and what a body that writes stores


class _Writer:
    """The Sharpy or python text of a shape."""

    end = ""
    keep, boom = "bs.append(b)", "boom(k)"
    lines = {"?r": "return -1", "?x": 'raise ValueError("a")', "?b": "break", "?n": "continue"}
    made = {
        "def-set": ["def b() -> None:", "    nonlocal x", f"    x = {WRITTEN}"],
        "def": ["def b() -> int:", "    return x"],
        "gen-def": ["def g() -> int:", "    yield x", "b = g()"],
        "lambda": ["b: () -> int = lambda: x"],
        "gen": ["b = (x + j for j in [0])"],
        "gen-if": ["b = (j for j in range(100) if j == x)"],
        "gen-inner": ["b = (j for _ in [0] for j in [x])"],
        "gen-first": ["b = (j for j in [x])"],
        "comp": ["b = [x + j for j in [0]]"],
    }
    lists = {"function": "() -> int", "sequence": "IEnumerable[int]", "generator": "Iterator[int]", "list": "list[int]"}

    def __init__(self, s: Shape, py: bool = False):
        self.s, self.py, self.stores, self.row = s, py, 0, BODIES[s.body]
        self.home = HOMES[s.home]
        self.i = "x" if self.home["counts"] else "i"
        # a body that writes is seen in what the function returns
        self.last = [] if s.falls else [f"return {'x' if self.row['writes'] else 0}{self.end}"]

    def put(self, value: object) -> List[str]:
        return [f"x = {value}{self.end}"]

    def store(self) -> List[str]:
        self.stores += 1
        return self.put(f"{10 * self.stores}{' + i' if self.s.loop and self.i == 'i' else ''}")

    def make(self) -> List[str]:
        made = self.made[self.s.body]
        return [line.replace(": () -> int", "").replace("g() -> int", "g()") for line in made] if self.py else made

    def value(self, b: str) -> str:
        return {"function": f"{b}()", "list": b}.get(str(self.row["gives"]), f"list({b})")

    def show(self, label: str, value: str) -> str:
        return f'print("{label}", {value})'

    def ask(self) -> List[str]:
        return [f"b(){self.end}" if self.row["writes"] else self.show("b", self.value("b"))]

    def cleanup(self, token: str) -> List[str]:
        return [self.show("d", "x")] if self.row["writes"] == (token == "d") else self.put(WRITTEN)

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
            return [*self.block("k < 5", inside), *self.sequence(events)]
        if token == "d" or (token == "m" and self.row["runs"] == "block"):
            return self.guarded(self.cleanup(token), self.sequence(events))
        if token == "m":
            here = [*self.make(), *[self.keep] * self.s.loop]
        elif token == "?!":
            here = [self.boom]
        else:
            leave = "return" if token == "?r" and self.s.falls else self.lines.get(token, "")
            here = self.store() if "s" in token else self.ask() if "c" in token else [leave + self.end]
            if token[0] == "?":
                here = self.block(f"{self.i} == k" if self.s.loop else "k == 1", here)
        return [*here, *self.sequence(events)]

    def block(self, test: str, lines: List[str]) -> List[str]:
        return [f"if {test}:", *_ind(lines)]

    def declare(self) -> List[str]:
        return [f"x: int = {START}" if self.home["value"] else "x: int"]

    def loop(self, kind: str, inside: List[str]) -> Tuple[List[str], List[str], List[str]]:
        """The list of the bodies, the loop, and what runs the bodies after it."""
        return ([f"bs{'' if self.py else f': list[{kind}]'} = []"], [f"for {self.i} in range({PASSES}):", *_ind(inside)],
                ["for h in bs:", f"    {self.show('b', self.value('h'))}"])  # fmt: skip

    def function(self) -> List[str]:
        """The body of `f`."""
        inside = bool(self.home["inside"])
        declare = self.declare() if not self.home["counts"] else []
        block = self.sequence(list(self.s.events))
        if not self.s.loop:
            return [*declare, *block]
        kept = self.row["gives"] != "nothing"
        bodies, loop, after = self.loop(self.lists.get(str(self.row["gives"]), ""), [*declare * inside, *block])
        return [*declare * (not inside), *bodies * kept, *loop, *after * kept, *self.last]

    def text(self) -> str:
        s = self.s
        boom = ["def boom(k: int) -> None:", "    if k == 1:", '        raise ValueError("a")'] * ("?!" in s.events)
        call = ["f(k)", 'print("f")'] if s.falls else ['print("f", f(k))']
        main = ["def main() -> None:", "    for k in range(2):", "        try:", *_ind(call, 3),
                "        except ValueError:", '            print("caught")']  # fmt: skip
        main += ["main()"] * self.py
        return "\n".join([*boom, f"def f(k: int) -> {'None' if s.falls else 'int'}:", *_ind(self.function()), *main]) + "\n"


def render(s: Shape, py: bool = False) -> str:
    return _Writer(s, py).text()


def no_csharp(s: Shape) -> Optional[str]:
    """None where C# has the same program; else why not."""
    if BODIES[s.body]["gives"] == "generator" and Facts(s, BASE).iterated_again:
        return "a LINQ sequence may be iterated again"
    if HOMES[s.home]["counts"] and any("s" in e for e in s.events):
        return "the variable of a `foreach` is read-only (CS1656)"
    return None


class _CSharp(_Writer):
    end = ";"
    keep, boom = "bs.Add(b);", "Boom(k);"
    lines = {**_Writer.lines, "?x": 'throw new ArgumentException("a")'}
    made = {
        "def-set": [f"void b() {{ x = {WRITTEN}; }}"],
        "def": ["int b() { return x; }"],
        "gen-def": ["IEnumerable<int> g() { yield return x; }", "var b = g();"],
        "lambda": ["Func<int> b = () => x;"],
        "gen": ["var b = new[] { 0 }.Select(j => x + j);"],
        "gen-if": ["var b = Enumerable.Range(0, 100).Where(j => j == x);"],
        "gen-inner": ["var b = new[] { 0 }.SelectMany(_ => new[] { x });"],
        "gen-first": ["var b = new[] { x }.Select(j => j);"],
        "comp": ["var b = new[] { 0 }.Select(j => x + j).ToList();"],
    }
    lists = {"function": "Func<int>", "sequence": "IEnumerable<int>", "generator": "IEnumerable<int>", "list": "List<int>"}

    def value(self, b: str) -> str:
        return f"{b}()" if self.row["gives"] == "function" else f"L({b})"

    def show(self, label: str, value: str) -> str:
        return f'Console.WriteLine("{label} " + {value});'

    def guarded(self, cleanup: List[str], rest: List[str]) -> List[str]:
        return ["try {", *_ind(rest), "} finally {", *_ind(cleanup), "}"]

    def block(self, test: str, lines: List[str]) -> List[str]:
        return [f"if ({test}) {{", *_ind(lines), "}"]

    def declare(self) -> List[str]:
        return [f"int x = {START};" if self.home["value"] else "int x;"]

    def loop(self, kind: str, inside: List[str]) -> Tuple[List[str], List[str], List[str]]:
        return ([f"var bs = new List<{kind}>();"],
                [f"foreach (var {self.i} in Enumerable.Range(0, {PASSES})) {{", *_ind(inside), "}"],
                [f"foreach (var h in bs) {self.show('b', self.value('h'))}"])  # fmt: skip

    def text(self) -> str:
        s = self.s
        call = 'F(k); Console.WriteLine("f");' if s.falls else 'Console.WriteLine("f " + F(k));'
        return "\n".join([
            "using System;", "using System.Collections.Generic;", "using System.Linq;", "static class P {",
            '  static string L(IEnumerable<int> l) { return "[" + string.Join(", ", l) + "]"; }',
            '  static void Boom(int k) { if (k == 1) { throw new ArgumentException("a"); } }',
            f"  static {'void' if s.falls else 'int'} F(int k) {{", *_ind(self.function(), 2), "  }",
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
    "allowed",  # is the program accepted, by what its read finds on each path: "yes" or "no"
    "unset",  # what a read that finds no value does: it "raises", or gives the "default"
)
Answers = Mapping[str, str]
DEFAULT = 0


@dataclass
class _Var:
    v: Optional[int] = None


@dataclass
class _Run:
    """One run of the function: `choose` says whether an event under its `if` happens (`i` the pass). A block is left (_Leave)
    by one of WAYS, or by a read that found no value ("unset")."""

    shape: Shape
    answers: Answers
    choose: Callable[[str, int], bool]
    model: "Model"
    out: List[str] = field(default_factory=list)
    missed: Set[Tuple[str, str]] = field(default_factory=set)  # (what ran the read, how its block was left)
    made: List[Callable[[], object]] = field(default_factory=list)  # the bodies, which a loop has run after it
    over: bool = False  # the function has ended
    left: str = ""
    result: str = ""

    def __post_init__(self) -> None:
        self.row, self.home = self.model.bodies[self.shape.body], self.model.homes[self.shape.home]

    def read(self, x: _Var, how: str) -> int:
        if x.v is not None:
            return x.v
        self.missed.add(("later" if self.over else how, self.left if how == "left" else ""))
        if self.answers["unset"] == "default":
            return DEFAULT
        raise _Leave("unset")

    def make(self, x: _Var) -> Callable[[], object]:
        """The body made here: what running it gives."""
        row, when = self.row, self.answers["when"]
        held = _Var(x.v) if self.answers["sees"] == "copy" else x
        if row["writes"]:
            return lambda: setattr(held, "v", WRITTEN)
        if row["gives"] == "function":
            return lambda: self.read(held, when)
        kept = [self.read(held, when)] if when == "made" else None
        if row["gives"] == "list":
            return lambda: kept
        spent: List[bool] = []

        def iterate() -> List[int]:
            if spent and self.answers["again"] == "nothing":
                return []
            spent.append(True)
            return kept if kept is not None else [self.read(held, when)]

        return iterate

    def clean(self, token: str, x: _Var) -> None:
        if self.row["writes"] == (token == "d"):
            self.out.append(f"d {self.read(x, self.answers['when'])}")
        else:
            x.v = WRITTEN

    def ask(self, b: Callable[[], object]) -> None:
        got = b()
        if not self.row["writes"]:
            self.out.append(f"b {got}")

    def last(self, x: _Var) -> None:
        """The `return` at the end of the function takes its value."""
        self.result = "f" if self.shape.falls else f"f {self.read(x, 'made') if self.row['writes'] else 0}"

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
                elif token == "d" or (token == "m" and self.row["runs"] == "block"):
                    if self.answers["when"] == "made":
                        self.clean(token, x)
                    else:
                        cleanups.append(token)
                elif token == "m":
                    b = self.make(x)
                    self.made.append(b)
                elif token in ("c", "?c"):
                    self.ask(b)
                elif token in ("s", "?s"):
                    x.v = 10 * nth + (i if self.shape.loop and not self.home["counts"] else 0)
                else:
                    raise _Leave(WAYS[token])
            if whole:
                self.last(x)
        except _Leave as how:
            leaving = how
        for token in cleanups[::-1] if self.answers["first"] == "last" else cleanups:
            self.left = leaving.how if leaving else ""
            try:
                self.clean(token, x)
            except _Leave as how:
                leaving = how
        if leaving is not None:
            raise leaving

    def numbered(self) -> List[Tuple[int, str]]:
        """The events, each store with its number."""
        stores = itertools.accumulate(e in ("s", "?s") for e in self.shape.events)
        return list(zip(stores, self.shape.events))

    def start(self, x: _Var, i: int) -> None:
        if self.home["value"]:
            x.v = i if self.home["counts"] else START

    def function(self) -> None:
        """What a call prints, and then `f` and what it returns; it may raise."""
        s, x = self.shape, _Var()
        inside = self.home["inside"]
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
                    if how.how == "break":
                        break
                    if how.how != "continue":
                        raise
            if s.loop:
                for b in self.made:
                    self.ask(b)
                self.last(x)
            self.out.append(self.result)
        except _Leave as how:
            if how.how != "return":
                raise
            self.out.append("f" if s.falls else "f -1")


Row = Tuple[Tuple[str, object], ...]


@lru_cache(maxsize=None)
def paths(s: Shape, body: Row, home: Row, answers: Row) -> FrozenSet[Tuple[str, str]]:
    """The reads that find no value on some path: what ran the read, and how its block was left. A path does each thing
    that stands under an `if` or does not, whatever it did before; it ends at such a read, as a run does. The bodies it made
    may be run after it has ended ("later"), by whom they were given to."""
    missed: Set[Tuple[str, str]] = set()
    model, given = Model({s.body: dict(body)}, {s.home: dict(home)}, ()), {**dict(answers), "unset": "default"}
    for left_out in itertools.product((True, False), repeat=sum(e in WAYS for e in s.events) * (PASSES if s.loop else 1)):
        does = iter(left_out)
        r = _Run(s, given, lambda token, i: next(does, True), model)
        try:
            r.function()
        except _Leave:
            pass
        r.over = True
        for b in r.made:
            b()
        missed |= r.missed
    return frozenset(missed)


def execute(s: Shape, model: "Model", answers: Answers) -> str:
    """What the program does, where it is not refused."""
    out: List[str] = []
    for k in range(2):
        r = _Run(s, answers, lambda token, i: token == "{" or (i if s.loop else 1) == k, model)
        try:
            r.function()
        except _Leave as how:
            if how.how == "unset":
                printed = "".join(line + "\n" for line in [*out, *r.out])
                return evidence.raised("UnboundLocalError", printed)
            r.out.append("caught")
        out += r.out
    return "runs:" + "".join(line + "\n" for line in out)


# --------------------------------------------------------------------------------------------
# Facts and claims.
# --------------------------------------------------------------------------------------------
@dataclass(frozen=True, eq=False)  # one is itself: `judge` keeps what it has judged by
class Model:
    bodies: Mapping[str, Mapping[str, object]]
    homes: Mapping[str, Mapping[str, bool]]
    claims: Tuple[Claim, ...]


@dataclass
class Facts:
    shape: Shape
    model: Model = field(repr=False)
    answers: Answers = field(default_factory=dict)  # to the questions before `allowed`, which is asked of the paths they give

    def body(self, prop: str) -> object:
        return self.model.bodies[self.shape.body][prop]

    def home(self, prop: str) -> bool:
        return bool(self.model.homes[self.shape.home][prop])

    @property
    def captures(self) -> bool:
        """What the body does with the variable is done in a function of its own."""
        return self.body("runs") in ("call", "iteration")

    @property
    def two(self) -> bool:
        return "d" in self.shape.events

    @property
    def iterated_again(self) -> bool:
        return self.body("gives") in ("sequence", "generator") and sum("c" in e for e in self.shape.events) + self.shape.loop > 1

    @property
    def stored(self) -> str:
        """Where the function stores to the variable: "below" the body, where a store can follow it, only "above", or nowhere."""
        s = self.shape
        again = s.loop and not self.home("inside")  # the next pass stores to the same variable
        below = s.events if again else s.events[s.events.index("m") :]
        return "below" if {"s", "?s"} & set(below) else "above" if {"s", "?s"} & set(s.events) else ""

    @property
    def named(self) -> bool:
        """It is a lambda or a nested `def`, the bodies the page speaks of."""
        return self.body("gives") in ("function", "sequence")

    @cached_property
    def missed(self) -> FrozenSet[Tuple[str, str]]:
        s, m = self.shape, self.model
        return paths(s, tuple(m.bodies[s.body].items()), tuple(m.homes[s.home].items()), tuple(self.answers.items()))

    @property
    def misses(self) -> bool:
        """A read that the program runs finds no value on some path."""
        return any(how != "later" for how, _ in self.missed)

    @property
    def misses_by_text(self) -> bool:
        """A read where the text stands, or at the end of a block, finds no value on a path that the text shows."""
        return any(how in ("made", "left") and left != "call" for how, left in self.missed)

    @property
    def misses_by_a_call(self) -> bool:
        """It finds none only where a call has raised, which the text does not show."""
        return bool(self.missed) and all(left == "call" for _, left in self.missed)

    @property
    def misses_asked(self) -> bool:
        """The body finds none when it is called or iterated, or if that is done after the function has ended."""
        return any(how in ("asked", "later") for how, _ in self.missed)


def says(question: str, answer: str) -> Callable[[Shape, Facts], Verdict]:
    return lambda s, f: (question, answer)  # type: ignore[return-value]


DOC = "docs/language_specification/"
VD, VS, LA, CO = DOC + "variable_declaration.md", DOC + "variable_scoping.md", DOC + "lambdas.md", DOC + "comprehensions.md"
CM, IN, RY = DOC + "context_managers.md", DOC + "introduction.md", "docs/process/rulings/rulings.yaml"
WHEN, READ = ("when",), ("read",)
CLAIMS: List[Claim] = [
    Claim("a-function-runs-when-called", "A1",
          f"{VD}: lambda and nested `def` bodies run when the closure is called, not where it is written",
          WHEN, lambda s, f: f.body("runs") == "call", says("when", "asked")),
    Claim("a-generator-runs-when-iterated", "A2",
          f"{VS}: a generator expression's element, its conditions and every iterable after the first run when the generator "
          f"is iterated; {DOC}generators.md: a generator function produces its values lazily",
          WHEN, lambda s, f: f.body("runs") == "iteration", says("when", "asked")),
    Claim("the-first-iterable-runs-where-it-stands", "A2",
          f"{VS}: a comprehension and a generator expression's first iterable run where they are written",
          WHEN, lambda s, f: f.body("runs") == "place", says("when", "made")),
    Claim("a-deferred-body-runs-at-the-end", "A1",
          f"{VD}: `defer` bodies run when the enclosing block is left, whichever way it is left",
          WHEN, lambda s, f: f.body("runs") == "block", says("when", "left")),
    Claim("a-generator-function-runs-again", "A1",
          f"{DOC}generators.md: every `for` loop over the same object runs the body again from the start "
          "(deviations.yaml, generator-multi-pass)",
          WHEN, lambda s, f: f.iterated_again and f.body("gives") == "sequence", says("again", "runs")),
    Claim("a-generator-expression-is-consumed-once", "A2",
          f"{CO}: a generator expression is evaluated lazily and consumed once: it is single-pass",
          WHEN, lambda s, f: f.iterated_again and f.body("gives") == "generator", says("again", "nothing")),
    Claim("the-last-deferred-is-first", "A1", f"{VD}: bodies run in LIFO order",
          WHEN, lambda s, f: f.two, says("first", "last")),
    Claim("captured-by-reference", "A1", f"{LA}: variables are captured by reference, not by value; {IN}: by reference",
          WHEN, lambda s, f: f.captures, says("sees", "variable")),
    Claim("one-for-each-pass", "R-LG", f"{RY} R-LG: every binding made inside a loop body is fresh per iteration; {VS} N5: "
          "targets are fresh per iteration",
          WHEN, lambda s, f: s.loop and f.home("inside"), says("pass", "fresh")),
    Claim("one-for-the-loop", "N5", f"{VS} N5: a local is visible from its declaration to the end of its block, so one that is "
          "declared before the loop is one variable",
          WHEN, lambda s, f: s.loop and not f.home("inside"), says("pass", "one")),
    Claim("assigned-on-every-path", "B7", f"{VD}: the variable must be assigned on all control-flow paths before it is read",
          READ, lambda s, f: not f.missed, says("allowed", "yes")),
    Claim("unassigned-where-it-is-read", "B7",
          f"{VD}: use-before-assign is a compile-time error (SPY0600), and follows the emitted control flow: a `defer` is a "
          "`finally`, which every way out of its block runs",
          READ, lambda s, f: f.misses_by_text, says("allowed", "no"), stage="now", issue="#2788"),
    Claim("assigned-nowhere", "B7",
          f"{VD}: a local assigned nowhere in the enclosing function is refused (SPY0600), since the closure could be "
          "called after the enclosing function returns",
          READ, lambda s, f: f.misses_asked and f.named and not f.stored, says("allowed", "no"), stage="now", issue="#2788"),
    Claim("assigned-later", "B7",
          f"{VD}: a read, in a lambda or a nested `def`, of a local assigned later in the enclosing scope is definitely assigned",
          READ, lambda s, f: f.misses_asked and f.named and f.stored == "below", says("allowed", "yes"),
          stage="now", issue="#2788"),
    Claim("a-generator-with-no-store", "B7",
          f"{VD} has the rule for a lambda and a nested `def`; the same for a generator expression",
          READ, lambda s, f: f.misses_asked and not f.named and not f.stored, says("allowed", "no"), stage="now", issue="#2788",
          unwritten=True),
    Claim("a-generator-and-a-later-store", "B7", f"{VD}: as above",
          READ, lambda s, f: f.misses_asked and not f.named and f.stored == "below", says("allowed", "yes"), stage="now",
          issue="#2788", unwritten=True),
    Claim("stored-above-on-some-path", "B7",
          f"{VD} has a local assigned later and one assigned nowhere, and not one that is assigned above the body on some path; "
          "measured: the compiler accepts it",
          READ, lambda s, f: f.misses_asked and f.stored == "above", says("allowed", "yes"), stage="now", issue="#2788",
          unwritten=True),
    Claim("deferred-and-assigned-later", "B7",
          f"{VD}: a deferred read of a local that is assigned later in the block is definitely assigned, unless a `return`, "
          "`raise`, `break` or `continue` leaves the block first",
          READ, lambda s, f: f.misses_by_a_call, says("allowed", "yes"), stage="now", issue="#2788"),
    Claim("no-value-is-an-error", "A3",
          f"{IN}: a read before the value is there gives never a default, it is an error; {CM}: and what the compiler has not "
          "refused raises `UnboundLocalError`",
          READ, lambda s, f: f.misses, says("unset", "raises"), stage="now", issue="#2788"),
    Claim("needs-no-store", "R-RT",
          f"{RY} R-RT: a `var` local whose type has a default may be declared without an initializer",
          READ, lambda s, f: bool(f.missed), says("allowed", "yes"), stage="pending", issue="#2788"),
    Claim("reads-the-default", "R-RT",
          f"{RY} R-RT: such a local reads as that default",
          READ, lambda s, f: f.misses, says("unset", "default"), stage="pending", issue="#2788"),
]  # fmt: skip
BASE = Model(BODIES, HOMES, tuple(CLAIMS))


def _by_question(fired: List[Tuple[Claim, Verdict]]) -> Dict[str, Set[str]]:
    out: Dict[str, Set[str]] = {}
    for _, (question, answer) in fired:  # type: ignore[misc]
        out.setdefault(question, set()).add(answer)
    return out


@dataclass
class Judgement:
    shape: Shape
    facts: Facts
    fired: List[Tuple[Claim, Verdict]]

    @property
    def asked(self) -> List[str]:
        """The questions the shape raises."""
        s, f = self.shape, self.facts
        raised = {"sees": f.captures, "pass": s.loop, "again": f.iterated_again, "first": f.two, "unset": f.misses}
        return [q for q in QUESTIONS if raised.get(q, True)]

    @property
    def answers(self) -> Dict[str, Set[str]]:
        return {**{q: set() for q in self.asked}, **_by_question(self.fired)}

    @property
    def status(self) -> str:
        many = [len(a) for a in self.answers.values()]
        return "gap" if 0 in many else "derived" if set(many) == {1} else "clash"


NO_ANSWER = {"when": "made", "sees": "variable", "pass": "one", "again": "runs", "first": "last",
             "allowed": "yes", "unset": "raises"}  # fmt: skip


@lru_cache(maxsize=None)
def judge(s: Shape, stage: str = "today", model: Model = BASE) -> Judgement:
    f = Facts(s, model)
    fired = fire(model.claims, stage, "when", s, f)
    f = Facts(s, model, _one(_by_question(fired)))
    return Judgement(s, f, fired + fire(model.claims, stage, "read", s, f))


def _one(answers: Mapping[str, Set[str]]) -> Dict[str, str]:
    return {**NO_ANSWER, **{q: min(a) for q, a in answers.items() if a}}


def settled(j: Judgement) -> Dict[str, str]:
    """The answers; for a question that has none, or two, one of them."""
    return _one(j.answers)


def predict(j: Judgement) -> str:
    answers = settled(j)
    return "refused:SPY0600" if answers["allowed"] == "no" else execute(j.shape, j.facts.model, answers)


def probe(s: Shape) -> None:
    """No shape asks the compiler a second question."""
