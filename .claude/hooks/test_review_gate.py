#!/usr/bin/env python3
"""Tests of review_gate.py, in throwaway git repositories: python3 test_review_gate.py"""

from __future__ import annotations

import contextlib
import importlib
import io
import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

sys.dont_write_bytecode = True  # leave no __pycache__ among the hooks
sys.path.insert(0, str(Path(__file__).resolve().parent))
gate = importlib.import_module("review_gate")

DONE = "Review-Simplify: done; 1 applied\nReview-Code: done; no findings\n"
ALL = DONE + "Review-Codex: done; gpt-6.2-sol; no findings\n"
SKIP_PR = 'Review-Skip: pr; owner: "push it"\n'


class Case(unittest.TestCase):
    def setUp(self) -> None:
        holder = tempfile.TemporaryDirectory()
        self.addCleanup(holder.cleanup)
        self.root = Path(holder.name).resolve()
        quiet = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
        quiet.update(GIT_CONFIG_GLOBAL=os.devnull, GIT_CONFIG_SYSTEM=os.devnull)
        patch = mock.patch.dict(os.environ, quiet, clear=True)
        patch.start()
        self.addCleanup(patch.stop)
        self.origin, self.work = self.root / "me" / "thing.git", self.root / "work"
        self.git("init", "-q", "--bare", "-b", "mainline", str(self.origin), at=self.root)
        self.git("init", "-q", "-b", "mainline", str(self.work), at=self.root)
        self.git("config", "user.name", "T")
        self.git("config", "user.email", "t@example.com")
        self.git("remote", "add", "origin", str(self.origin))
        self.base = self.commit("base", "base.txt")
        self.git("push", "-q", "origin", "mainline")
        self.git("switch", "-q", "-c", "topic")
        here = os.getcwd()
        os.chdir(self.work)
        self.addCleanup(os.chdir, here)

    def git(self, *args: str, at: Path | None = None) -> str:
        done = subprocess.run(
            ["git", *args], cwd=at or self.work, capture_output=True, text=True, check=True
        )
        return done.stdout.strip()

    def commit(self, message: str, name: str | None = None, text: str = "x", **who: str) -> str:
        if name:
            (self.work / name).write_text(text + "\n")
            self.git("add", name)
        author = [f"--author=A <{who['author']}>"] if who else []
        committer = who.get("committer", "t@example.com")
        config = ["-c", f"user.email={committer}"]
        self.git(*config, "commit", "-q", "--allow-empty", "-m", message, *author)
        return self.git("rev-parse", "HEAD")

    def shallow(self, depth: int) -> Path:
        clone, url = self.root / "shallow", f"file://{self.origin}"
        how = ("--depth", str(depth), "--no-single-branch")
        self.git("clone", "-q", *how, url, str(clone), at=self.root)
        return clone

    def run_mode(self, *args: str) -> tuple[int, str]:
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = gate.main(list(args))
        return code, out.getvalue()

    def check(self, *more: str) -> tuple[int, str]:
        return self.run_mode("check", "--head", "HEAD", "--not", "origin/mainline", *more)

    def hook(self, command: str, cwd: Path | None = None) -> str:
        """`deny`, `ask` or `` for a Bash command."""
        return self.hook_event("Bash", {"command": command}, cwd)[0]

    def hook_event(self, tool: str, given: dict, cwd: Path | None = None) -> tuple[str, str]:
        event = {"tool_name": tool, "tool_input": given, "cwd": str(cwd or self.work)}
        out, err = io.StringIO(), io.StringIO()
        given_in = mock.patch("sys.stdin", io.StringIO(json.dumps(event)))
        with given_in, contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            self.assertEqual(gate.main(["hook"]), 0)
        self.assertEqual(err.getvalue(), "")
        if not out.getvalue():
            return "", ""
        said = json.loads(out.getvalue())["hookSpecificOutput"]
        return said["permissionDecision"], said["permissionDecisionReason"]


