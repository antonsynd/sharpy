"""Measure the shapes of pieces 5 (flow.py) and 6 (typemodel.py) against the built compiler, python and Roslyn.

    python3 -m build_tools.semantic_model.measure_pieces flow|types [--jobs N] [--python EXE] [--fresh]

The cache (`measured/<piece>.json`) maps a shape's key to {"sharpy": observation, "codes": every error code
of a program that does not run, "warnings": the SPY codes a program that compiles warns with, "python":
observation or `no-twin`, "csharp": observation where the shape has a C# twin, "type": the type the compiler
gave the variable of a common-type program that runs, "of": a digest of the programs measured}. An entry whose programs have changed since is measured again. The observations are
ruling_evidence.py's, read from one `sharpyc run` per program. Nothing is measured, and nothing is kept, where the
binary was built from other compiler sources than the tree's, or python is not the oracle's minor (.python-version).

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


def type_of(module: ModuleType, shape, seen: Dict[str, str], pipe: Optional[str] = None) -> Dict[str, str]:
    """{"type": what the compiler calls the type of a common-type program's variable}, where the program runs."""
    text = module.render_type(shape) if hasattr(module, "render_type") and seen["sharpy"].startswith("runs:") else None
    if text is None:
        return {}
    with tempfile.TemporaryDirectory(prefix="model-") as tmp:
        source = Path(tmp) / "main.spy"
        source.write_text(text, encoding="utf-8")
        argv = [str(evidence.sharpyc_path()), "run", str(source)] + (["--server", pipe] if pipe else [])
        done = subprocess.run(argv, cwd=tmp, capture_output=True, text=True, timeout=300)
    found = module.TYPE_RE.search(done.stdout + "\n" + done.stderr)
    if found is None:
        raise evidence.EvidenceError(f"{shape.key()}: no refusal names the type: {(done.stdout + done.stderr)[:300]}")
    return {"type": found[1]}


def built_from() -> str:
    """The commit the selected sharpyc says it was built from (`sharpyc 0.27.0+c24da1c8`); "" if it names none."""
    out = subprocess.run([str(evidence.sharpyc_path()), "--version"], capture_output=True, text=True).stdout
    found = re.search(r"^sharpyc \S+\+([0-9a-f]{7,40})\b", out, re.M)
    return found[1] if found else ""


def refusal(module: ModuleType, python: str) -> str:
    """Why these tools may not be measured with; "" where they may."""
    built = built_from()
    changed = compiler_changed(built) if built else ["it names no commit"]
    if changed:
        return f"sharpyc was built from {built or '?'}, not from this tree ({', '.join(changed[:5])}): build it again"
    oracle = (Path(__file__).resolve().parents[2] / ".python-version").read_text(encoding="utf-8").split()[0]
    if module.PYTHON and python.split(".")[:2] != oracle.split(".")[:2]:
        return f"python is {python}, and the oracle is CPython {oracle} (.python-version)"
    return ""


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

    def observe(self, module: ModuleType, shape) -> Dict[str, str]:
        name = self.free.get()
        try:
            seen = observe(module.render(shape), name)
            return dict(seen, **type_of(module, shape, seen, name))
        finally:
            self.free.put(name)


def digest(module: ModuleType, shape) -> str:
    """What an entry was measured on: changes with any of the shape's programs."""
    texts = [module.render(shape), module.render(shape, py=True) if module.PYTHON else "",
             module.render_cs(shape) if module.no_csharp(shape) is None else ""]  # fmt: skip
    asked = module.render_type(shape) if hasattr(module, "render_type") else None
    texts += [asked] if asked is not None else []
    return hashlib.sha256("\0".join(texts).encode()).hexdigest()[:12]


def python_of(module: ModuleType, shape, python: str) -> str:
    return evidence.measure_python(module.render(shape, py=True), python) if module.PYTHON else "no-twin"


def stale(module: ModuleType, shapes, seen: Dict[str, Dict[str, str]], jobs: int = 4) -> List[tuple]:
    """The shapes a plain `sharpyc run` (no server) does not do what the cache says, with what it does."""
    parts = ("sharpy", "codes", "warnings", "type")

    def one(shape) -> Dict[str, str]:
        now = observe(module.render(shape))
        return dict(now, **type_of(module, shape, now))

    with ThreadPoolExecutor(jobs) as pool:
        live = list(pool.map(one, shapes))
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
    version = subprocess.check_output([args.python, "--version"], text=True).split()[-1]
    why = refusal(module, version)
    if why:
        print(why, flush=True)
        return 2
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
            seen = servers.observe(module, shape)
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
