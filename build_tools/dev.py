#!/usr/bin/env python3
"""Check and repair a Sharpy development setup: `doctor` reports, `sync` applies the cheap fixes.

Usage:
    python3 build_tools/dev.py doctor [--quiet]
    python3 build_tools/dev.py sync [--venv]

`doctor` checks what a contributor's machine (or a cloud session) needs, prints one line per check
(`ok`, `warn`, `FAIL`) with the command that fixes it, and exits 1 when any check fails. It makes no
network call and finishes in a second or two. `--quiet` prints only the failures, and nothing when
there are none: the SessionStart hook in .claude/settings.json runs it that way, so a session starts
knowing what is wrong with its setup (its stdout becomes session context).

`sync` applies the fixes that are safe to repeat: it installs the git hooks
(build_tools/install_githooks.sh) and restores the local .NET tools (`dotnet tool restore`), then
runs `doctor`. `sync --venv` also creates or refreshes the .venv with setup_env.sh's packages,
on python3.15. Installing an SDK or a CPython stays with build_tools/setup_env.sh, which `doctor`
names where one of those is missing.

Standard library only, Python 3.9+: it has to run before any .venv exists.
"""

from __future__ import annotations

import argparse
import json
import os
import platform
import re
import shutil
import signal
import subprocess
import sys
import time
from dataclasses import dataclass
from pathlib import Path
from typing import Callable, List, Optional, Sequence, Tuple, Union

REPO = Path(__file__).resolve().parent.parent
SHARPYC = Path("src/Sharpy.Cli/bin/Debug/net10.0") / (
    "sharpyc.exe" if os.name == "nt" else "sharpyc"
)
DOTNET_EXE = "dotnet.exe" if os.name == "nt" else "dotnet"
HOOKS_PATH = "build_tools/githooks"
SETUP = "build_tools/setup_env.sh"
# Where a .NET 10 install commonly lives when the `dotnet` on PATH is another version (Homebrew's
# `dotnet` formula moved to 11 on 2026-11-10; its dotnet@10 keg stays beside it).
DOTNET_CANDIDATES = (
    "~/.dotnet",
    "/opt/homebrew/opt/dotnet@10/libexec",
    "/usr/local/opt/dotnet@10/libexec",
    "/usr/local/share/dotnet",
    "/usr/share/dotnet",
    "/usr/lib/dotnet",
)
VENV_MODULES = ("yaml", "click", "pytest")
# The packages build_tools/setup_env.sh installs into the .venv (its step 5, default options);
# test_dev_doctor.py pins this list to that script's, so the two cannot drift.
RUFF_VERSION = "0.16.9"
VENV_PACKAGES = (
    "pyyaml>=6,<7",
    "click",
    "pytest",
    "pytest-asyncio",
    f"ruff=={RUFF_VERSION}",
    "-e",
    "build_tools/sharpy_auto_builder[dev]",
)
VENV_FIX = "python3 build_tools/dev.py sync --venv"
VENV_PYTHON = Path(".venv") / ("Scripts/python.exe" if os.name == "nt" else "bin/python")
# One subprocess may take TIMEOUT seconds and the whole doctor BUDGET: it runs at every session
# start, so a hung tool (a dotnet on a stalled network home) costs seconds, never minutes. Once the
# budget is spent, a check that still needs a subprocess reports it skipped.
TIMEOUT = 5
BUDGET = 10
_deadline: Optional[float] = None
# No first-run banner (it would shift `dotnet tool list`'s table), no sentinel write, no telemetry.
QUIET_ENV = {
    "DOTNET_NOLOGO": "1",
    "DOTNET_SKIP_FIRST_TIME_EXPERIENCE": "1",
    "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
}

OK, WARN, FAIL = "ok", "warn", "FAIL"


@dataclass(frozen=True)
class Result:
    name: str
    status: str
    detail: str
    fix: str = ""


class NotChecked(Exception):
    """A subprocess timed out or the doctor's budget was spent: the check is inconclusive, never
    a FAIL (an empty listing would otherwise read as "no .NET 10") and never an ok."""


