"""Tests for build_tools/githooks (commit-msg, pre-push) and build_tools/install_githooks.sh.

The hooks run CI's quick checks before a push: check_commit_subjects.py's rules (on one message, then
on the pushed range) and check_skill_refs.py. Every hook test is end to end: a temporary repository
whose core.hooksPath is this checkout's build_tools/githooks, driven by real `git commit` / `git push`.
"""

from __future__ import annotations

import os
import shutil
import stat
import subprocess
import sys
from pathlib import Path

import pytest

TOOLS = Path(__file__).resolve().parent.parent
HOOKS = TOOLS / "githooks"
sys.path.insert(0, str(TOOLS))

import check_commit_subjects as mod  # noqa: E402

LONG = "x" * 73
AT_LIMIT = "y" * 72
ENV = {
    **os.environ,
    "GIT_AUTHOR_NAME": "t",
    "GIT_AUTHOR_EMAIL": "t@example.com",
    "GIT_COMMITTER_NAME": "t",
    "GIT_COMMITTER_EMAIL": "t@example.com",
    "GIT_CONFIG_GLOBAL": os.devnull,
    "GIT_CONFIG_NOSYSTEM": "1",
}


def git(repo: Path, *args: str, check: bool = True) -> subprocess.CompletedProcess:
    return subprocess.run(
        ["git", *args], cwd=repo, capture_output=True, text=True, env=ENV, check=check
    )


def head(repo: Path) -> str:
    return git(repo, "rev-parse", "HEAD").stdout.strip()


@pytest.fixture
def repo(tmp_path: Path) -> Path:
    r = tmp_path / "work"
    r.mkdir()
    git(r, "init", "-q", "-b", "main")
    git(r, "config", "core.hooksPath", str(HOOKS))
    (r / "f").write_text("0\n")
    git(r, "add", "f")
    git(r, "commit", "-q", "-m", "chore: base")
    return r


@pytest.fixture
def remote(repo: Path, tmp_path: Path) -> Path:
    bare = tmp_path / "remote.git"
    subprocess.run(["git", "init", "-q", "--bare", str(bare)], check=True, env=ENV)
    git(repo, "remote", "add", "origin", str(bare))
    git(repo, "push", "-q", "origin", "main")
    return bare


def touch_commit(repo: Path, message: str, *extra: str) -> subprocess.CompletedProcess:
    (repo / "f").write_text(message + "\n")
    return git(repo, "commit", "-q", "-a", "-m", message, *extra, check=False)


def unhooked_commit(repo: Path, message: str) -> str:
    """A commit no commit-msg hook saw, as `git commit-tree` makes one."""
    (repo / "f").write_text(message + "\n")
    git(repo, "add", "f")
    tree = git(repo, "write-tree").stdout.strip()
    sha = git(repo, "commit-tree", tree, "-p", "HEAD", "-m", message).stdout.strip()
    git(repo, "reset", "-q", "--soft", sha)
    return sha


def remote_has(bare: Path, ref: str) -> str:
    out = subprocess.run(
        ["git", "rev-parse", "--verify", "-q", ref], cwd=bare, capture_output=True, text=True
    )
    return out.stdout.strip()


# --- the message reader -----------------------------------------------------------------------


def test_message_from_file_drops_comments_scissors_and_leading_blank_lines():
    raw = (
        "\n\nfeat: subject\n\nbody line\n# Please enter the commit message\n"
        "# ------------------------ >8 ------------------------\n"
        "diff --git a/f b/f\n"
    )
    assert mod.message_from_file(raw) == "feat: subject\n\nbody line\n"


def test_message_from_file_honours_another_comment_char_and_crlf():
    raw = "; note\r\nfeat: s\r\n; Please enter the commit message\r\n"
    assert mod.message_from_file(raw, ";") == "feat: s\n"


def test_hooks_and_installer_are_executable():
    for path in (HOOKS / "commit-msg", HOOKS / "pre-push", TOOLS / "install_githooks.sh"):
        assert path.stat().st_mode & stat.S_IXUSR, path


