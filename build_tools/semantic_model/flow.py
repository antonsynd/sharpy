"""Piece 5 of the semantic model, slice 1: control flow inside one function body.

Three rules of the specification ask the same question, "does this hold on every path that reaches
here?": a bare local is assigned before it is read, a narrowing still holds at a read, and a function
that returns a value returns one on every path. Each is written in its own document with its own list of
constructs. This slice states the paths once and asks all three of the one statement:

    CONSTRUCTS  the definitions: one row per statement form, its arms and the edges between them, and
                where a `break`, a `continue` or an exception of an arm goes. Nothing else in the model
                knows what a construct is.
    FACTS       one row per thing that can hold on a path (assigned, narrowed by a guard, narrowed by a
                store, ...): what the entry gives, what a store does to it, what an exception edge keeps.
    graph()     the two tables and a shape give the flow graph; a fact holds at a node where every edge
                into it brings it (`holds`). The graph is the same for every fact.
    execute()   the concrete meaning of the same shape, written without the graph: what each run
                prints. `test_the_graph_is_sound` holds the two to each other: where the graph says a
                fact holds, no run reads without it.
    CLAIMS      one record per sentence, a guard over the facts and a verdict (binding.py's types).

A shape is one construct, what each of its arms does (`BODIES`), one fact, and the place where the fact is
read. A program runs the function for k = 0, 1 and 2, which between them take every conditional exit and
every arm a run can reach (a handler runs only where the body raises), so its output shows which paths read what.

Where the compiler is not the model, the class (DIVERGENCES) names one cell of the tables and the value
the compiler uses for it, so the gate checks more than "they differ": the compiler is the model with that
cell changed.
"""

from __future__ import annotations

import itertools
from dataclasses import dataclass, field, replace
from typing import (
    Callable,
    Dict,
    FrozenSet,
    Iterator,
    List,
    Mapping,
    Optional,
    Sequence,
    Tuple,
    Union,
)

from .binding import STAGES, Claim, Resolution, Verdict, refuse, run, value_at


def _stage(today: object, ruled: object) -> Dict[str, object]:
    return {"today": today, "ruled": ruled}


# --------------------------------------------------------------------------------------------
# What an arm does: a tuple of events, each one statement (or one nested construct).
#
#   s            a store to `x` (what it does to the fact is the fact's: FACTS `store`)
#   r x b c      `return`, `raise ValueError("a")`, `break`, `continue`
#   ?r ?x ?b ?c  the same under `if k == 1:`: the arm may leave here or go on
# --------------------------------------------------------------------------------------------
EXITS = {"r": "return", "x": "raise", "b": "break", "c": "continue"}


@dataclass(frozen=True)
class Nest:
    """A construct standing as one statement of an arm."""

    construct: str
    bodies: Tuple[Tuple[object, ...], ...]

    def spelled(self) -> str:
        return f"{self.construct}({_bodies(self.bodies)})"


Body = Tuple[Union[str, Nest], ...]


def _bodies(bodies: Sequence[Body]) -> str:
    return "/".join(
        "+".join(e if isinstance(e, str) else e.spelled() for e in b) or "-"
        for b in bodies
    )


# --------------------------------------------------------------------------------------------
# Definitions: a construct.
#
#   arms      its bodies, in the order they are written
#   edges     `a>b`: control goes from the end of a to the start of b. `in` is before the construct,
#             `out` after it, `head` a loop's test (or a `for`'s next element)
#             `a~b`: an exception raised anywhere in a goes to b
#   exits     where an arm's `break`, `continue` and `raise` go; one not named goes to the enclosing
#             construct, and past the last one out of the function
#   final     the arm a way out of the construct runs first (`finally`)
#   through   the ways out that run it: the arms' end (`next`), and a `return`, `raise`, `break` or `continue`
#   swallows  the manager may swallow the body's exception, so `body~out` exists but the read after is
#             checked at run time, not refused (context_managers.md, #1839)
#   test      the edges the header's test takes when it is true and when it is false (the `tested` fact)
#   loop      it is a loop (its arms may `break` and `continue`)
# --------------------------------------------------------------------------------------------
def _c(
    arms, edges, exits=None, final="", swallows=False, test=None, loop=False
) -> Dict[str, object]:
    through = ("next",) + tuple(EXITS) if final else ()
    return {"arms": tuple(arms.split()), "edges": tuple(edges.split()), "exits": exits or {}, "final": final,
            "through": through, "swallows": swallows, "test": test or {}, "loop": loop}  # fmt: skip


_LOOP = {"body": {"b": "out", "c": "head"}}
_CATCH = {"body": {"x": "handler"}}
CONSTRUCTS: Dict[str, Dict[str, object]] = {
    "if": _c("then", "in>then in>out then>out", test={"in>then": True, "in>out": False}),
    "if-else": _c("then else", "in>then in>else then>out else>out", test={"in>then": True, "in>else": False}),
    "match": _c("case wild", "in>case in>wild case>out wild>out"),  # case 0 / case _
    "match-open": _c("case other", "in>case in>other in>out case>out other>out"),  # case 0 / case 1
    "while": _c("body", "in>head head>body head>out body>head", _LOOP, loop=True,
                test={"head>body": True, "head>out": False}),
    "while-else": _c("body else", "in>head head>body head>else body>head else>out", _LOOP, loop=True,
                     test={"head>body": True, "head>else": False}),
    "while-true": _c("body", "in>head head>body body>head", _LOOP, loop=True),  # `while True:` has no way past its test
    "for": _c("body", "in>head head>body head>out body>head", _LOOP, loop=True),
    "for-else": _c("body else", "in>head head>body head>else body>head else>out", _LOOP, loop=True),
    "try-except": _c("body handler", "in>body body>out body~handler handler>out", _CATCH),
    "try-except-else": _c("body handler else", "in>body body>else else>out body~handler handler>out", _CATCH),
    "try-finally": _c("body final", "in>body body>out", final="final"),
    "try-except-finally": _c("body handler final", "in>body body>out body~handler handler>out", _CATCH, final="final"),
    "with": _c("body", "in>body body>out"),
    "with-swallow": _c("body", "in>body body>out body~out", {"body": {"x": "out"}}, swallows=True),
}  # fmt: skip

