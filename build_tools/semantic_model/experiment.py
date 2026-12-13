"""The experiment bed: judge every shape under a variant and report what moved against the baseline.

    python3 -m build_tools.semantic_model.experiment --list
    python3 -m build_tools.semantic_model.experiment --variant NAME [--stage today|ruled] [--examples N]
    python3 -m build_tools.semantic_model.experiment --sweep [--top N]

A shape *changes* when its status or its verdicts differ. The changes are grouped into classes:

    new clash     the variant gives the shape two answers (which claims)
    new gap       the variant gives it none (which claims answered at baseline)
    run->refuse   it ran and is refused
    refuse->run   it was refused and runs
    run->other    it runs and writes another binding
    refuse->other it is refused with other codes
    now derived   a clash or gap at baseline has one answer under the variant

The variant's verdicts are derived, not measured: no compiler implements it. Where a shape runs
under the variant, the report says whether the output the model predicts equals the python twin's,
from the cache. `--sweep` flips every boolean of both tables, one at a time, and ranks the flips by
how many shapes change.
"""

from __future__ import annotations

import argparse
from collections import defaultdict
from dataclasses import dataclass, field
from typing import Dict, Iterator, List, Optional, Tuple

from .binding import BASE, STAGES, Config, Judgement, Model, configs, judge
from .measure import load
from .render import predict, render
from .variants import VARIANTS, Variant, apply

SHAPES_NOTE = (
    "Shapes: the baseline's, enumerated once with the baseline tables. A variant that would make "
    "new shapes writable (a lambda or a comprehension holding statements, a declaration in a "
    "lambda) is judged on these shapes only."
)
DERIVED_NOTE = (
    "Variant verdicts are DERIVED, NOT MEASURED: no compiler implements the variant. `sharpy` is "
    "today's compiler on the baseline language; `python` is the python twin."
)


def verdict_text(j: Judgement) -> str:
    if j.status != "derived":
        parts = [_one(v, j.config.use) for v in j.verdicts] or ["no verdict"]
        return f"{j.status}: " + " / ".join(parts)
    return _one(j.verdicts[0], j.config.use)


def _one(v, use: str = "store") -> str:
    if v[0] == "refuse":
        return "refuse " + (v[1] if isinstance(v[1], str) else "|".join(v[1]))
    if v[0] == "raise":
        return "raise " + str(v[1])
    verb = "reads" if use == "read" else "writes"
    return f"run, {verb} " + " ".join(str(p) for p in v[1])


def _claims(j: Judgement) -> str:
    return ", ".join(sorted({c.id for c, _ in j.fired})) or "none"


def classify(before: Judgement, after: Judgement) -> Optional[Tuple[str, ...]]:
    """The class of a change, as a key (its first item is the kind), or None where nothing moved."""
    if (before.status, before.verdicts) == (after.status, after.verdicts):
        return None
    if after.status == "clash":
        lines = sorted(f"{c.id} -> {_one(v, after.config.use)}" for c, v in after.fired)
        return ("new clash",) + tuple(lines)
    if after.status == "gap":
        return ("new gap", f"baseline: {verdict_text(before)} by {_claims(before)}")
    if before.status != "derived":
        return ("now derived", f"variant: {verdict_text(after)} by {_claims(after)}")
    was, now = before.verdicts[0][0], after.verdicts[0][0]
    kind = f"{was}->other" if was == now else f"{was}->{now}"
    return (
        kind,
        f"baseline: {verdict_text(before)} by {_claims(before)}",
        f"variant: {verdict_text(after)} by {_claims(after)}",
    )


KINDS = (
    "new clash",
    "new gap",
    "run->refuse",
    "refuse->run",
    "run->other",
    "refuse->other",
    "run->raise",
    "refuse->raise",
    "raise->run",
    "raise->refuse",
    "now derived",
)