# --- --message-file ---------------------------------------------------------------------------


def run_message(tmp_path: Path, text: str, cwd: Path | None = None) -> subprocess.CompletedProcess:
    f = tmp_path / "MSG"
    f.write_text(text)
    return subprocess.run(
        [sys.executable, mod.__file__, "--message-file", str(f)],
        cwd=cwd or tmp_path,
        capture_output=True,
        text=True,
        env=ENV,
    )


@pytest.mark.parametrize(
    "text, rc",
    [
        (AT_LIMIT + "\n", 0),
        (LONG + "\n", 1),
        ("feat: short\n# Please enter the commit message\n# " + LONG + "\n", 0),
        ("# " + LONG + "\n", 1),
        ("feat: short\n\nThis fixes #12.\n", 1),
        ("feat: short\n\nRefs #12.\n", 0),
        ('Revert "' + LONG + '"\n', 0),
    ],
)
def test_message_file_verdicts(repo: Path, tmp_path: Path, text: str, rc: int):
    result = run_message(tmp_path, text, cwd=repo)
    assert result.returncode == rc, result.stdout + result.stderr


def test_message_file_long_subject_is_exempt_only_during_a_merge(repo: Path, tmp_path: Path):
    assert run_message(tmp_path, LONG + "\n", cwd=repo).returncode == 1
    (repo / ".git" / "MERGE_HEAD").write_text(head(repo) + "\n")
    assert run_message(tmp_path, LONG + "\n", cwd=repo).returncode == 0


def test_message_file_with_a_range_is_a_usage_error(tmp_path: Path):
    f = tmp_path / "MSG"
    f.write_text("feat: s\n")
    result = subprocess.run(
        [sys.executable, mod.__file__, "--message-file", str(f), "HEAD"], capture_output=True
    )
    assert result.returncode == 2


# --- commit-msg -------------------------------------------------------------------------------


def test_commit_msg_refuses_a_long_subject_and_keeps_head(repo: Path):
    before = head(repo)
    result = touch_commit(repo, LONG)
    assert result.returncode != 0
    assert "73 chars (max 72)" in result.stdout + result.stderr
    assert head(repo) == before


def test_commit_msg_accepts_a_subject_at_the_limit(repo: Path):
    assert touch_commit(repo, AT_LIMIT).returncode == 0


def test_commit_msg_refuses_a_closing_keyword_in_the_body(repo: Path):
    result = touch_commit(repo, "feat: short", "-m", "Closes #7")
    assert result.returncode != 0
    assert "closing keyword" in result.stdout + result.stderr


def test_commit_msg_lets_a_merge_keep_a_long_subject(repo: Path):
    git(repo, "switch", "-q", "-c", "side")
    touch_commit(repo, "feat: side")
    git(repo, "switch", "-q", "main")
    (repo / "g").write_text("1\n")
    git(repo, "add", "g")
    git(repo, "commit", "-q", "-m", "feat: main")
    result = git(repo, "merge", "--no-ff", "-m", LONG, "side", check=False)
    assert result.returncode == 0, result.stdout + result.stderr
    assert git(repo, "log", "-1", "--format=%s").stdout.strip() == LONG


# --- pre-push ---------------------------------------------------------------------------------


def test_pre_push_refuses_a_new_branch_with_an_unhooked_long_subject(repo: Path, remote: Path):
    git(repo, "switch", "-q", "-c", "topic")
    unhooked_commit(repo, LONG)
    result = git(repo, "push", "origin", "topic", check=False)
    assert result.returncode != 0
    assert "73 chars (max 72)" in result.stdout + result.stderr
    assert remote_has(remote, "refs/heads/topic") == ""


def test_pre_push_accepts_a_new_branch_of_short_subjects(repo: Path, remote: Path):
    git(repo, "switch", "-q", "-c", "topic")
    touch_commit(repo, "feat: one")
    touch_commit(repo, AT_LIMIT)
    assert git(repo, "push", "origin", "topic", check=False).returncode == 0
    assert remote_has(remote, "refs/heads/topic") == head(repo)