# What each arm may do. An arm of a loop may also leave or restart it; a `finally` may not leave (SPY0702).
PLAIN: Tuple[Body, ...] = ((), ("s",), ("r",), ("x",))
PROTECTED: Tuple[Body, ...] = ((), ("s",), ("r",), ("x",), ("s", "x"), ("?x", "s"))
LOOPED: Tuple[Body, ...] = (
    (),
    ("s",),
    ("r",),
    ("x",),
    ("b",),
    ("c",),
    ("s", "b"),
    ("s", "c"),
    ("?b", "s"),
    ("?c", "s"),
    ("s", "?b"),
)
FINAL: Tuple[Body, ...] = ((), ("s",))


def _alphabet(construct: str, arm: str) -> Tuple[Body, ...]:
    row = CONSTRUCTS[construct]
    if arm == row["final"]:
        return FINAL
    if arm != "body":
        return PLAIN
    return LOOPED if row["loop"] else PROTECTED


# --------------------------------------------------------------------------------------------
# Definitions: a fact, what may hold on a path.
#
#   entry      it holds where the construct starts
#   store      what an `s` does to it: "gen" (makes it hold), "kill", or "" (nothing)
#   raise_     what an exception edge keeps of it: "every" (it held at every point the exception may
#              leave from) or "none"
#   vacuous    a read no path reaches has it (no path reaches the read without it)
#   swallow    it takes the edge a swallowing manager adds
#   tested     the construct's own test is about `x`: its true edge ends the fact, its false edge makes it
#   slot       the declared type of `x`; "" where the function has none (`returns`)
#   code       what a read without the fact is refused with; "" where it is not
#   loose      the slot is a `T | None` (as ruled it is read without a narrowing, R-OP)
#   strict     the slot is a `T?`: a store of `Some(1)` ends a narrowing ("a store of a call result
#              (including `Some(…)` and `None()`) ... ends the narrowing")
# --------------------------------------------------------------------------------------------
def _f(
    entry,
    store,
    slot,
    code,
    raise_="every",
    tested=False,
    loose=False,
    strict=False,
):
    return {"entry": entry, "store": store, "slot": slot, "code": code, "raise_": raise_,
            "vacuous": True, "swallow": True, "tested": tested, "loose": loose, "strict": strict}  # fmt: skip


FACTS: Dict[str, Dict[str, object]] = {
    # `x: int`, never given a value above the construct
    "assigned": _f(False, "gen", "int", "SPY0600"),
    # a parameter narrowed by `if x is None: return` above; the store is `x = None` / `x = None()`
    "guarded": _f(True, "kill", "int | None", "SPY0220", loose=True),
    "guarded-strict": _f(True, "kill", "int?", "SPY0220", strict=True),
    # a parameter narrowed by `x = 1` above; the store is `x = None`
    "stored": _f(True, "kill", "int | None", "SPY0220", loose=True),
    # a parameter not narrowed above; the store is `x = 1`, which narrows
    "filled": _f(False, "gen", "int | None", "SPY0220", loose=True),
    # a parameter the construct's own test asks about (`if x is None:`); the store is `x = 1` / `x = Some(1)`
    "tested": _f(False, "gen", "int | None", "SPY0220", tested=True, loose=True),
    "tested-strict": _f(False, "kill", "int?", "SPY0220", tested=True, strict=True),
    # no variable: whether the end of a function that returns an `int` is reached
    "returns": _f(False, "", "", ""),
}

# What the slice does not vary, each with its reason (the next slices' list).
LEFT_OUT: Dict[str, str] = {
    "a narrowing by a declaration's own initializer": "`x: int | None = 3` narrows nothing today, so `return x` from a "
    "function of an `int` is refused below it (SPY0260); a store in a statement of its own does (`stored`)",
    "`isinstance`, a union case, a compound test": "the narrowed type is piece 6's; this slice needs only whether "
    "a fact holds, so one test (`is None`) stands for all",
    "a narrowing of a member or an element (`self.v`, `t[0]`)": "what ends it is a store to any prefix, a call, "
    "another name for the object: an alias question, not a path question",
    "`and` / `or` / a conditional's arms": "expression-level edges; the next slice's",
    "a closure's body": "it runs later, so its entry is every point it may be called from "
    "(variable_declaration.md's fourth bullet); piece 3 owns `later`",
    "`defer`": "experimental, and its edges are every exit of its scope",
    "a `yield`": "a generator may be dropped at one, so an exit edge leaves from it; refused in a swallowing "
    "`with` (SPY0703)",
    "a `match` that is exhaustive without a wildcard": "whether its arms cover the type is piece 6's",
    "`elif` and a third case": "one more arm of the same two edges",
    "a slot of a reference type": "as ruled a bare `x: str` is refused at its declaration (R-RT), before any path "
    "question; today the analysis reads no type",
    "a struct's `__init__` fields": "piece 4's path axis (members.PATHS) holds them",
    "a binder (`for x`, `except ... as x`)": "piece 2's regions: a binder is a fresh name, so it never assigns the "
    "outer one",
}


@dataclass(frozen=True)
class Shape:
    fact: str
    construct: str
    bodies: Tuple[Body, ...]
    at: str = (
        "out"  # where the fact is read: after the construct, or at the start of an arm
    )

    def key(self) -> str:
        return f"{self.fact} @ {self.construct}({_bodies(self.bodies)})/{self.at}"


# The nested shapes: an exit of the inner construct crosses it to reach the outer one.
NEST_OUTER: Tuple[Tuple[str, Tuple[Body, ...]], ...] = (
    ("for", ()), ("while-true", ()), ("try-except", ((),)), ("try-except", (("r",),)), ("try-finally", ((),)),
    ("try-finally", (("s",),)),
)  # fmt: skip
NEST_INNER: Tuple[str, ...] = (
    "if",
    "match",
    "try-except",
    "try-finally",
    "with",
    "with-swallow",
    "for",
)


def _nested() -> Iterator[Tuple[str, Tuple[Body, ...]]]:
    for (outer, rest), inner in itertools.product(NEST_OUTER, NEST_INNER):
        loop = bool(CONSTRUCTS[outer]["loop"])
        first: Tuple[Body, ...] = (("s",), ("r",), ("x",)) + (
            (("b",), ("c",)) if loop else ()
        )
        arms = CONSTRUCTS[inner]["arms"]
        for body, later in itertools.product(first, ((), ("s",))):
            bodies = (body,) + tuple(later for _ in arms[1:])
            if len(arms) == 1 and later:
                continue
            for after in ((), ("s",)):
                yield outer, ((Nest(inner, bodies),) + after,) + rest