@dataclass
class Comparison:
    variant: Variant
    stage: str
    variant_stage: str
    shapes: int = 0
    classes: Dict[Tuple[str, ...], List[Tuple[Judgement, Judgement]]] = field(
        default_factory=lambda: defaultdict(list)
    )
    derivation_only: int = 0

    @property
    def changed(self) -> int:
        return sum(len(v) for v in self.classes.values())

    def count(self, kind: str) -> int:
        return sum(len(v) for k, v in self.classes.items() if k[0] == kind)


def compare(
    variant: Variant,
    stage: str = "today",
    shapes: Optional[List[Config]] = None,
    model: Optional[Model] = None,
) -> Comparison:
    """Judge every shape at baseline (at `stage`) and under the variant (at its own stage, or
    `stage`)."""
    model = apply(variant) if model is None else model
    variant_stage = variant.stage or stage
    out = Comparison(variant, stage, variant_stage)
    for c in configs() if shapes is None else shapes:
        out.shapes += 1
        before = judge(c, stage=stage)
        after = judge(c, stage=variant_stage, model=model)
        key = classify(before, after)
        if key is not None:
            out.classes[key].append((before, after))
        elif {cl.id for cl, _ in before.fired} != {cl.id for cl, _ in after.fired}:
            out.derivation_only += 1
    return out


def _python_agreement(pairs, measured) -> Tuple[int, int]:
    """(running or raising under the variant and observed in python, of which the prediction
    equals python)."""
    seen = agree = 0
    for _, after in pairs:
        predicted = predict(after)
        python = measured.get(after.config.key(), {}).get("python")
        if predicted and predicted.startswith(("runs:", "raises:")) and python:
            seen += 1
            agree += predicted == python
    return seen, agree


def report(
    cmp: Comparison, measured: Dict[str, Dict[str, str]], examples: int = 1
) -> List[str]:
    v = cmp.variant
    out = [f"== variant {v.name} ==", v.question]
    out += ["overlay:"] + [f"    {line}" for line in v.overlay()]
    if v.note:
        out.append(f"note: {v.note}")
    out.append(f"stage: baseline at {cmp.stage}, variant at {cmp.variant_stage}")
    out += [DERIVED_NOTE, SHAPES_NOTE, ""]
    out.append(
        f"shapes: {cmp.shapes}; judgement changed: {cmp.changed}; "
        f"same judgement, other claims: {cmp.derivation_only}"
    )
    for kind in KINDS:
        n = cmp.count(kind)
        if n:
            out.append(
                f"    {kind}: {n} shapes in {sum(1 for k in cmp.classes if k[0] == kind)} classes"
            )
    for key, pairs in sorted(
        cmp.classes.items(), key=lambda kv: (KINDS.index(kv[0][0]), -len(kv[1]))
    ):
        out.append("")
        out.append(f"[{len(pairs)}] {key[0]}")
        out += [f"    {line}" for line in key[1:]]
        seen, agree = _python_agreement(pairs, measured)
        if seen:
            out.append(
                f"    runs (or raises) under the variant with a python observation: {seen}; "
                f"predicted output equals python: {agree}"
            )
        for before, after in pairs[:examples]:
            c = after.config
            obs = measured.get(c.key(), {})
            out.append(f"    e.g. {c.key()}")
            out.append("        " + render(c).rstrip().replace("\n", "\n        "))
            out.append(f"        baseline: {verdict_text(before)}")
            out.append(f"        variant:  {verdict_text(after)}  (derived)")
            predicted = predict(after)
            if predicted and predicted.startswith("runs:"):
                same = "equals" if predicted == obs.get("python") else "differs from"
                out.append(
                    f"        variant predicts {predicted!r}, which {same} python {obs.get('python')!r}"
                )
            out.append(
                f"        measured: sharpy={obs.get('sharpy')!r} python={obs.get('python')!r}"
            )
    return out


