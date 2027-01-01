"""Measure every config against the built compiler and the python oracle; cache the observations.

    python3 -m build_tools.semantic_model.measure [--out FILE] [--jobs N] [--python EXE] [--csharp]

The cache maps a config's key to {"sharpy": observation, "python": observation}, and, for a shape
with a C# twin (csharp.py), "csharp": observation. An observation is build_tools/ruling_evidence.py's:
`runs:<stdout>`, `refused:<code>`, `raises:<type>`, `crashes:<code>`. `--csharp` measures only the
missing `csharp` observations, in one Roslyn batch through the serialized dotnet wrapper.
"""

from __future__ import annotations

import argparse
import json
import subprocess
import sys
import time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from typing import Optional

from build_tools.ruling_evidence import EvidenceError, measure_python, measure_sharpy

from .binding import configs
from .render import render

DEFAULT_OUT = Path(__file__).resolve().parent / "measured" / "binding.json"

# The infrastructure codes (SPY0900-SPY0999) that say the machine failed, not the compiler or the
# program: a cancelled compile, an unreadable file, a reference or package that could not be fetched,
# no dotnet host, an assembly that could not be written (SPY0902) (DiagnosticCodes.cs). Measured under load, SPY0913 came back for programs that run.
# The others in the range (SPY0908 a C# compile error behind the lowering, SPY0909 an internal error,
# ...) are the compiler's own and are observations.
HOST_FAILURES = frozenset({"SPY0901", "SPY0902", "SPY0903", "SPY0910", "SPY0911", "SPY0913"})


def host_failure(observation: str) -> bool:
    return observation.startswith("crashes:") and observation.split(":", 1)[1] in HOST_FAILURES


def measure_sharpy_stable(program: str, attempts: int = 3) -> str:
    """ruling_evidence.measure_sharpy, but a host failure is no observation: it is tried again, and after
    `attempts` it raises EvidenceError, so it is neither cached nor compared."""
    for attempt in range(attempts):
        seen = measure_sharpy(program)
        if not host_failure(seen):
            return seen
        time.sleep(1 + attempt)
    raise EvidenceError(f"the host failed {attempts} times ({seen}); nothing was measured")


def one(config, python):
    try:
        sharpy = measure_sharpy_stable(render(config))
    except EvidenceError as exc:
        sharpy = "unmeasured:" + str(exc)[:300]
    try:
        twin = measure_python(render(config, py=True), python)
    except EvidenceError as exc:
        twin = "unmeasured:" + str(exc)[:300]
    return config.key(), {"sharpy": sharpy, "python": twin}


# Shapes the frame grammar leaves out because the compiler refuses the nesting itself. Each is
# measured, so "this cannot be written" is an observation and not an assumption of the model.
EXCLUDED = {
    "def/class": "def main() -> None:\n    class C:\n        pass\n",
    "block/class": "def main() -> None:\n    if True:\n        class C:\n            pass\n",
    "module/let": "let x: int = 1\ndef main() -> None:\n    pass\n",
}


# What `sharpyc` is built from (src/Sharpy.Cli and the projects it references, and the build's own
# settings). The cache records one `compiler_sha`; an observation may be added at another HEAD only where
# none of these differs from that sha, so the one sha stays true of every observation.
COMPILER_INPUTS = (
    "src/Sharpy.Cli", "src/Sharpy.Compiler", "src/Sharpy.Core", "src/Sharpy.Stdlib", "src/Sharpy.Lsp",
    "Directory.Build.props", "Directory.Build.targets", "global.json",
)  # fmt: skip


