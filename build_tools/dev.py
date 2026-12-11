#!/usr/bin/env python3
"""Check and repair a Sharpy development setup: `doctor` reports, `sync` applies the cheap fixes.

Usage:
    python3 build_tools/dev.py doctor [--quiet]
    python3 build_tools/dev.py sync

`doctor` checks what a contributor's machine (or a cloud session) needs, prints one line per check
(`ok`, `warn`, `FAIL`) with the command that fixes it, and exits 1 when any check fails. It makes no
network call and finishes in a second or two. `--quiet` prints only the problems, and nothing when
there are none: the SessionStart hook in .claude/settings.json runs it that way, so a session starts
knowing what is wrong with its setup (its stdout becomes session context).

`sync` applies the fixes that are safe to repeat: it installs the git hooks
(build_tools/install_githooks.sh) and restores the local .NET tools (`dotnet tool restore`), then
runs `doctor`. Installing an SDK, a CPython or the .venv stays with build_tools/setup_env.sh, which
`doctor` names where one of those is missing.

Standard library only, Python 3.9+: it has to run before any .venv exists.
"""

from __future__ import annotations

import argparse
import json
import os
import platform
import re
import shutil
import subprocess
import sys
from dataclasses import dataclass
from pathlib import Path
from typing import Callable, List, Optional, Sequence, Tuple, Union

REPO = Path(__file__).resolve().parent.parent
SHARPYC = Path("src/Sharpy.Cli/bin/Debug/net10.0/sharpyc")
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
TIMEOUT = 15

OK, WARN, FAIL = "ok", "warn", "FAIL"


@dataclass(frozen=True)
class Result:
    name: str
    status: str
    detail: str
    fix: str = ""


def run(cmd: Sequence[str], cwd: Optional[Path] = None) -> Tuple[int, str]:
    """Exit status and combined output; 127 when the program is missing, 124 on timeout."""
    try:
        p = subprocess.run(
            list(cmd),
            cwd=cwd,
            capture_output=True,
            text=True,
            timeout=TIMEOUT,
            check=False,
        )
    except FileNotFoundError:
        return 127, ""
    except PermissionError as exc:
        return 126, str(exc)
    except subprocess.TimeoutExpired:
        return 124, f"timed out after {TIMEOUT} s"
    return p.returncode, (p.stdout or "") + (p.stderr or "")


# --- .NET -------------------------------------------------------------------------------------


def sdk_band(repo: Path) -> Tuple[str, int]:
    """global.json's `major.minor` and lowest feature band (`10.0.100` -> ("10.0", 100))."""
    try:
        version = json.loads((repo / "global.json").read_text())["sdk"]["version"]
    except (OSError, ValueError, KeyError):
        return "10.0", 100
    major, minor, patch = (version.split(".") + ["0", "0"])[:3]
    return f"{major}.{minor}", int(re.sub(r"\D.*", "", patch) or 0)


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
        exe = d / ("dotnet.exe" if os.name == "nt" else "dotnet")
        if not exe.is_file() or (
            skip and os.path.realpath(exe) == os.path.realpath(skip)
        ):
            continue
        _, _, sdk_ok, rt_ok = has_net(str(exe), repo)
        if sdk_ok and rt_ok:
            return str(d)
    return None


def env_fix(directory: Optional[str]) -> str:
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


def check_dotnet_root(
    repo: Path, candidates: Sequence[str] = DOTNET_CANDIDATES
) -> Result:
    """An app host (the built sharpyc, the programs `sharpyc run` starts) looks for its runtime in
    DOTNET_ROOT before anywhere else, so a DOTNET_ROOT without .NET 10 breaks them even when the
    `dotnet` on PATH is fine (Homebrew's `dotnet` keg moved to 11 while a profile still named it).
    """
    name, value = dotnet_root_var()
    if not name:
        return Result(
            "DOTNET_ROOT", OK, "unset (app hosts use the default install location)"
        )
    want, _ = sdk_band(repo)
    exe = Path(value) / ("dotnet.exe" if os.name == "nt" else "dotnet")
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
    py = repo / ".venv" / "bin" / "python"
    if not py.exists():
        return Result(
            ".venv",
            WARN,
            "no .venv (pytest build_tools/tests needs one, or its packages elsewhere)",
            SETUP,
        )
    rc, out = run([str(py), "-c", "import " + ", ".join(VENV_MODULES)])
    if rc != 0:
        missing = re.findall(r"No module named '([^']+)'", out)
        return Result(
            ".venv",
            WARN,
            f".venv lacks {', '.join(missing) or 'a build_tools package'}",
            SETUP,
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


def doctor(repo: Path) -> List[Result]:
    results: List[Result] = []
    for check in CHECKS:
        r = check(repo)
        results.extend(r if isinstance(r, list) else [r])
    return results


def report(results: Sequence[Result], quiet: bool) -> str:
    problems = [r for r in results if r.status != OK]
    shown = problems if quiet else list(results)
    if quiet and not problems:
        return ""
    lines = []
    if quiet:
        n = len(problems)
        lines.append(
            f"dev.py doctor: {n} problem{'s' if n != 1 else ''} in this Sharpy dev setup"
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


def sync(repo: Path) -> int:
    rc = 0
    print("dev.py sync: git hooks")
    rc |= (
        subprocess.run(
            ["bash", str(repo / "build_tools" / "install_githooks.sh")], check=False
        ).returncode
        != 0
    )
    if shutil.which("dotnet"):
        print("dev.py sync: dotnet tool restore")
        rc |= (
            subprocess.run(
                ["dotnet", "tool", "restore"], cwd=repo, check=False
            ).returncode
            != 0
        )
    else:
        print("dev.py sync: dotnet tool restore skipped (no dotnet on PATH)")
    return 1 if rc else 0


def main(argv: Optional[Sequence[str]] = None) -> int:
    ap = argparse.ArgumentParser(description=(__doc__ or "").splitlines()[0])
    sub = ap.add_subparsers(dest="command", required=True)
    d = sub.add_parser("doctor", help="check the setup; exit 1 if a check fails")
    d.add_argument(
        "--quiet", action="store_true", help="print only problems (nothing when none)"
    )
    sub.add_parser(
        "sync", help="install the git hooks, restore .NET tools, then run doctor"
    )
    ap.add_argument("--repo", type=Path, default=REPO, help=argparse.SUPPRESS)
    args = ap.parse_args(argv)
    repo = args.repo.resolve()
    status = 0
    if args.command == "sync":
        status = sync(repo)
    results = doctor(repo)
    text = report(results, getattr(args, "quiet", False))
    if text:
        print(text)
    return 1 if status or any(r.status == FAIL for r in results) else 0


if __name__ == "__main__":
    sys.exit(main())
