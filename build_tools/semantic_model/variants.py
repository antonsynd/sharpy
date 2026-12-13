"""Variants: a named, declarative change to the model, for trying a behaviour before ruling on it.

A Variant states what differs from the model as written: property values in SCOPE_KINDS and
BINDING_KINDS, claims disabled or added, resolutions removed or added, and the stage it is judged
at. `apply()` builds a new binding.Model from copies, so applying a variant never changes the
baseline. `experiment.py` judges every shape under it and reports what moved.

A variant's verdicts are derived, never measured: no compiler implements it.
"""

from __future__ import annotations

import copy
from dataclasses import dataclass
from typing import Dict, List, Mapping, Optional, Tuple

from . import binding
from .binding import BASE, STAGES, USES, WALRUS_HEADERS, Claim, Config, Facts, Model, Resolution, refuse


@dataclass(frozen=True)
class Variant:
    """What differs from the baseline model.

    scopes       {scope kind: {property: bool}}
    orders       {order: {property: bool}} (ORDERS: where a binding sits against the use)
    regions      {region: {property: value}} (REGIONS: a construct that binds `x` inside it)
    bindings     {binding kind: {property: value}}; a value may be {stage: value} to change one
                 stage only (the other stages keep the baseline's value)
    disable      claim ids taken out
    add          claims put in
    drop         resolution keys (Resolution.key) taken out
    resolve      resolutions put in
    stage        judge the variant at this stage, whatever stage the baseline is judged at
    """

    name: str
    question: str
    scopes: Mapping[str, Mapping[str, bool]] = None  # type: ignore[assignment]
    bindings: Mapping[str, Mapping[str, object]] = None  # type: ignore[assignment]
    orders: Mapping[str, Mapping[str, bool]] = None  # type: ignore[assignment]
    regions: Mapping[str, Mapping[str, object]] = None  # type: ignore[assignment]
    disable: Tuple[str, ...] = ()
    add: Tuple[Claim, ...] = ()
    drop: Tuple[str, ...] = ()
    resolve: Tuple[Resolution, ...] = ()
    stage: Optional[str] = None
    note: str = ""

    def overlay(self) -> List[str]:
        """The changes, one line each, as the report prints them."""
        lines = [
            f"SCOPE_KINDS[{k!r}][{p!r}] = {v!r}"
            for k, row in (self.scopes or {}).items()
            for p, v in row.items()
        ]
        lines += [
            f"BINDING_KINDS[{k!r}][{p!r}] = {v!r}"
            for k, row in (self.bindings or {}).items()
            for p, v in row.items()
        ]
        lines += [
            f"ORDERS[{k!r}][{p!r}] = {v!r}"
            for k, row in (self.orders or {}).items()
            for p, v in row.items()
        ]
        lines += [
            f"REGIONS[{k!r}][{p!r}] = {v!r}"
            for k, row in (self.regions or {}).items()
            for p, v in row.items()
        ]
        lines += [f"claim disabled: {c}" for c in self.disable]
        lines += [f"claim added: {c.id}" for c in self.add]
        lines += [f"resolution removed: {r}" for r in self.drop]
        lines += [f"resolution added: {r.key}" for r in self.resolve]
        if self.stage:
            lines.append(f"judged at stage: {self.stage}")
        return lines or ["(nothing: the baseline)"]


def _per_stage(old: object, value: object) -> object:
    """A cell's new value: a dict of stages changes those stages and keeps the others."""
    if not isinstance(value, dict):
        return value
    unknown = set(value) - set(STAGES)
    if unknown:
        raise KeyError(f"no stage {sorted(unknown)}")
    per_stage = dict(old) if isinstance(old, dict) else {s: old for s in STAGES}
    per_stage.update(value)
    return per_stage


_BUILT: Dict[str, Model] = {}


def apply(variant: Variant, base: Model = BASE) -> Model:
    """The model with `variant` applied. Unknown kinds, properties, claims or resolutions are an
    error, so a variant cannot silently change nothing. A registered variant (VARIANTS) on BASE is
    built once and keeps its judgements (binding.memoized); any other is built afresh."""
    if base is BASE and VARIANTS.get(variant.name) is variant:
        if variant.name not in _BUILT:
            _BUILT[variant.name] = binding.memoized(_apply(variant, base))
        return _BUILT[variant.name]
    return _apply(variant, base)