def _applies(fact: str, construct: str, bodies: Sequence[Body]) -> bool:
    row = FACTS[fact]
    if row["tested"] and not CONSTRUCTS[construct]["test"]:
        return False
    return bool(row["store"]) or not any(_holds_store(b) for b in bodies)


def _holds_store(body: Body) -> bool:
    return any(
        any(_holds_store(b) for b in e.bodies) if isinstance(e, Nest) else e == "s"
        for e in body
    )


def shapes() -> Iterator[Shape]:
    """Every shape the tables allow: each construct with every choice of its arms' bodies, read after it;
    read at the start of each later arm; and the nested shapes."""
    for fact in FACTS:
        for name, row in CONSTRUCTS.items():
            arms = row["arms"]
            for bodies in itertools.product(*(_alphabet(name, a) for a in arms)):
                if _applies(fact, name, bodies):
                    yield Shape(fact, name, bodies)
            if fact == "returns" or FACTS[fact]["tested"]:
                continue
            # a read inside an arm that another arm precedes: the arm itself does nothing else
            for i, arm in enumerate(arms):
                if i == 0 or arm in ("wild", "other") or name == "if-else":
                    continue
                for before in itertools.product(
                    *(_alphabet(name, a) for a in arms[:i])
                ):
                    yield Shape(fact, name, before + ((),) * (len(arms) - i), arm)
        if FACTS[fact]["tested"] or FACTS[fact]["strict"]:
            continue
        for name, bodies in _nested():
            if _applies(fact, name, bodies):
                yield Shape(fact, name, bodies)


# --------------------------------------------------------------------------------------------
# The flow graph of a shape. Built from the tables alone.
# --------------------------------------------------------------------------------------------
@dataclass(frozen=True)
class Model:
    constructs: Mapping[str, Mapping[str, object]]
    facts: Mapping[str, Mapping[str, object]]
    claims: Tuple[Claim, ...] = ()
    resolutions: Tuple[Resolution, ...] = ()


@dataclass
class Graph:
    events: List[str] = field(
        default_factory=list
    )  # a node is its index; an event or ""
    edges: List[Tuple[int, int, str]] = field(
        default_factory=list
    )  # (from, to, "next" | "raise" | "true" | "false")
    reads: List[int] = field(
        default_factory=list
    )  # the nodes that read `x` (a `finally` has a copy per way in)
    written: Dict[object, List[int]] = field(
        default_factory=dict
    )  # a statement's place -> its copies
    swallowed: List[int] = field(
        default_factory=list
    )  # where a manager that swallows lets an exception go

    def node(self, event: str = "") -> int:
        self.events.append(event)
        return len(self.events) - 1


ENTRY, END, LEFT = (
    0,
    1,
    2,
)  # before the construct; the end of the function's body; out of the function


def graph(s: Shape, model: Optional["Model"] = None) -> Graph:
    model = BASE if model is None else model
    g = Graph()
    for _ in range(3):
        g.node()
    after = g.node("read" if s.at == "out" and s.fact != "returns" else "")
    if g.events[after]:
        g.reads.append(after)
        g.written["read"] = [after]
    g.edges.append((after, END, "next"))
    _place(
        g,
        model,
        s,
        s.construct,
        s.bodies,
        ENTRY,
        after,
        {e: LEFT for e in EXITS},
        (),
    )
    return g


def _place(g, model, s, name, bodies, start, after, leave, place) -> None:
    """Add one construct between the nodes `start` and `after`. `leave` says where each exit goes."""
    row = model.constructs[name]
    arms, final = row["arms"], row["final"]

    def through(target: int, kind: str) -> int:
        """`target`, reached through a copy of the `finally` arm where the construct has one."""
        if not final or kind not in row["through"]:
            return target
        if (target, kind) not in copies:
            first = g.node()
            copies[(target, kind)] = first
            last = _body(
                g,
                model,
                s,
                name,
                arms.index(final),
                bodies[arms.index(final)],
                first,
                leave,
                place,
            )
            g.edges.append((last, target, "next"))
        return copies[(target, kind)]

    copies: Dict[Tuple[int, str], int] = {}
    out = through(after, "next")
    nodes = {
        "in": start,
        "out": out,
        **{a: g.node() for a in arms if a != final},
    }
    if any("head" in e for e in row["edges"]):
        nodes["head"] = g.node()
    if row["swallows"]:
        g.swallowed.append(nodes["out"])
    ends: Dict[str, int] = {"in": start, "head": nodes.get("head", start)}
    spans: Dict[str, Tuple[int, int]] = {}
    for i, arm in enumerate(arms):
        if arm == final:
            continue
        # the exits this construct does not take leave it, through its `finally`
        goes = {e: nodes[row["exits"][arm][e]] if e in row["exits"].get(arm, {}) else through(t, e)
                for e, t in leave.items()}  # fmt: skip
        low = len(g.events)
        ends[arm] = _body(
            g, model, s, name, i, bodies[i], nodes[arm], goes, place
        )
        spans[arm] = (low, len(g.events))
    for edge in row["edges"]:
        raises = "~" in edge
        a, b = edge.split("~" if raises else ">")
        if not raises:
            test = model.constructs[name]["test"]
            tested = (
                s.fact != "returns"
                and model.facts[s.fact]["tested"]
                and not place
                and edge in test
            )
            g.edges.append(
                (
                    ends[a],
                    nodes[b],
                    ("true" if test[edge] else "false") if tested else "next",
                )
            )
            continue
        # an exception may leave from before the arm's first statement, or from between any two
        for n in [nodes[a]] + list(range(*spans[a])):
            g.edges.append((n, nodes[b], "raise"))
    if final:
        for arm in spans:
            # an exception no handler names leaves through the `finally` too
            for n in [nodes[arm]] + list(range(*spans[arm])):
                g.edges.append((n, through(leave["x"], "x"), "raise"))


def _body(g, model, s, name, i, body, first, leave, place) -> int:
    """The statements of one arm after the node `first`; the node its end is."""
    here = place + ((name, i),)
    at = first
    arm = model.constructs[name]["arms"][i]
    if s.at == arm and not place:
        at = _then(g, at, "read", "read")
        g.reads.append(at)
    if not body and at == first:
        return _then(g, at, "", here)  # `pass`
    for j, event in enumerate(body):
        where = here + (j,)
        if isinstance(event, Nest):
            after = g.node()
            _place(
                g,
                model,
                s,
                event.construct,
                event.bodies,
                at,
                after,
                leave,
                where,
            )
            at = after
            continue
        if event == "s":
            at = _then(g, at, "s", where)
            continue
        leaves = _then(g, at, event[-1], where)
        kind = "raise" if event[-1] == "x" else "next"
        g.edges.append((leaves, leave[event[-1]], kind))
        if event.startswith("?"):
            at = _then(g, at, "", None)
        else:
            at = g.node()  # nothing reaches what follows
    return at


