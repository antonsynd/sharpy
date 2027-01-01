"""What pieces 5, 6 and 7 (flow.py, typemodel.py, calls.py) share: a cell of a model changed, and the compiler
stated as the model with cells changed.

A class of differences between the compiler and the model is, first choice, the cells the compiler has
instead: the model with them changed then predicts what each program does today, so a gate checks more than
"they differ". Where the analysis is right and the lowering is not, no cell says it, and the class is a guard
with the observation the defect gives.
"""

from __future__ import annotations

from dataclasses import dataclass, replace
from typing import Any, Callable, Iterable, Mapping, Optional, Tuple


@dataclass(frozen=True)
class Divergence:
    id: str
    issue: str  # its open tracker
    what: str
    cells: Tuple[Tuple[str, str, str, object], ...] = ()  # (table, row, property, the compiler's value)
    guard: Optional[Callable[[Any, Any], bool]] = None
    seen: str = ""  # what every program the guard holds does, where it is not refused


def with_cell(model, table: str, row: str, prop: str, value: object):
    rows = getattr(model, table)
    return replace(model, **{table: {**rows, row: {**rows[row], prop: value}}})


def compiler(base, divergences: Iterable[Divergence], without: str = ""):
    """The model with every cell of the divergences changed, but those of the class `without`."""
    for d in divergences:
        for cell in d.cells if d.id != without else ():
            base = with_cell(base, *cell)
    return base


def lowered(divergences: Iterable[Divergence], s, f, seen: str, without: str = "") -> str:
    """What a program the analysis says does `seen` does once it is lowered. A refused one is not lowered."""
    if seen.startswith("refused:"):
        return seen
    return next((d.seen for d in divergences if d.guard and d.id != without and d.guard(s, f)), seen)


def cells(step: str, routes: Iterable[str], value: object = False) -> Tuple[Tuple[str, str, str, object], ...]:
    """What the compiler has at one step of these routes."""
    return tuple(("steps", r, step, value) for r in routes)


def did(seen: Mapping[str, str]) -> str:
    """What an entry of a cache says `sharpyc` did, as a piece's `today` writes it: what ran, or every error code."""
    return seen["sharpy"] if seen["sharpy"].startswith("runs:") else seen["codes"]
