"""What `sharpyc` does with the order of a call (order.py), stated as the model with defects.

The emitter writes one C# expression for the call, and C# evaluates that from left to right. So a call goes wrong in two
ways. An argument that C# has no expression for becomes statements, which run ahead of the whole expression: what stands
to its left must be kept in a variable first. And where the signature has a `*rest` or a keyword-only parameter, the
arguments are written in the order of the parameters, by name.

What the compiler does on the way is a table, STEPS: for each route, what is right there. In the model all of it is, and
a defect is the cells the compiler has instead. Which argument fills which parameter is slice 1's (calls_today.py), with
its defects, as one step here. `today` with no defect does what the model allows, and with all of them what was measured,
to the last error code.
"""

from __future__ import annotations

from dataclasses import dataclass, field, replace
from functools import lru_cache
from typing import Dict, Iterable, List, Mapping, Sequence, Tuple, Union

from . import calls, calls_today
from .calls import BY_NAME
from .order import BASE, CALLEE, ROUTES, Event, Facts, Model, Shape, body, bound_call, facts, run
from .pieces import Divergence, cells, compiler

# What becomes statements in C#. A tuple is put in a variable, whose items are then the arguments.
STATEMENTS = ("step", "set-step", "pair")
LISTS = tuple(a for a, row in BASE.args.items() if row["gives"] == "*l")

# The steps:
#   bound     each argument fills its parameter (slice 1)
#   written   the arguments are evaluated as they are written, not as the parameters are
#   kept      where the signature has an order of its own, what stands left of a statement is kept first
#   together  elsewhere, a positional argument is kept before a statement of a keyword one, and the keyword ones too
#   callee    the callee is kept before the statements of an argument
#   taken     the items of a spread are taken before the next argument
#   once      an argument before a spread is evaluated once
#   placed    statements have a place where the call stands
#   opened    `print(*xs)` prints the items of a list
#   piped     `x |> f()` passes `x` where the first parameter of `f` is a `*rest`
#   tested    `o()?.m(...)` tests `o()` before the statements of an argument
STEPS = ("bound", "written", "kept", "together", "callee", "taken", "once", "placed", "tested", "opened", "piped")


@dataclass(frozen=True)
class Compiler(Model):
    steps: Mapping[str, Mapping[str, object]] = field(default_factory=dict)


RIGHT = Compiler(BASE.args, BASE.routes, BASE.claims, {r: dict.fromkeys(STEPS, True) for r in ROUTES})
SAYS = ("method", "value", "call", "maybe", "gone")
BINDS = calls_today.made(calls_today.DEFECTS)
DEFECTS: Tuple[Divergence, ...] = (
    Divergence("an-argument-fills-another-parameter", "#2944", "slice 1's defects: calls_today.DEFECTS", cells("bound", ROUTES)),
    Divergence("the-order-of-the-parameters", "#2694",
               "a call of a signature with a `*rest` or a keyword-only parameter evaluates its arguments in the order of the "
               "parameters, the required ones first",
               cells("written", ROUTES)),
    Divergence("nothing-is-kept-by-name", "#2694",
               "such a call runs the statements of an argument before the arguments to its left",
               cells("kept", ROUTES)),
    Divergence("a-keyword-is-generated-apart", "#2694",
               "elsewhere the statements of a keyword argument run before every argument left of it",
               cells("together", ROUTES)),
    Divergence("the-callee-is-not-kept", "#2694",
               "`o().m(...)` evaluates `o()` after the statements of an argument",
               cells("callee", SAYS)),
    Divergence("items-are-taken-late", "#2694",
               "the items of a list or a generator spread beside another value of `*rest` are taken after all the arguments",
               cells("taken", ROUTES)),
    Divergence("an-argument-runs-twice", "#2694",
               "where a fixed parameter takes from a spread tuple, the statements of an argument before it run two times",
               cells("once", ROUTES)),
    Divergence("a-base-call-has-no-place", "#2939",
               "the statements of an argument of `super().__init__(...)` are lost: CS0103",
               cells("placed", ("super-init",))),
    Divergence("print-takes-a-list-whole", "#2944",
               "`print(*xs)` with a list prints the list, and beside another argument is CS1929",
               cells("opened", ("print",))),
    Divergence("a-pipe-loses-its-value", "#2944",
               "`x |> f(...)` drops `x` where the first parameter of `f` is a `*rest`, and an `x` without statements is not "
               "even evaluated; the next value counts as the second parameter's, so a keyword for that one is SPY0235",
               cells("piped", ("pipe",))),
    Divergence("the-statements-before-the-test", "#2939",
               "`o()?.m(...)` runs the statements of an argument, and then `o()`, where `o()` is None",
               cells("tested", ("gone",))),
)  # fmt: skip


@lru_cache(maxsize=None)
def made(defects: Tuple[Divergence, ...]) -> Compiler:
    return compiler(RIGHT, defects)


@lru_cache(maxsize=None)
def bound(s: calls.Shape) -> Union[Dict[str, object], str]:
    """Slice 1's compiler: what each parameter gets, or the codes."""
    codes = calls_today.today(s)
    if not codes.startswith("runs:"):
        return codes
    return calls_today.bind(calls_today.csharp_order(s), calls_today.lower(s, BINDS, calls.facts(s)))  # type: ignore[arg-type]


def bound_as(s: Shape) -> str:
    """The callee of slice 1 that the compiler lowers this one as."""
    return s.route if s.route in calls.ROUTES else "method" if s.route in ("maybe", "gone") else "function"