def _apply(variant: Variant, base: Model) -> Model:
    scopes = copy.deepcopy(dict(base.scopes))
    bindings = copy.deepcopy(dict(base.bindings))
    orders = copy.deepcopy(dict(base.orders))
    regions = copy.deepcopy(dict(base.regions))
    for region, row in (variant.regions or {}).items():
        for prop, value in row.items():
            if prop not in regions[region]:
                raise KeyError(f"REGIONS[{region!r}] has no property {prop!r}")
            regions[region][prop] = _per_stage(regions[region][prop], value)
    for order, row in (variant.orders or {}).items():
        for prop, value in row.items():
            if prop not in orders[order]:
                raise KeyError(f"ORDERS[{order!r}] has no property {prop!r}")
            orders[order][prop] = value
    for kind, row in (variant.scopes or {}).items():
        for prop, value in row.items():
            if prop not in scopes[kind]:
                raise KeyError(f"SCOPE_KINDS[{kind!r}] has no property {prop!r}")
            scopes[kind][prop] = value
    for kind, row in (variant.bindings or {}).items():
        for prop, value in row.items():
            if prop not in bindings[kind]:
                raise KeyError(f"BINDING_KINDS[{kind!r}] has no property {prop!r}")
            bindings[kind][prop] = _per_stage(bindings[kind][prop], value)
    ids = {c.id for c in base.claims}
    missing = set(variant.disable) - ids
    if missing:
        raise KeyError(f"no claim {sorted(missing)}")
    claims = tuple(c for c in base.claims if c.id not in variant.disable) + tuple(
        variant.add
    )
    keys = {r.key for r in base.resolutions}
    missing = set(variant.drop) - keys
    if missing:
        raise KeyError(f"no resolution {sorted(missing)}")
    resolutions = tuple(r for r in base.resolutions if r.key not in variant.drop)
    resolutions += tuple(variant.resolve)
    return Model(scopes, bindings, claims, resolutions, orders, regions)


# --------------------------------------------------------------------------------------------
# The registry: behaviours the owner may consider. Each is expressible with today's properties.
# --------------------------------------------------------------------------------------------
BASELINE = Variant("baseline", "The model as written (a control: it changes nothing).")

# python's rule for a read above the function's own binding: the name is the function's local
# from its first line, unassigned until the binding runs.
_UNASSIGNED_RAISES = Claim(
    "read-unassigned-raises",
    "-",
    "variant: python's UnboundLocalError",
    ("read",),
    lambda c, f: f.own_below,
    lambda c, f: ("raise", "UnboundLocalError"),
)

# ---- "an outer variable is read only under a declaration" (the owner's footgun, 2026-12-10) ----
# A bare read of a variable that another function may write (BINDING_KINDS `variable` and
# `declarable`: a `var` or a parameter; a `let` or a `const` is never written from another function,
# so it is read bare) is refused unless a `global x` / `nonlocal x` covers it. A declaration opens a
# def's body and covers the lambdas and comprehensions nested in it (they cannot declare); whether it
# also covers the defs nested in it, or each def declares its own, is the second axis.
def _covered(f: Facts, per_def: bool) -> bool:
    j = f.declaring
    if j is None:
        return False
    if not per_def:
        return True
    return not any(f.frames[k].kind == "def" for k in range(j + 1, f.fn + 1))  # a def between


def _needs_declaration(enclosing: bool, per_def: bool) -> Claim:
    def guard(c: Config, f: Facts) -> bool:
        if f.fn is None or f.own_visible or _covered(f, per_def):
            return False
        kind, frame = f.outer
        if frame is not None and not enclosing:
            return False
        return bool(f.bound(kind) and f.has(kind, "variable") and f.has(kind, "declarable"))

    where = "the module's or an enclosing function's" if enclosing else "the module's"
    return Claim(
        "outer-read-needs-declaration",
        "-",
        f"variant: a bare read of {where} variable needs `global x` / `nonlocal x`"
        + ("; each def declares its own" if per_def else "; a declaration covers every scope nested in it"),
        ("read",),
        guard,
        lambda c, f: refuse("*"),
    )


def _reads_need_declaration(name: str, enclosing: bool, per_def: bool) -> Variant:
    claim = _needs_declaration(enclosing, per_def)
    losers = (("read-enclosing",) if enclosing else ()) + ("read-module",) + (("declaration-reads",) if per_def else ())
    return Variant(
        name,
        "What if a function read an outer variable (one another function may write: a `var` or a "
        "parameter) only after declaring it, so a local declared above by accident could not change "
        "what the name means? Scope: "
        + ("the module's and an enclosing function's variables" if enclosing else "the module's variables only")
        + "; a declaration covers the lambdas and comprehensions nested in its def"
        + (", but each nested def declares its own." if per_def else " and the defs nested in it too."),
        add=(claim,),
        resolve=tuple(
            Resolution(loser, (claim.id,), "text", "Variant: an undeclared outer read is refused.")
            for loser in losers
        ),
        note="A lambda cannot declare, so it reads an outer variable only through its def's declaration; "
        "a variable of the def that directly encloses it can be named by no declaration at all.",
    )


