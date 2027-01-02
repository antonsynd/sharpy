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

from dataclasses import dataclass, field
from functools import lru_cache
from typing import Dict, Iterable, List, Mapping, Sequence, Tuple, Union

from . import calls, calls_today
from .order import BASE, BODY, CALLEE, ROUTES, Event, Facts, Model, Shape, body, bound_call, facts, filled, places, run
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
#   declared  a default that is evaluated at each call is put where the body can read it
#   named     a keyword finds the parameter of such a default
STEPS = ("bound", "written", "kept", "together", "callee", "taken", "once", "placed", "tested", "opened", "piped",
         "declared", "named")  # fmt: skip


@dataclass(frozen=True)
class Compiler(Model):
    steps: Mapping[str, Mapping[str, object]] = field(default_factory=dict)


RIGHT = Compiler(BASE.args, BASE.routes, BASE.claims, {r: dict.fromkeys(STEPS, True) for r in ROUTES})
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
               cells("callee", ROUTES)),
    Divergence("items-are-taken-late", "#2694",
               "the items of a list or a generator spread beside another value of `*rest` are taken after all the arguments",
               cells("taken", ROUTES)),
    Divergence("an-argument-runs-twice", "#2694",
               "where a fixed parameter takes from a spread tuple, the statements of an argument before it run two times",
               cells("once", ROUTES)),
    Divergence("a-base-call-has-no-place", "#2939",
               "the statements of an argument of `super().__init__(...)` are lost: CS0103 (slice 1's "
               "a-base-call-loses-its-tuple is the same with the variable of a tuple)",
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
               cells("tested", ("maybe", "gone"))),
    Divergence("a-default-at-the-call-is-not-declared", "#2793",
               "`=>` at a parameter of an `__init__` or of a nested function: the body cannot read the parameter, CS0103",
               cells("declared", ("constructor", "super-init", "nested"))),
    Divergence("a-keyword-finds-no-such-default", "#2793",
               "a keyword for a parameter with `=>` is CS1739 in a call of a nested function or a base `__init__`",
               cells("named", ("nested", "super-init"))),
)  # fmt: skip


@lru_cache(maxsize=None)
def made(defects: Tuple[Divergence, ...]) -> Compiler:
    return compiler(RIGHT, defects)


@lru_cache(maxsize=None)
def bound(s: calls.Shape) -> Union[Dict[str, object], str]:
    """Slice 1's compiler: what each parameter gets, or the codes."""
    codes = calls_today.today(s)
    return calls_today.filled(s, BINDS) if codes.startswith("runs:") else codes


def lost(s: Shape, does: Mapping[str, object]) -> int:
    """How many arguments the C# call has not: the piped one, where the first parameter is a `*rest`."""
    return int(s.params[0].kind == "rest" and not does["piped"]) if s.params else 0


@lru_cache(maxsize=None)
def by_parameter(s: Shape, without: int) -> Tuple[List[int], List[int]]:
    """Where the signature has an order of its own: the arguments as they are generated, in the order of the parameters,
    and as they are written in the C# call, the required parameters first. What `*rest` takes is last in both."""
    call, place = bound_call(s, without), places(s, without)
    fills = {name: place[values[0]][0] for name, values in calls.facts(call).walk[0].items() if name != "rest"}
    fills.update({a.name: i for i, a in enumerate(s.args) if a.name})

    def of(params: Sequence[calls.Param]) -> List[int]:
        return list(dict.fromkeys([*(fills[p.name] for p in params if p.name in fills), *range(without, len(s.args))]))

    return of(s.params), of(calls_today.csharp_order(call))


def order(s: Shape, does: Mapping[str, object], f: Facts, without: int) -> List[Event]:
    """What the C# program does, in its order, up to the taking of the items."""
    callee = [CALLEE] if f.has("says") else []
    if not f.called and does["tested"]:
        return callee
    binds = calls_today.RIGHT if does["bound"] else BINDS
    own = calls_today.reorders(s.params) and bool(binds.steps[bound_call(s).route]["ordered"])
    generated = emitted = list(range(without, len(s.args)))
    if own and not does["written"]:
        generated, emitted = by_parameter(s, without)
    statement = [i for i, a in enumerate(s.args) if a.does in STATEMENTS]

    def keeps(i: int) -> bool:
        """What is generated before the argument `i` is put in variables first."""
        return i in statement and bool(does["kept"] if own else does["together"] or not s.args[i].name)

    last = max((at for at, i in enumerate(generated) if keeps(i)), default=0)
    first = [i for i in [*range(without), *generated] if i in statement or i in generated[:last]]
    if own and not does["once"]:  # the spread has no name: the call is generated again, as it is written
        fixed = [p for p in s.params if p.kind == "plain"]
        first = [i for i in first if i in statement and any(i < at < len(fixed) for _, at in f.taken)] + first
    ahead = [("arg", i) for i in first]
    inline = [("arg", i) for i in emitted if i not in first] if f.called else []
    return [*callee, *ahead, *inline] if does["callee"] else [*ahead, *callee, *inline]


def today(s: Shape, defects: Iterable[Divergence] = DEFECTS) -> str:
    """What the compiler with these defects does: `runs:` and what is printed, or every error code it reports."""
    c = made(tuple(defects))
    f, does = facts(s, c), c.steps[s.route]
    without = lost(s, does)
    if without and {a.name for a in s.args} & {p.name for p, a in zip(s.params, s.args) if not a.name}:
        return "SPY0235"
    call = bound_call(s, without)
    fills = filled(call) if does["bound"] else bound(call)
    nowhere = not does["placed"] and any(a.does in STATEMENTS for a in s.args)
    undeclared = ["CS0103"] * bool(s.late and not does["declared"])
    if isinstance(fills, str) and (fills.startswith("SPY") or not nowhere):
        return fills if fills.startswith("SPY") else ",".join([*undeclared, fills])
    if nowhere or isinstance(fills, str):
        return "CS0103,SPY0908"
    unnamed = ["CS1739"] * bool(not does["named"] and {a.name for a in s.args} & set(s.late))
    if undeclared or unnamed:
        return ",".join([*undeclared, *unnamed, "SPY0908"])
    whole = not does["opened"] and any(a.does in LISTS for a in s.args)
    if whole and len(s.args) > 1:
        return "CS1929,SPY0908"
    happens = order(s, does, f, without)
    if f.called:
        late = not does["taken"] and sum(not a.name for a in s.args) > 1
        for e in f.taken:
            happens.insert(len(happens) if late else happens.index(("arg", e[1])) + 1, e)
        # slice 1's compiler fills a parameter that has a default: that one is not evaluated
        happens += [e for e in f.defaults if fills[s.params[e[1]].name] in calls.DEFAULTS.values()]
        happens.append(BODY)
    return run(f, tuple(happens), lambda got, default: str(got[0]) if whole else body(f, fills, got, default, without))
