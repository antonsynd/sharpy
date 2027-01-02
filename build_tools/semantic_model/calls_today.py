"""What `sharpyc` does with a call (calls.py), stated as the model with defects.

Two steps, as in the compiler: the checks refuse a call, and a call they accept is lowered to a C# call, which C#
binds to the C# signature by its own rules. That signature is in another order than the Sharpy one (C# wants what
is required first and `params` last), so an argument written without a name can land elsewhere.

What the compiler does on the way is a table, STEPS: for each route, what is right there. In the model all of it is,
on every route (a route changes nothing); a defect is the cells the compiler has instead. `today` with no defect does
what the model allows, and with all of them what was measured, to the last error code.
"""

from __future__ import annotations

from dataclasses import dataclass, field, replace
from functools import lru_cache
from typing import Dict, Iterable, List, Mapping, Sequence, Tuple, Union

from .binding import fire
from .calls import BASE, BY_NAME, DEFAULTS, KINDS, OPEN, ROUTES, Facts, Model, Param, Shape, facts, passed, ran, shown
from .pieces import Divergence, cells, compiler

# The checks:
#   placed    a position does not fill a keyword-only parameter
#   asked     each required parameter is asked for
#   looked    each keyword is looked up
#   matched   a keyword is compared with what a spread fills
#   counted   the count is refused before a keyword is
#   measured  a list is refused where no `*rest` takes it
# and the lowering:
#   ordered   the arguments are put into the order of the C# signature, by name
#   written   a default is written out where values for `*rest` follow
#   expanded  a spread is its items, wherever it stands
#   held      the variable a spread tuple is put in is one the call can see
#   called    the written `__init__` runs wherever it can
STEPS = ("placed", "asked", "looked", "matched", "counted", "measured", "ordered", "written", "expanded", "held", "called")
SKIPS: Dict[str, Tuple[str, ...]] = {  # the claims a check that is not made leaves out
    "placed": ("no-place-left",),
    "asked": ("required-is-given",),
    "looked": ("keyword-names-a-parameter", "positional-only", "filled-once"),
}


@dataclass(frozen=True)
class Compiler(Model):
    steps: Mapping[str, Mapping[str, object]] = field(default_factory=dict)


# A wrong count ends the checks, one of the positions too: the specification gives no order between that and a keyword.
ENDS = tuple(replace(r, winners=(*r.winners, "no-place-left")) for r in BASE.resolutions)
RIGHT = Compiler(BASE.kinds, BASE.gives, BASE.routes, BASE.claims, ENDS, {r: dict.fromkeys(STEPS, True) for r in ROUTES})