# ---- no shadowing: a declaration may not reuse a visible variable's name --------------------
# C#'s CS0136 for an enclosing local, and a sub-variant that adds the module. A declaration is a
# frame's own binding (a `var`, `let`, parameter), a region's binder or block declaration; it
# shadows when it is nested inside the scope of another open frame's variable binding (a class body
# is closed: a method's local may hide a member, as a C# local may hide a field), or, with the
# module, whenever the module binds the name as a variable.
def _shadows(module: bool) -> Claim:
    def guard(c: Config, f: Facts) -> bool:
        scopes = f.model.scopes
        open_ = [i for i, fr in enumerate(c.frames) if not scopes[fr.kind]["closed"]]
        binds = [i for i in open_ if f.bound(c.frames[i].binding) and f.has(c.frames[i].binding, "variable")]
        regions = [i for i in open_ if c.frames[i].region]
        if any(k > i for i in binds for k in binds) or any(k >= i for i in binds for k in regions):
            return True
        return bool(module and f.bound(f.module) and f.has(f.module, "variable") and (binds or regions))

    return Claim(
        "declaration-shadows",
        "-",
        "variant: a declaration that reuses a variable visible from an enclosing scope"
        + (" or the module" if module else "")
        + " is refused (C#'s CS0136)",
        USES,
        guard,
        lambda c, f: refuse("*"),
    )


RUNS = ("own-rebindable", "new-local", "declaration-writes", "bare-store-writes-through", "bare-store-writes-module",
        "read-own", "read-enclosing", "read-module", "binder-body-store")


def _no_shadowing(name: str, module: bool) -> Variant:
    claim = _shadows(module)
    return Variant(
        name,
        "What if no declaration (a `var`, `let`, parameter, binder target or block declaration) could "
        "reuse the name of a variable visible from an enclosing scope"
        + (" or the module" if module else " (C#'s CS0136; the module and class members may be hidden)")
        + "?",
        add=(claim,),
        resolve=tuple(
            Resolution(loser, (claim.id,), "text", "Variant: the shadowing declaration is refused.")
            for loser in RUNS
        ),
    )


# ---- design B and the binders rulings it supersedes (owner, 2026-12-11, 2026-12-12, 2026-12-13) --------
# As ruled (design B, 2026-12-13): every binder target is a declaring position, a fresh binding for its
# construct that shadows (the base model has no binder claim: the read after the construct is an ordinary
# read); a bare walrus is a store position and never declares (`bare-store-needs-let`, `comp-walrus-needs-let`).
# The rulings it supersedes are counter-variants, each the model as it was then ruled:
#   binders-write          design C, the `ruled` of 2026-12-12 ("consistency"): a bare statement binder over a
#                          visible `var` writes it, a comprehension's target may not reuse a visible name, and
#                          a bare walrus on a new name declares
#   binders-no-reuse       the morning of 2026-12-12: no bare binder reuses a visible local or module variable
#   binders-ignore-module  2026-12-11: no bare binder reuses a visible local; a module variable's name may be
# S2 extended to a `case` capture is the option the 2026-12-11 rule was chosen over (against B).
def _s2(c: Config, f: Facts) -> bool:
    """S2 as #2425 wrote it, extended to a `case` capture: a statement binder's target (a block
    holds it) that reuses a name visible after the construct, which reads it."""
    return any(
        f.region(i, "target") and f.region(i, "holder") == "block" and not f.region_seen(i)
        for i in f.regions
    ) and (f.own_visible or f.outer_visible)


def _binder_claim(cid: str, text: str, guard) -> Claim:
    return Claim(cid, "-", text, USES, guard, lambda c, f: refuse("*"), stage="always")


def _binder_variant(name: str, question: str, claim: Claim, disable: Tuple[str, ...] = ()) -> Variant:
    return Variant(
        name,
        question,
        disable=disable,
        add=(claim,),
        resolve=tuple(
            Resolution(loser, (claim.id,), "text", f"Variant: {claim.source}")
            # declaration-writes: a nested def's `global x` under the refused binder (the declared read's
            # sub-judgement), which the refusal of the program decides
            for loser in ("read-own", "read-enclosing", "read-module", "declaration-writes")
        ) + (
            Resolution(claim.id, ("declaration-reads",), "text",
                       "R-RK: a read under its own function's declaration reads what the declaration names."),
        ),
        stage="ruled",
    )


BINDER_OPTIONS = {
    "s2-extended-to-case": _binder_variant(
        "s2-extended-to-case",
        "Option (2): S2 as written, extended to a `case` capture, in place of the binders rulings: a "
        "statement binder's target that reuses a visible name (the module's too) is refused where the "
        "name is read after the construct.",
        _binder_claim("s2-with-case", "S2 extended to a case capture", _s2),
    ),
}