def _then(g: Graph, at: int, event: str, place) -> int:
    n = g.node(event)
    g.edges.append((at, n, "next"))
    if place is not None:
        g.written.setdefault(place, []).append(n)
    return n


def reached(g: Graph, swallow: bool = True) -> FrozenSet[int]:
    skip = set() if swallow else set(g.swallowed)
    out: Dict[int, List[int]] = {}
    for a, b, kind in g.edges:
        if not (kind == "raise" and b in skip):
            out.setdefault(a, []).append(b)
    seen, work = {ENTRY}, [ENTRY]
    while work:
        for b in out.get(work.pop(), []):
            if b not in seen:
                seen.add(b)
                work.append(b)
    return frozenset(seen)


def holds(g: Graph, row: Mapping[str, object], swallow: bool = True) -> Dict[int, bool]:
    """node -> the fact holds there, before its own event, on every path that reaches it."""
    live = reached(g, swallow)
    skip = set() if swallow else set(g.swallowed)
    into: Dict[int, List[Tuple[int, str]]] = {}
    for a, b, kind in g.edges:
        if a in live and not (kind == "raise" and b in skip):
            into.setdefault(b, []).append((a, kind))
    before = {n: n != ENTRY or bool(row["entry"]) for n in live}

    def along(a: int, kind: str) -> bool:
        if kind == "raise":
            return row["raise_"] == "every" and before[a]
        if kind in ("true", "false"):
            return kind == "false"
        if g.events[a] == "s" and row["store"]:
            return row["store"] == "gen"
        return before[a]

    moved = True
    while moved:
        moved = False
        for n in live:
            if n != ENTRY and before[n] and not all(along(a, k) for a, k in into[n]):
                before[n], moved = False, True
    return before


# --------------------------------------------------------------------------------------------
# What a shape's program does, k by k. Written from the language's meaning, not from the graph.
# --------------------------------------------------------------------------------------------
class _Leave(Exception):
    def __init__(self, how: str):
        self.how = how


UNSET, TURNS = object(), 2
FIRST, STORED = (
    5,
    1,
)  # the argument's value, and what a store that makes the fact hold writes


class _Run:
    """One call of the program's function: `x`'s value, and what was printed."""

    def __init__(self, s: Shape, k: int, x: object, default: object = UNSET, none: bool = False):
        self.s, self.k, self.row, self.out, self.none = s, k, FACTS[s.fact], [], none
        self.x = {"assigned": default, "stored": STORED}.get(s.fact, x)
        self.missed = (
            False  # a read found no value: unassigned, or None in an `int`'s place
        )

    def read(self) -> None:
        if self.x is UNSET or self.x is None and not self.none:
            self.missed = True
            raise _Leave("missed")
        self.out.append(f"at {self.x}")

    def body(self, body: Body, top: str = "") -> None:
        if top and top == self.s.at:
            self.read()
        for e in body:
            if isinstance(e, Nest):
                self.construct(e.construct, e.bodies, False)
            elif e == "s":
                self.x = (
                    STORED
                    if self.row["store"] == "gen" or self.s.fact == "tested-strict"
                    else None
                )
            elif not e.startswith("?") or self.k == 1:
                raise _Leave(e[-1])

    def construct(self, name: str, bodies: Sequence[Body], top: bool) -> None:
        tested = top and self.row["tested"]
        arm = lambda i: self.body(bodies[i], CONSTRUCTS[name]["arms"][i] if top else "")  # noqa: E731
        if name in ("if", "if-else"):
            if self.x is None if tested else self.k == 0:
                arm(0)
            elif name == "if-else":
                arm(1)
        elif name in ("match", "match-open"):
            if self.k == 0:
                arm(0)
            elif name == "match" or self.k == 1:
                arm(1)
        elif CONSTRUCTS[name]["loop"]:
            self.loop(name, arm, len(bodies) == 2, tested)
        elif name in ("with", "with-swallow"):
            try:
                arm(0)
            except _Leave as left:
                if name == "with" or left.how != "x":
                    raise
        else:
            self.attempt(name, arm, len(bodies))

    def loop(self, name: str, arm, has_else: bool, tested: bool) -> None:
        turn = 0
        while True:
            if tested:
                go = self.x is None
            else:
                go = name == "while-true" or turn < self.k
            if not go:
                break
            turn += 1
            if (name == "while-true" or tested) and turn > TURNS:
                raise _Leave(
                    "x"
                )  # the program's own guard against a loop that never ends
            try:
                arm(0)
            except _Leave as left:
                if left.how == "b":
                    return
                if left.how != "c":
                    raise
        if has_else:
            arm(1)

    def attempt(self, name: str, arm, arms: int) -> None:
        handler, last = "except" in name, arms - 1 if "finally" in name else None
        try:
            try:
                arm(0)
            except _Leave as left:
                if not handler or left.how != "x":
                    raise
                arm(1)
            else:
                if name == "try-except-else":
                    arm(2)
        finally:
            if last is not None:
                arm(last)


def calls(s: Shape) -> List[Tuple[int, object]]:
    """The calls a shape's program makes: every k, and for a tested `x` every k with None and with a value."""
    values = (None, FIRST) if FACTS[s.fact]["tested"] else (FIRST,)
    return [(k, x) for x in values for k in range(3)]


def execute(s: Shape, default: object = UNSET, none: bool = False) -> Tuple[List[str], int, int]:
    """(the lines printed by calls that do not miss, up to the first that does; the calls made; how many
    of all the calls read `x` without a value). With `none` a read of `None` is no miss: it prints it, as
    python does."""
    lines: List[str] = []
    missed = made = 0
    for k, x in calls(s):
        r = _Run(s, k, x, default, none)
        end = "end"
        try:
            if s.fact in ("guarded", "guarded-strict") and r.x is None:
                raise _Leave("r")
            r.construct(s.construct, s.bodies, True)
            if s.at == "out" and s.fact != "returns":
                r.read()
        except _Leave as left:
            end = {"r": "return", "x": "left"}.get(left.how, left.how)
        if not missed:
            made += 1
            lines += r.out
            if not r.missed:
                if s.fact == "returns":
                    lines.append(
                        {"return": "ret 1", "left": "left", "end": "ret None"}[end]
                    )
                elif end == "left":
                    lines.append("left")
        missed += r.missed
    return lines, made, missed


