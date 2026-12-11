"""Tests for build_tools/dev.py (`doctor`, `sync`): each check against fake tools on PATH.

Every check's red is a real failure of this kind of setup: today's was a DOTNET_ROOT left on the .NET 11
keg while the `dotnet` on PATH was 10, so the built sharpyc did not start.
"""

from __future__ import annotations

import os
import platform
import shutil
import subprocess
import sys
import time
from pathlib import Path

import pytest

TOOLS = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(TOOLS))

import dev  # noqa: E402

SYSTEM_TOOLS = ("bash", "git", "dirname", "basename", "env", "cat", "uname")


def fake(directory: Path, name: str, script: str) -> Path:
    directory.mkdir(parents=True, exist_ok=True)
    path = directory / name
    path.write_text("#!/bin/sh\n" + script)
    path.chmod(0o755)
    return path


def fake_dotnet(directory: Path, sdk: str, runtime: str, tools: str = "") -> Path:
    return fake(
        directory,
        "dotnet",
        f"""case "$1 $2" in
  "--list-sdks ") echo "{sdk} [{directory}/sdk]" ;;
  "--list-runtimes ") echo "Microsoft.AspNetCore.App {runtime} [x]"; echo "Microsoft.NETCore.App {runtime} [x]" ;;
  "tool list") printf 'Package Id      Version      Commands       Manifest\\n------\\n{tools}' ;;
  "tool restore") echo restored ;;
esac
""",
    )


@pytest.fixture
def repo(tmp_path: Path) -> Path:
    r = tmp_path / "repo"
    r.mkdir()
    (r / "global.json").write_text(
        '{"sdk": {"version": "10.0.100", "rollForward": "latestFeature"}}'
    )
    (r / ".python-version").write_text("# oracle\n3.15\n")
    return r


@pytest.fixture
def path(monkeypatch, tmp_path: Path) -> Path:
    """An isolated PATH: a fake-tool directory, then links to the few system tools the scripts need
    (never a directory such as /opt/homebrew/bin or /usr/bin that may hold a real dotnet or python);
    no DOTNET_ROOT*."""
    bin_dir = tmp_path / "bin"
    bin_dir.mkdir()
    sys_dir = tmp_path / "sysbin"
    sys_dir.mkdir()
    for tool in SYSTEM_TOOLS:
        found = shutil.which(tool)
        if found:
            (sys_dir / tool).symlink_to(found)
    monkeypatch.setenv("PATH", f"{bin_dir}{os.pathsep}{sys_dir}")
    for name in list(os.environ):
        if name.startswith("DOTNET_ROOT"):
            monkeypatch.delenv(name)
    return bin_dir


# --- dotnet on PATH ---------------------------------------------------------------------------


def test_dotnet_10_on_path_is_ok(repo, path):
    fake_dotnet(path, "10.0.405", "10.0.16")
    r = dev.check_dotnet(repo, candidates=())
    assert r.status == dev.OK and "10.0.405" in r.detail


def test_dotnet_11_only_fails_and_names_a_dotnet_10_it_found(repo, path, tmp_path):
    fake_dotnet(path, "11.0.101", "11.0.1")
    keg = tmp_path / "dotnet10"
    fake_dotnet(keg, "10.0.405", "10.0.16")
    r = dev.check_dotnet(repo, candidates=(str(keg),))
    assert r.status == dev.FAIL
    assert "11.0.1" in r.detail
    assert f"DOTNET_ROOT={keg}" in r.fix


def test_a_prerelease_sdk_does_not_satisfy_global_json(repo, path):
    fake_dotnet(path, "10.0.100-rc.2.25502.107", "10.0.0-rc.2.25502.107")
    r = dev.check_dotnet(repo, candidates=())
    assert r.status == dev.FAIL and "SDK 10.0.100+" in r.detail
    (repo / "global.json").write_text('{"sdk": {"version": "10.0.100", "allowPrerelease": true}}')
    assert dev.check_dotnet(repo, candidates=()).status == dev.OK