# --------------------------------------------------------------------------------------------
# The sweep: every single-boolean flip of both tables.
# --------------------------------------------------------------------------------------------
def flips(base: Model = BASE) -> Iterator[Variant]:
    """One variant per boolean cell. A per-stage value is one cell per stage."""
    for kind, row in base.scopes.items():
        for prop, value in row.items():
            if isinstance(value, bool):
                yield Variant(
                    f"SCOPE_KINDS.{kind}.{prop}={not value}",
                    "sweep",
                    scopes={kind: {prop: not value}},
                )
    for order, row in base.orders.items():
        for prop, value in row.items():
            yield Variant(
                f"ORDERS.{order}.{prop}={not value}",
                "sweep",
                orders={order: {prop: not value}},
            )
    for region, row in base.regions.items():
        for prop, value in row.items():
            if isinstance(value, bool):
                yield Variant(
                    f"REGIONS.{region}.{prop}={not value}",
                    "sweep",
                    regions={region: {prop: not value}},
                )
            elif isinstance(value, dict) and isinstance(value["today"], bool):  # a moving holder is no boolean
                for stage in STAGES:
                    yield Variant(
                        f"REGIONS.{region}.{prop}@{stage}={not value[stage]}",
                        "sweep",
                        regions={region: {prop: {stage: not value[stage]}}},
                    )
    for kind, row in base.bindings.items():
        for prop, value in row.items():
            if isinstance(value, bool):
                yield Variant(
                    f"BINDING_KINDS.{kind}.{prop}={not value}",
                    "sweep",
                    bindings={kind: {prop: not value}},
                )
            elif isinstance(value, dict):
                for stage in STAGES:
                    yield Variant(
                        f"BINDING_KINDS.{kind}.{prop}@{stage}={not value[stage]}",
                        "sweep",
                        bindings={kind: {prop: {stage: not value[stage]}}},
                    )


def sweep(
    shapes: Optional[List[Config]] = None,
) -> List[Tuple[Variant, Dict[str, Comparison]]]:
    shapes = list(configs()) if shapes is None else shapes
    rows = []
    for v in flips():
        model = apply(v)
        rows.append((v, {s: compare(v, s, shapes, model) for s in STAGES}))
    rows.sort(key=lambda row: (-sum(c.changed for c in row[1].values()), row[0].name))
    return rows


def sweep_report(rows, top: Optional[int] = None) -> List[str]:
    out = [
        f"== sweep: {len(rows)} single-boolean flips, judged at both stages ==",
        DERIVED_NOTE,
        SHAPES_NOTE,
        "",
    ]
    out.append(f"{'flip':48} {'today':>6} {'ruled':>6}  classes (today | ruled)")
    for v, by_stage in rows[:top]:

        def summary(c: Comparison) -> str:
            return ", ".join(f"{k} {c.count(k)}" for k in KINDS if c.count(k)) or "-"

        out.append(
            f"{v.name:48} {by_stage['today'].changed:>6} {by_stage['ruled'].changed:>6}  "
            f"{summary(by_stage['today'])} | {summary(by_stage['ruled'])}"
        )
    return out


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(
        description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter
    )
    what = parser.add_mutually_exclusive_group(required=True)
    what.add_argument("--list", action="store_true")
    what.add_argument("--variant", choices=sorted(VARIANTS))
    what.add_argument("--sweep", action="store_true")
    parser.add_argument("--stage", choices=tuple(STAGES), default="today")
    parser.add_argument("--examples", type=int, default=1)
    parser.add_argument("--top", type=int, default=None)
    args = parser.parse_args(argv)
    if args.list:
        for v in VARIANTS.values():
            print(f"{v.name:30} {v.question}")
        return 0
    if args.sweep:
        print("\n".join(sweep_report(sweep(), args.top)))
        return 0
    measured = load()["observations"]
    print(
        "\n".join(
            report(compare(VARIANTS[args.variant], args.stage), measured, args.examples)
        )
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