def _binder_writes(comprehensions: bool):
    """The verdict of a binder that writes: the read after it sees the binding it wrote, with the binder's
    value (render's region value, or 60 + i for a nested binder), unless a function nested in the binder's
    declares `x` (then the read means what the declaration names, R-RK)."""

    def verdict(c: Config, f: Facts):
        where, kind = f.binder_written(comprehensions=comprehensions)
        if not f.has(kind, "variable"):
            return refuse("*")  # a `let` or `const` (none in the bed)
        i = f.regions[0]
        if any(b in binding.TYPE_MISMATCH_BINDERS for b in (f.frames[i].region, f.frames[i].inner)):
            return refuse("SPY0220")
        value = (60 if f.frames[i].inner else 50) + i
        j = f.declaring
        seen = where if j is None else "module" if f.frames[j].declared == "global" else j - 1
        return ("run", ("binder", where, value, seen))

    return verdict


# Design C's claims, as the base model held them on 2026-12-12.
_BINDER_WRITES = Claim(
    "binder-writes", "N5",
    "owner, 2026-12-12 (\"me personally, i would go for consistency. simpler language and mental model. linters can "
    "steer away from using them, but if someone wants to, they can\"; superseded 2026-12-13 by design B): a bare "
    "`for`, `with ... as`, `except ... as` or `case` target behaves like a walrus: on a name nothing visible binds "
    "it declares; on a visible `var` it writes that binding; on a `let` or `const` it is a compile error; the "
    "written value's type must fit the variable's (SPY0220)",
    ("read",), lambda c, f: f.fn is not None and not f.binder_under_declaration and not f.comp_binder
    and f.binder_written() is not None, _binder_writes(False), stage="pending")
_COMP_LOCAL = Claim(
    "binder-reuses-local", "N5",
    "owner, 2026-12-11, kept 2026-12-12 for a comprehension's target only: a bare comprehension target that reuses "
    "a visible local (or a binder's target in scope) is a compile error that steers to `for var x`",
    USES, lambda c, f: f.fn is not None and f.binder_reuses_local and f.comp_binder, lambda c, f: refuse("*"),
    stage="pending")
_COMP_MODULE = Claim(
    "binder-reuses-module", "N5",
    "owner, 2026-12-12 (\"maybe compile error\"), as kept for a comprehension's target: nor a visible module variable",
    USES, lambda c, f: f.binder_reuses_module and f.comp_binder and not f.binder_under_declaration,
    lambda c, f: refuse("*"), stage="pending")
# A bare walrus on a new name declared before design B: Stage 2's rule for `=` alone.
_STORE_NEEDS_LET = Claim(
    "bare-store-needs-let", "#1974",
    "#1974 Stage 2: `let` is required for a new local; a bare `=` to a name nothing binds visibly is refused (a "
    "bare walrus on one declares, as before design B)",
    ("store",), lambda c, f: f.fn is not None and not f.bound(f.own) and not f.bound(f.outer[0]),
    lambda c, f: refuse("*"), stage="pending")
_WALRUS_DECLARES = {"disable": ("bare-store-needs-let", "comp-walrus-needs-let"), "add": (_STORE_NEEDS_LET,)}
_BINDER_LOSERS = (
    *(Resolution(loser, ("binder-writes",), "text",
                 "Binders write (2026-12-12): the read after the binder sees the binding it wrote.")
      for loser in ("read-own", "read-enclosing", "read-module", "declaration-reads")),
    *(Resolution(loser, ("binder-reuses-module",), "text",
                 "The binders ruling extended (2026-12-12): a binder that reuses a module variable refuses the program.")
      for loser in ("read-module", "declaration-writes")),
    *(Resolution(loser, ("binder-reuses-local",), "text",
                 "The binders ruling (2026-12-11): a binder that reuses a visible local refuses the program.")
      for loser in ("read-own", "read-enclosing", "binder-body-store")),
)
# The no-reuse rule over every bare binder (2026-12-11; the module half the morning of 2026-12-12).
_FULL_LOCAL = Claim("binder-reuses-local", "N5", "the binders ruling as decided 2026-12-11: no bare binder reuses a visible local",
                    USES, lambda c, f: f.fn is not None and f.binder_reuses_local, lambda c, f: refuse("*"), stage="pending")
_FULL_MODULE = Claim("binder-reuses-module", "N5", "2026-12-12 morning (\"maybe compile error\"): nor a visible module variable",
                     USES, lambda c, f: f.binder_reuses_module, lambda c, f: refuse("*"), stage="pending")
_LOCAL_RESOLUTIONS = tuple(
    Resolution(loser, ("binder-reuses-local",), "text",
               "The binders ruling (2026-12-11): a binder that reuses a visible local refuses the program.")
    for loser in ("read-own", "read-enclosing", "binder-body-store", "read-module"))  # global-kept takes the first 3