# --------------------------------------------------------------------------------------------
# The program a shape is, in Sharpy, python and C#.
# --------------------------------------------------------------------------------------------
PYTHON = True  # every shape has a python twin: the same statements
# Sharpy's two forms of `__exit__`: with no argument it cannot swallow; with three it returns a `bool`
# (SPY0320 refuses any other), so a manager that has it may.
MANAGERS = """class Plain:
    def __enter__(self) -> int:
        return 1
    def __exit__(self{plain}) -> None:
        pass
class Swallow:
    def __enter__(self) -> int:
        return 1
    def __exit__(self{args}) -> bool:
        return True
"""
SPY_ARGS = ", exc_type: object?, exc_val: Exception?, exc_tb: object?"
PY_ARGS = ", exc_type, exc_val, exc_tb"


def _uses_manager(name: str, bodies: Sequence[Body]) -> bool:
    return name.startswith("with") or any(
        isinstance(e, Nest) and _uses_manager(e.construct, e.bodies) for b in bodies for e in b)  # fmt: skip


def _ind(lines: List[str], by: int = 1) -> List[str]:
    return ["    " * by + line for line in lines]


class _Writer:
    """The Sharpy or python text of a shape (`py` says which)."""

    def __init__(self, s: Shape, py: bool):
        self.s, self.py, self.row, self.turns = s, py, FACTS[s.fact], 0
        strict = bool(self.row["strict"]) and not py
        self.none = "None()" if strict else "None"
        filled = self.row["store"] == "gen" or s.fact == "tested-strict"
        self.stored = ("Some(1)" if strict else "1") if filled else self.none

    def read(self) -> List[str]:
        if self.s.fact == "assigned":
            return ['print("at", x)']
        return ["n: int = x", 'print("at", n)']

    def body(self, body: Body, top: str = "") -> List[str]:
        out = self.read() if top and top == self.s.at else []
        for e in body:
            if isinstance(e, Nest):
                out += self.construct(e.construct, e.bodies, False)
            elif e == "s":
                out.append(f"x = {self.stored}")
            else:
                leave = {"r": "return 1" if self.s.fact == "returns" else "return", "x": 'raise ValueError("a")',
                         "b": "break", "c": "continue"}[e[-1]]  # fmt: skip
                out += ["if k == 1:", "    " + leave] if e.startswith("?") else [leave]
        return out or ["pass"]

    def construct(self, name: str, bodies: Sequence[Body], top: bool) -> List[str]:
        row = CONSTRUCTS[name]
        arms = [self.body(b, a if top else "") for a, b in zip(row["arms"], bodies)]
        tested = top and self.row["tested"]
        if row["loop"]:
            return self.loop(name, arms, tested)
        heads = {
            "if": ["if x is None:" if tested else "if k == 0:", "else:"],
            "try": ["try:"] + {"try-except": ["except ValueError:"], "try-except-else": ["except ValueError:", "else:"],
                               "try-finally": ["finally:"],
                               "try-except-finally": ["except ValueError:", "finally:"]}.get(name, []),
            "with": ["with Swallow():" if name == "with-swallow" else "with Plain():"],
            "match": ["case 0:", "case _:" if name == "match" else "case 1:"],
        }[name.split("-")[0]]  # fmt: skip
        lines = [line for head, arm in zip(heads, arms) for line in [head] + _ind(arm)]
        return ["match k:"] + _ind(lines) if name.startswith("match") else lines

    def loop(self, name: str, arms: List[List[str]], tested: bool) -> List[str]:
        self.turns += 1
        i = f"i{self.turns}"
        out: List[str] = []
        if name.startswith("for"):
            out += [f"for {i} in range(k):"] + _ind(arms[0])
        else:
            test = (
                "x is None"
                if tested
                else "True"
                if name == "while-true"
                else f"{i} < k"
            )
            guard = (
                [f"if {i} > {TURNS}:", '    raise ValueError("turns")']
                if name == "while-true" or tested
                else []
            )
            out += [f"{i}: int = 0", f"while {test}:"] + _ind(
                [f"{i} += 1"] + guard + arms[0]
            )
        return out + (["else:"] + _ind(arms[1]) if len(arms) == 2 else [])


def render(s: Shape, py: bool = False, spelling: str = "keywordless") -> str:
    """The Sharpy program, or with `py` the python one. `spelling="var"` writes the bare local of an
    `assigned` shape `var x: int`: the program a `ruled` verdict is about (binding.SPELLING)."""
    w, row = _Writer(s, py), FACTS[s.fact]
    slot = str(row["slot"])
    params = "k: int" + (f", x: {slot}" if slot and s.fact != "assigned" else "")
    if py:
        params = params.replace("int?", "int | None")
    body: List[str] = []
    if s.fact == "assigned":  # python too: the annotation makes `x` a local even where no arm assigns it
        body.append("var x: int" if spelling == "var" and not py else "x: int")
    if s.fact.startswith("guarded"):
        body += ["if x is None:", "    return"]
    if s.fact == "stored":
        body.append("x = 1")
    body += w.construct(s.construct, s.bodies, True)
    if s.at == "out" and s.fact != "returns":
        body += w.read()
    returns = s.fact == "returns"
    out = ["from __future__ import annotations"] if py else []
    if _uses_manager(s.construct, s.bodies):
        out += MANAGERS.format(args=PY_ARGS if py else SPY_ARGS, plain=PY_ARGS if py else "").splitlines()
    out += [f"def f({params}) -> {'int' if returns else 'None'}:"] + _ind(body)
    out += ["def main() -> None:"]
    strict = bool(row["strict"]) and not py
    spelled = {
        None: "None()" if strict else "None",
        FIRST: f"Some({FIRST})" if strict else str(FIRST),
    }
    for value in dict.fromkeys(x for _, x in calls(s)):
        call = (
            "f(k)" if s.fact in ("assigned", "returns") else f"f(k, {spelled[value]})"
        )
        out += _ind(["for k in range(3):", "    try:", "        " + (f'print("ret", {call})' if returns else call),
                     "    except ValueError:", '        print("left")'])  # fmt: skip
    return "\n".join(out + (["main()"] if py else [])) + "\n"


