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
import re
import subprocess
import sys
import tempfile
import time
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path
from typing import Any, Callable, Dict, Iterable, Optional, Tuple

from build_tools.ruling_evidence import RUN_BANNER, EvidenceError, measure_python, observe_sharpy, run, sharpyc_path

from .binding import configs
from .render import render

DEFAULT_OUT = Path(__file__).resolve().parent / "measured" / "binding.json"

# The infrastructure codes (SPY0900-SPY0999) that say the machine failed, not the compiler or the
# program: a cancelled compile, an unreadable file, a reference or package that could not be fetched,
# no dotnet host (DiagnosticCodes.cs). SPY0902 is the assembly step's catch-all: an assembly that could
# not be written, but an exception inside Roslyn too. It is no observation either way: it is tried again
# and then stops the measurement or is kept as `unmeasured:`, which the gates refuse. Measured under load, SPY0913 came back for programs that run.
# The others in the range (SPY0908 a C# compile error behind the lowering, SPY0909 an internal error,
# ...) are the compiler's own and are observations.
HOST_FAILURES = frozenset({"SPY0901", "SPY0902", "SPY0903", "SPY0910", "SPY0911", "SPY0913"})


def host_failure(observation: str) -> bool:
    return observation.startswith("crashes:") and observation.split(":", 1)[1] in HOST_FAILURES


def measure_sharpy_stable(program: str, attempts: int = 3) -> str:
    """ruling_evidence.measure_sharpy, but a host failure is no observation (run_sharpyc)."""
    return observe_sharpy(*run_sharpyc(program, attempts=attempts))


def or_unmeasured(measure: Callable[..., str], *args) -> str:
    """The observation, or `unmeasured:` and why there is none."""
    try:
        return measure(*args)
    except EvidenceError as exc:
        return "unmeasured:" + str(exc)[:300]


def one(config, python):
    return config.key(), {"sharpy": or_unmeasured(measure_sharpy_stable, render(config)),
                          "python": or_unmeasured(measure_python, render(config, py=True), python)}  # fmt: skip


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


def built_from() -> str:
    """The commit the selected sharpyc says it was built from (`sharpyc 0.27.0+c24da1c8`); "" if it names none."""
    out = subprocess.run([str(sharpyc_path()), "--version"], capture_output=True, text=True).stdout
    found = re.search(r"^sharpyc \S+\+([0-9a-f]{7,40})\b", out, re.M)
    return found[1] if found else ""


def refusal(python: str, cached: str = "") -> str:
    """Why sharpyc and python (its version, "" where none is asked) may not be measured with, "" where they
    may: `cached` is the python of the entries that are kept. Asked once the tree is the cache's compiler
    (`compiler_changed`). The binary is known by the commit it names: one built from edits that were taken
    back since names the same commit, and is not found."""
    built = built_from()
    changed = compiler_changed(built) if built else ["it names no commit"]
    if changed:
        return f"sharpyc was built from {built or '?'}, not from this tree ({', '.join(changed[:5])}): build it again"
    oracle = (Path(__file__).resolve().parents[2] / ".python-version").read_text(encoding="utf-8").split()[0]
    if python and python.split(".")[:2] != oracle.split(".")[:2]:
        return f"python is {python}, and the oracle is CPython {oracle} (.python-version)"
    if python and cached and python != cached:
        return f"the cache is of python {cached}, this is {python}: measure everything with --fresh"
    return ""


def load(path: Path = DEFAULT_OUT) -> dict:
    if not path.is_file():
        return {"observations": {}, "excluded": {}}
    return json.loads(path.read_text(encoding="utf-8"))


def save(path: Path, cache: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(cache, indent=0, sort_keys=True) + "\n", encoding="utf-8")


def fill(path: Path, cache: dict, todo: Iterable[Any], one: Callable[[Any], Tuple[str, Dict[str, str]]],
         jobs: int, every: int = 50) -> None:  # fmt: skip
    """Measure each of `todo` with `one`, which gives its key and its entry, into the cache, saved as they come."""
    start, running = time.time(), []
    try:
        with ThreadPoolExecutor(jobs) as pool:
            try:
                for x in todo:
                    running.append(pool.submit(one, x))
                for n, ended in enumerate(as_completed(running), 1):
                    cache["observations"].update([ended.result()])
                    if n % every == 0:
                        save(path, cache)
                        print(f"{n}/{len(running)} {time.time() - start:.0f}s", flush=True)
            except BaseException:
                pool.shutdown(cancel_futures=True)  # what runs ends, and the rest is not begun
                raise
    except BaseException:  # what was measured is kept, where a worker failed too
        measured = [each.result() for each in running if each.done() and not each.cancelled() and not each.exception()]
        if measured:
            cache["observations"].update(measured)
            save(path, cache)
        raise
    save(path, cache)