_MODULE_RESOLUTIONS = (
    *(Resolution(loser, ("binder-reuses-module",), "text",
                 "The binders ruling extended (2026-12-12): a binder that reuses a module variable refuses the program.")
      for loser in ("read-own", "read-enclosing", "read-module", "declaration-writes")),
    Resolution("binder-reuses-module", ("declaration-reads",), "text",
               "R-RK: a read under its own function's declaration reads what the declaration names."),
)


def _no_reuse(module: bool) -> Dict[str, object]:
    """The no-reuse rule as ruled then, with that day's walrus (it declared on a new name)."""
    return {
        "disable": _WALRUS_DECLARES["disable"],
        "add": _WALRUS_DECLARES["add"] + (_FULL_LOCAL,) + ((_FULL_MODULE,) if module else ()),
        "resolve": _LOCAL_RESOLUTIONS + (_MODULE_RESOLUTIONS if module else ()),
    }


SUPERSEDED_BINDERS = {
    "binders-write": Variant(
        "binders-write",
        "Design (C), the `ruled` of 2026-12-12 (\"consistency\"), superseded 2026-12-13 by design B: a bare walrus or a "
        "bare statement binder target declares on a name nothing visible binds and writes a visible `var`; a "
        "comprehension's bare target may not reuse a visible local or module variable.",
        disable=_WALRUS_DECLARES["disable"],
        add=_WALRUS_DECLARES["add"] + (_BINDER_WRITES, _COMP_LOCAL, _COMP_MODULE), resolve=_BINDER_LOSERS,
        stage="ruled",
    ),
    "binders-no-reuse": Variant(
        "binders-no-reuse",
        "The binders as decided the morning of 2026-12-12 (the 2026-12-11 no-reuse rule with its module half; "
        "superseded): a bare binder target that reuses a visible local or module variable is a compile error that "
        "steers to `for var x`; a bare walrus on a new name declares.",
        **_no_reuse(module=True), stage="ruled",
    ),
    "binders-ignore-module": Variant(
        "binders-ignore-module",
        "The binders as decided 2026-12-11 (superseded): a bare binder target that reuses a visible local is "
        "refused; one that reuses a module variable's name shadows it for the construct; a bare walrus on a new "
        "name declares.",
        **_no_reuse(module=False), stage="ruled",
    ),
}  # fmt: skip


# ---- no-global (owner, 2026-12-12: "yes"): its counter-variants --------------------------------
# The ruling: module variables are the outermost scope. A function reads one by bare name (ruling 2's
# read half of 2026-12-11 withdrawn, so BINDING_KINDS var `bare` is True at every stage); with Stage 2
# a bare store, augmented store or walrus writes it with no `global x` (`bare-store-writes-module`,
# pending); `global x` is deprecated like `nonlocal`, accepted with today's meaning, so it moves no
# shape. Each counter-variant below takes one part of it out of the model as ruled (design B and all).
def _DECLARED_WRITE(name: str, uses: Tuple[str, ...]) -> Claim:
    def guard(c: Config, f: Facts) -> bool:
        j = f.declaring
        outer_global = j is not None and f.fn is not None and j < f.fn and f.frames[j].declared == "global"
        return outer_global and f.writable_by_declaration(f.module)

    return Claim(name, "-", "variant: a write in a def nested in one that declares `global x` reaches the module's variable",
                 uses, guard, lambda c, f: ("run", ("module",)))


