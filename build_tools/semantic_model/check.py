"""Read the model against itself, the compiler and python; print the classes of finding.

    python3 -m build_tools.semantic_model.check [--measured FILE] [--raw] [--examples N]

Four questions, in the order they are worth answering:

    clash        two claims give one writable program two answers          (the text disagrees)
    gap          no claim gives it an answer                               (the text is silent)
    divergence   the model derives one answer and the compiler gives another  (a defect, or a
                 sentence the model has wrong)
    python       the program runs in Sharpy and prints something else in python  (a deviation that
                 docs/deviations.yaml must hold, by the test of name-resolution.md)

`--raw` drops RESOLUTIONS, to show what the text says before any guard was narrowed.
A finding is reported by class: the claims involved and the facts they turned on, with one program.
"""

from __future__ import annotations

import argparse
import json
from collections import defaultdict
from pathlib import Path
from typing import Dict, List, Tuple

from .binding import CLAIMS, RESOLUTIONS, Config, configs, facts, judge
from .measure import DEFAULT_OUT, load
from .render import predict, render


def _agrees(predicted: str, seen: str) -> bool:
    if predicted.startswith("refused:") and seen.startswith("refused:"):
        codes = predicted.split(":", 1)[1].split("|")
        return "*" in codes or seen.split(":", 1)[1] in codes
    return predicted == seen


def _verdict_text(v) -> str:
    if v[0] == "refuse":
        return "refuse " + (v[1] if isinstance(v[1], str) else "|".join(v[1]))
    if v[0] == "raise":
        return "raise " + str(v[1])
    return "run, " + " ".join(str(p) for p in v[1])


def _signature(c: Config) -> str:
    f = facts(c)
    near = f.nearest_enclosing[1] if f.nearest_enclosing else "none"
    return (
        f"use={c.use} function={f.fn_kind} own={f.own} enclosing={near} "
        f"member={'yes' if f.members else 'no'} module={f.module}"
    )


def report(
    measured: Dict[str, Dict[str, str]], raw: bool, examples: int, stage: str = "today"
) -> Dict[str, int]:
    resolutions = [] if raw else RESOLUTIONS
    classes: Dict[str, Dict[Tuple[str, ...], List[Config]]] = defaultdict(
        lambda: defaultdict(list)
    )
    counts: Dict[str, int] = defaultdict(int)
    for c in configs():
        j = judge(c, resolutions, stage)
        seen = measured.get(c.key(), {})
        sharpy, python = seen.get("sharpy"), seen.get("python")
        counts["configs"] += 1
        if j.status == "clash":
            ids = tuple(sorted(f"{cl.id} -> {_verdict_text(v)}" for cl, v in j.fired))
            classes["clash"][
                ids + (f"compiler: {(sharpy or 'unmeasured').splitlines()[0]}",)
            ].append(c)
        elif j.status == "gap":
            classes["gap"][
                (
                    _signature(c).split(" module=")[0],
                    f"compiler: {(sharpy or 'unmeasured').split(':')[0]}",
                )
            ].append(c)
        else:
            counts["derived"] += 1
            predicted = predict(j)
            if sharpy is not None and not _agrees(predicted, sharpy):
                by = ", ".join(cl.id for cl, _ in j.fired)
                short = lambda o: o if o.startswith("refused:") else o.split(":")[0]  # noqa: E731
                wrote = (
                    " (another binding written)"
                    if short(predicted) == short(sharpy)
                    else ""
                )
                key = (
                    by,
                    _signature(c).split(" module=")[0],
                    f"model: {short(predicted)}",
                    f"compiler: {short(sharpy)}{wrote}",
                )
                classes["divergence"][key].append(c)
            elif sharpy is not None:
                counts["derived and measured equal"] += 1
        if sharpy and python and sharpy.startswith("runs:") and python != sharpy:
            classes["python"][
                (_signature(c).split(" module=")[0], f"python: {python.split(':')[0]}")
            ].append(c)

    for kind in ("clash", "gap", "divergence", "python"):
        groups = classes[kind]
        total = sum(len(v) for v in groups.values())
        counts[kind] = total
        counts[kind + " classes"] = len(groups)
        print(f"\n== {kind}: {total} configs in {len(groups)} classes ==")
        for key, members in sorted(groups.items(), key=lambda kv: -len(kv[1])):
            print(f"\n[{len(members)}]")
            for line in key:
                print(f"    {line}")
            for c in members[:examples]:
                seen = measured.get(c.key(), {})
                print(f"    e.g. {c.key()}")
                print("    " + render(c).rstrip().replace("\n", "\n    "))
                print(
                    f"    sharpy={seen.get('sharpy')!r} python={seen.get('python')!r}"
                )
    print("\n== summary ==")
    for name, n in counts.items():
        print(f"{name}: {n}")
    print(f"claims: {len(CLAIMS)}, resolutions applied: {len(resolutions)}")
    return dict(counts)


def main(argv=None) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--measured", type=Path, default=DEFAULT_OUT)
    parser.add_argument("--raw", action="store_true")
    parser.add_argument("--examples", type=int, default=0)
    parser.add_argument("--stage", choices=("today", "ruled"), default="today")
    args = parser.parse_args(argv)
    measured = load(args.measured)["observations"]
    report(measured, args.raw, args.examples, args.stage)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