def run(cmd: Sequence[str], cwd: Optional[Path] = None) -> Tuple[int, str]:
    """Exit status and combined output; 127 when the program is missing. Raises NotChecked on a
    timeout or when the doctor's budget is spent. A timed-out command's whole process group is killed, so a
    grandchild holding the pipe cannot keep the doctor waiting."""
    limit = float(TIMEOUT)
    if _deadline is not None:
        limit = min(limit, _deadline - time.monotonic())
        if limit <= 0:
            raise NotChecked(f"skipped: the doctor's {BUDGET} s budget was spent")
    try:
        p = subprocess.Popen(
            list(cmd),
            cwd=cwd,
            stdin=subprocess.DEVNULL,
            stdout=subprocess.PIPE,
            stderr=subprocess.STDOUT,
            text=True,
            env={**os.environ, **QUIET_ENV},
            start_new_session=os.name != "nt",
        )
    except FileNotFoundError:
        return 127, ""
    except PermissionError as exc:
        return 126, str(exc)
    try:
        out, _ = p.communicate(timeout=limit)
    except subprocess.TimeoutExpired:
        try:
            if os.name != "nt":
                os.killpg(p.pid, signal.SIGKILL)
            else:
                p.kill()
        except OSError:
            pass
        try:
            p.communicate(timeout=1)
        except subprocess.TimeoutExpired:
            pass
        raise NotChecked(f"timed out after {limit:.0f} s: {' '.join(cmd)}")
    return p.returncode, out or ""


# --- .NET -------------------------------------------------------------------------------------


def sdk_band(repo: Path) -> Tuple[str, int]:
    """global.json's `major.minor` and lowest feature band (`10.0.100` -> ("10.0", 100))."""
    try:
        version = json.loads((repo / "global.json").read_text())["sdk"]["version"]
    except (OSError, ValueError, KeyError):
        return "10.0", 100
    major, minor, patch = (version.split(".") + ["0", "0"])[:3]
    return f"{major}.{minor}", int(re.sub(r"\D.*", "", patch) or 0)


def allows_prerelease(repo: Path) -> bool:
    try:
        sdk = json.loads((repo / "global.json").read_text())["sdk"]
        return bool(sdk.get("allowPrerelease", False))
    except (OSError, ValueError, KeyError, AttributeError):
        return False


def versions(listing: str, prefix: str = "") -> List[str]:
    """The versions `dotnet --list-sdks` / `--list-runtimes` prints, for lines starting `prefix`."""
    out = []
    for line in listing.splitlines():
        if prefix and not line.startswith(prefix + " "):
            continue
        rest = line[len(prefix) :].strip() if prefix else line.strip()
        if rest:
            out.append(rest.split()[0])
    return out


def has_net(dotnet: str, repo: Path) -> Tuple[List[str], List[str], bool, bool]:
    """(sdks, runtimes, an SDK satisfies global.json, a matching Microsoft.NETCore.App runtime)."""
    want, band = sdk_band(repo)
    _, sdk_out = run([dotnet, "--list-sdks"], cwd=Path("/"))
    _, rt_out = run([dotnet, "--list-runtimes"], cwd=Path("/"))
    sdks = versions(sdk_out)
    if not allows_prerelease(repo):
        # global.json's allowPrerelease: false makes the CLI skip `10.0.100-rc.2`; so does this.
        sdks = [v for v in sdks if "-" not in v]
    runtimes = versions(rt_out, "Microsoft.NETCore.App")

    def patch(v: str) -> int:
        return (
            int(re.sub(r"\D.*", "", v.split(".")[2]) or 0) if v.count(".") >= 2 else 0
        )

    sdk_ok = any(v.startswith(want + ".") and patch(v) >= band for v in sdks)
    rt_ok = any(v.startswith(want + ".") for v in runtimes)
    return sdks, runtimes, sdk_ok, rt_ok


def other_dotnet(
    repo: Path, candidates: Sequence[str], skip: Optional[str]
) -> Optional[str]:
    """The first candidate directory whose dotnet has the SDK and runtime global.json wants."""
    for c in candidates:
        d = Path(os.path.expanduser(c))
        exe = d / DOTNET_EXE
        if not exe.is_file() or (
            skip and os.path.realpath(exe) == os.path.realpath(skip)
        ):
            continue
        try:
            _, _, sdk_ok, rt_ok = has_net(str(exe), repo)
        except NotChecked:
            return None
        if sdk_ok and rt_ok:
            return str(d)
    return None


