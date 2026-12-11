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

from .binding import BASE, STAGES, Claim, Model, Resolution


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
            regions[region][prop] = value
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
            old = bindings[kind][prop]
            if isinstance(value, dict):
                unknown = set(value) - set(STAGES)
                if unknown:
                    raise KeyError(f"no stage {sorted(unknown)}")
                per_stage = (
                    dict(old) if isinstance(old, dict) else {s: old for s in STAGES}
                )
                per_stage.update(value)
                value = per_stage
            bindings[kind][prop] = value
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
    )
}