def test_pre_push_judges_only_the_new_commits_of_an_existing_branch(repo: Path, remote: Path):
    # A long subject already on the remote is CI's business, not this push's.
    unhooked_commit(repo, LONG)
    git(repo, "push", "-q", "--no-verify", "origin", "main")
    touch_commit(repo, "feat: after")
    assert git(repo, "push", "origin", "main", check=False).returncode == 0
    unhooked_commit(repo, "chore: fine\n\nfix #3")
    result = git(repo, "push", "origin", "main", check=False)
    assert result.returncode != 0
    assert "closing keyword" in result.stdout + result.stderr


def test_pre_push_judges_a_force_push_by_its_new_commits(repo: Path, remote: Path):
    touch_commit(repo, "feat: pushed")
    git(repo, "push", "-q", "origin", "main")
    git(repo, "reset", "-q", "--hard", "HEAD~1")
    unhooked_commit(repo, LONG)
    result = git(repo, "push", "--force", "origin", "main", check=False)
    assert result.returncode != 0
    assert "73 chars" in result.stdout + result.stderr


def test_pre_push_ignores_tags_and_deletions(repo: Path, remote: Path):
    git(repo, "switch", "-q", "-c", "topic")
    git(repo, "push", "-q", "origin", "topic")
    unhooked_commit(repo, LONG)
    git(repo, "tag", "v1")
    assert git(repo, "push", "origin", "v1", check=False).returncode == 0
    assert git(repo, "push", "origin", "--delete", "topic", check=False).returncode == 0


def test_pre_push_runs_check_skill_refs_when_the_repo_has_skills(repo: Path, remote: Path):
    skill = repo / ".claude" / "skills" / "x" / "SKILL.md"
    skill.parent.mkdir(parents=True)
    skill.write_text("---\nname: x\n---\n\nRun `build_tools/nope.py` first.\n")
    git(repo, "add", ".claude")
    git(repo, "commit", "-q", "-m", "docs: skill")
    result = git(repo, "push", "origin", "main", check=False)
    assert result.returncode != 0
    assert "build_tools/nope.py" in result.stdout + result.stderr
    skill.write_text("---\nname: x\n---\n\nRun the thing first.\n")
    git(repo, "commit", "-q", "-am", "docs: fix skill")
    assert git(repo, "push", "origin", "main", check=False).returncode == 0


# --- install_githooks.sh ----------------------------------------------------------------------


@pytest.fixture
def clone(tmp_path: Path) -> Path:
    """A repository holding a copy of the installer, the hooks and the rule script."""
    r = tmp_path / "clone"
    (r / "build_tools").mkdir(parents=True)
    shutil.copy2(TOOLS / "install_githooks.sh", r / "build_tools")
    shutil.copy2(TOOLS / "check_commit_subjects.py", r / "build_tools")
    shutil.copytree(HOOKS, r / "build_tools" / "githooks")
    git(r, "init", "-q", "-b", "main")
    git(r, "add", ".")
    git(r, "commit", "-q", "-m", "chore: base")
    return r


def install(r: Path, *args: str) -> subprocess.CompletedProcess:
    return subprocess.run(
        ["bash", str(r / "build_tools" / "install_githooks.sh"), *args],
        capture_output=True,
        text=True,
        env=ENV,
    )


def hooks_path(r: Path) -> str:
    return git(r, "config", "--get", "core.hooksPath", check=False).stdout.strip()


def test_install_sets_the_relative_hooks_path_and_is_idempotent(clone: Path):
    first = install(clone)
    assert first.returncode == 0, first.stderr
    assert hooks_path(clone) == "build_tools/githooks"
    again = install(clone)
    assert again.returncode == 0 and "already installed" in again.stdout


