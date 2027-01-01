"""Measure every member shape (members.py) against the built compiler and the python oracle.

    python3 -m build_tools.semantic_model.measure_members [--out FILE] [--jobs N] [--fresh]

The cache maps a shape's key to {"sharpy": observation, "python": observation, "codes": every error
code of a shape that does not run}; `python` is `no-twin` where members.python_twin gives a reason. The observations and the one `compiler_sha` are measure.py's.
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path
from typing import Dict

from build_tools.ruling_evidence import EvidenceError, measure_python, observe_sharpy

from .measure import codes_in, fill, load, opening, or_unmeasured, run_sharpyc, unfinished, unmeasured
from .members import python_twin, render, shapes

DEFAULT_OUT = Path(__file__).resolve().parent / "measured" / "members.json"


def observe(shape) -> Dict[str, str]:
    """What one `sharpyc run` of a shape's program did, and its error codes where it does not run."""
    try:
        code, out, err = run_sharpyc(render(shape))
        seen = {"sharpy": observe_sharpy(code, out, err)}
    except EvidenceError as exc:
        return {"sharpy": "unmeasured:" + str(exc)[:300]}
    if not seen["sharpy"].startswith("runs:"):
        seen["codes"] = codes_in(out + "\n" + err)
    return seen


def one(shape, python):
    twin = "no-twin" if python_twin(shape) is not None else or_unmeasured(measure_python, render(shape, py=True), python)
    return shape.key(), dict(observe(shape), python=twin)


def main(argv=None) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT)
    parser.add_argument("--jobs", type=int, default=4)
    parser.add_argument("--python", default=sys.executable)
    parser.add_argument("--fresh", action="store_true", help="measure everything again")
    args = parser.parse_args(argv)
    cache = {"observations": {}} if args.fresh else load(args.out)
    done = cache["observations"]
    origin = opening(cache, done, args.python)
    if origin is None:
        return 2
    cache.update(origin)
    cache.pop("excluded", None)
    todo = [s for s in shapes() if s.key() not in done or unmeasured(done[s.key()])
            or not done[s.key()]["sharpy"].startswith("runs:") and "codes" not in done[s.key()]]  # fmt: skip
    print(f"{len(done)} cached, {len(todo)} to measure", flush=True)
    fill(args.out, cache, todo, lambda s: one(s, args.python), args.jobs)
    return unfinished(done)


if __name__ == "__main__":
    raise SystemExit(main())
