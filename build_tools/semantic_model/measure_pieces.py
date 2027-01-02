"""Measure the shapes of pieces 3 (later.py, fields.py), 5 (flow.py), 6 (typemodel.py) and 7 (calls.py, overloads.py, inference.py, order.py) against the built compiler, python and Roslyn.

    python3 -m build_tools.semantic_model.measure_pieces flow|types|calls|overloads|inference|order|later|fields [--jobs N] [--python EXE] [--fresh]

The cache (`measured/<piece>.json`) maps a shape's key to {"sharpy": observation, "codes": every error code
of a program that does not run, "warnings": the SPY codes a program that compiles warns with, "python":
observation or `no-twin`, "csharp": observation where the shape has a C# twin, "type": the type the compiler
gave the variable of a common-type program that runs, "of": a digest of the programs measured}. An entry whose programs have changed since is measured again. The observations are
ruling_evidence.py's, read from one `sharpyc run` per program. Nothing is measured where measure.refusal
says why not: the commit sharpyc names is of other compiler sources than the tree, or python is another.

Each worker compiles through a keep-alive `sharpyc server` of its own (one pipe serves one client at a
time): the same compiler without its two-second start. The `semantic_live` tests measure a sample again
with a plain `sharpyc run`, so an observation that rested on the server would be found there.
"""

from __future__ import annotations

import argparse
import hashlib
import importlib
import os
import queue
import re
import subprocess
import sys
import time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from typing import Any, Dict, Iterator, List, Optional, Protocol, Tuple

from build_tools import ruling_evidence as evidence

from .measure import codes_in, fill, load, opening, run_sharpyc, save

MEASURED = Path(__file__).resolve().parent / "measured"
PIECES = {"flow": "flow", "types": "typemodel", "calls": "calls", "overloads": "overloads", "inference": "inference",
          "order": "order", "later": "later", "fields": "fields"}
WARNING_RE = re.compile(r"warning\[(SPY\d{4})\]")


class Piece(Protocol):
    """A module that holds a piece's shapes and how each is written."""

    PYTHON: bool  # a shape has a python twin, `render(s, py=True)`
    OPTIONS: Tuple[str, ...]  # what `sharpyc run` is given beside each of its programs

    def shapes(self) -> Iterator[Any]: ...
    def render(self, s: Any) -> str: ...
    def no_csharp(self, s: Any) -> Optional[str]: ...  # why a shape has no C# twin; None where it has
    def render_cs(self, s: Any) -> str: ...

    def probe(self, s: Any) -> Optional[Tuple[str, str, "re.Pattern[str]"]]:
        """A further question to the compiler about a shape that runs: the cache's name for the answer, a program,
        and the pattern that finds the answer in what the compiler says of it."""


def piece(name: str) -> Piece:
    return importlib.import_module(f"{__package__}.{PIECES[name]}")


def cache_path(name: str) -> Path:
    return MEASURED / f"{name}.json"


def observe(program: str, pipe: Optional[str] = None, options: Tuple[str, ...] = ()) -> Dict[str, str]:
    """What one `sharpyc run` of a program did: its observation, its error codes and its warnings."""
    code, out, err = run_sharpyc(program, pipe, options=options)
    seen = {"sharpy": evidence.observe_sharpy(code, out, err)}
    if seen["sharpy"].startswith(("runs:", "raises:")):
        seen["warnings"] = ",".join(sorted(set(WARNING_RE.findall(out + "\n" + err))))
    else:
        seen["codes"] = codes_in(out + "\n" + err)
    return seen


def observe_shape(module: Piece, shape, pipe: Optional[str] = None) -> Dict[str, str]:
    """What a shape's program did, and where it runs the answer to the shape's further question, if it has one."""
    seen = observe(module.render(shape), pipe, module.OPTIONS)
    asked = module.probe(shape) if seen["sharpy"].startswith("runs:") else None
    if asked is not None:
        name, program, answer = asked
        said = "\n".join(run_sharpyc(program, pipe, options=module.OPTIONS)[1:])
        found = answer.search(said)
        if found is None:
            raise evidence.EvidenceError(f"{shape.key()}: nothing answers `{name}`: {said[:300]}")
        seen[name] = found[1]
    return seen