def test_install_refuses_over_a_hook_of_the_clones_own_unless_forced(clone: Path):
    own = clone / ".git" / "hooks" / "pre-commit"
    own.write_text("#!/bin/sh\nexit 0\n")
    own.chmod(0o755)
    refused = install(clone)
    assert refused.returncode == 1 and "pre-commit" in refused.stderr
    assert hooks_path(clone) == ""
    assert install(clone, "--force").returncode == 0
    assert hooks_path(clone) == "build_tools/githooks"


def test_installed_hooks_run_in_a_linked_worktree(clone: Path, tmp_path: Path):
    assert install(clone).returncode == 0
    wt = tmp_path / "wt"
    git(clone, "worktree", "add", "-q", "-b", "wt", str(wt))
    (wt / "f").write_text("1\n")
    git(wt, "add", "f")
    assert git(wt, "commit", "-q", "-m", LONG, check=False).returncode != 0
    assert git(wt, "commit", "-q", "-m", "feat: short", check=False).returncode == 0


# --- review findings on #2847 ------------------------------------------------------------------


def test_message_without_editor_instructions_keeps_a_hash_led_subject():
    # `git commit -m "#2847 ..."`: whitespace cleanup keeps the line, so it is the subject.
    assert mod.message_from_file("#2847 feat: s\n\nbody\n") == "#2847 feat: s\n\nbody\n"


def test_message_with_editor_instructions_drops_comment_lines():
    raw = "feat: s\n\n# Please enter the commit message for your changes. Lines starting\n# with '#' will be ignored.\n"
    assert mod.message_from_file(raw) == "feat: s\n"


def test_commit_msg_judges_a_long_hash_led_subject_given_with_dash_m(repo: Path):
    result = touch_commit(repo, "#2847 " + LONG)
    assert result.returncode != 0
    assert "max 72" in result.stdout + result.stderr


def test_commit_msg_does_not_judge_a_body_paragraph_as_the_subject(repo: Path):
    assert touch_commit(repo, "#1 short", "-m", "z" * 120).returncode == 0


def test_commit_msg_strips_git_template_comments_when_the_editor_runs(repo: Path):
    (repo / "f").write_text("e\n")
    result = subprocess.run(
        ["git", "commit", "-q", "-a", "-e", "-m", "feat: edited"],
        cwd=repo, capture_output=True, text=True, env={**ENV, "GIT_EDITOR": "true"},
    )
    assert result.returncode == 0, result.stdout + result.stderr
    assert git(repo, "log", "-1", "--format=%s").stdout.strip() == "feat: edited"


def broken_skill(repo: Path) -> Path:
    skill = repo / ".claude" / "skills" / "x" / "SKILL.md"
    skill.parent.mkdir(parents=True, exist_ok=True)
    skill.write_text("---\nname: x\n---\n\nRun `build_tools/nope.py` first.\n")
    return skill


def test_pre_push_skips_check_skill_refs_when_the_push_is_not_the_clean_checkout(
    repo: Path, remote: Path
):
    good = repo / ".claude" / "skills" / "x" / "SKILL.md"
    good.parent.mkdir(parents=True)
    good.write_text("---\nname: x\n---\n\nRun the thing first.\n")
    git(repo, "add", ".claude")
    git(repo, "commit", "-q", "-m", "docs: skill")
    git(repo, "branch", "clean")
    broken_skill(repo)  # modified, not committed: the pushed commit is fine
    result = git(repo, "push", "origin", "clean", check=False)
    assert result.returncode == 0, result.stdout + result.stderr
    assert "check_skill_refs.py skipped" in result.stdout + result.stderr


def test_pre_push_measures_a_push_to_a_url_against_every_remote(repo: Path, remote: Path):
    # A long subject already on origin is not this push's: pushing by URL must not re-judge it.
    unhooked_commit(repo, LONG)
    git(repo, "push", "-q", "--no-verify", "origin", "main")
    git(repo, "switch", "-q", "-c", "topic")
    touch_commit(repo, "feat: topic")
    result = git(repo, "push", str(remote), "topic", check=False)
    assert result.returncode == 0, result.stdout + result.stderr