def test_an_sdk_10_without_a_10_runtime_fails(repo, path):
    fake_dotnet(path, "10.0.405", "11.0.1")
    r = dev.check_dotnet(repo, candidates=())
    assert r.status == dev.FAIL and "runtime 10.0" in r.detail


def test_dotnet_fix_falls_back_to_setup_env(repo, path):
    fake_dotnet(path, "11.0.101", "11.0.1")
    assert dev.SETUP in dev.check_dotnet(repo, candidates=()).fix


def test_an_sdk_below_global_json_band_fails(repo, path):
    (repo / "global.json").write_text('{"sdk": {"version": "10.0.300"}}')
    fake_dotnet(path, "10.0.105", "10.0.16")
    r = dev.check_dotnet(repo, candidates=())
    assert r.status == dev.FAIL and "SDK 10.0.300+" in r.detail


def test_no_dotnet_on_path_fails(repo, path):
    assert dev.check_dotnet(repo, candidates=()).status == dev.FAIL


# --- DOTNET_ROOT ------------------------------------------------------------------------------


def test_dotnet_root_unset_judges_the_default_location(repo, path, tmp_path):
    """Unset, an app host falls back to the registered or default install location: that is the
    one judged (this Mac's /usr/local/share/dotnet held only .NET 8)."""
    default = tmp_path / "default"
    fake_dotnet(default, "8.0.100", "8.0.8")
    ten = tmp_path / "dotnet10"
    fake_dotnet(ten, "10.0.405", "10.0.16")
    r = dev.check_dotnet_root(repo, candidates=(str(ten),), default_root=str(default))
    assert r.status == dev.FAIL and "8.0.8" in r.detail and f"DOTNET_ROOT={ten}" in r.fix
    fake_dotnet(default, "10.0.405", "10.0.16")
    assert dev.check_dotnet_root(repo, candidates=(), default_root=str(default)).status == dev.OK


def test_dotnet_root_unset_and_no_default_install_warns(repo, path, tmp_path):
    r = dev.check_dotnet_root(repo, candidates=(), default_root=str(tmp_path / "none"))
    assert r.status == dev.WARN


def test_dotnet_root_on_an_11_install_fails_even_with_10_on_path(
    repo, path, monkeypatch, tmp_path
):
    fake_dotnet(path, "10.0.405", "10.0.16")
    eleven = tmp_path / "dotnet11"
    fake_dotnet(eleven, "11.0.101", "11.0.1")
    ten = tmp_path / "dotnet10"
    fake_dotnet(ten, "10.0.405", "10.0.16")
    monkeypatch.setenv("DOTNET_ROOT", str(eleven))
    r = dev.check_dotnet_root(repo, candidates=(str(ten),))
    assert r.status == dev.FAIL
    assert "11.0.1" in r.detail
    assert f"DOTNET_ROOT={ten}" in r.fix


def test_dotnet_root_on_a_10_install_is_ok(repo, path, monkeypatch, tmp_path):
    ten = tmp_path / "dotnet10"
    fake_dotnet(ten, "10.0.405", "10.0.16")
    monkeypatch.setenv("DOTNET_ROOT", str(ten))
    assert dev.check_dotnet_root(repo, candidates=()).status == dev.OK


def test_dotnet_root_without_a_dotnet_fails(repo, path, monkeypatch, tmp_path):
    monkeypatch.setenv("DOTNET_ROOT", str(tmp_path / "nowhere"))
    assert dev.check_dotnet_root(repo, candidates=()).status == dev.FAIL


