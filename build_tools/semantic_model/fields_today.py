"""What `sharpyc` does with the fields of an object under construction (fields.py), stated as the model with defects.

None of R-RM to R-RV is built, and the model's stage `today` has the pages as they are without them. What the compiler does
otherwise than those is mostly one thing: it does not ask whether a field gets a value, and the CLR has a zero there.
"""

from __future__ import annotations

from dataclasses import dataclass, replace
from functools import lru_cache
from typing import Iterable, Mapping, Tuple

from .fields import BASE, BASE_FIRST, BASES, EMPTY, HOSTS, SLOTS, Shape, execute, judge, refusals, settled
from .pieces import Divergence, cells, compiler

# The steps, for a slot, a host or a base:
#   assigned  a field that some `__init__` leaves unassigned, and that may not rest on its default, is refused
#   checked   a read that finds no value, where there is no default to rest on, raises
#   chained   an `__init__` that chains to another has assigned what that one assigns
#   own       what has no code of its own is refused with one: a base call that is not there, and that needs an argument
#   argument  the argument of `super().__init__(...)` may name `self`
STEPS = {**dict.fromkeys(SLOTS, ("assigned", "checked")), **dict.fromkeys(HOSTS, ("chained",)),
         **dict.fromkeys(BASES, ("own", "argument"))}  # fmt: skip


@dataclass(frozen=True)
class Compiler:
    steps: Mapping[str, Mapping[str, object]]


RIGHT = Compiler({row: dict.fromkeys(steps, True) for row, steps in STEPS.items()})
DEFECTS: Tuple[Divergence, ...] = (
    Divergence("a-field-is-not-asked-for", EMPTY,
               "a class whose `__init__` leaves a field without a value is accepted; only a `property init` is asked for",
               cells("assigned", tuple(x for x in SLOTS if x != "init"))),
    Divergence("a-read-too-early-is-the-default", EMPTY,
               "a read that finds no value gives the zero of the type, `None` for a `str`",
               cells("checked", SLOTS)),
    Divergence("a-chained-struct-init-is-refused", EMPTY,
               "a struct's `__init__` that chains to one that assigns every field is refused as if it assigned none (SPY0252)",
               cells("chained", ("struct",))),
    Divergence("a-missing-base-call-is-an-internal-error", BASE_FIRST,
               "where the base's `__init__` needs an argument and nothing calls it, C# refuses what is written (CS7036, SPY0908)",
               cells("own", ("takes",))),
    Divergence("a-base-argument-names-self", BASE_FIRST,
               "`super().__init__(self.x)` is written as `: base(this.X)`, which C# refuses (CS0027, SPY0908)",
               cells("argument", ("takes",))),
)  # fmt: skip


@lru_cache(maxsize=None)
def made(defects: Tuple[Divergence, ...]) -> Compiler:
    return compiler(RIGHT, defects)


def unchained(s: Shape) -> Shape:
    """The program where no `__init__` of this class calls another."""
    return replace(s, events=tuple(e for e in s.events or () if e != "c"))


def today(s: Shape, defects: Iterable[Divergence] = DEFECTS) -> str:
    """What the compiler with these defects does: `runs:` and what is printed, what is raised, or the error codes. Where no page
    names the code of a refusal it is `*`."""
    steps = made(tuple(defects)).steps
    slot, other, host, base = steps[s.slot], steps["str"], steps[s.host], steps[s.base]
    j, struct = judge(s), HOSTS[s.host]["value"]
    answers, no = settled(j), set()
    if struct:
        no |= {"SPY0252"} if "ends" in refusals(answers) else set()
        if not host["chained"] and "c" in s.tokens:
            no |= {"SPY0252"} if "ends" in refusals(settled(judge(unchained(s)))) else set()
    else:
        asked = {"x": slot["assigned"], "y": other["assigned"]}  # `y` is a `str`
        no |= {"SPY0426" if x == "x" and SLOTS[s.slot]["init_only"] else "*" for x in j.facts.unassigned if asked[x]}
    no |= {"SPY0292"} if answers["order"] == "no" else set()
    if answers["call"] == "refused":
        no |= {"*"} if base["own"] else set() if no else {"CS7036", "SPY0908"}
    if not base["argument"] and {"^x", "^h"} & set(s.tokens) and not no:
        no = {"CS0027", "SPY0908"}
    return ",".join(sorted(no)) or execute(s, BASE, {**answers, "unset": "raises" if slot["checked"] else "default"})