class Check(Case):
    def test_all_recorded(self) -> None:
        self.commit("work", "a.txt")
        self.assertEqual(self.check()[0], 1)
        self.commit(f"Record the reviews\n\n{ALL}")
        self.assertEqual(self.check()[0], 0)

    def test_each_review_is_needed(self) -> None:
        for line in ALL.splitlines():
            self.git("reset", "-q", "--hard", "origin/mainline")
            self.commit("work\n\n" + ALL.replace(line + "\n", ""), "a.txt")
            code, said = self.check()
            self.assertEqual((code, said.count("::error::")), (1, 1), line)

    def test_codex_may_be_unavailable_but_the_others_not(self) -> None:
        self.commit(f"work\n\n{DONE}Review-Codex: unavailable; out of usage", "a.txt")
        self.assertEqual(self.check()[0], 0)
        self.git("reset", "-q", "--hard", "origin/mainline")
        self.commit("work\n\n" + ALL.replace("Code: done", "Code: unavailable"), "a.txt")
        code, said = self.check()
        self.assertEqual(code, 1)
        self.assertIn("malformed", said)

    def test_malformed_lines_do_not_count(self) -> None:
        for bad in ("Review-Code: done", "Review-Code: yes; fine", "  Review-Code: done; fine"):
            self.git("reset", "-q", "--hard", "origin/mainline")
            text = ALL.replace("Review-Code: done; no findings", bad)
            self.commit("work\n\nBody.\n" + text, "a.txt")
            self.assertEqual(self.check()[0], 1, bad)

    def test_a_later_change_makes_a_record_stale(self) -> None:
        self.commit(f"work\n\n{ALL}", "a.txt")
        late = self.commit("more", "b.txt")
        code, said = self.check()
        self.assertEqual((code, said.count("::error::")), (1, 3))
        self.assertIn(late[:9], said)
        self.commit(f"again\n\n{ALL}")
        self.assertEqual(self.check()[0], 0)

    def test_a_clean_merge_keeps_the_records_and_an_edited_one_does_not(self) -> None:
        reviewed = self.commit(f"work\n\n{ALL}", "a.txt")
        self.git("switch", "-q", "mainline")
        self.commit("other", "c.txt")
        self.git("push", "-q", "origin", "mainline")
        self.git("switch", "-q", "topic")
        self.git("merge", "-q", "--no-edit", "mainline")
        self.assertEqual(self.check()[0], 0)
        self.git("reset", "-q", "--hard", reviewed)
        self.git("merge", "-q", "--no-commit", "--no-ff", "mainline")
        self.commit("merge with an edit", "c.txt", "edited")
        self.assertEqual(self.check()[0], 1)

    def test_a_merge_of_three_is_a_change(self) -> None:
        reviewed = self.commit(f"work\n\n{ALL}", "a.txt")
        names = ("one", "two")
        for name in names:
            self.git("switch", "-q", "-c", name, "origin/mainline")
            self.commit(name, f"{name}.txt", author=gate.BOT[0], committer=gate.BOT[1])
        self.git("switch", "-q", "topic")
        self.git("merge", "-q", "--no-edit", names[0])
        self.assertEqual(self.check()[0], 0)
        self.git("reset", "-q", "--hard", reviewed)
        self.git("merge", "-q", "--no-edit", *names)
        self.assertEqual(self.check()[0], 1)

    def test_the_work_of_another_branch_is_not_reviewed(self) -> None:
        self.git("switch", "-q", "-c", "other")
        self.commit("other", "c.txt")
        self.git("switch", "-q", "topic")
        self.commit(f"work\n\n{ALL}", "a.txt")
        self.git("merge", "-q", "--no-edit", "other")
        self.assertEqual(self.check()[0], 1)

    def test_a_skip_covers_what_it_names_up_to_its_commit(self) -> None:
        skip = 'Review-Skip: simplify, code-review; owner: "a typo"'
        self.commit(f"work\n\n{skip}", "a.txt")
        code, said = self.check()
        self.assertEqual((code, said.count("::error::")), (1, 1))
        self.assertIn("codex-review: no record", said)
        self.commit("rest\n\nReview-Skip: codex-review; owner: no codex today")
        self.assertEqual(self.check()[0], 0)
        self.commit("more", "b.txt")  # such as the next pull request of a stack
        self.assertEqual(self.check()[1].count("::error::"), 3)

    def test_a_shallow_clone_without_the_fork_point(self) -> None:
        fork = self.git("rev-parse", "HEAD")
        self.git("switch", "-q", "mainline")
        for name in ("m1.txt", "m2.txt", "m3.txt"):
            self.commit(name, name)
        self.git("push", "-q", "origin", "mainline")
        self.git("switch", "-q", "topic")
        self.assertEqual(self.git("rev-parse", "HEAD"), fork)
        self.commit("work", "a.txt")
        self.git("push", "-q", "origin", "topic")
        os.chdir(self.shallow(2))
        with self.assertRaisesRegex(gate.GitError, "shallow"):
            gate.read_range("origin/topic", ["origin/mainline"])

    def test_a_shallow_clone_without_the_base_of_a_merge(self) -> None:
        self.git("switch", "-q", "mainline")
        for text in "abcd":
            self.commit(text, "base.txt", text)
        self.git("push", "-q", "origin", "mainline")
        self.git("switch", "-q", "topic")
        self.commit("work", "a.txt")
        self.git("merge", "-q", "--no-edit", "mainline")
        self.commit(f"reviews\n\n{ALL}")
        self.git("push", "-q", "origin", "topic")
        self.git("push", "-q", "origin", "topic:refs/pull/7/head")
        self.assertEqual(self.hook("gh pr merge 7"), "")
        clone = self.shallow(3)
        decision, reason = self.hook_event("Bash", {"command": "gh pr merge topic"}, clone)
        self.assertEqual(decision, "deny")
        self.assertIn("--unshallow", reason)
        self.git("fetch", "-q", "--unshallow", at=clone)
        self.assertEqual(self.hook("gh pr merge topic", cwd=clone), "")

    def test_an_example_in_a_fence_is_not_a_record(self) -> None:
        self.commit(f"work\n\n```\n{ALL}```\n", "a.txt")
        self.assertEqual(self.check()[0], 1)
        self.commit(f"reviews\n\n```\nx\n```\n{ALL}")
        self.assertEqual(self.check()[0], 0)

    def test_a_skip_needs_the_owners_words_and_a_known_name(self) -> None:
        names = "simplify, code-review, codex-review"
        for bad in (names, f"{names}; owner:", f'{names}; owner: ""', f"{names}, all; owner: yes"):
            self.git("reset", "-q", "--hard", "origin/mainline")
            self.commit(f"work\n\nReview-Skip: {bad}", "a.txt")
            self.assertEqual(self.check()[0], 1, bad)

    def test_dependabot_and_empty_ranges_need_nothing(self) -> None:
        self.assertEqual(self.check()[0], 0)
        bot = f"49699333+{gate.BOT[0]}"
        self.commit("bump", "a.txt", author=bot, committer=gate.BOT[1])
        self.assertEqual(self.check()[0], 0)
        self.commit("bump, edited by a session", "b.txt", author=bot)
        self.assertEqual(self.check()[0], 1)

    def test_a_draft_is_only_warned(self) -> None:
        self.commit("work", "a.txt")
        code, said = self.check("--draft")
        self.assertEqual((code, said.count("::warning::")), (0, 3))

    def test_an_unknown_base_is_an_error_not_a_pass(self) -> None:
        self.assertEqual(self.run_mode("check", "--head", "HEAD", "--not", "origin/gone")[0], 2)