def test_the_architecture_variable_wins_over_dotnet_root(
    repo, path, monkeypatch, tmp_path
):
    arch = {"arm64": "ARM64", "aarch64": "ARM64", "x86_64": "X64", "amd64": "X64"}.get(
        platform.machine().lower()
    )
    if not arch:
        pytest.skip(f"no DOTNET_ROOT_<ARCH> for {platform.machine()}")
    ten = tmp_path / "dotnet10"
    fake_dotnet(ten, "10.0.405", "10.0.16")
    eleven = tmp_path / "dotnet11"
    fake_dotnet(eleven, "11.0.101", "11.0.1")
    monkeypatch.setenv("DOTNET_ROOT", str(ten))
    monkeypatch.setenv(f"DOTNET_ROOT_{arch}", str(eleven))
    r = dev.check_dotnet_root(repo, candidates=())
    assert r.status == dev.FAIL and f"DOTNET_ROOT_{arch}" in r.detail


# --- the built sharpyc ------------------------------------------------------------------------


def test_sharpyc_not_built_warns(repo, path):
    assert dev.check_sharpyc(repo, candidates=()).status == dev.WARN


def test_sharpyc_that_starts_is_ok(repo, path):
    fake(repo / dev.SHARPYC.parent, "sharpyc", 'echo "sharpyc 0.26.0+abc"\n')
    r = dev.check_sharpyc(repo, candidates=())
    assert r.status == dev.OK and r.detail == "sharpyc 0.26.0+abc"


def test_sharpyc_without_its_runtime_fails(repo, path):
    fake(
        repo / dev.SHARPYC.parent,
        "sharpyc",
        'echo "You must install or update .NET to run this application." >&2\nexit 150\n',
    )
    r = dev.check_sharpyc(repo, candidates=())
    assert r.status == dev.FAIL and "runtime is missing" in r.detail


# --- Python, .venv ----------------------------------------------------------------------------


def test_python_oracle_present_and_absent(repo, path):
    assert [r.status for r in dev.check_python(repo) if r.name == "python3.15"] == [
        dev.WARN
    ]
    fake(path, "python3.15", 'echo "Python 3.15.3"\n')
    assert [r.status for r in dev.check_python(repo) if r.name == "python3.15"] == [
        dev.OK
    ]


def test_a_different_ci_oracle_minor_is_checked_too(repo, path):
    (repo / ".python-version").write_text("3.16\n")
    names = [r.name for r in dev.check_python(repo)]
    assert "python3.15" in names and "python3.16" in names


def test_venv_missing_a_package_warns_naming_it(repo, path):
    fake(
        repo / ".venv" / "bin",
        "python",
        "echo \"ModuleNotFoundError: No module named 'click'\" >&2\nexit 1\n",
    )
    r = dev.check_venv(repo)
    assert r.status == dev.WARN and "click" in r.detail


def test_venv_with_its_packages_is_ok(repo, path):
    fake(repo / ".venv" / "bin", "python", "exit 0\n")
    assert dev.check_venv(repo).status == dev.OK


# --- git hooks, dotnet tools ------------------------------------------------------------------


def git(repo: Path, *args: str) -> None:
    subprocess.run(["git", *args], cwd=repo, check=True, capture_output=True)


def test_hooks_unset_fail_and_installed_pass(repo, path):
    git(repo, "init", "-q")
    assert dev.check_hooks(repo).status == dev.FAIL
    git(repo, "config", "core.hooksPath", dev.HOOKS_PATH)
    assert dev.check_hooks(repo).status == dev.OK


def test_unrestored_local_tool_warns(repo, path):
    (repo / "dotnet-tools.json").write_text('{"tools": {"dotnet-stryker": {}}}')
    fake_dotnet(path, "10.0.405", "10.0.16", tools="")
    assert dev.check_tools(repo).status == dev.WARN
    fake_dotnet(
        path, "10.0.405", "10.0.16", tools="dotnet-stryker  4.0  dotnet-stryker  x\\n"
    )
    assert dev.check_tools(repo).status == dev.OK


# --- report and exit status -------------------------------------------------------------------