def env_fix(directory: Optional[str]) -> str:
    if directory and os.name == "nt":
        return f"set DOTNET_ROOT={directory} and put {directory} first on PATH"
    if directory:
        return f'export DOTNET_ROOT={directory} PATH="{directory}:$PATH"'
    return f"{SETUP} (installs the .NET 10 SDK into ~/.dotnet)"


def check_dotnet(repo: Path, candidates: Sequence[str] = DOTNET_CANDIDATES) -> Result:
    want, band = sdk_band(repo)
    dotnet = shutil.which("dotnet")
    if not dotnet:
        return Result(
            "dotnet",
            FAIL,
            "no `dotnet` on PATH",
            env_fix(other_dotnet(repo, candidates, None)),
        )
    sdks, runtimes, sdk_ok, rt_ok = has_net(dotnet, repo)
    if sdk_ok and rt_ok:
        sdk = max(
            (v for v in sdks if v.startswith(want + ".")),
            key=lambda v: [int(x) for x in re.findall(r"\d+", v)],
        )
        rt = max(
            (v for v in runtimes if v.startswith(want + ".")),
            key=lambda v: [int(x) for x in re.findall(r"\d+", v)],
        )
        return Result("dotnet", OK, f"SDK {sdk}, runtime {rt} ({dotnet})")
    missing = " and ".join(
        x
        for x, ok in (
            (f"SDK {want}.{band}+ (global.json)", sdk_ok),
            (f"runtime {want}", rt_ok),
        )
        if not ok
    )
    found = ", ".join(sorted(set(runtimes))) or "none"
    return Result(
        "dotnet",
        FAIL,
        f"`dotnet` on PATH ({dotnet}) has no .NET {missing}; runtimes found: {found}."
        " The build and the built sharpyc need .NET 10",
        env_fix(other_dotnet(repo, candidates, dotnet)),
    )


def dotnet_root_var() -> Tuple[str, str]:
    """The variable an app host reads its .NET location from, and its value: DOTNET_ROOT_<ARCH>
    first, then DOTNET_ROOT (("", "") when neither is set)."""
    arch = {"arm64": "ARM64", "aarch64": "ARM64", "x86_64": "X64", "amd64": "X64"}.get(
        platform.machine().lower(), ""
    )
    for name in ([f"DOTNET_ROOT_{arch}"] if arch else []) + ["DOTNET_ROOT"]:
        value = os.environ.get(name, "")
        if value:
            return name, value
    return "", ""


def default_dotnet_root() -> str:
    """Where an app host looks when no DOTNET_ROOT* is set: the registered install location
    (/etc/dotnet/install_location_<arch>, then /etc/dotnet/install_location), else the platform's
    default directory."""
    arch = {"arm64": "arm64", "aarch64": "arm64", "x86_64": "x64", "amd64": "x64"}.get(
        platform.machine().lower(), ""
    )
    for name in ([f"install_location_{arch}"] if arch else []) + ["install_location"]:
        try:
            lines = (Path("/etc/dotnet") / name).read_text().strip().splitlines()
        except OSError:
            continue
        if lines and lines[0].strip():
            return lines[0].strip()
    if os.name == "nt":
        return os.path.join(os.environ.get("ProgramFiles", r"C:\Program Files"), "dotnet")
    return "/usr/local/share/dotnet" if sys.platform == "darwin" else "/usr/share/dotnet"


