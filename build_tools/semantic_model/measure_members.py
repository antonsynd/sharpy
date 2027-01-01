"""Measure every member shape (members.py) against the built compiler and the python oracle.

    python3 -m build_tools.semantic_model.measure_members [--out FILE] [--jobs N] [--fresh]

The cache maps a shape's key to {"sharpy": observation, "python": observation, "codes": every error
code of a shape that does not run}; `python` is `no-twin` where members.python_twin gives a reason. The observations and the one `compiler_sha` are measure.py's.
"""

from __future__ import annotations

import argparse
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from build_tools.ruling_evidence import EvidenceError, measure_python

from .measure import codes_in, load, measure_sharpy_stable, opening, run_sharpyc, save, unfinished, unmeasured
from .members import python_twin, render, shapes

DEFAULT_OUT = Path(__file__).resolve().parent / "measured" / "members.json"


def codes_of(program: str) -> str:
    """Every error code one compile of the program reports (measure.codes_in)."""
    _, out, err = run_sharpyc(program)
    return codes_in(out + "\n" + err)


def one(shape, python):
    try:
        sharpy = measure_sharpy_stable(render(shape))
    except EvidenceError as exc:
        sharpy = "unmeasured:" + str(exc)[:300]
    seen = {"sharpy": sharpy}
    if not sharpy.startswith("runs:"):
        seen["codes"] = codes_of(render(shape))
    if python_twin(shape) is not None:
        return shape.key(), dict(seen, python="no-twin")
    try:
        twin = measure_python(render(shape, py=True), python)
    except EvidenceError as exc:
        twin = "unmeasured:" + str(exc)[:300]
    return shape.key(), dict(seen, python=twin)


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
    with ThreadPoolExecutor(args.jobs) as pool:
        for n, (key, seen) in enumerate(pool.map(lambda s: one(s, args.python), todo), 1):
            done[key] = seen
            if n % 50 == 0:
                save(args.out, cache)
                print(f"{n}/{len(todo)}", flush=True)
    save(args.out, cache)
    return unfinished(done)


if __name__ == "__main__":
    raise SystemExit(main())