def test_quiet_report_is_empty_without_problems_and_lists_only_problems():
    ok = dev.Result("a", dev.OK, "fine")
    warn = dev.Result("b", dev.WARN, "meh", "do x")
    assert dev.report([ok], quiet=True) == ""
    # A warning (not built yet, no .venv) is a fresh checkout's normal state: quiet says nothing.
    assert dev.report([ok, warn], quiet=True) == ""
    fail = dev.Result("c", dev.FAIL, "broken", "do y")
    text = dev.report([ok, warn, fail], quiet=True)
    assert text.splitlines()[0].startswith("dev.py doctor: 1 failure in this Sharpy dev setup")
    assert "fine" not in text and "meh" not in text and "fix: do y" in text


def test_a_hung_tool_times_out_and_the_budget_skips_the_rest(monkeypatch, tmp_path):
    pidfile = tmp_path / "grandchild.pid"
    hung = fake(tmp_path, "hang", f"sleep 30 &\necho $! > {pidfile}\nsleep 30\n")
    monkeypatch.setattr(dev, "TIMEOUT", 1)
    with pytest.raises(dev.NotChecked, match="timed out"):
        dev.run([str(hung)])
    # The whole process group died, the backgrounded grandchild holding the pipe included.
    grandchild = int(pidfile.read_text())
    for _ in range(50):
        try:
            os.kill(grandchild, 0)
        except ProcessLookupError:
            break
        time.sleep(0.05)
    else:
        pytest.fail(f"grandchild {grandchild} outlived the timeout")
    monkeypatch.setattr(dev, "_deadline", 0.0)
    with pytest.raises(dev.NotChecked, match="budget"):
        dev.run(["true"])


def test_a_timed_out_check_warns_not_checked_and_quiet_stays_silent(repo, path, monkeypatch):
    """A slow cold `dotnet` on a good setup must not read as "no .NET 10" (a FAIL)."""
    fake(path, "dotnet", "exec /bin/sleep 30\n")
    monkeypatch.setattr(dev, "TIMEOUT", 1)
    monkeypatch.setattr(dev, "CHECKS", [dev.check_dotnet])
    results = dev.doctor(repo)
    assert [(r.name, r.status) for r in results] == [("dotnet", dev.WARN)]
    assert "not checked" in results[0].detail
    assert dev.report(results, quiet=True) == ""


def run_main(repo: Path, *args: str) -> subprocess.CompletedProcess:
    return subprocess.run(
        [sys.executable, str(TOOLS / "dev.py"), "--repo", str(repo), *args],
        capture_output=True,
        text=True,
        env=os.environ.copy(),
    )


def test_doctor_exits_1_on_a_failure_and_0_on_warnings_only(repo, path, monkeypatch):
    git(repo, "init", "-q")
    # Hooks unset: a FAIL.
    assert run_main(repo, "doctor").returncode == 1
    git(repo, "config", "core.hooksPath", dev.HOOKS_PATH)
    fake_dotnet(path, "10.0.405", "10.0.16")
    monkeypatch.setenv("DOTNET_ROOT", str(path))
    for name in ("gh", "python3.15"):
        fake(path, name, 'echo "Python 3.15.3"\n')
    result = run_main(repo, "doctor")
    # Only warnings left (no .venv, sharpyc not built).
    assert result.returncode == 0, result.stdout
    assert "0 failed" in result.stdout


def test_sync_installs_the_hooks_then_reports(repo, path):
    (repo / "build_tools").mkdir()
    shutil.copy(TOOLS / "install_githooks.sh", repo / "build_tools")
    shutil.copytree(TOOLS / "githooks", repo / "build_tools" / "githooks")
    git(repo, "init", "-q")
    fake_dotnet(path, "10.0.405", "10.0.16")
    result = run_main(repo, "sync")
    assert "dotnet tool restore" in result.stdout
    assert dev.check_hooks(repo).status == dev.OK, result.stdout + result.stderr