class Servers:
    """`count` compile servers, each lent to one worker at a time."""

    def __init__(self, count: int):
        self.names = [f"sharpyc-model-{os.getpid()}-{i}" for i in range(count)]
        self.free: "queue.Queue[str]" = queue.Queue()
        self.running: List[subprocess.Popen] = []

    def __enter__(self) -> "Servers":
        try:
            for name in self.names:
                argv = [str(evidence.sharpyc_path()), "server", "--pipe", name]
                self.running.append(subprocess.Popen(argv, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL))
                self.free.put(name)
            time.sleep(2)
        except BaseException:  # `with` calls no `__exit__` where `__enter__` raises
            self.__exit__()
            raise
        return self

    def __exit__(self, *_) -> None:
        for server in self.running:
            server.terminate()
        for server in self.running:
            server.wait()

    def observe(self, module: Piece, shape) -> Dict[str, str]:
        name = self.free.get()
        try:
            return observe_shape(module, shape, name)
        finally:
            self.free.put(name)


def digest(module: Piece, shape) -> str:
    """What an entry was measured on: changes with any of the shape's programs, and with the piece's options."""
    texts = [module.render(shape), module.render(shape, py=True) if module.PYTHON else "",
             module.render_cs(shape) if module.no_csharp(shape) is None else ""]  # fmt: skip
    asked = module.probe(shape)
    texts += [asked[1]] if asked is not None else []
    texts += module.OPTIONS
    return hashlib.sha256("\0".join(texts).encode()).hexdigest()[:12]


def python_of(module: Piece, shape, python: str) -> str:
    return evidence.measure_python(module.render(shape, py=True), python) if module.PYTHON else "no-twin"


def stale(module: Piece, shapes, seen: Dict[str, Dict[str, str]], jobs: int = 4) -> List[tuple]:
    """The shapes a plain `sharpyc run` (no server) does not do what the cache says, with what it does."""
    with ThreadPoolExecutor(jobs) as pool:
        live = list(pool.map(lambda shape: observe_shape(module, shape), shapes))
    return [(s.key(), now) for s, now in zip(shapes, live)
            if now != {k: v for k, v in seen[s.key()].items() if k not in ("python", "csharp", "of")}]  # fmt: skip


def measure(module: Piece, out: Path, cache: dict, todo: Dict[str, Any], jobs: int, python: str) -> None:
    """Measure the shapes `todo` into the cache, which is saved as they come."""
    with Servers(jobs) as servers:

        def one(key: str):
            seen = servers.observe(module, todo[key])
            return key, dict(seen, python=python_of(module, todo[key], python), of=digest(module, todo[key]))

        fill(out, cache, todo, one, jobs, every=200)


def main(argv=None) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("piece", choices=list(PIECES))
    parser.add_argument("--jobs", type=int, default=4)
    parser.add_argument("--python", default=sys.executable)
    parser.add_argument("--fresh", action="store_true", help="measure everything again")
    args = parser.parse_args(argv)
    module, out = piece(args.piece), cache_path(args.piece)
    cache = {"observations": {}} if args.fresh else load(out)
    every = {s.key(): s for s in module.shapes()}
    done = {k: v for k, v in cache["observations"].items() if k in every and v.get("of") == digest(module, every[k])}
    origin = opening(cache, done, args.python, module.PYTHON)
    if origin is None:
        return 2
    cache = {**origin, "observations": done}
    todo = [k for k in every if k not in done]
    print(f"{len(done)} cached, {len(todo)} to measure", flush=True)

    if todo:
        measure(module, out, cache, {k: every[k] for k in todo}, args.jobs, args.python)
    twins = {k: module.render_cs(s) for k, s in every.items() if module.no_csharp(s) is None and "csharp" not in done[k]}
    if twins:
        from .csharp import measure_csharp

        print(f"{len(twins)} C# twins to measure", flush=True)
        for key, seen in measure_csharp(twins).items():
            done[key]["csharp"] = seen
    save(out, cache)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