def opening(cache: dict, done: dict, python: str, asks_python: bool = True) -> Optional[Dict[str, str]]:
    """What a cache says of its origin, where the entries `done` may be kept and others measured beside them: the
    compiler's commit and python's version. None where not, and the reason is printed. sharpyc is built from
    the working tree, so the recorded sha is compared with that, uncommitted edits included; where the
    sources are the same it stays true of every observation, the new ones too."""
    sha = subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip()
    recorded = str(cache.get("compiler_sha")) if done else sha
    changed = compiler_changed(recorded)
    version = ""
    if changed:  # the observations added now would be another compiler's, under the cache's one sha
        why = (f"the compiler's sources differ from {recorded} ({', '.join(changed[:5])}{', ...' if len(changed) > 5 else ''}); "
               + ("measure everything with --fresh" if done else "commit them first"))  # fmt: skip
    else:
        version = subprocess.check_output([python, "--version"], text=True).split()[-1]
        why = refusal(version if asks_python else "", str(cache.get("python")) if done else "")
    if why:
        print(why, flush=True)
        return None
    return {"compiler_sha": recorded, "python": version}


def unmeasured(seen: dict) -> bool:
    """A part of an entry is no observation (the host failed): the entry is measured again by the next run."""
    return any(str(part).startswith("unmeasured:") for part in seen.values())


def unfinished(done: dict) -> int:
    """The exit code of a tool that measured `done`: 1, with the count, where entries are still to be measured."""
    left = sum(map(unmeasured, done.values()))
    if left:
        print(f"{left} could not be measured: run this again", flush=True)
    return int(bool(left))


CODE_RE = re.compile(r"error\[(SPY\d{4})\]|\((CS\d{4}):")


OWN_LINE_RE = re.compile(r"^error\[(SPY\d{4})\]", re.M)
THROWN = "Unhandled exception."


def codes_in(text: str) -> str:
    """Every error code a compile reported, sorted and comma-separated: the SPY codes of a refusal, and behind
    an internal error (SPY0908) the C# compiler's own. An observation keeps only the first code, which lets a claim that
    over-predicts a second one pass, and cannot tell two defects that both end in SPY0908 apart."""
    return ",".join(sorted({a or b for a, b in CODE_RE.findall(text)}))


def run_sharpyc(
    program: str, pipe: Optional[str] = None, attempts: int = 3, options: Tuple[str, ...] = ()
) -> Tuple[int, str, str]:
    """(exit code, stdout, stderr) of one `sharpyc run` of a program, through the compile server at `pipe` where
    one is given, with `options` of its own. A host failure is no answer: it is tried again, and after `attempts` it raises
    EvidenceError with the compiler's own line. Once the program prints there is none, whatever it prints."""
    for attempt in range(attempts):
        with tempfile.TemporaryDirectory(prefix="model-") as tmp:
            source = Path(tmp) / "main.spy"
            source.write_text(program, encoding="utf-8")
            argv = [str(sharpyc_path()), "run", str(source), *options] + (["--server", pipe] if pipe else [])
            code, out, err = run(argv, Path(tmp))
        text = out + "\n" + err
        _, banner, printed = out.partition(RUN_BANNER)
        if not banner:
            asked = codes_in(text).split(",")
        else:  # only the start of the program can fail: sharpyc says so itself, on a line of its own, and nothing is printed
            own = err.partition(THROWN)[0]  # the message of an exception may have such a line too
            asked = OWN_LINE_RE.findall(own) if code and not printed.strip() else []
        if not set(asked) & HOST_FAILURES:
            return code, out, err
        said = [line.strip() for line in text.splitlines() if CODE_RE.search(line)][:3]
        time.sleep(1 + attempt)
    raise EvidenceError(f"the host failed {attempts} times ({said}); nothing was measured")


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
    origin = opening(cache, done, args.python)
    if origin is None:
        return 2
    cache.update(origin)
    cache["excluded"] = {
        key: measure_sharpy_stable(program) for key, program in EXCLUDED.items()
    }
    todo = [c for c in configs() if c.key() not in done or unmeasured(done[c.key()])]
    print(f"{len(done)} cached, {len(todo)} to measure", flush=True)

    def again(config):
        """The two observations; the C# one, which another run measures (`--csharp`), is kept."""
        key, seen = one(config, args.python)
        return key, {**{k: v for k, v in done.get(key, {}).items() if k == "csharp"}, **seen}

    fill(args.out, cache, todo, again, args.jobs)
    return unfinished(done)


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
    save(out, cache)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