# ---- C#: definite assignment and the end of a function are C#'s rules too (Axiom 1) ------------
CS_NONE = {
    "a loop's `else`": lambda s: any(
        c in ("while-else", "for-else") for c in _all_constructs(s)
    ),
    "a `try`'s `else`": lambda s: "try-except-else" in _all_constructs(s),
    "a manager that swallows": lambda s: "with-swallow" in _all_constructs(s),
    "a `break` in a `switch` leaves the `switch`": lambda s: _match_breaks(
        s.bodies, False
    ),
    "a narrowing": lambda s: s.fact not in ("assigned", "returns"),
}


def _all_constructs(s: Shape) -> List[str]:
    out, work = [s.construct], list(s.bodies)
    while work:
        for e in work.pop():
            if isinstance(e, Nest):
                out.append(e.construct)
                work += e.bodies
    return out


def _match_breaks(bodies: Sequence[Body], inside: bool) -> bool:
    return any(_match_breaks(e.bodies, e.construct.startswith("match")) if isinstance(e, Nest) else inside and e[-1] == "b"
               for b in bodies for e in b)  # fmt: skip


def no_csharp(s: Shape) -> Optional[str]:
    """None where C# has a program that asks the same question; else why it has none."""
    return next((why for why, test in CS_NONE.items() if test(s)), None)


def render_cs(s: Shape) -> str:
    turns = itertools.count(1)
    returns = s.fact == "returns"

    def body(b: Body, top: str = "") -> List[str]:
        out = ['Console.WriteLine("at " + x);'] if top and top == s.at else []
        for e in b:
            if isinstance(e, Nest):
                out += construct(e.construct, e.bodies, False)
            elif e == "s":
                out.append("x = 1;")
            else:
                leave = {"r": "return 1;" if returns else "return;", "x": 'throw new ArgumentException("a");',
                         "b": "break;", "c": "continue;"}[e[-1]]  # fmt: skip
                out += (
                    ["if (k == 1)", "{", "    " + leave, "}"]
                    if e.startswith("?")
                    else [leave]
                )
        return out

    def block(head: str, lines: List[str]) -> List[str]:
        return [head, "{"] + _ind(lines) + ["}"]

    def construct(name: str, bodies: Sequence[Body], top: bool) -> List[str]:
        arms = [
            body(b, a if top else "") for a, b in zip(CONSTRUCTS[name]["arms"], bodies)
        ]
        i = f"i{next(turns)}"
        if name.startswith("if"):
            return block("if (k == 0)", arms[0]) + (
                block("else", arms[1]) if len(arms) == 2 else []
            )
        if name.startswith("match"):
            lines: List[str] = []
            for label, arm in zip(
                ("case 0:", "default:" if name == "match" else "case 1:"), arms
            ):
                ends = bool(arm) and arm[-1].split()[0].rstrip(";") in (
                    "return",
                    "throw",
                    "continue",
                )
                lines += [label] + _ind(arm + ([] if ends else ["break;"]))
            return block("switch (k)", lines)
        if name == "for":
            return block(f"foreach (var {i} in Enumerable.Range(0, k))", arms[0])
        if name.startswith("while"):
            guard = (
                block(f"if ({i} > {TURNS})", ['throw new ArgumentException("turns");'])
                if name == "while-true"
                else []
            )
            test = "true" if name == "while-true" else f"{i} < k"
            return [f"int {i} = 0;"] + block(
                f"while ({test})", [f"{i} += 1;"] + guard + arms[0]
            )
        if name == "with":
            return block("using (new MemoryStream())", arms[0])
        heads = (
            ["try"]
            + (["catch (ArgumentException)"] if "except" in name else [])
            + (["finally"] if "finally" in name else [])
        )
        return [line for head, arm in zip(heads, arms) for line in block(head, arm)]

    lines = ([] if returns else ["int x;"]) + construct(s.construct, s.bodies, True)
    if s.at == "out" and not returns:
        lines.append('Console.WriteLine("at " + x);')
    call = 'Console.WriteLine("ret " + f(k));' if returns else "f(k);"
    main = block(
        "for (int k = 0; k < 3; k++)",
        block("try", [call])
        + block("catch (ArgumentException)", ['Console.WriteLine("left");']),
    )
    text = block(f"static {'int' if returns else 'void'} f(int k)", lines) + block(
        "static void Main()", main
    )
    usings = ["using System;", "using System.IO;", "using System.Linq;"]
    return "\n".join(usings + block("static class P", text)) + "\n"


# --------------------------------------------------------------------------------------------
# Facts: what the claims read.
# --------------------------------------------------------------------------------------------
@dataclass(frozen=True)
class Facts:
    shape: Shape
    stage: str
    model: Model = field(repr=False)
    held: bool = False  # the fact holds at the read on every path, one through a swallowing manager included
    held_else: bool = False  # it holds on every path but those
    live: bool = True  # some path reaches the read
    ends: bool = False  # some path reaches the end of the function's body
    dead: bool = False  # some statement is reached by no path

    def fact(self, prop: str) -> object:
        return value_at(self.model.facts[self.shape.fact][prop], self.stage)

    @property
    def reads(self) -> bool:
        return bool(self.fact("slot"))


def _dead(g: Graph) -> bool:
    live = reached(g)
    return any(not any(n in live for n in copies) for copies in g.written.values())


def facts(s: Shape, stage: str = "today", model: Optional[Model] = None) -> Facts:
    model = BASE if model is None else model
    g = graph(s, model)
    row = {k: value_at(v, stage) for k, v in model.facts[s.fact].items()}

    def held(swallow: bool) -> bool:
        at = holds(g, row, swallow)
        here = [at[n] for n in g.reads if n in at]
        return all(here) if here else bool(row["vacuous"])

    return Facts(s, stage, model, held=held(bool(row["swallow"])), held_else=held(False),
                 live=any(n in reached(g) for n in g.reads), ends=END in reached(g), dead=_dead(g))  # fmt: skip


# --------------------------------------------------------------------------------------------
# Claims. A guard reads the facts, never a construct's or a fact's name.
# --------------------------------------------------------------------------------------------
VD = "docs/language_specification/variable_declaration.md"
TN = "docs/language_specification/type_narrowing.md"
CM = "docs/language_specification/context_managers.md"
RY = "docs/process/rulings/rulings.yaml"
MEASURED = "no sentence; measured"
READ = ("read",)
END_ = ("end",)


