"""What `sharpyc` does with a body that runs later (later.py), stated as the model with defects.

The C# that it writes is right: a closure is a closure, and a `defer` is a `finally` of its own block. What is wrong is the
analysis that says whether the variable has a value (DefiniteAssignmentAnalysis over ControlFlowGraphBuilder's graph). It
asks another question than the model in the five ways of STEPS, and a read that it lets through finds the zero of the type.
"""

from __future__ import annotations

from dataclasses import dataclass, field, replace
from functools import lru_cache
from typing import Iterable, Mapping, Tuple

from .later import BASE, BODIES, Facts, Model, Shape, execute, judge, settled
from .pieces import Divergence, cells, compiler

# The steps, for each body:
#   clauses    a read in an iterable or a condition of a generator expression is asked, as one in its element is
#   iterated   the body of a generator expression is asked where it is iterated, not where it is written
#   left       a deferred body is asked at the end of its own block, on every way out of it, and not at the end of the function
#   seen       the store that a body makes counts where it has run
#   checked    a read that may find no value, and is not refused, raises where it finds none
STEPS = ("clauses", "iterated", "left", "seen", "checked")


@dataclass(frozen=True, eq=False)
class Compiler(Model):
    steps: Mapping[str, Mapping[str, object]] = field(default_factory=dict)


RIGHT = Compiler(BASE.bodies, BASE.homes, BASE.claims, {b: dict.fromkeys(STEPS, True) for b in BODIES})
DEFECTS: Tuple[Divergence, ...] = (
    Divergence("a-clause-is-not-asked", "#2144",
               "a read in an iterable or a condition of a comprehension or a generator expression is never refused",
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


def missing_at_the_end(s: Shape) -> bool:
    """Whether a deferred read is refused where all of them are asked at the end of the function, the last first. Nothing
    is asked where no statement falls through to there. A loop and an `if` may be passed by, so a store inside is none."""
    if not s.falls or BASE.homes[s.home]["value"]:
        return False
    inside = s.loop
    has = False
    for e in s.events:
        inside = {"{": True, "}": False}.get(e, inside)
        has = has or (e == "s" and not inside)
    return not has and s.events.index("m") > (s.events.index("d") if "d" in s.events else -1)


def refused(s: Shape, c: Compiler) -> bool:
    does, j = c.steps[s.body], judge(s)
    if not does["clauses"]:
        return False
    asked = s
    if "c" in s.events and not does["seen"]:
        asked = replace(s, events=tuple(e for e in s.events if e not in ("c", "?c")))  # the calls leave no store
    if BODIES[s.body]["deferred"] and not does["left"]:
        own = BODIES[s.body]["writes"] and bool(Facts(s, BASE, {**settled(j), "when": "never"}).misses_by_text)
        return own or missing_at_the_end(s)
    if not does["iterated"]:
        return Facts(s, BASE, {**settled(j), "when": "made"}).misses
    return settled(judge(asked))["unset"] == "refused"


def today(s: Shape, defects: Iterable[Divergence] = DEFECTS) -> str:
    """What the compiler with these defects does: `runs:` and what is printed, what is raised, or the error code."""
    c = made(tuple(defects))
    if refused(s, c):
        return "SPY0600"
    answers = settled(judge(s))
    late = "raises" if c.steps[s.body]["checked"] else "default"
    return execute(s, c, {**answers, "unset": late})