def check_dotnet_root(
    repo: Path,
    candidates: Sequence[str] = DOTNET_CANDIDATES,
    default_root: Optional[str] = None,
) -> Result:
    """An app host (the built sharpyc, the programs `sharpyc run` starts) looks for its runtime in
    DOTNET_ROOT before anywhere else, so a DOTNET_ROOT without .NET 10 breaks them even when the
    `dotnet` on PATH is fine (Homebrew's `dotnet` keg moved to 11 while a profile still named it).
    """
    name, value = dotnet_root_var()
    want, _ = sdk_band(repo)
    if not name:
        root = default_root or default_dotnet_root()
        exe = Path(root) / DOTNET_EXE
        if not exe.is_file():
            return Result(
                "DOTNET_ROOT",
                WARN,
                f"unset, and the default install location {root} holds no dotnet:"
                " the built sharpyc and the programs `sharpyc run` starts may not find a runtime",
                env_fix(other_dotnet(repo, candidates, None)),
            )
        _, rt_out = run([str(exe), "--list-runtimes"], cwd=Path("/"))
        runtimes = versions(rt_out, "Microsoft.NETCore.App")
        if any(v.startswith(want + ".") for v in runtimes):
            return Result(
                "DOTNET_ROOT", OK, f"unset; the default location {root} has runtime {want}"
            )
        return Result(
            "DOTNET_ROOT",
            FAIL,
            f"unset, so app hosts use {root}, which has no .NET {want} runtime"
            f" (found {', '.join(runtimes) or 'none'})",
            env_fix(other_dotnet(repo, candidates, None)),
        )
    exe = Path(value) / DOTNET_EXE
    if not exe.is_file():
        return Result(
            "DOTNET_ROOT",
            FAIL,
            f"{name}={value} holds no dotnet",
            env_fix(other_dotnet(repo, candidates, None))
            + " (and fix it where your shell profile sets it)",
        )
    _, rt_out = run([str(exe), "--list-runtimes"], cwd=Path("/"))
    runtimes = versions(rt_out, "Microsoft.NETCore.App")
    if any(v.startswith(want + ".") for v in runtimes):
        return Result("DOTNET_ROOT", OK, f"{name}={value} (runtime {want} present)")
    return Result(
        "DOTNET_ROOT",
        FAIL,
        f"{name}={value} has no .NET {want} runtime (found {', '.join(runtimes) or 'none'}):"
        " the built sharpyc and the programs `sharpyc run` starts look there first",
        env_fix(other_dotnet(repo, candidates, None))
        + " (and fix it where your shell profile sets it)",
    )


def check_sharpyc(repo: Path, candidates: Sequence[str] = DOTNET_CANDIDATES) -> Result:
    exe = repo / SHARPYC
    if not exe.exists():
        return Result(
            "sharpyc",
            WARN,
            f"not built ({SHARPYC})",
            "the /build skill, or .claude/scripts/dotnet-serialized build sharpy.sln",
        )
    rc, out = run([str(exe), "--version"], cwd=repo)
    first = out.strip().splitlines()[0] if out.strip() else ""
    if rc == 0 and first.startswith("sharpyc"):
        return Result("sharpyc", OK, first)
    reason = (
        "its .NET runtime is missing"
        if "install or update .NET" in out
        else (first or f"exit {rc}")
    )
    return Result(
        "sharpyc",
        FAIL,
        f"{SHARPYC} does not start: {reason}",
        env_fix(other_dotnet(repo, candidates, shutil.which("dotnet"))),
    )


# --- Python -----------------------------------------------------------------------------------


def oracle_minor(repo: Path) -> str:
    try:
        lines = (repo / ".python-version").read_text().splitlines()
    except OSError:
        return "3.15"
    return next(
        (l.strip() for l in lines if l.strip() and not l.startswith("#")), "3.15"
    )


def check_python(repo: Path) -> List[Result]:
    out = []
    v = sys.version_info
    if v < (3, 9):
        out.append(
            Result(
                "python3",
                FAIL,
                f"{sys.executable} is {v.major}.{v.minor}; build_tools needs 3.9+",
                SETUP,
            )
        )
    minors = ["3.15"]
    oracle = oracle_minor(repo)
    if oracle not in minors:
        minors.append(oracle)
    for m in minors:
        exe = shutil.which(f"python{m}")
        role = (
            "the CPython oracle (CLAUDE.md Rule 6)"
            if m == "3.15"
            else "CI's oracle minor (.python-version)"
        )
        if exe:
            _, ver = run([exe, "--version"])
            out.append(Result(f"python{m}", OK, f"{ver.strip()} ({exe})"))
        else:
            out.append(
                Result(
                    f"python{m}",
                    WARN,
                    f"no python{m} on PATH: {role}",
                    f"uv python install {m}, or {SETUP}",
                )
            )
    return out