class Landed(Case):
    def landed(self, pull_request: bool) -> tuple[int, str]:
        known = mock.patch.object(gate, "has_pull_request", return_value=pull_request)
        with known, mock.patch.object(gate.time, "sleep"):
            return self.run_mode("landed", "--before", self.base, "--after", "HEAD")

    def test_a_squash_keeps_the_lines(self) -> None:
        self.commit(f"work (#1)\n\n* work\n\n{ALL}\nCo-Authored-By: x", "a.txt")
        self.assertEqual(self.landed(True)[0], 0)
        self.assertEqual(self.landed(False)[0], 1)
        self.git("commit", "-q", "--amend", "-m", "work (#1)")
        self.assertEqual(self.landed(True)[0], 1)

    def test_a_merge_commit(self) -> None:
        self.commit(f"work\n\n{ALL}", "a.txt")
        self.git("switch", "-q", "mainline")
        self.git("merge", "-q", "--no-ff", "--no-edit", "topic")
        self.assertEqual(self.landed(True)[0], 0)
        self.assertIn("without a pull request", self.landed(False)[1])

    def test_the_owner_can_skip_the_pull_request(self) -> None:
        self.commit(f"work\n\n{ALL}{SKIP_PR}", "a.txt")
        self.assertEqual(self.landed(False)[0], 0)

    def test_a_skip_of_the_pull_request_goes_stale(self) -> None:
        self.commit(f"work\n\n{SKIP_PR}", "a.txt")
        self.commit(f"work\n\n{SKIP_PR}", "c.txt")
        late = self.commit(f"more\n\n{ALL}", "b.txt")
        code, said = self.landed(False)
        self.assertEqual((code, said.count("::error::")), (1, 1))
        self.assertIn(late[:9], said)

    def test_a_release_from_dev_brings_nothing_new(self) -> None:
        self.commit("work", "a.txt")
        self.git("push", "-q", "origin", "topic:dev")
        self.assertEqual(self.landed(False)[0], 0)

    def test_an_unknown_start_is_let_through(self) -> None:
        self.assertEqual(self.run_mode("landed", "--before", "0" * 40, "--after", "HEAD")[0], 0)