MEMBER = ("method", "self", "inherited", "interface")
DEFECTS: Tuple[Divergence, ...] = (
    Divergence("missing-is-only-counted", "#2969",
               "a call that passes enough arguments is not asked whether each required parameter got one: CS7036, or "
               "a keyword-only parameter after `*rest` silently takes a positional value",
               cells("asked", ROUTES)),
    Divergence("a-position-fills-a-keyword-only", "#2969",
               "a call through a member, and `super().__init__`, lets a position fill a keyword-only parameter",
               cells("placed", (*MEMBER, "static", "super", "super-init"))),
    Divergence("keywords-are-not-looked-at", "#2969",
               "a static method and `super().m` check no keyword: one that names nothing is CS1739, one for a "
               "positional-only parameter is accepted, and a value given twice is moved into `*rest`",
               cells("looked", ("static", "super"))),
    Divergence("a-keyword-before-the-count", "#2969",
               "a call through a member, and `super().__init__`, reports the keyword and then the count, which "
               "the specification puts first",
               cells("counted", (*MEMBER, "super-init"))),
    Divergence("a-base-call-forgets-its-spread", "#2944",
               "`super().__init__(*t, a=1)`, where a position fills `a` already, is not SPY0235: a crash, or the count alone",
               cells("matched", ("super-init",))),
    Divergence("a-list-counts-as-one", "#2944",
               "a spread of a list is taken for one argument: it is refused only by a function or a constructor "
               "without a `*rest`, and elsewhere stands for one parameter (CS1503, SPY0518)",
               (("gives", "*l", "count", 1), *cells("measured", (*MEMBER, "static", "super", "super-init", "call")))),
    Divergence("the-rest-fills-a-default", "#2944",
               "a parameter left to its default is not written in the C# call, so the first values meant for "
               "`*rest` fill it",
               cells("written", ROUTES)),
    Divergence("a-spread-is-not-its-items", "#2944",
               "a spread beside another argument: refused (SPY0518) where there is no `*rest` and no keyword-only "
               "parameter; written as it stands where a fixed parameter takes from it; and in `*rest` a tuple beside a "
               "value is CS1929 or CS1503, where a list is right",
               cells("expanded", ROUTES)),
    Divergence("super-names-no-argument", "#2944",
               "`super().m(...)` and `super().__init__(...)` are lowered as they are written, in the Sharpy order, to "
               "a signature in the C# order; a spread beside another argument there is SPY0518",
               cells("ordered", ("super", "super-init"))),
    Divergence("a-base-call-loses-its-tuple", "#2944",
               "`super().__init__(*t)` with a tuple puts it in a variable that the C# `: base(...)` cannot see: CS0103",
               cells("held", ("super-init",))),
    Divergence("a-struct-wants-its-arguments", "#2023",
               "`V()` is refused where the written `__init__` has a required parameter",
               (("routes", "struct", "empty", False),)),
    Divergence("a-struct-skips-its-defaults", "#2023",
               "`V()` runs no `__init__` where each parameter of the written one has a default: C# picks the empty "
               "constructor, so a field is silently zero and not its default",
               cells("called", ("struct",))),
)  # fmt: skip


@lru_cache(maxsize=None)
def made(defects: Tuple[Divergence, ...]) -> Compiler:
    return compiler(RIGHT, defects)


def many(p: Param) -> bool:
    return KINDS[p.kind]["many"]


def by_position(p: Param) -> bool:
    return KINDS[p.kind]["position"]


def refused(s: Shape, m: Compiler) -> List[str]:
    """The codes of the checks. A list that nothing can take ends them."""
    does, f = m.steps[s.route], facts(s, model=m)
    if does["measured"] and facts(s).uncounted and not any(map(many, s.params)):  # a name is found twice before that
        return [OPEN] + (["SPY0235"] if len(set(s.names)) < len(s.names) else [])
    skipped = {claim for step, claims in SKIPS.items() if not does[step] for claim in claims}
    if not does["matched"] and any(g != "v" for g in s.gives):
        skipped.add("filled-once")
    asked = [c for c in m.claims if c.id not in skipped]
    fired = fire(asked, "today", "bind", s, f, m.resolutions if does["counted"] else ())
    return [str(v[1]) for _, v in fired if v[0] == "refuse"]


# An argument of a C# call: its name ("" for none), and an `int`, or an `int[]` as a tuple.
Arg = Tuple[str, object]


def csharp_order(s: Shape) -> List[Param]:
    """The parameters as the C# signature has them: required, optional, `params`; in each what a position may
    fill first."""
    return sorted(s.params, key=lambda p: (many(p), p.optional))


def reorders(params: Sequence[Param]) -> bool:
    """Whether the C# signature can have another order than this one, or a parameter no position fills."""
    return any(many(p) or not by_position(p) for p in params)