def compiler_changed(cached: str, head: Optional[str] = None, repo: Optional[Path] = None) -> list:
    """The compiler's inputs that differ between `cached` and `head`; with no `head`, between `cached`
    and the working tree, which sharpyc is built from: uncommitted edits and new files count. An
    unknown sha differs in all."""
    repo = repo or Path(__file__).resolve().parents[2]
    git = lambda *a: subprocess.run(["git", *a], capture_output=True, text=True, cwd=repo)  # noqa: E731
    out = git("diff", "--name-only", cached, *([head] if head else []), "--", *COMPILER_INPUTS)
    if out.returncode != 0:
        return list(COMPILER_INPUTS)
    changed = out.stdout.split()
    if head is None:
        new = git("ls-files", "--others", "--exclude-standard", "--", *COMPILER_INPUTS)
        changed += new.stdout.split()
    return sorted(set(changed))


def load(path: Path = DEFAULT_OUT) -> dict:
    if not path.is_file():
        return {"observations": {}, "excluded": {}}
    return json.loads(path.read_text(encoding="utf-8"))


def main(argv=None) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT)
    parser.add_argument("--jobs", type=int, default=4)
    parser.add_argument("--python", default=sys.executable)
    parser.add_argument("--fresh", action="store_true", help="measure everything again")
    parser.add_argument("--csharp", action="store_true", help="measure the C# twins (and nothing else)")
    args = parser.parse_args(argv)
    if args.csharp:
        return measure_twins(args.out, args.fresh)
    cache = {"observations": {}} if args.fresh else load(args.out)
    done = cache["observations"]
    sha = subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip()
    # sharpyc is built from the working tree: compare the recorded sha with it, uncommitted edits included
    recorded = str(cache.get("compiler_sha")) if done else sha
    changed = compiler_changed(recorded)
    if changed:  # the observations added now would be another compiler's, under the cache's one sha
        print(
            f"the compiler's sources differ from {recorded} "
            f"({', '.join(changed[:5])}{', ...' if len(changed) > 5 else ''}); "
            + ("measure everything with --fresh" if done else "commit them first"),
            flush=True,
        )
        return 2
    # the same compiler sources: the recorded sha stays true of every observation, the new ones included
    cache["compiler_sha"] = recorded
    version = subprocess.check_output([args.python, "--version"], text=True).split()[-1]
    cache["python"] = version
    cache["excluded"] = {
        key: measure_sharpy_stable(program) for key, program in EXCLUDED.items()
    }
    todo = [c for c in configs() if c.key() not in done]
    print(f"{len(done)} cached, {len(todo)} to measure", flush=True)
    args.out.parent.mkdir(parents=True, exist_ok=True)

    def save() -> None:
        args.out.write_text(
            json.dumps(cache, indent=0, sort_keys=True) + "\n", encoding="utf-8"
        )

    with ThreadPoolExecutor(args.jobs) as pool:
        for n, (key, seen) in enumerate(
            pool.map(lambda c: one(c, args.python), todo), 1
        ):
            done[key] = seen
            if n % 50 == 0:
                save()
                print(f"{n}/{len(todo)}", flush=True)
    save()
    return 0


def measure_twins(out: Path, fresh: bool) -> int:
    """Measure the `csharp` observation of every shape that has a C# twin and lacks one."""
    from .csharp import HAND, measure_csharp, no_twin, render_cs, roslyn_version

    cache = load(out)
    done = cache["observations"]
    todo = {
        c.key(): render_cs(c)
        for c in configs()
        if no_twin(c) is None and (fresh or "csharp" not in done.get(c.key(), {}))
    }
    print(f"{len(todo)} C# twins to measure", flush=True)
    hand = {"hand:" + name: source for name, source in HAND.items()}
    measured = measure_csharp({**todo, **hand})
    for key in todo:
        done.setdefault(key, {})["csharp"] = measured[key]
    cache["csharp_hand"] = {
        name: {"source": source, "csharp": measured["hand:" + name]} for name, source in HAND.items()
    }
    cache["csharp"] = {"roslyn": roslyn_version(), "language": "latest"}
    out.write_text(json.dumps(cache, indent=0, sort_keys=True) + "\n", encoding="utf-8")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