def _narrowing(f: Facts) -> bool:
    return f.reads and bool(f.fact("loose") or f.fact("strict"))


def _assigning(f: Facts) -> bool:
    return f.reads and not _narrowing(f)


CLAIMS: List[Claim] = [
    Claim(
        "read-assigned",
        "B7",
        f"{VD}: the variable must be assigned on all control-flow paths before it is read",
        READ,
        lambda s, f: _assigning(f) and f.held,
        lambda s, f: run("value"),
    ),
    Claim(
        "read-unassigned",
        "B7",
        f"{VD}: use-before-assign is a compile-time error (SPY0600)",
        READ,
        lambda s, f: _assigning(f) and not f.held and not f.held_else,
        lambda s, f: refuse("SPY0600"),
        stage="now",
        issue="#2785",
    ),
    Claim(
        "read-checked-at-run-time",
        "R-AI",
        f"{CM}: such a read is runtime-checked, not refused: when a suppressed exception skipped the assignment "
        "it raises `UnboundLocalError`",
        READ,
        lambda s, f: _assigning(f) and not f.held and f.held_else,
        lambda s, f: run("value"),
        stage="now",
        issue="#2785",
    ),
    Claim(
        "read-default",
        "R-RT",
        f"{RY} R-RT: a `var` local whose type has a default may be declared without an initializer and reads as "
        "that default",
        READ,
        lambda s, f: _assigning(f) and not f.held,
        lambda s, f: run("value"),
        stage="pending",
        issue="#2785",
    ),
    Claim(
        "read-narrowed",
        "N5",
        f"{TN}: narrowing describes what a read sees",
        READ,
        lambda s, f: _narrowing(f) and f.held,
        lambda s, f: run("value"),
    ),
    Claim(
        "read-not-narrowed-strict",
        "R-G",
        f"{RY} R-OP: a `T?` is refused until narrowed; the code is the slot's type error (SPY0220)",
        READ,
        lambda s, f: bool(f.fact("strict")) and not f.held,
        lambda s, f: refuse(str(f.fact("code"))),
    ),
    Claim(
        "read-not-narrowed-loose",
        "R-OP",
        f"{TN}: `n: int = d` is SPY0220 once the narrowing has ended; for a `T | None` of a value type: {MEASURED}",
        READ,
        lambda s, f: bool(f.fact("loose")) and not f.held,
        lambda s, f: refuse(str(f.fact("code"))),
        stage="now",
        issue="#2674",
    ),
    Claim(
        "read-loose",
        "R-OP",
        "docs/design/nullability.md: a `T | None` value may be stored into a plain `T`, with a warning, and raises "
        f"`TypeError` there if it is `None` ({RY} R-OP, R-OV)",
        READ,
        lambda s, f: bool(f.fact("loose")) and not f.held,
        lambda s, f: run("value"),
        stage="pending",
        issue="#2674",
    ),
    Claim(
        "returns-on-every-path",
        "B7",
        f"{CM}: the function must return a value in all code paths",
        END_,
        lambda s, f: not f.reads and not f.ends,
        lambda s, f: run("value"),
    ),
    Claim(
        "end-reached",
        "B7",
        f"{CM}: SPY0266, the function must return a value in all code paths",
        END_,
        lambda s, f: not f.reads and f.ends,
        lambda s, f: refuse("SPY0266"),
    ),
]
RESOLUTIONS: List[Resolution] = []

BASE = Model(CONSTRUCTS, FACTS, tuple(CLAIMS), tuple(RESOLUTIONS))


@dataclass
class Judgement:
    shape: Shape
    fired: List[Tuple[Claim, Verdict]]
    stage: str
    facts: Facts

    @property
    def verdicts(self) -> List[Verdict]:
        return list(dict.fromkeys(v for _, v in self.fired))

    @property
    def status(self) -> str:
        return {0: "gap", 1: "derived"}.get(len(self.verdicts), "clash")


def judge(s: Shape, stage: str = "today", model: Optional[Model] = None) -> Judgement:
    """Apply every claim of `model` in force at `stage` to a shape (binding.judge's rule)."""
    model = BASE if model is None else model
    f = facts(s, stage, model)
    use = "read" if f.reads else "end"
    fired = [
        (c, c.verdict(s, f))
        for c in model.claims
        if c.stage in STAGES[stage] and use in c.uses and c.guard(s, f)
    ]
    return Judgement(s, fired, stage, f)


# What a read that finds no value raises: an unassigned local checked at run time, a None in an `int`.
MISSED = {"today": "UnboundLocalError", "ruled": "TypeError"}
NULLABLE = "InvalidOperationException"  # what today's read of an empty `T | None` or `T?` raises
DEFAULT = 0


def predict(j: Judgement) -> str:
    """The observation a derived judgement predicts (ruling_evidence's spelling)."""
    (v,) = j.verdicts
    if v[0] == "refuse":
        return f"refused:{v[1]}"
    # a read the rule proved is not checked at run time: were the proof wrong, it would read the default too
    rests = any(c.id in ("read-default", "read-assigned") for c, _ in j.fired)
    lines, _, missed = execute(j.shape, DEFAULT if rests else UNSET)
    printed = "".join(line + "\n" for line in lines)
    if missed:
        how = NULLABLE if j.stage == "today" and (j.facts.fact("loose") or j.facts.fact("strict")) else MISSED[j.stage]
        return f"raises:{how}" + ("\n" + printed if printed else "")
    return "runs:" + printed


UNREACHABLE = "SPY0450"


def warns(j: Judgement) -> bool:
    """A program that compiles draws the unreachable-code warning."""
    return j.facts.dead


def with_cell(
    table: str, row: str, prop: str, value: object, model: Optional[Model] = None
) -> Model:
    model = BASE if model is None else model
    rows = getattr(model, table)
    return replace(model, **{table: {**rows, row: {**rows[row], prop: value}}})


# --------------------------------------------------------------------------------------------
# Where the compiler is not the model. A class is the cells the compiler has instead, so `COMPILER` is
# the model with all of them changed, and predicts what each shape does today; or it is a guard with the
# observation the defect gives, where the analysis is right and the lowering is not.
# --------------------------------------------------------------------------------------------
@dataclass(frozen=True)
class Divergence:
    id: str
    issue: str  # its open tracker
    what: str
    cells: Tuple[Tuple[str, str, str, object], ...] = ()
    guard: Optional[Callable[[Shape, Facts], bool]] = None
    seen: str = ""  # what every shape the guard holds does