GLOBAL_OPTIONS = {
    # The two models the no-global card compares, as they were ruled: walrus and binders as of 2026-12-11.
    "global-kept": Variant(
        "global-kept",
        "The `ruled` of 2026-12-11 (ruling 2, superseded 2026-12-12): a function sees a module variable only "
        "under `global x` in it or in a def around it; a bare store to it crosses (SPY0621); a bare binder may "
        "not reuse a visible local, and reuses a module variable freely unless the function declared it; a bare "
        "walrus on a new name declares.",
        bindings={"var": {"bare": {"ruled": False}}},
        disable=("bare-store-writes-module",) + _WALRUS_DECLARES["disable"],
        add=_WALRUS_DECLARES["add"] + (_FULL_LOCAL,), resolve=_LOCAL_RESOLUTIONS[:3],
        stage="ruled",
    ),
    "module-writes-need-global": Variant(
        "module-writes-need-global",
        "N6 as shipped (#2424) kept through Stage 2, as the language is today, with that day's binders and walrus: "
        "a function reads a module variable by bare name, but writes it only under `global x` (a bare store "
        "crosses, SPY0621); binders as decided 2026-12-11 (no reuse of a visible local; a module variable's name "
        "may be reused); a bare walrus on a new name declares.",
        disable=("bare-store-writes-module",) + _WALRUS_DECLARES["disable"],
        add=_WALRUS_DECLARES["add"] + (_FULL_LOCAL,), resolve=_LOCAL_RESOLUTIONS, stage="ruled",
    ),
    # Each part of no-global taken out of the model as ruled now (design B and all): its own share.
    "global-kept-b": Variant(
        "global-kept-b",
        "Ruling 2 of 2026-12-11 in place of no-global, every other ruling as ruled (design B): a function sees a "
        "module variable only under `global x` in it or in a def around it; a bare store to it crosses (SPY0621).",
        bindings={"var": {"bare": {"ruled": False}}}, disable=("bare-store-writes-module",), stage="ruled",
    ),
    "module-writes-need-global-b": Variant(
        "module-writes-need-global-b",
        "No-global's write half taken out, every other ruling as ruled (design B): a function reads a module "
        "variable bare but writes it only under `global x` (a bare store crosses, SPY0621).",
        disable=("bare-store-writes-module",), stage="ruled",
    ),
    "nonlocal-reaches-declared-global": Variant(
        "nonlocal-reaches-declared-global",
        "Ruling 2's open write question, option (b): in a def nested in one that declares `global x`, "
        "`nonlocal x` reaches the module's variable like any enclosing name (python: SyntaxError).",
        add=(_DECLARED_WRITE("nonlocal-names-declared-global", ("nonlocal",)),),
        resolve=(Resolution("nonlocal-names-a-local", ("nonlocal-names-declared-global",), "text",
                            "Variant (b): the enclosing declaration makes `x` a name of its scope."),),
        stage="ruled",
    ),
}  # fmt: skip


# ---- rulings A and B of 2026-12-11 (Stage 2, #1974): their rejected forms, and one undo per ruling ---
# The owner retired `nonlocal` with Stage 2 (A) and let a nested scope's bare store write a module
# variable an enclosing function declared `global` (B; subsumed by no-global on 2026-12-12, so its
# undo `nested-write-needs-own-global` is gone): the baseline's pending claims
# `bare-store-writes-through` and `bare-store-needs-let`. Each undo below takes one ruling out of
# the model as ruled, so `compare(undo, "ruled")` is what that ruling alone moves.
def _store_crosses(name: str, target: str, source: str) -> Claim:
    return Claim(name, "-", source, ("store", "aug", "walrus"),
                 lambda c, f: (f.write_through or ("",))[0] == target, lambda c, f: refuse("SPY0621"))


_ENCLOSING_CROSSES = _store_crosses(
    "enclosing-store-crosses", "frame",
    "what-if: a bare store to an enclosing function's variable still crosses (SPY0621); `nonlocal x` is required")


def _undo_through(name: str, question: str, claim: Claim) -> Variant:
    return Variant(name, question, add=(claim,),
                   resolve=(Resolution("bare-store-writes-through", (claim.id,), "text", "What-if: " + question),),
                   stage="ruled")


RULING_UNDO: Dict[str, Variant] = {
    "nonlocal-required": _undo_through(
        "nonlocal-required",
        "Ruling A rejected (the old rule): with Stage 2's `let` required, a bare store in a nested scope "
        "still may not write an enclosing function's variable without `nonlocal x` (SPY0621).",
        _ENCLOSING_CROSSES),
    "stage2-not-landed": Variant(
        "stage2-not-landed",
        "Stage 2 (#1974) not landed, with rulings A and B, no-global's write half and design B's store half: a "
        "bare store or walrus declares a new local or crosses, as today; a walrus header stays today's bare "
        "walrus, a `var` of the function (the codemod to `(let x := e)` is Stage 2's).",
        disable=("bare-store-writes-through", "bare-store-needs-let", "bare-store-writes-module"),
        regions={r: {"rebindable": {"ruled": True}, "holder": {"ruled": ""}} for r in WALRUS_HEADERS}, stage="ruled"),
    "let-stays-mutable": Variant(
        "let-stays-mutable",
        "#1974 B1 not landed: a `let` is rebound by its own function as today.",
        bindings={"let": {"rebindable": {"ruled": True}}}, stage="ruled"),
    "rkx-not-landed": Variant(
        "rkx-not-landed",
        "R-KX not landed (neither half): a read above its own declaration, or past a later enclosing "
        "binding, reads an outer binding.",
        disable=("read-above-own-binding", "read-past-later-enclosing-binding"), stage="ruled"),
    "binders-not-landed": Variant(
        "binders-not-landed",
        "Binder targets var-like (2026-12-11) not landed: a `with` target is read-only, as today. (A bare binder "
        "shadows as ruled, design B, as it does today.)",
        regions={"with-as": {"rebindable": {"ruled": False}}}, stage="ruled"),
    "comp-target-exception-kept": Variant(
        "comp-target-exception-kept",
        "B's one exception kept (2026-12-12, dropped 2026-12-13): a walrus onto a comprehension's target is a "
        "compile error, as today (SPY0704; Python's SyntaxError).",
        regions={"comp-target": {"rebindable": {"ruled": False}}}, stage="ruled"),
    "walrus-scope-enclosing-block": Variant(
        "walrus-scope-enclosing-block",
        "The keyword walrus's name in the enclosing block, the option not ruled (2026-12-13: \"i agree to "
        "all\" chose the construct): it is read, or refused as not definitely assigned, after its statement.",
        regions={r: {"holder": {"ruled": ""}} for r in ("if-walrus", "elif-walrus", "and-walrus", "or-walrus",
                                                         "while-walrus")}, stage="ruled"),
    "module-let-not-landed": Variant(
        "module-let-not-landed",
        "#1974 B9 not landed (the owner's 2026-12-11 \"give const its usual meaning\" undone): a module "
        "`let` is refused (SPY0340) as today.",
        bindings={"module_let": {"module": {"ruled": False}}}, stage="ruled",
        resolve=(Resolution("bare-store-writes-through", ("module-let-refused",), "compiler",
                            "As today: the refused module `let` refuses the program, so nothing of it runs."),)),
}