def lost(s: Shape, does: Mapping[str, object]) -> int:
    """How many arguments the C# call has not: the piped one, where the first parameter is a `*rest`."""
    return int(s.route == "pipe" and s.params[0].kind == "rest" and not does["piped"])


def call_of(s: Shape, without: int) -> calls.Shape:
    return replace(bound_call(replace(s, args=s.args[without:])), route=bound_as(s))


def places(s: Shape, without: int) -> Dict[int, int]:
    """The argument each of slice 1's values stands for."""
    out = {BY_NAME[a.name]: i for i, a in enumerate(s.args) if a.name}
    values = [v for _, v in calls.passed(call_of(s, without))]
    for i, some in zip([i for i, a in enumerate(s.args) if not a.name and i >= without], values):
        out.update(dict.fromkeys(some, i))
    return out


def by_parameter(s: Shape, without: int) -> Tuple[List[int], List[int]]:
    """Where the signature has an order of its own: the arguments as they are generated, in the order of the parameters,
    and as they are written in the C# call, the required parameters first. What `*rest` takes is last in both."""
    call = call_of(s, without)
    at = calls.facts(call).walk[0]
    place, keywords = places(s, without), {a.name: i for i, a in enumerate(s.args) if a.name}

    def of(params: Sequence[calls.Param]) -> List[int]:
        fixed = [keywords[p.name] if p.name in keywords else place[at[p.name][0]]
                 for p in params if p.kind != "rest" and (p.name in keywords or p.name in at)]  # fmt: skip
        return list(dict.fromkeys([*fixed, *range(without, len(s.args))]))

    return of(s.params), of(calls_today.csharp_order(call))


def order(s: Shape, does: Mapping[str, object], f: Facts) -> List[Event]:
    """What the C# program does, in its order, up to the taking of the items."""
    everything = range(len(s.args))
    own = any(p.kind in ("rest", "named") for p in s.params) and bool(does["bound"] or BINDS.steps[bound_as(s)]["ordered"])
    gone = lost(s, does)
    generated, emitted = by_parameter(s, gone) if own and not does["written"] else 2 * (list(everything)[gone:],)
    statement = {i for i in everything if s.args[i].does in STATEMENTS}
    kept = {i for at, i in enumerate(generated) for later in generated[at + 1 :]
            if later in statement and (does["kept"] if own else does["together"] or not s.args[later].name)}  # fmt: skip
    first = [i for i in (*range(gone), *generated) if i in statement | kept]
    if own and not does["once"]:  # the spread has no name: the call is generated again, as it is written
        fixed = [p for p in s.params if p.kind == "plain"]
        first = [i for i in first if any(i < at < len(fixed) for _, at in f.taken)] + first
    callee = [CALLEE] if f.has("says") else []
    if not f.called and does["tested"]:
        return callee
    ahead = [("arg", i) for i in first]
    inline = [("arg", i) for i in emitted if i not in first and f.called]
    return [*callee, *ahead, *inline] if does["callee"] else [*ahead, *callee, *inline]


def today(s: Shape, defects: Iterable[Divergence] = DEFECTS) -> str:
    """What the compiler with these defects does: `runs:` and what is printed, or every error code it reports."""
    c = made(tuple(defects))
    f, does = facts(s, c), c.steps[s.route]
    gone = lost(s, does)
    if gone and {a.name for a in s.args} & {p.name for p, a in zip(s.params, s.args) if not a.name}:
        return "SPY0235"
    filled = None if does["bound"] else bound(call_of(s, gone))
    nowhere = not does["placed"] and any(a.does in STATEMENTS for a in s.args)
    if isinstance(filled, str) and (filled.startswith("SPY") or not nowhere):
        return filled
    if nowhere:
        return "CS0103,SPY0908"
    whole = not does["opened"] and any(a.does in LISTS for a in s.args)
    if whole and len(s.args) > 1:
        return "CS1929,SPY0908"
    happens = order(s, does, f)
    if f.called:
        late = not does["taken"] and sum(not a.name for a in s.args) > 1
        for e in f.taken:
            happens.insert(len(happens) if late else happens.index(("arg", e[1])) + 1, e)
        # slice 1's compiler fills a parameter that has a default: that one is not evaluated
        left = {n for n, v in filled.items() if v == calls.DEFAULTS.get(n)} if isinstance(filled, dict) else set(s.late)
        happens += [e for e in f.defaults if s.params[e[1]].name in left]
        happens.append(("body", 0))

    def prints(_: Shape, got: Dict[int, List[int]], default: Dict[str, int]) -> str:
        if whole:
            return str(got[0])
        return shown(s, filled, gone, got, default) if isinstance(filled, dict) else body(s, got, default)

    return run(f, tuple(happens), prints)


def shown(s: Shape, filled: Mapping[str, object], without: int, got: Dict[int, List[int]], default: Dict[str, int]) -> str:
    """What the callee prints where slice 1's compiler puts the values."""
    place = places(s, without)
    first = {i: min(v for v, at in place.items() if at == i) for i in place.values()}

    def real(v: int) -> List[int]:
        """What slice 1's value `v` is here: an item of its argument, and of `l` as many as it has by then."""
        if v < 0:
            return [v]
        i, nth = place[v], v - first[place[v]]
        return got[i][nth : nth + 1] if s.args[i].does != "held" else [] if nth else got[i]

    out: List[str] = []
    for p in s.params:
        v = filled[p.name]
        if p.kind != "rest":
            out.append(str(default.get(p.name, real(v)[0])))  # type: ignore[arg-type]
            continue
        many = [x for one in v for x in real(one)]  # type: ignore[attr-defined]
        if s.route == "print":
            return " ".join(map(str, many))
        out.append(str(many))
    return " ".join(["body", *out])