def lower(s: Shape, m: Compiler, f: Facts) -> Union[List[Arg], str]:
    """The arguments of the C# call, or the codes of the crash."""
    does = m.steps[s.route]
    values: List[Tuple[str, Tuple[int, ...]]] = []
    for g, items in passed(s):
        whole = g != "v" and (not does["expanded"] or f.uncounted)
        values += [(g, items)] if whole else [("v", (x,)) for x in items]
    keywords = {n: BY_NAME[n] for n in s.names}

    def unnamed(some: Sequence[Tuple[str, Tuple[int, ...]]]) -> List[Arg]:
        return [("", x) for g, v in some for x in ((v,) if g == "*l" else v)]

    mixed = len(values) > 1 and any(g != "v" for g, _ in values)
    plain = not reorders(s.params)
    if mixed and (plain or not does["ordered"]):
        return "SPY0518"
    if not does["held"] and any(g == "*t" for g, _ in values):
        return "CS0103,SPY0908"
    as_written = unnamed(values) + list(keywords.items())
    if not does["ordered"] or plain:
        return as_written
    given: Dict[str, object] = {}
    used = 0
    for p in s.params:
        if p.name in keywords and not many(p):
            given[p.name] = keywords.pop(p.name)
        elif by_position(p) and not many(p) and used < len(values):
            if values[used][0] != "v":  # a spread has no name: what is left is written as it stands
                return unnamed(values) + list(keywords.items())
            given[p.name] = values[used][1][0]
            used += 1
    left = values[used:]
    if does["written"] and any(map(many, s.params)):
        given = {**{p.name: DEFAULTS[p.name] for p in s.params if p.optional}, **given}
    out: List[Arg] = [(p.name, given[p.name]) for p in csharp_order(s) if p.name in given] + list(keywords.items())
    if len(left) > 1 and any(g != "v" for g, _ in left) and any(map(many, s.params)):
        if any(g == "*t" for g, _ in left):  # `x.Concat(y)`, and a tuple is neither
            return ("CS1929" if left[0][0] == "*t" else "CS1503") + ",SPY0908"
        return [*out, ("", tuple(x for _, v in left for x in v))]
    return out + unnamed(left)


def bind(signature: Sequence[Param], args: Sequence[Arg]) -> Union[Dict[str, object], str]:
    """What C# gives each parameter, or the code of its refusal: a type that does not fit is found last."""
    names = [p.name for p in signature]
    fixed = [p.name for p in signature if not many(p)]
    last = next((p.name for p in signature if many(p)), "")
    got: Dict[str, object] = {}
    rest: List[object] = []
    moved = False  # a named argument stands out of its position
    fits = True
    for i, (name, value) in enumerate(args):
        if name:
            if name not in names:
                return "CS1739"
            if name in got or name == last and rest:
                return "CS1744"
            moved = moved or names.index(name) != i
            got[name] = value
        elif moved:
            return "CS8323"
        elif i < len(fixed):
            fits = fits and not isinstance(value, tuple)
            got[fixed[i]] = value
        elif not last or last in got:
            return "CS1501"
        else:
            rest.append(value)
    fits = fits and not (len(rest) > 1 and any(isinstance(x, tuple) for x in rest))
    rest = [got[last]] if last in got else rest
    got[last] = rest[0] if rest and isinstance(rest[0], tuple) else tuple(rest)
    if any(p.name not in got and not p.optional for p in signature):
        return "CS7036"
    return {**DEFAULTS, **got} if fits else "CS1503"


def filled(s: Shape, m: Compiler) -> Union[Dict[str, object], str]:
    """What each parameter gets in the C# call, or the codes of the crash."""
    args = lower(s, m, facts(s))
    return args if isinstance(args, str) else bind(csharp_order(s), args)


def today(s: Shape, defects: Iterable[Divergence] = DEFECTS) -> str:
    """What the compiler with these defects does: `runs:` and what is printed, or every error code it reports."""
    m = made(tuple(defects))
    f = facts(s, model=m)
    codes = refused(s, m)
    if codes:
        return ",".join(sorted(set(codes)))
    if f.empty:
        return ran(f)
    if not m.steps[s.route]["called"] and s.params and not s.gives and not s.names:
        return "runs:"  # `new C()`
    got = filled(s, m)
    if isinstance(got, str):
        return got if "SPY" in got else got + ",SPY0908"
    return "runs:" + shown(tuple(got[p.name] for p in s.params)) + "\n"