# ---- the declare-or-write question: design B ruled (owner, 2026-12-13, "B"); C and A its counters -----
# (B) the model as ruled: declaring positions (`let`, `var`, a parameter, every binder target) always make a
#     fresh binding and never write; store positions (`=`, augmented `=`, the bare walrus) always write the
#     nearest visible binding and never declare. `(let x := e)` / `(var x := e)` declare in an expression.
# (C) `binders-write` (SUPERSEDED_BINDERS): the hybrid, the `ruled` of 2026-12-12.
# (A) `keyword-only`: as (B), but a binder target needs the keyword too (`for var x in`): a bare binder
#     target is a store, writing a visible `var` (its function's, an enclosing one's, the module's) or a
#     compile error on a name nothing visible binds. `for var x` means what (B)'s bare binder does.
_RUNS = ("own-rebindable", "walrus-follows-store", "new-local", "bare-store-writes-through",
         "bare-store-writes-module", "declaration-writes", "read-own", "read-enclosing", "read-module",
         "declaration-reads", "binder-stores", "binder-body-store")


def _whole_program(claim: Claim, reason: str) -> Tuple[Resolution, ...]:
    """A refusal of the program: every claim that would run loses to it."""
    return tuple(Resolution(loser, (claim.id,), "text", reason) for loser in _RUNS)


_BARE_BINDER_NEEDS_VAR = Claim(
    "bare-binder-needs-var", "-",
    "design variant (keyword-only): a bare binder target is a store; on a name nothing visible binds it is a "
    "compile error that steers to `for var x`",
    USES, lambda c, f: any(f.region(i, "target") for i in f.regions) and not f.binder_under_declaration
    and f.binder_written(comprehensions=True) is None, lambda c, f: refuse("*"), stage="pending")
_BINDER_STORES = Claim(
    "binder-stores", "-",
    "design variant (keyword-only): a bare binder target, a comprehension's included, writes the visible `var`",
    ("read",), lambda c, f: f.fn is not None and not f.binder_under_declaration
    and f.binder_written(comprehensions=True) is not None, _binder_writes(True), stage="pending")

DESIGN_OPTIONS = {
    "binders-write": SUPERSEDED_BINDERS["binders-write"],
    "keyword-only": Variant(
        "keyword-only",
        "Design (A), not chosen (2026-12-13): as (B), but a binder target needs the keyword (`for var x in`); a bare "
        "binder target, a comprehension's included, is a store: it writes a visible `var`, and on a name nothing "
        "visible binds it is a compile error.",
        add=(_BARE_BINDER_NEEDS_VAR, _BINDER_STORES),
        resolve=_whole_program(_BARE_BINDER_NEEDS_VAR, "Design variant: a bare binder on a new name refuses the program.")
        + tuple(Resolution(loser, ("binder-stores",), "text", "Design variant: the read sees what the target wrote.")
                for loser in ("read-own", "read-enclosing", "read-module", "read-unbound", "read-region-unready",
                              "declaration-reads")),
        stage="ruled",
    ),
}  # fmt: skip


