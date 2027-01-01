"""What `sharpyc` does with a call (calls.py), stated as the model with defects.

Two steps, as in the compiler: the checks refuse a call, and a call they accept is lowered to a C# call, which C#
binds to the C# signature by its own rules. That signature is in another order than the Sharpy one (C# wants what
is required first and `params` last), so an argument written without a name can land elsewhere.

Each row of DEFECTS can be taken out. With none of them `today` is what the model says; with all of them it is what
was measured.
"""

from __future__ import annotations

from typing import Dict, FrozenSet, List, Optional, Sequence, Tuple

from .calls import (
    BARRED,
    BY_NAME,
    COUNT,
    DEFAULTS,
    OPEN,
    SPREAD,
    TWICE,
    UNKNOWN,
    Facts,
    Param,
    Shape,
    facts,
    ran,
    shown,
)
from .pieces import Divergence

DEFECTS: Tuple[Divergence, ...] = (
    Divergence("missing-is-only-counted", "#2969",
               "a call that passes enough arguments is not asked whether each required parameter got one: CS7036, or "
               "a keyword-only parameter after `*rest` silently takes a positional value"),
    Divergence("a-position-fills-a-keyword-only", "#2969",
               "a call through a member, and `super().__init__`, lets a position fill a keyword-only parameter"),
    Divergence("keywords-are-not-looked-at", "#2969",
               "a static method and `super().m` check no keyword: one that names nothing is CS1739, one for a "
               "positional-only parameter is accepted, and a value given twice is moved into `*rest`"),
    Divergence("a-keyword-before-the-count", "#2969",
               "a call through a member, and `super().__init__`, reports the keyword and then the count, which "
               "the specification puts first"),
    Divergence("a-list-counts-as-one", "#2944",
               "a spread of a list is taken for one argument: it is refused only by a function or a constructor "
               "without a `*rest`, and elsewhere stands for one parameter (CS1503, SPY0518)"),
    Divergence("the-rest-fills-a-default", "#2944",
               "a parameter left to its default is not written in the C# call, so the first values meant for "
               "`*rest` fill it"),
    Divergence("a-spread-beside-a-value", "#2944",
               "a spread that is not the only argument, or stands before a fixed parameter: SPY0518, CS1929, CS1503"),
    Divergence("super-names-no-argument", "#2944",
               "`super().m(...)` and `super().__init__(...)` are lowered as they are written, in the Sharpy order, to "
               "a signature in the C# order; a spread there is SPY0518"),
    Divergence("a-struct-wants-its-arguments", "#2023",
               "`V()` is refused where the written `__init__` has a required parameter"),
    Divergence("a-struct-skips-its-defaults", "#2023",
               "`V()` runs no `__init__` where each parameter of the written one has a default: C# picks the empty "
               "constructor, so a field is silently zero and not its default"),
)  # fmt: skip
ALL: FrozenSet[str] = frozenset(d.id for d in DEFECTS)

# Which checks a route has.
#   place      a position may not fill a keyword-only parameter
#   keywords   each keyword is looked up; "late" where that is done before the count is refused
#   spread     a list is refused where there is no `*rest`
#   symbol     the lowering knows the callee's parameters, so it can order and name the arguments
ROUTE: Dict[str, Dict[str, bool]] = {
    **dict.fromkeys(("function", "nested", "constructor", "struct"),
                    {"place": True, "keywords": True, "first": False, "spread": True, "symbol": True}),
    "call": {"place": True, "keywords": True, "first": False, "spread": False, "symbol": True},
    **dict.fromkeys(("method", "self", "inherited", "interface"),
                    {"place": False, "keywords": True, "first": True, "spread": False, "symbol": True}),
    "static": {"place": False, "keywords": False, "first": False, "spread": False, "symbol": True},
    "super": {"place": False, "keywords": False, "first": False, "spread": False, "symbol": False},
    "super-init": {"place": False, "keywords": True, "first": True, "spread": False, "symbol": False},
}  # fmt: skip


def refused(s: Shape, f: Facts, defects: FrozenSet[str]) -> List[str]:
    """The codes of the checks."""
    route, many = ROUTE[s.route], any(f.has(p, "many") for p in s.params)
    on = defects.__contains__
    codes = [TWICE] if f.repeated else []
    if f.miscounted or f.empty and on("a-struct-wants-its-arguments"):
        codes.append(COUNT)
    # the places a list taken for one argument, and what stands beside it, would fill
    placed = f.given - len(s.names) if on("a-list-counts-as-one") and f.uncounted else 0
    places = [p.name for p in s.params if f.has(p, "position")]
    if (f.surplus or placed > len(places) and not many) and (route["place"] or not on("a-position-fills-a-keyword-only")):
        codes.append(COUNT)
    if f.missing and not on("missing-is-only-counted"):
        codes.append(COUNT)
    if f.uncounted and not (on("a-list-counts-as-one") and (many or not route["spread"])):
        codes.append(OPEN)
    if (route["keywords"] or not on("keywords-are-not-looked-at")) and (
        not f.miscounted or route["first"] and on("a-keyword-before-the-count")
    ):
        codes += [code for code, wrong in ((UNKNOWN, f.nameless), (BARRED, f.barred), (TWICE, f.twice)) if wrong]
        if set(places[:placed]) & set(s.names):
            codes.append(TWICE)
    return codes


