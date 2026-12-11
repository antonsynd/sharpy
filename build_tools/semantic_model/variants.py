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

from .binding import BASE, STAGES, USES, Claim, Config, Facts, Model, Resolution, refuse, run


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


def apply(variant: Variant, base: Model = BASE) -> Model:
    """The model with `variant` applied. Unknown kinds, properties, claims or resolutions are an
    error, so a variant cannot silently change nothing."""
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


RUNS = ("own-rebindable", "new-local", "declaration-writes", "read-own", "read-enclosing", "read-module")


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


# ---- the binders ruling's options (owner, 2026-12-11) ------------------------------------------
# The ruling: a bare binder target that reuses a visible local (of its function, an enclosing one,
# or a binder in scope) is refused (`binder-reuses-local`, pending). The options it was chosen
# from, judged at `ruled`, and the what-if that adds the module's names.
def _binder_reuses_module(c: Config, f: Facts) -> bool:
    return any(f.region(i, "target") for i in f.regions) and bool(
        f.bound(f.module) and f.has(f.module, "variable")
    )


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
            for loser in ("read-own", "read-enclosing", "read-module")
        ),
        stage="ruled",
    )


BINDER_OPTIONS = {
    "s2-extended-to-case": _binder_variant(
        "s2-extended-to-case",
        "Option (2): S2 as written, extended to a `case` capture, in place of the binders ruling: a "
        "statement binder's target that reuses a visible name (the module's too) is refused where the "
        "name is read after the construct.",
        _binder_claim("s2-with-case", "S2 extended to a case capture", _s2),
        disable=("binder-reuses-local",),
    ),
    "binders-reuse-module-too": _binder_variant(
        "binders-reuse-module-too",
        "What if the binders ruling also counted the module's variables: a binder target that reuses "
        "a module variable's name is refused too?",
        _binder_claim("binder-reuses-module", "a binder reuses a module variable", _binder_reuses_module),
    ),
}


# ---- ruling 2 of 2026-12-11: `global x` for reads as well as writes of a module variable --------
def _outer_global(f: Facts) -> bool:
    """A `global x` in a def enclosing the use's function (not in the function itself)."""
    j = f.declaring
    return j is not None and f.fn is not None and j < f.fn and f.frames[j].declared == "global"


_PER_DEF = Claim(
    "global-per-def", "-",
    "variant: a def nested in one that declares `global x` does not see the module's variable without its own",
    ("read",),
    lambda c, f: _outer_global(f) and not f.has(f.module, "bare")
    and any(f.frames[k].kind == "def" for k in range(f.declaring + 1, f.fn + 1)),
    lambda c, f: refuse("SPY0200"),
)


def _DECLARED_WRITE(name: str, uses: Tuple[str, ...]) -> Claim:
    return Claim(name, "-", "variant: a write in a def nested in one that declares `global x` reaches the module's variable",
                 uses, lambda c, f: _outer_global(f) and f.writable_by_declaration(f.module),
                 lambda c, f: ("run", ("module",)))

GLOBAL_OPTIONS = {
    "module-reads-bare": Variant(
        "module-reads-bare",
        "The rejected form of ruling 2 (today's language): a function names a module variable by bare "
        "name with no `global x`, for a read; a bare store to it crosses (SPY0621).",
        bindings={"var": {"bare": {"ruled": True}}},
        resolve=(
            Resolution("read-module", ("binder-reuses-local",), "text",
                       "The binders ruling (2026-12-11): a binder that reuses a visible local refuses the program."),
        ),
        stage="ruled",
    ),
    "global-each-def-declares-its-own": Variant(
        "global-each-def-declares-its-own",
        "The other reading of ruling 2 (the owner leaned against it, 2026-12-11): a `global x` names the "
        "module's variable in the declaring def and its lambdas and comprehensions only; a def nested "
        "in it declares its own (Python's rule for a write, applied to a read).",
        add=(_PER_DEF,),
        resolve=tuple(
            Resolution(loser, (_PER_DEF.id,), "text", "Variant: each def declares its own `global x`.")
            for loser in ("declaration-reads", "read-module")
        ),
        stage="ruled",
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
    "bare-store-writes-declared-global": Variant(
        "bare-store-writes-declared-global",
        "Ruling 2's open write question, option (c): in a def nested in one that declares `global x`, a "
        "bare store writes the module's variable with no declaration of its own (python: a new local).",
        add=(_DECLARED_WRITE("bare-store-writes-declared-global", ("store", "aug")),),
        resolve=(Resolution("crossing", ("bare-store-writes-declared-global",), "text",
                            "Variant (c): the enclosing declaration's name is written through."),),
        stage="ruled",
    ),
}  # fmt: skip


# ---- the Stage 2 experiment (#1974): is `nonlocal` still needed once a bare store writes through? --
# Stage 2 makes `let` (or an annotated declaration) required for a new local and a bare `x = e`
# write-through only. The smallest per-stage reading the model needs: a bare store (and an augmented
# store, and a walrus where it follows `=`) to a name with no binding of its own function writes the
# nearest enclosing function's binding it can see, with no `nonlocal`; a bare store to a name nothing
# binds visibly is refused (no code named: no sentence names one yet). A module variable is not
# reached this way: ruling 2 keeps module state marked (`global x` in the function itself), and an
# enclosing function's `global x` is the open write question's baseline (a), still refused.
def _through(f: Facts) -> bool:
    """What `nonlocal x` would write, with no `nonlocal x`: the nearest enclosing function's
    binding, where it is seen (a nearer one bound below the nested def is not passed over, as
    nonlocal-bound-below and R-KX's nested half refuse)."""
    return (
        f.fn is not None
        and not f.bound(f.own)
        and f.near_visible
        and f.writable_by_declaration(f.near)
    )


_S2_THROUGH = Claim(
    "stage2-store-writes-through", "#1974",
    "experiment (Stage 2, #1974): bare `x = e` is write-through only, so it writes the enclosing "
    "function's binding it can see with no `nonlocal x`",
    ("store", "aug", "walrus"), lambda c, f: _through(f),
    lambda c, f: run("frame", f.nearest_enclosing[0]),
)
_S2_NEEDS_LET = Claim(
    "stage2-store-needs-let", "#1974",
    "experiment (Stage 2, #1974): a new local needs `let` (or an annotated declaration); a bare "
    "store to a name nothing binds visibly is refused",
    ("store",), lambda c, f: f.fn is not None and not f.bound(f.own) and not f.bound(f.outer[0]),
    lambda c, f: refuse("*"),
)
STAGE2 = Variant(
    "stage2-bare-store-writes-through",
    "Stage 2 (#1974) as an experiment: a bare `x = e` never declares; it writes the binding of its own "
    "function or of the nearest enclosing function it can see, with no `nonlocal x`, and a bare store "
    "to a name nothing binds visibly is refused. Module state stays marked (`global x`, ruling 2).",
    add=(_S2_THROUGH, _S2_NEEDS_LET),
    resolve=(
        *(Resolution(loser, (_S2_THROUGH.id,), "text", "Experiment: Stage 2's bare store writes through.")
          for loser in ("crossing", "cannot-declare-crossing")),
        Resolution("member-not-bare", (_S2_THROUGH.id,), "text",
                   "N1: the enclosing function's binding is nearer than the class member it hides."),
        Resolution("new-local", (_S2_NEEDS_LET.id,), "text", "Experiment: Stage 2 retires the keywordless declaration."),
    ),
    stage="ruled",
)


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
        *GLOBAL_OPTIONS.values(),
        STAGE2,
    )
}
