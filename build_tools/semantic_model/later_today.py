"""What `sharpyc` does with a body that runs later (later.py), stated as the model with defects.

The C# that it writes is right: a closure is a closure, and a `defer` is a `finally` of its own block. What is wrong is the
analysis that says whether the variable has a value (DefiniteAssignmentAnalysis over ControlFlowGraphBuilder's graph). It
asks another question than the model in the five ways of STEPS, and a read that it lets through finds the zero of the type.
"""

from __future__ import annotations

from dataclasses import dataclass, replace
from functools import lru_cache
from typing import Iterable, Mapping, Tuple

from .later import BASE, BODIES, Facts, Shape, execute, judge, settled
from .pieces import Divergence, cells, compiler

# The steps, for each body:
#   clauses    a read in an iterable or a condition of a generator expression is asked, as one in its element is
#   iterated   the body of a generator expression is asked where it is iterated, not where it is written
#   left       a deferred body is asked at the end of its own block, on every way out of it, and not at the end of the function
#   seen       the store that a body makes counts where it has run
#   checked    a read that may find no value, and is not refused, raises where it finds none
STEPS = ("clauses", "iterated", "left", "seen", "checked")


@dataclass(frozen=True)
class Compiler:
    steps: Mapping[str, Mapping[str, object]]


RIGHT = Compiler({b: dict.fromkeys(STEPS, True) for b in BODIES})
DEFECTS: Tuple[Divergence, ...] = (
    Divergence("a-clause-is-not-asked", "#2144",
               "a read in an iterable or a condition of a comprehension or a generator expression is never refused, where "
               "that is not itself in a nested function",
               cells("clauses", ("gen-if", "gen-inner", "gen-first"))),
    Divergence("a-generator-is-asked-where-it-stands", "#2144",
               "a read in the element of a generator expression is refused where the variable gets its value before the "
               "generator is iterated",
               cells("iterated", ("gen",))),
    Divergence("a-defer-is-asked-at-the-end-of-the-function", "#3059",
               "every `defer` of a function is asked where the last statement of the function ends, whatever block it stands "
               "in and however that is left, and not at all in a function that ends in a `return`",
               cells("left", ("defer", "defer-set"))),
    Divergence("the-store-of-a-body-is-not-seen", "#2144",
               "a variable that gets its value in a call of a nested function has none after the call",
               cells("seen", ("def-set",))),
    Divergence("a-read-too-early-is-the-default", "#2788",
               "a read that the analysis lets through and that finds no value gives 0",
               cells("checked", BODIES)),
)  # fmt: skip


@lru_cache(maxsize=None)
def made(defects: Tuple[Divergence, ...]) -> Compiler:
    return compiler(RIGHT, defects)


def at_the_end(s: Shape) -> Shape:
    """The program the compiler asks about: what the function defers stands at its end, the last first."""
    rest = tuple(e for e in s.events if e not in "md") if not s.loop else ()  # a loop may be passed by, with its stores
    reads = "d" if BODIES[s.body]["writes"] else "m"
    deferred = tuple("m" if e == reads else "s" for e in reversed(s.events) if e in "md")
    return replace(s, body="comp", home="set" if BASE.homes[s.home]["value"] else "bare", events=rest + deferred, loop=False)


def refused(s: Shape, does: Mapping[str, object]) -> bool:
    """Each step that is wrong changes the program that is asked about, or where its body is asked."""
    if not does["clauses"]:
        return False
    if not does["left"]:
        returned = any(how == "made" for how, _ in judge(s).facts.missed)  # the value of the `return` is asked as it stands
        return returned or (s.falls and judge(at_the_end(s)).facts.misses)
    if not does["iterated"]:
        return Facts(s, BASE, {**settled(judge(s)), "when": "made"}).misses
    if not does["seen"]:
        s = replace(s, events=tuple(e for e in s.events if e not in ("c", "?c")))  # the calls leave no store
    return settled(judge(s))["allowed"] == "no"


def today(s: Shape, defects: Iterable[Divergence] = DEFECTS) -> str:
    """What the compiler with these defects does: `runs:` and what is printed, what is raised, or the error code."""
    does = made(tuple(defects)).steps[s.body]
    if refused(s, does):
        return "SPY0600"
    return execute(s, BASE, {**settled(judge(s)), "unset": "raises" if does["checked"] else "default"})