# An argument of a C# call: its name ("" for none), and an `int`, or an `int[]` as a tuple.
Arg = Tuple[str, object]


def csharp_order(s: Shape) -> List[Param]:
    """The parameters as the C# signature has them: required, optional, `params`; in each what a position may
    fill first."""
    rank = {"named": 1, "rest": 2}
    return sorted(s.params, key=lambda p: (p.kind == "rest", p.optional, rank.get(p.kind, 0)))


def lower(s: Shape, defects: FrozenSet[str]) -> Tuple[Optional[List[Arg]], str]:
    """(the arguments of the C# call, "") or (None, the crash)."""
    values: List[Tuple[str, object]] = []
    at = 1
    for g in s.gives:
        items = tuple(range(at, at + (1 if g == "v" else SPREAD)))
        at += len(items)
        if g == "v" or "a-spread-beside-a-value" not in defects and not (g == "*l" and facts(s).uncounted):
            values += [("v", x) for x in items]
        else:
            values.append((g, items))
    by_name = {n: BY_NAME[n] for n in s.names}
    spreads = [g for g, _ in values if g != "v"]

    def unnamed(some: Sequence[Tuple[str, object]]) -> List[Arg]:
        return [("", x) for g, v in some for x in (v if g == "*t" else (v,))]  # type: ignore[union-attr]

    symbol = ROUTE[s.route]["symbol"] or "super-names-no-argument" not in defects
    ordered = any(p.kind in ("rest", "named") for p in s.params)
    if spreads and not symbol or not ordered and "*l" in spreads and len(values) > 1:
        return None, "crashes:SPY0518"
    if not ordered or not symbol:
        return unnamed(values) + list(by_name.items()), ""
    given: Dict[str, object] = {}
    used = 0
    for p in s.params:
        if p.kind == "rest":
            continue
        if p.name in by_name:
            given[p.name] = by_name.pop(p.name)
        elif p.kind != "named" and used < len(values):
            if values[used][0] != "v":  # a spread has no name: everything is written as it stands
                return unnamed(values) + list(by_name.items()), ""
            given[p.name] = values[used][1]
            used += 1
    left = values[used:]
    if left and "the-rest-fills-a-default" not in defects:
        given = {**{p.name: DEFAULTS[p.name] for p in s.params if p.optional}, **given}
    out: List[Arg] = [(p.name, given[p.name]) for p in csharp_order(s) if p.name in given] + list(by_name.items())
    if len(left) > 1 and any(g != "v" for g, _ in left) and any(p.kind == "rest" for p in s.params):
        if any(g == "*t" for g, _ in left):
            return None, "crashes:SPY0908"  # a tuple has no `Concat` (CS1929)
        return [*out, ("", tuple(x for g, v in left for x in ((v,) if g == "v" else v)))], ""  # type: ignore[union-attr]
    return out + unnamed(left), ""


def bind(signature: Sequence[Param], args: Sequence[Arg]) -> Optional[Dict[str, object]]:
    """What C# gives each parameter; None where it refuses the call. (That an argument without a name may not follow
    a named one out of its place, CS8323, is left out: every such call here is refused by another rule too.)"""
    fixed = [p.name for p in signature if p.kind != "rest"]
    names = [p.name for p in signature]
    got: Dict[str, object] = {}
    rest: List[object] = []
    for i, (name, value) in enumerate(args):
        if name:
            if name not in names or name in got:
                return None  # CS1739, CS1740, CS1744
            got[name] = value
        elif i < len(fixed):
            if isinstance(value, tuple) or fixed[i] in got:
                return None  # CS1503, CS1744
            got[fixed[i]] = value
        elif len(fixed) == len(names):
            return None  # CS1501
        else:
            rest.append(value)
    if "rest" in got and rest or len(rest) > 1 and any(isinstance(x, tuple) for x in rest):
        return None
    if "rest" not in got:
        got["rest"] = rest[0] if rest and isinstance(rest[0], tuple) else tuple(rest)
    elif not isinstance(got["rest"], tuple):
        got["rest"] = (got["rest"],)
    for p in signature:
        if p.name not in got:
            if not p.optional:
                return None  # CS7036
            got[p.name] = DEFAULTS[p.name]
    return got


def today(s: Shape, defects: FrozenSet[str] = ALL) -> Tuple[str, ...]:
    """The observations the compiler with these defects allows: one, or a refusal by any of the codes."""
    f = facts(s)
    codes = refused(s, f, defects)
    if codes:
        return tuple(dict.fromkeys(f"refused:{c}" for c in codes))
    if f.empty:
        return (ran(f),)
    if s.route == "struct" and not s.gives and not s.names and "a-struct-skips-its-defaults" in defects:
        return ("runs:",)  # `new C()`
    args, crash = lower(s, defects)
    got = bind(csharp_order(s), args) if args is not None else None
    if got is None:
        return (crash or "crashes:SPY0908",)
    return ("runs:" + shown(tuple(got[p.name] for p in s.params)) + "\n",)