EITHER = "either"  # the answer depends on the compiler's blocks, which the model does not have: both are allowed
NARROWED = tuple(f for f, row in FACTS.items() if row["loose"] or row["strict"])
STORED_ = tuple(f for f in NARROWED if FACTS[f]["store"] == "gen" or f == "stored")
TESTS = tuple(f for f in NARROWED if f not in ("stored", "filled"))


def _arm(s: Shape, name: str) -> Body:
    arms = CONSTRUCTS[s.construct]["arms"]
    return s.bodies[arms.index(name)] if name in arms else ()


DIVERGENCES: Tuple[Divergence, ...] = (
    Divergence("endless-loop-ends", "#2956",
               "`while True:` is given a way past its test: a read after it, or the end of the function, counts as "
               "reached (SPY0600, SPY0266) and is not reported unreachable",
               (("constructs", "while-true", "edges", CONSTRUCTS["while-true"]["edges"] + ("head>out",)),)),
    Divergence("only-the-end-runs-finally", "#3059",
               "the analysis enters a `finally` from the end of the arms and from nowhere else: it lets a `return`, "
               "`raise`, `break` or `continue` pass it by, and an exception no handler names (each runs it)",
               tuple(("constructs", c, "through", ("next",)) for c in CONSTRUCTS if CONSTRUCTS[c]["final"])),
    Divergence("a-store-is-not-on-the-path", "#2488",
               "a store's narrowing is kept by the block it stands in, not by the paths: one in an arm neither makes "
               "nor ends a narrowing for what follows the arm",
               tuple(("facts", f, "store", "") for f in STORED_)),
    Divergence("an-exception-drops-every-test", "#3060",
               "where an exception may arrive, no narrowing by a test is left, whatever held at the `try`",
               tuple(("facts", f, "raise_", "none") for f in TESTS)),
    Divergence("a-swallowed-exception-is-no-path", "#3060",
               "narrowing does not take the edge a swallowing manager adds (the assigned-before-read rule does)",
               tuple(("facts", f, "swallow", False) for f in TESTS)),
    Divergence("an-unreachable-read", "#2488",
               "a narrowed read no path reaches is refused where no edge enters its block; a narrowing made by a guard "
               "above the construct is kept in a block after that one, and one made by a store above it is kept in both",
               tuple(("facts", f, "vacuous", EITHER if f.startswith("guarded") else False)
                     for f in NARROWED if f != "stored")),
    Divergence("else-return-throws", "#3061",
               "a `try` whose `else` holds a `return` ends with `throw new InvalidOperationException(\"unreachable\")`, "
               "which runs when a handler falls through",
               guard=lambda s, f: "r" in _arm(s, "else") and not CONSTRUCTS[s.construct]["loop"]
               and bool({"x", "?x"} & set(_arm(s, "body"))) and not {"r", "x"} & set(_arm(s, "handler")),
               seen="raises:InvalidOperationException"),
    Divergence("else-that-leaves-is-cs0161", "#3061",
               "an `else` every path leaves by is lowered to `if (flag) { ... }`, and Roslyn sees the way past it: "
               "CS0161 behind SPY0908",
               guard=lambda s, f: not f.reads and not f.ends and bool({"r", "x"} & set(_arm(s, "else")))
               and (bool(CONSTRUCTS[s.construct]["loop"])
                    or bool(_arm(s, "handler")) and "x" in _arm(s, "else") and not _arm(s, "body")),
               seen="crashes:SPY0908"),
)  # fmt: skip


def compiler(without: str = "") -> Model:
    """The model with every cell of DIVERGENCES changed (but those of the class `without`)."""
    model = BASE
    for d in DIVERGENCES:
        for cell in d.cells if d.id != without else ():
            model = with_cell(*cell, model=model)
    return model


COMPILER = compiler()


def today(s: Shape, model: Optional[Model] = None, without: str = "") -> FrozenSet[str]:
    """What the compiler does with a shape today: one observation, or two where its answer depends
    on its blocks (EITHER)."""
    model = COMPILER if model is None else model
    row = model.facts[s.fact]
    answers = (True, False) if row["vacuous"] == EITHER else (row["vacuous"],)
    out = set()
    for vacuous in answers:
        j = judge(s, "today", with_cell("facts", s.fact, "vacuous", vacuous, model))
        seen = predict(j)
        if not seen.startswith("refused:"):
            seen = next((d.seen for d in DIVERGENCES if d.guard and d.id != without and d.guard(s, j.facts)), seen)
        out.add(seen)
    return frozenset(out)


def flips() -> Iterator[Tuple[Tuple[str, str, str, str], Model]]:
    """Every cell of the two tables changed, one at a time: ((table, row, property, which), the model). An
    edge, an exit, a way through a `finally` is taken out; a boolean is turned; what a store or an exception
    edge does is given its other value. (`loop` says what an arm may hold, so `shapes` reads it and the graph
    does not; `returns` has no variable, so no fact to turn.)"""
    for name, row in CONSTRUCTS.items():
        for prop in ("edges", "through"):
            for i, which in enumerate(row[prop]):
                yield ("constructs", name, prop, which), with_cell(
                    "constructs", name, prop, row[prop][:i] + row[prop][i + 1 :])  # fmt: skip
        for arm, goes in row["exits"].items():
            for e in goes:
                rest = {**row["exits"], arm: {k: v for k, v in goes.items() if k != e}}
                yield ("constructs", name, "exits", e), with_cell("constructs", name, "exits", rest)
        for edge, way in row["test"].items():
            yield ("constructs", name, "test", edge), with_cell(
                "constructs", name, "test", {**row["test"], edge: not way})  # fmt: skip
        if row["swallows"]:
            yield ("constructs", name, "swallows", ""), with_cell("constructs", name, "swallows", False)
    for name, row in FACTS.items():
        if not row["slot"]:
            continue
        for prop, value in row.items():
            if isinstance(value, bool):
                yield ("facts", name, prop, ""), with_cell("facts", name, prop, not value)
        if row["store"]:
            for other in {"gen", "kill", ""} - {row["store"]}:
                yield ("facts", name, "store", other), with_cell("facts", name, "store", other)
        yield ("facts", name, "raise_", "none"), with_cell("facts", name, "raise_", "none")


def uses(s: Shape, table: str, row: str) -> bool:
    """A shape the row can move: it has the construct, or is about the fact."""
    return s.fact == row if table == "facts" else row in _all_constructs(s)