class Push(Case):
    def test_mainline_takes_no_push(self) -> None:
        self.commit(f"work\n\n{ALL}", "a.txt")
        os.environ["HOME"] = str(self.root)
        for command in (
            "git push origin HEAD:mainline",
            f"git push {self.origin} HEAD:mainline",
            f"git push file://{self.origin} HEAD:mainline",
            "git push origin $S:mainline",
            "git switch mainline && git merge --ff-only topic && git push",
            "git checkout mainline && git merge topic && git push origin HEAD",
            "git checkout -B mainline && git push origin HEAD",
            "for i in 1 2; do git push origin HEAD:mainline && break; done",
            "if true; then git push origin HEAD:mainline; fi",
            "timeout -k 5 60 git push origin HEAD:mainline",
            "gh api -X PATCH repos/me/thing/git/refs/heads/mainline -f sha=abc",
            "gh api repos/me/thing/merges -f base=mainline -f head=topic",
            "gh api -X PUT repos/me/thing/contents/a.txt -f message=x -f content=eA==",
            "git push origin topic:refs/heads/mainline",
            "git push -u origin +topic:mainline 2>&1 | tail -3",
            f"cd / && git -C {self.work} push origin HEAD:mainline",
            "true\ngit push origin HEAD:mainline",
            "X=1 git push --force origin HEAD:mainline # it's fine",
            "git log # one\ngit push origin HEAD:mainline",
            "cat > f <<EOF && git push origin HEAD:mainline\ntext\nEOF",
        ):
            self.assertEqual(self.hook(command), "deny", command)
        home = f"cd ~/{self.work.name} && git push origin HEAD:mainline"
        (self.root / "elsewhere").mkdir()
        self.assertEqual(self.hook(home, cwd=self.root / "elsewhere"), "deny")
        self.git("switch", "-q", "mainline")
        self.git("merge", "-q", "topic")
        for command in (
            "git push",
            "git push origin 2>&1 | tail -3",
            "git push origin HEAD",
            "git push origin mainline",
        ):
            self.assertEqual(self.hook(command), "deny", command)
        self.assertEqual(self.hook("git push -n origin mainline"), "")
        self.git("switch", "-q", "topic")
        self.assertEqual(self.hook("git push --all"), "deny")
        self.assertEqual(self.hook("git push origin HEAD"), "")

    def test_mainline_is_never_rewound(self) -> None:
        self.git("switch", "-q", "mainline")
        self.commit(f"work\n\n{ALL}", "a.txt")
        self.git("push", "-q", "origin", "mainline")
        self.git("reset", "-q", "--hard", "HEAD~1")
        for command in (
            "git push --force",
            "git push -f origin mainline",
            "git push -uf origin topic:mainline",
            "git push --force-with-lease=mainline origin HEAD:mainline",
            "git push origin +topic:mainline",
            "git push origin --delete mainline",
            "git push origin :mainline",
        ):
            self.assertEqual(self.hook(command), "deny", command)
        said = self.hook_event("Bash", {"command": "git push origin :mainline"})[1]
        self.assertIn("never deleted", said)
        for command in ("git push -f origin topic", "git push origin :topic"):
            self.assertEqual(self.hook(command), "", command)

    def test_however_the_command_is_written(self) -> None:
        self.commit("work", "a.txt")
        (self.root / "elsewhere").mkdir()
        push = "git push origin HEAD:mainline"
        for command in (
            f'git commit -m "#12: fix" && {push}',
            f'OUT="$({push} 2>&1)"; echo "$OUT"',
            f"OUT=`{push}`",
            f"nice -n 10 {push}",
            f"env -u FOO {push}",
            f"timeout --signal TERM 60 {push}",
            f"bash -c '{push}'",
            f'eval "{push}"',
            "echo HEAD:mainline | xargs git push origin HEAD:mainline",
            f"(cd {self.root}/elsewhere && git status); {push}",
            f"B=mainline; {push.replace('mainline', '$B')}",
            push.replace("mainline", "heads/mainline"),
            f"cat <<'END-OF'\nit's\nEND-OF\n{push}",
            f"cat <<A <<\\B\n(\nA\n'\nB\n{push}",
        ):
            self.assertEqual(self.hook(command), "deny", command)
        for go in (f"cd {self.work}", f"D={self.work}; cd $D", f"pushd {self.work}"):
            command = f"{go} && {push}"
            self.assertEqual(self.hook(command, cwd=self.root / "elsewhere"), "deny", command)
        for document in ("<<'END-OF'\n%s\nEND-OF", "<<\\EOF\n%s\nEOF", "<<A <<B\nA\n%s\nB"):
            self.assertEqual(self.hook(f"cat {document % push}"), "", document)

    def test_what_the_text_leaves_open(self) -> None:
        self.commit("work", "a.txt")
        for command in (
            'cd "$SOMEWHERE" && git push origin HEAD:mainline',
            "for b in topic mainline; do git push origin HEAD:$b; done",
            "for b in topic mainline; do git push origin $b; done",
            "git push origin 'HEAD:mainline",  # bash refuses it too
            'git push origin "HEAD:${BASE:-dev}"',
            'git push origin "refs/heads/*"',
            "git push origin 'refs/heads/*:refs/heads/m*'",
            "git push origin :",
            'cd "$SOMEWHERE" && git push origin +mainline',
        ):
            self.assertEqual(self.hook(command), "ask", command)
        for command in (
            'cd "$SOMEWHERE" && git push origin topic',
            "git fetch origin mainline; B=$(git branch --show-current); git push origin HEAD:$B",
            "echo 'it is not a push",
            'B=$(git branch --show-current) && git fetch origin dev && git push -u origin "$B"',
            'B=x$(date) && git push origin "$B" && gh api -X POST repos/me/thing/pulls -f base=dev',
            "git push origin 'refs/heads/claude/*' 'refs/tags/*'",
        ):
            self.assertEqual(self.hook(command), "", command)

    def test_the_branch_that_is_checked_out(self) -> None:
        self.git("push", "-q", "origin", "mainline:dev")
        self.git("fetch", "-q")
        self.commit("work", "a.txt")
        moves = (
            "git switch dev && git reset --hard topic && git push origin dev",
            "git branch -f dev topic && git push origin dev",
            "git checkout -B dev topic && git push origin dev",
            "git fetch . topic:dev && git push origin dev",
        )
        for command in ("git switch dev && git merge topic && git push origin HEAD", *moves):
            self.assertEqual(self.hook(command), "deny", command)
        self.git("switch", "-q", "-c", "late", "origin/dev")
        self.commit("late", "late.txt")
        for command in ("git checkout --track origin/dev", "git switch -t origin/dev"):
            for push in ("git push", "git push origin HEAD"):
                said = self.hook(f"{command} && git merge topic && {push}")
                self.assertEqual(said, "deny", command)
        self.git("switch", "-q", "topic")
        self.git("branch", "-q", "dev", "origin/dev")
        self.assertEqual(self.hook("git push origin dev"), "")
        for command in moves:
            said = self.hook_event("Bash", {"command": command})[1]
            self.assertIn("in a command of its own", said, command)
        for command in (
            "git checkout dev -- base.txt && git commit -m x && git push",
            "git checkout dev && git pull && git checkout - && git push",
            "git checkout base.txt && git push origin HEAD",
            "git checkout dev base.txt && git commit -m x && git push",
            "git checkout --theirs dev && git commit -m x && git push",
            "git checkout -- dev && git commit -m x && git push",  # a file
            f"git -C {self.work} switch dev && cd {self.root} && git status",
        ):
            self.assertEqual(self.hook(command), "", command)
        self.git("switch", "-q", "-c", "clean", "origin/mainline")
        self.git("switch", "-q", "mainline")
        self.git("merge", "-q", "topic")
        self.assertEqual(
            self.hook("git checkout clean -- base.txt && git push origin HEAD"), "deny"
        )
        self.git("switch", "-q", "topic")
        self.git("switch", "-q", "clean")
        self.assertEqual(self.hook("git switch - && git push origin HEAD"), "")
        self.git("switch", "-q", "mainline")
        self.git("switch", "-q", "topic")
        back = "git switch clean && git switch - && git push origin HEAD"
        self.assertEqual(self.hook(back), "")
        other = self.root / "other"
        self.git("clone", "-q", str(self.origin), str(other), at=self.root)
        command = f"git -C {other} switch mainline && git push origin HEAD"
        self.assertEqual(self.hook(command), "")

    def test_it_reads_no_pipe_and_no_device(self) -> None:
        os.mkfifo(self.work / "pipe")
        for name in ("pipe", "/dev/zero"):
            self.assertEqual(self.hook(f"cat {name} & git push origin topic"), "", name)
            self.assertEqual(self.hook(f"git commit -F {name} && git push"), "", name)

    def test_a_hook_that_fails_asks(self) -> None:
        self.commit("work\n\n\x01", "a.txt")
        self.assertEqual(self.hook("git push origin HEAD:mainline"), "deny")
        slow = subprocess.TimeoutExpired("git", 45)
        with mock.patch.object(gate.subprocess, "run", side_effect=slow) as run:
            self.assertEqual(self.hook("git push origin HEAD:mainline"), "ask")
            self.assertAlmostEqual(run.call_args.kwargs["timeout"], 45, delta=5)
            gate.Limits.end = 0  # long past
            self.assertRaises(subprocess.TimeoutExpired, gate.git, "status")
        self.assertEqual(run.call_args.kwargs["timeout"], 0.1)
        with mock.patch.object(gate, "judge_command", side_effect=KeyError("x")):
            self.assertEqual(self.hook("git push"), "ask")
            self.assertEqual(self.hook("git log --merges"), "")
        with mock.patch.object(gate, "judge_gh", side_effect=KeyError("x")):
            self.assertEqual(self.hook("gh pr merge 7; git push origin HEAD:mainline"), "deny")

    def test_a_skip_of_the_pull_request_goes_stale(self) -> None:
        self.commit(f"work\n\n{SKIP_PR}", "a.txt")
        self.git("push", "-q", "origin", "topic")
        self.commit(f"more\n\n{ALL}", "b.txt")
        said = self.hook_event("Bash", {"command": "git push origin HEAD:mainline"})
        self.assertEqual(said[0], "deny")
        self.assertIn("pr: recorded, but", said[1])

    def test_other_pushes_are_free(self) -> None:
        self.commit("work", "a.txt")
        for command in (
            "git push",
            "git push -u origin topic",
            "echo git push origin HEAD:mainline",
            "git commit -m x && git push origin topic # not to mainline",
            "git merge -m 'two words' mainline && git push origin topic",
            "git checkout -b next && git commit -m x && git push -u origin HEAD",
            "git push https://github.com/me/other.git HEAD:mainline",
            "gh api repos/me/thing/git/refs/heads/mainline",
            "gh api -X PUT repos/me/thing/contents/a.txt -f branch=topic -f message=x",
            "gh api repos/me/thing/issues/1/comments -F body=@x.md",
            "cat > f <<'EOF'\ngit push origin HEAD:mainline\nEOF\n",
            'git commit -m "git push origin HEAD:mainline"',
            "git log mainline",
        ):
            self.assertEqual(self.hook(command), "", command)

    def test_a_clone_that_does_not_know_mainline(self) -> None:
        self.commit("work", "a.txt")
        self.git("update-ref", "-d", "refs/remotes/origin/mainline")
        self.assertEqual(self.hook("git push origin HEAD:mainline"), "deny")
        self.assertEqual(self.hook("git push origin HEAD:dev"), "")  # makes the branch
        self.git("push", "-q", "origin", "mainline:dev")
        self.git("update-ref", "-d", "refs/remotes/origin/dev")
        self.git("update-ref", "refs/remotes/origin/dev/x", "HEAD")  # in the way of a fetch
        self.assertEqual(self.hook("git push origin HEAD:dev"), "ask")

    def test_files_written_through_the_github_tools(self) -> None:
        given = {"owner": "me", "repo": "thing", "branch": "topic", "message": "x"}
        tool = "mcp__github__push_files"
        self.assertEqual(self.hook_event(tool, given)[0], "")
        self.assertEqual(self.hook_event(tool, {**given, "branch": "mainline"})[0], "deny")
        del given["branch"]
        self.assertEqual(self.hook_event(tool, given)[0], "deny")
        self.assertEqual(self.hook_event(tool, {**given, "branch": "refs/heads/dev"})[0], "deny")
        given.update(branch="topic", message="x\n\nReview-Skip: simplify; owner: no need")
        self.assertEqual(self.hook_event(tool, given)[0], "ask")
        self.assertEqual(self.hook_event(tool, {**given, "repo": "other"})[0], "")
        given["message"] = "x"
        self.assertEqual(self.hook_event(tool, given, self.root)[0], "")

    def test_files_written_through_the_api(self) -> None:
        put = "gh api -X PUT repos/me/thing/contents/a.txt -f content=eA=="
        skip = "x\\n\\nReview-Skip: simplify; owner: no need"
        (self.work / "message").write_text(skip.replace("\\n", "\n"))
        for more, decision in (
            ("-f branch=topic -f message=x", ""),
            (f"-f branch=topic -f message=$'{skip}'", "ask"),
            ("-f branch=topic -f message=`cat message`", "ask"),
            ("-f branch=topic -F message=@message", "ask"),
            ('-f branch=topic -f message="$(cat message)"', "ask"),
            ("-f branch=topic -f message='fix branch: dev docs'", ""),
            ('-f branch="$B" -f message=x', ""),
            ("-f branch=mainline -f message=x", "deny"),
            ("-f branch=refs/heads/dev -f message=x", "deny"),
        ):
            self.assertEqual(self.hook(f"{put} {more}"), decision, more)
        (self.work / "message").unlink()
        self.assertEqual(self.hook(f"M=$'{skip}'; {put} -f branch=topic -f message=\"$M\""), "ask")
        body = 'repos/me/thing/contents/a --method put --input - <<E\n{"branch": "%s"}\nE'
        self.assertEqual(self.hook("gh   api " + body % "mainline"), "deny")
        self.assertEqual(self.hook("gh api " + body % "topic"), "")
        for more, decision in (("", "ask"), (" -f branch=topic", ""), (" -f branch=dev", "deny")):
            command = f"make-it > gone.json && {put} --input gone.json{more}"
            self.assertEqual(self.hook(command), decision, command)
        piped = 'jq -n \'{message: "m", branch: "%s"}\' | gh api -X PUT repos/me/thing/contents/a'
        self.assertEqual(self.hook(f"{piped % 'topic'} --input -"), "")
        self.assertEqual(self.hook(f"{piped % 'dev'} --input -"), "deny")
        loop = f"for b in topic dev; do {put} -f message=x -f branch=$b; done"
        self.assertEqual(self.hook(loop), "ask")
        comment = "gh api -X POST repos/me/thing/issues/5/comments -f body=mergePullRequest"
        self.assertEqual(self.hook(comment, cwd=self.root), "")
        self.assertEqual(self.hook(f"{put} -f branch=topic", cwd=self.root), "")

    def test_the_owner_confirms_a_skip_of_the_pull_request(self) -> None:
        self.commit(f"work\n\n{SKIP_PR}", "a.txt")
        self.assertEqual(self.hook("git push origin HEAD:mainline"), "deny")  # no reviews
        self.commit(f"reviews\n\n{ALL}")
        self.assertEqual(self.hook("git push origin HEAD:mainline"), "ask")

    def test_the_owner_confirms_a_skip_once(self) -> None:
        self.commit("work\n\nReview-Skip: simplify; owner: no need", "a.txt")
        decision, reason = self.hook_event("Bash", {"command": "git push origin topic"})
        self.assertEqual(decision, "ask")
        self.assertIn("owner: no need", reason)
        for command in (
            'git push -u origin "$(git branch --show-current)"',
            "B=topic; git push -u origin $B",
            "for i in 1 2; do git push -u origin topic && break; done",
        ):
            self.assertEqual(self.hook(command), "ask", command)
        self.assertEqual(self.hook("git push origin --delete gone"), "")
        for command in (
            "git switch -c next && git push -u origin next",
            "git checkout -b next && git commit -m x && git push -u origin next",
            "git branch next && git push origin next",
            "git switch -C mainline && git push origin mainline:next",
        ):
            self.assertEqual(self.hook(command), "ask", command)
        self.git("update-ref", "refs/remotes/second/topic", "topic")  # another remote has it
        self.assertEqual(self.hook("git push origin topic"), "ask")
        self.git("switch", "-q", "-c", "other", "origin/mainline")
        (self.work / "other").write_text("a file with the name of a branch")
        self.assertEqual(self.hook("git push origin other"), "")
        self.assertEqual(self.hook("git push --all"), "ask")
        for how in ("merge", "rebase", "reset --hard"):
            self.assertEqual(self.hook(f"git {how} topic && git push origin other"), "ask", how)
        self.git("switch", "-q", "topic")
        self.git("push", "-q", "origin", "topic")
        self.commit("more", "b.txt")
        self.assertEqual(self.hook("git push origin topic"), "")
        self.git("remote", "add", "fork", str(self.root / "fork.git"))
        self.assertEqual(self.hook("git push fork topic"), "ask")
        self.git("update-ref", "refs/remotes/origin/mainline", "topic")  # it landed
        self.assertEqual(self.hook("git push fork topic"), "")

    def test_a_commit_and_a_push_to_mainline_in_one_command(self) -> None:
        self.assertEqual(self.hook("git commit -m x && git push origin HEAD:mainline"), "deny")
        self.assertEqual(self.hook("git push origin HEAD:mainline"), "")

    def test_a_skip_committed_in_the_same_command(self) -> None:
        self.commit("work", "a.txt")
        line = "Review-Skip: simplify; owner: no need"
        self.assertEqual(self.hook(f"git commit -m x -m '{line}' && git push"), "deny")
        (self.work / "message").write_text(f"x\n\n{line}\n")
        self.assertEqual(self.hook("git commit -F message && git push"), "deny")
        command = f"cd {self.work} && git commit -F message && git push"
        self.assertEqual(self.hook(command, cwd=self.root), "deny")
        command = f"git -C {self.work} commit -F message && git -C {self.work} push"
        self.assertEqual(self.hook(command, cwd=self.root), "deny")
        self.assertEqual(self.hook("git commit -m x && git push"), "")
        for dry in ("-n", "--dry-run"):
            self.assertEqual(self.hook(f"git commit -F message; git push {dry}"), "")
        (self.work / "sub").mkdir()
        (self.work / "sub" / "deep").write_text(f"x\n\n{line}\n")
        for command in (
            "cd sub && git commit -F deep && cd .. && git push",
            "(cd sub && git commit -F deep); git push",
            f'git -C "$WT" commit -m \'{line}\' && git -C "$WT" push',
        ):
            self.assertEqual(self.hook(command), "deny", command)
        self.assertEqual(self.hook("cat message; git push"), "")
        self.assertEqual(self.hook("git add message && git push"), "")
        for command in (
            "git commit -F - < message && git push",
            "M=message; git commit -F $M && git push",
            "git commit --file=message && git push",
            "cat message | git commit -F - && git push",
            "git commit -qF message && git push",
            "git commit -Fmessage && git push",
            'git commit -m "$(< message)" && git push',
            f"git commit -m '#12: fix' -m '{line}' && git push",
            f"git commit -F - <<'E'\nx\n\n{line}\nE\ngit push",
            f"L='{line}'; git commit -m \"$L\" && git push",
            f"git commit --trailer '{line.replace(': ', '=', 1)}' && git push",
            f"printf 'x\\n\\n{line}' | git commit -F - && git push",
        ):
            self.assertEqual(self.hook(command), "deny", command)
        self.assertEqual(self.hook(f"git commit -m 'about {line}' && git push"), "")

    def test_the_owner_sees_their_words(self) -> None:
        line = 'Review-Skip: simplify; owner: "typo, don\'t bother"'
        self.commit(f"work\n\n{line}", "a.txt")
        for command in ("git push", "git commit -m x && git push"):
            decision, reason = self.hook_event("Bash", {"command": command})
            self.assertEqual(decision, "ask", command)
            self.assertEqual(reason.splitlines()[1:], [line], command)

    def test_a_fence_hides_nothing_in_another_message(self) -> None:
        self.commit("an example\n\n```\nnot closed", "a.txt")
        self.commit("work\n\nReview-Skip: simplify; owner: no need", "b.txt")
        self.commit("more\n\n```\nnot closed", "c.txt")
        self.assertEqual(self.hook("git push"), "ask")

    def test_what_only_quotes_a_skip_is_none(self) -> None:
        (self.work / "case.py").write_text('M = "x\\n\\nReview-Skip: simplify; owner: no need"\n')
        for command in (
            "git add case.py && git commit -m x && git push",
            "git commit -m 'Add a case to case.py' && git push",
            "git commit -m 'The \"Review-Skip: ...; owner:\" line.' && git push",
        ):
            self.assertEqual(self.hook(command), "", command)
        self.commit("About \\nReview-Skip: simplify; owner: ok", "a.txt")
        self.assertEqual(self.hook("git push"), "")

    def test_a_fenced_example_in_the_command_is_no_skip(self) -> None:
        text = "```\nReview-Skip: simplify; owner: no need\n```"
        self.assertEqual(self.hook(f"cat > D <<'E'\n{text}\nE\ngit commit -am x; git push"), "")

    def test_a_release_from_dev_may_be_pushed(self) -> None:
        self.commit("work", "a.txt")
        self.git("push", "-q", "origin", "topic:dev")
        self.git("fetch", "-q")
        self.assertEqual(self.hook("git push origin HEAD:mainline"), "")
        self.commit("not on dev", "b.txt")
        self.assertEqual(self.hook("git push origin HEAD:mainline"), "deny")
        self.assertEqual(self.hook("git push origin HEAD:dev"), "deny")


