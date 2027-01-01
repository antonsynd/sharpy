"""Measure the shapes of pieces 5 (flow.py) and 6 (typemodel.py) against the built compiler, python and Roslyn.

    python3 -m build_tools.semantic_model.measure_pieces flow|types [--jobs N] [--python EXE] [--fresh]

The cache (`measured/<piece>.json`) maps a shape's key to {"sharpy": observation, "codes": every error code
of a program that does not run, "warnings": the SPY codes a program that compiles warns with, "python":
observation or `no-twin`, "csharp": observation where the shape has a C# twin, "of": a digest of the
programs measured}. An entry whose programs have changed since is measured again. The observations are
ruling_evidence.py's, read from one `sharpyc run` per program.

Each worker compiles through a keep-alive `sharpyc server` of its own (one pipe serves one client at a
time): the same compiler without its two-second start. The `semantic_live` tests measure a sample again
with a plain `sharpyc run`, so an observation that rested on the server would be found there.
"""

from __future__ import annotations

import argparse
import hashlib
import importlib
import json
import os
import queue
import re
import subprocess
import sys
import tempfile
import time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from types import ModuleType
from typing import Dict, List, Optional

from build_tools import ruling_evidence as evidence

from .measure import HOST_FAILURES, compiler_changed, load

MEASURED = Path(__file__).resolve().parent / "measured"
PIECES = {"flow": "flow", "types": "typemodel"}
ERROR_RE = re.compile(r"error\[(SPY\d{4})\]|\((CS\d{4}):")
WARNING_RE = re.compile(r"warning\[(SPY\d{4})\]")


def piece(name: str) -> ModuleType:
    """The module that holds a piece's shapes and how each is written."""
    return importlib.import_module(f"{__package__}.{PIECES[name]}")


def cache_path(name: str) -> Path:
    return MEASURED / f"{name}.json"


def observe(program: str, pipe: Optional[str] = None, attempts: int = 3) -> Dict[str, str]:
    """What one `sharpyc run` of a program did: its observation, its error codes and its warnings."""
    for attempt in range(attempts):
        with tempfile.TemporaryDirectory(prefix="model-") as tmp:
            source = Path(tmp) / "main.spy"
            source.write_text(program, encoding="utf-8")
            argv = [str(evidence.sharpyc_path()), "run", str(source)] + (["--server", pipe] if pipe else [])
            done = subprocess.run(argv, cwd=tmp, capture_output=True, text=True, timeout=300)
        text = done.stdout + "\n" + done.stderr
        codes = sorted({a or b for a, b in ERROR_RE.findall(text)})
        if set(codes) & HOST_FAILURES:
            time.sleep(1 + attempt)
            continue
        seen = {"sharpy": evidence.observe_sharpy(done.returncode, done.stdout, done.stderr)}
        if not seen["sharpy"].startswith(("runs:", "raises:")):
            seen["codes"] = ",".join(codes)
        else:
            seen["warnings"] = ",".join(sorted(set(WARNING_RE.findall(text))))
        return seen
    raise evidence.EvidenceError(f"the host failed {attempts} times ({codes}); nothing was measured")


class Servers:
    """`count` compile servers, each lent to one worker at a time."""

    def __init__(self, count: int):
        self.names = [f"sharpyc-model-{os.getpid()}-{i}" for i in range(count)]
        self.free: "queue.Queue[str]" = queue.Queue()
        self.running: List[subprocess.Popen] = []

    def __enter__(self) -> "Servers":
        for name in self.names:
            argv = [str(evidence.sharpyc_path()), "server", "--pipe", name]
            self.running.append(subprocess.Popen(argv, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL))
            self.free.put(name)
        time.sleep(2)
        return self

    def __exit__(self, *_) -> None:
        for server in self.running:
            server.terminate()
        for server in self.running:
            server.wait()

    def observe(self, program: str) -> Dict[str, str]:
        name = self.free.get()
        try:
            return observe(program, name)
        finally:
            self.free.put(name)


def digest(module: ModuleType, shape) -> str:
    """What an entry was measured on: changes with any of the shape's programs."""
    texts = [module.render(shape), module.render(shape, py=True) if module.PYTHON else "",
             module.render_cs(shape) if module.no_csharp(shape) is None else ""]  # fmt: skip
    return hashlib.sha256("\0".join(texts).encode()).hexdigest()[:12]


def python_of(module: ModuleType, shape, python: str) -> str:
    return evidence.measure_python(module.render(shape, py=True), python) if module.PYTHON else "no-twin"


def stale(module: ModuleType, shapes, seen: Dict[str, Dict[str, str]], jobs: int = 4) -> List[tuple]:
    """The shapes a plain `sharpyc run` (no server) does not do what the cache says, with what it does."""
    parts = ("sharpy", "codes", "warnings")
    with ThreadPoolExecutor(jobs) as pool:
        live = list(pool.map(lambda s: observe(module.render(s)), shapes))
    return [(s.key(), now) for s, now in zip(shapes, live)
            if [now.get(p) for p in parts] != [seen[s.key()].get(p) for p in parts]]  # fmt: skip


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
    sha = subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip()
    recorded = str(cache.get("compiler_sha")) if done else sha
    changed = compiler_changed(recorded)
    if changed:
        print(f"the compiler's sources differ from {recorded} ({', '.join(changed[:5])}); "
              + ("measure everything with --fresh" if done else "commit them first"), flush=True)  # fmt: skip
        return 2
    version = subprocess.check_output([args.python, "--version"], text=True).split()[-1]
    if module.PYTHON and done and cache.get("python") != version:
        print(f"the cache is of python {cache.get('python')}, this is {version}: measure everything with --fresh", flush=True)
        return 2
    cache = {"compiler_sha": recorded, "python": version, "observations": done}
    todo = [k for k in every if k not in done]
    print(f"{len(done)} cached, {len(todo)} to measure", flush=True)

    def save() -> None:
        out.write_text(json.dumps(cache, indent=0, sort_keys=True) + "\n", encoding="utf-8")

    start = time.time()
    with Servers(args.jobs) as servers, ThreadPoolExecutor(args.jobs) as pool:

        def one(key: str):
            shape = every[key]
            seen = servers.observe(module.render(shape))
            return key, dict(seen, python=python_of(module, shape, args.python), of=digest(module, shape))

        for n, (key, seen) in enumerate(pool.map(one, todo), 1):
            done[key] = seen
            if n % 200 == 0:
                save()
                print(f"{n}/{len(todo)} {time.time() - start:.0f}s", flush=True)
    twins = {k: module.render_cs(s) for k, s in every.items() if module.no_csharp(s) is None and "csharp" not in done[k]}
    if twins:
        from .csharp import measure_csharp

        print(f"{len(twins)} C# twins to measure", flush=True)
        for key, seen in measure_csharp(twins).items():
            done[key]["csharp"] = seen
    save()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