def check_venv(repo: Path) -> Result:
    py = repo / VENV_PYTHON
    if not py.exists():
        return Result(
            ".venv",
            WARN,
            "no .venv (pytest build_tools/tests needs one, or its packages elsewhere)",
            VENV_FIX,
        )
    rc, out = run([str(py), "-c", "import " + ", ".join(VENV_MODULES)])
    if rc != 0:
        missing = re.findall(r"No module named '([^']+)'", out)
        return Result(
            ".venv",
            WARN,
            f".venv lacks {', '.join(missing) or 'a build_tools package'}",
            VENV_FIX,
        )
    return Result(".venv", OK, f"{', '.join(VENV_MODULES)} importable")


# --- git and tools ----------------------------------------------------------------------------


def check_hooks(repo: Path) -> Result:
    rc, out = run(["git", "config", "--get", "core.hooksPath"], cwd=repo)
    current = out.strip() if rc == 0 else ""
    if current == HOOKS_PATH:
        return Result("git hooks", OK, f"core.hooksPath={HOOKS_PATH}")
    return Result(
        "git hooks",
        FAIL,
        f"core.hooksPath is {current or 'unset'}: commit-msg and pre-push will not run",
        "build_tools/install_githooks.sh (or: python3 build_tools/dev.py sync)",
    )


def check_tools(repo: Path) -> Result:
    manifest = repo / "dotnet-tools.json"
    if not manifest.exists():
        manifest = repo / ".config" / "dotnet-tools.json"
    try:
        wanted = sorted(json.loads(manifest.read_text()).get("tools", {}))
    except (OSError, ValueError):
        return Result("dotnet tools", OK, "no local tool manifest")
    if not shutil.which("dotnet"):
        return Result("dotnet tools", WARN, "not checked: no dotnet", "")
    rc, out = run(["dotnet", "tool", "list", "--local"], cwd=repo)
    listed = {line.split()[0].lower() for line in out.splitlines()[2:] if line.strip()}
    missing = [
        t for t in wanted if t.lower() not in listed or "not restored" in out.lower()
    ]
    if rc != 0 or missing:
        return Result(
            "dotnet tools",
            WARN,
            f"not restored: {', '.join(missing) or 'unknown'}",
            "dotnet tool restore (or: python3 build_tools/dev.py sync)",
        )
    return Result("dotnet tools", OK, ", ".join(wanted))


def check_cli(name: str, purpose: str, fix: str, required: bool) -> Result:
    exe = shutil.which(name)
    if exe:
        return Result(name, OK, exe)
    return Result(
        name,
        WARN if required else OK,
        f"not on PATH ({purpose})" + ("" if required else "; optional"),
        fix if required else "",
    )


CHECKS: List[Callable[[Path], Union[Result, List[Result]]]] = [
    check_dotnet,
    check_dotnet_root,
    check_sharpyc,
    check_python,
    check_venv,
    check_hooks,
    check_tools,
    lambda repo: check_cli(
        "gh", "issues and pull requests", "https://cli.github.com", True
    ),
    lambda repo: check_cli(
        "codex", "the Codex review of every PR", f"{SETUP} --with-codex", False
    ),
]


CHECK_NAMES = (
    "dotnet",
    "DOTNET_ROOT",
    "sharpyc",
    "python",
    ".venv",
    "git hooks",
    "dotnet tools",
    "gh",
    "codex",
)


def doctor(repo: Path) -> List[Result]:
    global _deadline
    _deadline = time.monotonic() + BUDGET
    results: List[Result] = []
    for i, check in enumerate(CHECKS):
        try:
            r = check(repo)
        except NotChecked as exc:
            name = CHECK_NAMES[i] if i < len(CHECK_NAMES) else "check"
            r = Result(name, WARN, f"not checked: {exc}", "python3 build_tools/dev.py doctor")
        results.extend(r if isinstance(r, list) else [r])
    return results


def report(results: Sequence[Result], quiet: bool) -> str:
    # --quiet (the SessionStart hook) reports failures only: a warning such as "not built yet" is
    # the normal state of a fresh checkout and would be noise in every session.
    failures = [r for r in results if r.status == FAIL]
    shown = failures if quiet else list(results)
    if quiet and not failures:
        return ""
    lines = []
    if quiet:
        n = len(failures)
        lines.append(
            f"dev.py doctor: {n} failure{'s' if n != 1 else ''} in this Sharpy dev setup"
            " (python3 build_tools/dev.py doctor for the full report)"
        )
    for r in shown:
        lines.append(f"{r.status:<4} {r.name}: {r.detail}")
        if r.fix and r.status != OK:
            lines.append(f"     fix: {r.fix}")
    if not quiet:
        f = sum(r.status == FAIL for r in results)
        w = sum(r.status == WARN for r in results)
        lines.append(f"dev.py doctor: {len(results)} checks, {f} failed, {w} warnings")
    return "\n".join(lines)