class Merge(Case):
    def pull_request(self, message: str) -> None:
        self.commit(message, "a.txt")
        self.git("push", "-q", "-f", "origin", "HEAD:refs/pull/7/head")
        self.git("push", "-q", "-f", "origin", "topic")
        self.git("switch", "-q", "mainline")

    COMMANDS = (
        "gh pr merge 7 --merge",
        "gh pr merge topic",
        "gh pr merge -R me/thing --squash 7",
        "gh pr merge --repo=me/thing -d 7",
        "gh pr -R github.com/me/thing merge 7",
        "gh pr merge 7 > log 2>&1",
        "timeout 60 gh pr merge 7",
        "gh pr merge https://github.com/me/thing/pull/7",
        "gh api -X PUT repos/me/thing/pulls/7/merge -f merge_method=merge",
        "gh api repos/{owner}/{repo}/pulls/7/ccr/auto_merge --method PUT",
        "gh api -X put repos/$OWNER/$NAME/pulls/7/merge",
        "R=me/thing; gh api -X PUT repos/$R/pulls/7/merge",
        'gh api -X PUT "repos/$GH_REPO/pulls/7/merge"',
        'OUT="$(gh pr merge 7 --merge 2>&1)"; echo "$OUT"',
        'gh pr create --body "## Summary foo" && gh pr merge 7 --merge',
        'gh pr merge 7 --merge --body "see -R foo/bar"',
        "N=7; gh pr merge $N -sd --subject x",
        "gh api --hostname github.com -X PUT repos/me/thing/pulls/7/merge",
        "gh api --not-known-yet x -X PUT repos/me/thing/pulls/7/merge",
        "gh api -X PUT repos/:owner/:repo/pulls/7/merge",
        "GH_REPO=me/thing gh pr merge 7",
    )

    def test_without_records_it_is_refused(self) -> None:
        self.pull_request("work")
        for command in self.COMMANDS:
            self.assertEqual(self.hook(command), "deny", command)
        given = {"owner": "me", "repo": "thing", "pullNumber": 7}
        self.assertEqual(self.hook_event("mcp__github__merge_pull_request", given)[0], "deny")

    def test_with_records_it_goes_through(self) -> None:
        self.pull_request(f"work\n\n{ALL}")
        for command in self.COMMANDS:
            self.assertEqual(self.hook(command), "", command)

    def test_what_is_not_a_merge_of_this_repository(self) -> None:
        self.pull_request("work")
        for command in (
            "gh api repos/me/thing/pulls/7/merge",
            "gh pr merge 7 -R me/other",
            "gh pr view 7 && git merge topic",
            "GH_REPO=me/other gh pr merge 7",
            "gh pr merge 7 --disable-auto",
            "gh pr merge --help",
            "gh api -X DELETE repos/me/thing/pulls/7/ccr/auto_merge",
            "gh api -X delete repos/me/thing/pulls/7/ccr/auto_merge",
            "gh pr comment 7 --body 'pr merge'",
            "gh pr list --state merged --search merge",
        ):
            self.assertEqual(self.hook(command), "", command)

    def test_the_branch_as_it_was_pushed_counts(self) -> None:
        self.pull_request("work")
        self.git("switch", "-q", "topic")
        self.commit(f"not pushed\n\n{ALL}")
        self.assertEqual(self.hook("gh pr merge --merge"), "deny")
        self.git("push", "-q", "origin", "topic")
        self.assertEqual(self.hook("gh pr merge --merge"), "")
        self.assertEqual(self.git("for-each-ref", "refs/review-gate"), "")

    def test_a_merge_that_cannot_be_read_is_asked_about(self) -> None:
        self.pull_request("work")
        query = "gh api graphql -f query='mutation{mergePullRequest(input:{})}'"
        self.assertEqual(self.hook(query), "ask")
        self.assertEqual(self.hook("gh api graphql -F query=@merge.graphql"), "ask")
        self.assertEqual(self.hook("gh api graphql -f query='{viewer{login}}'"), "")
        self.assertEqual(self.hook("gh api graphql -F n=7 -f query=@merge.graphql"), "")
        self.assertEqual(self.hook('gh api -X PUT "$SOME_URL/merge"'), "ask")
        reason = self.hook_event("Bash", {"command": "gh pr merge 7"}, self.root)[1]
        self.assertNotIn("update-ref", reason)
        self.assertEqual(self.hook("gh pr merge --squash=true 7"), "ask")
        self.assertEqual(self.hook("gh pr merge --not-known-yet 7"), "ask")

    def test_a_squash_message_keeps_the_lines(self) -> None:
        self.pull_request(f"work\n\n{ALL}")
        short = "gh pr merge 7 --squash --body 'Part of #1.'"
        self.assertEqual(self.hook(short), "deny")
        self.assertEqual(self.hook(f"gh pr merge 7 --squash --body '{ALL}'"), "")
        (self.work / "body").write_text(ALL)
        api = "gh api -X PUT repos/me/thing/pulls/7/merge -f merge_method=squash"
        self.assertEqual(self.hook(f"{api} -F commit_message=@body"), "")
        self.assertEqual(self.hook(f"{api} -f commit_message=short"), "deny")
        self.assertEqual(self.hook(f"{api} -f commit_title=short"), "")
        (self.work / "input").write_text('{"merge_method": "squash"}')
        put = "gh api -X PUT repos/me/thing/pulls/7/merge --input input"
        self.assertEqual(self.hook(put), "")
        copied = 'gh pr merge 7 --squash --body "$(git log -1 --format=%b)"'
        self.assertEqual(self.hook(copied), "ask")
        there = f"\"$(cat <<'E'\n{ALL.strip()}\nE\n)\""
        self.assertEqual(self.hook(f"gh pr merge 7 --squash --body {there}"), "")
        self.assertEqual(self.hook(f"{api} -f commit_message={there}"), "")
        for body in ("missing", "<(git log -1 --format=%b)"):  # written by then, or a pipe
            self.assertEqual(self.hook(f"gh pr merge 7 --squash -F {body}"), "ask", body)
        self.assertEqual(self.hook("gh pr merge 7 --squash --body-file body"), "")
        written = f"cat > new <<'E'\nPart of #1.\n\n{ALL}E\ngh pr merge 7 --squash -F new"
        self.assertEqual(self.hook(written), "")
        self.assertEqual(self.hook(written.replace("Review-Code", "Code")), "ask")
        names = "Review-Simplify: Review-Code: Review-Codex:"
        self.assertEqual(self.hook(f"gh pr merge 7 --squash --body '{names}'"), "deny")

    def test_a_push_before_the_merge_in_one_command(self) -> None:
        self.pull_request(f"work\n\n{ALL}")
        api = "gh api -X PUT repos/me/thing/pulls/7/merge -f merge_method=merge"
        for command in (
            "git commit -am fix && git push origin topic && gh pr merge 7 --merge",
            f"git push origin topic && sleep 1 && {api}",
            'git -C "$WT" push && gh pr merge 7',
        ):
            decision, reason = self.hook_event("Bash", {"command": command})
            self.assertEqual(decision, "deny", command)
            self.assertIn("Merge in a command of its own", reason)
        self.assertEqual(self.hook("git fetch && gh pr merge 7 --merge"), "")
        self.assertEqual(self.hook("git push origin topic && gh pr merge 7 -R me/other"), "")

    def test_a_squash_of_nothing_needs_no_lines(self) -> None:
        self.commit("empty")
        self.git("push", "-q", "origin", "HEAD:refs/pull/7/head")
        self.assertEqual(self.hook("gh pr merge 7 --squash --body 'Part of #1.'"), "")

    def test_a_pull_request_that_cannot_be_read_is_asked_about(self) -> None:
        self.assertEqual(self.hook("gh pr merge 99"), "ask")
        self.assertEqual(self.hook("git push origin HEAD:mainline", cwd=self.root), "ask")


if __name__ == "__main__":
    unittest.main()
