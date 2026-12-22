"""Measure every member shape (members.py) against the built compiler and the python oracle.

    python3 -m build_tools.semantic_model.measure_members [--out FILE] [--jobs N] [--fresh]

The cache maps a shape's key to {"sharpy": observation, "python": observation}; `python` is `no-twin`
where members.python_twin gives a reason. The observations and the one `compiler_sha` are measure.py's.
"""

from __future__ import annotations

import argparse
import json
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from build_tools.ruling_evidence import EvidenceError, measure_python

from .measure import compiler_changed, load, measure_sharpy_stable
from .members import python_twin, render, shapes

DEFAULT_OUT = Path(__file__).resolve().parent / "measured" / "members.json"


def one(shape, python):
    try:
        sharpy = measure_sharpy_stable(render(shape))
    except EvidenceError as exc:
        sharpy = "unmeasured:" + str(exc)[:300]
    if python_twin(shape) is not None:
        return shape.key(), {"sharpy": sharpy, "python": "no-twin"}
    try:
        twin = measure_python(render(shape, py=True), python)
    except EvidenceError as exc:
        twin = "unmeasured:" + str(exc)[:300]
    return shape.key(), {"sharpy": sharpy, "python": twin}


def main(argv=None) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT)
    parser.add_argument("--jobs", type=int, default=4)
    parser.add_argument("--python", default=sys.executable)
    parser.add_argument("--fresh", action="store_true", help="measure everything again")
    args = parser.parse_args(argv)
    cache = {"observations": {}} if args.fresh else load(args.out)
    done = cache["observations"]
    sha = subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip()
    recorded = str(cache.get("compiler_sha")) if done else sha
    changed = compiler_changed(recorded)
    if changed:
        print(f"the compiler's sources differ from {recorded} ({', '.join(changed[:5])}); "
              + ("measure everything with --fresh" if done else "commit them first"), flush=True)  # fmt: skip
        return 2
    cache["compiler_sha"] = recorded
    cache["python"] = subprocess.check_output([args.python, "--version"], text=True).split()[-1]
    cache.pop("excluded", None)
    todo = [s for s in shapes() if s.key() not in done]
    print(f"{len(done)} cached, {len(todo)} to measure", flush=True)
    args.out.parent.mkdir(parents=True, exist_ok=True)

    def save() -> None:
        args.out.write_text(json.dumps(cache, indent=0, sort_keys=True) + "\n", encoding="utf-8")

    with ThreadPoolExecutor(args.jobs) as pool:
        for n, (key, seen) in enumerate(pool.map(lambda s: one(s, args.python), todo), 1):
            done[key] = seen
            if n % 50 == 0:
                save()
                print(f"{n}/{len(todo)}", flush=True)
    save()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