def say(line: str) -> None:
    """A progress line, flushed before the command it introduces writes to the same terminal."""
    print(line, flush=True)


def sync_venv(repo: Path) -> int:
    """Create (or refresh) the .venv with setup_env.sh's packages, on python3.15. Uses uv when it is
    on PATH, as setup_env.sh does, else the standard venv module and pip."""
    venv = repo / ".venv"
    py = repo / VENV_PYTHON
    oracle = shutil.which("python3.15")
    uv = shutil.which("uv")
    current = ""
    if py.exists():
        try:
            _, current = run([str(py), "-c", "import sys; print('%d.%d' % sys.version_info[:2])"])
        except NotChecked:
            current = ""
        current = current.strip()
    if current != "3.15":
        # As setup_env.sh: a .venv on another Python (or a broken one) is recreated, never reused,
        # and --clear empties a leftover directory first.
        why = f"it is on Python {current}" if current else "none works"
        if uv:
            say(f"dev.py sync: creating {venv} (uv, Python 3.15; {why})")
            create = [uv, "venv", "--clear", "--seed", "--python", "3.15", str(venv)]
        elif oracle:
            say(f"dev.py sync: creating {venv} ({oracle} -m venv; {why})")
            create = [oracle, "-m", "venv", "--clear", str(venv)]
        else:
            say("dev.py sync: neither uv nor python3.15 is on PATH: install either one")
            return 1
        if subprocess.run(create, cwd=repo, check=False).returncode != 0:
            return 1
    say("dev.py sync: installing " + " ".join(VENV_PACKAGES))
    if uv:
        install = [uv, "pip", "install", "--python", str(py), *VENV_PACKAGES]
    else:
        install = [str(py), "-m", "pip", "install", "--quiet", *VENV_PACKAGES]
    return 0 if subprocess.run(install, cwd=repo, check=False).returncode == 0 else 1


def sync(repo: Path, venv: bool = False) -> int:
    rc = 0
    say("dev.py sync: git hooks")
    rc |= (
        subprocess.run(
            ["bash", str(repo / "build_tools" / "install_githooks.sh")], check=False
        ).returncode
        != 0
    )
    if shutil.which("dotnet"):
        say("dev.py sync: dotnet tool restore")
        rc |= (
            subprocess.run(
                ["dotnet", "tool", "restore"], cwd=repo, check=False
            ).returncode
            != 0
        )
    else:
        say("dev.py sync: dotnet tool restore skipped (no dotnet on PATH)")
    if venv:
        rc |= sync_venv(repo) != 0
    return 1 if rc else 0


def main(argv: Optional[Sequence[str]] = None) -> int:
    ap = argparse.ArgumentParser(description=(__doc__ or "").splitlines()[0])
    sub = ap.add_subparsers(dest="command", required=True)
    d = sub.add_parser("doctor", help="check the setup; exit 1 if a check fails")
    d.add_argument(
        "--quiet", action="store_true", help="print only failures (nothing when none)"
    )
    sy = sub.add_parser(
        "sync", help="install the git hooks, restore .NET tools, then run doctor"
    )
    sy.add_argument(
        "--venv",
        action="store_true",
        help="also create or refresh the .venv with setup_env.sh's packages (python3.15)",
    )
    ap.add_argument("--repo", type=Path, default=REPO, help=argparse.SUPPRESS)
    args = ap.parse_args(argv)
    repo = args.repo.resolve()
    status = 0
    if args.command == "sync":
        status = sync(repo, venv=args.venv)
    results = doctor(repo)
    text = report(results, getattr(args, "quiet", False))
    if text:
        print(text)
    return 1 if status or any(r.status == FAIL for r in results) else 0


if __name__ == "__main__":
    sys.exit(main())