VARIANTS: Dict[str, Variant] = {
    v.name: v
    for v in (
        BASELINE,
        Variant(
            "lambda-can-declare",
            "What if a lambda's scope could hold `global` / `nonlocal`?",
            scopes={"lambda": {"declares": True}},
            note="A lambda holds no statement, so no shape declares inside one: only the walrus "
            "is judged, and it still crosses (SPY0621). Making lambdas hold statements is a new "
            "set of shapes, which the bed does not enumerate.",
        ),
        Variant(
            "comprehension-is-a-function",
            "What if a comprehension were a function scope of its own (closed, like a Python 3 "
            "comprehension's loop variable)?",
            scopes={"comp": {"function": True}},
            note="Python's walrus in a comprehension binds in the containing function (PEP 572), "
            "so where the variant writes the comprehension's own binding the python twin differs.",
        ),
        Variant(
            "class-is-not-closed",
            "What if methods saw class-body names by bare name, as nested functions see an "
            "enclosing function's locals?",
            scopes={"class": {"closed": False}},
        ),
        Variant(
            "let-immutable-now",
            "What if #1974's immutable `let` landed today?",
            bindings={"let": {"rebindable": {"today": False}}},
        ),
        Variant(
            "parameters-let-like-now",
            "What if parameters were `let`-like (R-GV's B3: reassigning one is an error; the "
            "escape is a shadow `let s = s.strip()`)? The rejected option: the owner ruled on "
            "2026-12-11 \"keep params reassignable\".",
            bindings={
                "param": {
                    "rebindable": {"today": False, "ruled": False},
                    "declarable": {"today": False, "ruled": False},
                }
            },
            note="Not rebindable and not declarable is the 2026-12-09 \"SPY0225 like a let\" "
            "reading of B3, the one the R-TI drafts recorded and the 2026-12-11 ruling withdrew.",
        ),
        Variant(
            "pending-rulings-landed",
            "What changes once every pending ruling lands? (the baseline at --stage, against ruled)",
            stage="ruled",
        ),
        Variant(
            "method-store-is-local",
            "What if a bare store in a method to a name the class also binds made a new local, as in "
            "Python, instead of SPY0606?",
            drop=("new-local < member-not-bare",),
            resolve=(
                Resolution(
                    "member-not-bare",
                    ("new-local",),
                    "text",
                    "Variant: a store to an unbound name in a method declares a local; the class "
                    "body's binding is not in the method's scope chain.",
                ),
            ),
        ),
        Variant(
            "blocks-leak",
            "What if a block were not a scope (python): a binding made in an `if`, loop, `try`, "
            "`with` or `match` body, or a `for`, `with` or `match` target, stayed visible to the "
            "rest of the function after the block?",
            scopes={"block": {"hides": False}},
        ),
        Variant(
            "comprehensions-leak",
            "What if a comprehension's target stayed visible after it (python 2's list "
            "comprehension)?",
            scopes={"comp": {"hides": False}},
        ),
        Variant(
            "capture-by-value",
            "What if a nested def or a lambda read an enclosing function's binding as it was when "
            "the nested function was made (a copy), instead of when it runs (by reference, as a "
            "C# closure does)?",
            scopes={"def": {"late": False}, "lambda": {"late": False}},
        ),
        Variant(
            "use-before-definition-raises",
            "What if a read above its own function's binding of the name raised at run time "
            "(python's UnboundLocalError), instead of reading an outer binding (today) or being "
            "refused at compile time (R-KX, ruled)?",
            add=(_UNASSIGNED_RAISES,),
            disable=("read-above-own-binding", "interim-no-module-below"),
            resolve=tuple(
                Resolution(
                    loser,
                    ("read-unassigned-raises",),
                    "text",
                    "Variant: the function's own binding is the name's meaning for the "
                    "whole function, so the read does not fall outward.",
                )
                for loser in ("read-enclosing", "read-module", "read-unbound")
            ),
            note="T2 prefers the compile-time error; this variant measures what it costs.",
        ),
        _reads_need_declaration("outer-reads-need-a-declaration", enclosing=True, per_def=False),
        _reads_need_declaration("outer-reads-need-a-declaration-per-def", enclosing=True, per_def=True),
        _reads_need_declaration("module-reads-need-a-declaration", enclosing=False, per_def=False),
        _reads_need_declaration("module-reads-need-a-declaration-per-def", enclosing=False, per_def=True),
        _no_shadowing("no-shadowing", module=False),
        _no_shadowing("no-shadowing-with-module", module=True),
        *BINDER_OPTIONS.values(),
        Variant(
            "rkx-same-scope-only",
            "The rejected options of 2026-12-10 ((c); (b) also keeps the interim rule): R-KX stays "
            "same-scope, so a nested function's read past a binding its enclosing function makes "
            "below the nested def reads an outer binding (or is SPY0200) once the interim retires.",
            disable=("read-past-later-enclosing-binding",),
            stage="ruled",
        ),
        *SUPERSEDED_BINDERS.values(),
        *GLOBAL_OPTIONS.values(),
        *RULING_UNDO.values(),
        DESIGN_OPTIONS["keyword-only"],
    )
}
