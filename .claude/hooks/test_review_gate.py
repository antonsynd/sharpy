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
        clone = self.root / "shallow"
        url = f"file://{self.origin}"
        self.git("clone", "-q", "--depth", "2", "--no-single-branch", url, str(clone), at=self.root)
        os.chdir(clone)
        with self.assertRaisesRegex(gate.GitError, "shallow"):
            gate.read_range("origin/topic", ["origin/mainline"])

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
        for command in ("git push origin --delete mainline", "git push -n origin mainline"):
            self.assertEqual(self.hook(command), "", command)
        self.git("switch", "-q", "topic")
        self.assertEqual(self.hook("git push --all"), "deny")
        self.assertEqual(self.hook("git push origin HEAD"), "")

    def test_other_pushes_are_free(self) -> None:
        self.commit("work", "a.txt")
        for command in (
            "git push",
            "git push -u origin topic",
            "echo git push origin HEAD:mainline",
            "git commit -m x && git push origin topic # not to mainline",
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

    def test_files_written_through_the_github_tools(self) -> None:
        given = {"owner": "me", "repo": "thing", "branch": "topic", "message": "x"}
        tool = "mcp__github__push_files"
        self.assertEqual(self.hook_event(tool, given)[0], "")
        self.assertEqual(self.hook_event(tool, {**given, "branch": "mainline"})[0], "deny")
        del given["branch"]
        self.assertEqual(self.hook_event(tool, given)[0], "deny")
        given.update(branch="topic", message="x\n\nReview-Skip: simplify; owner: no need")
        self.assertEqual(self.hook_event(tool, given)[0], "ask")
        self.assertEqual(self.hook_event(tool, {**given, "repo": "other"})[0], "")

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
        self.git("switch", "-q", "-c", "other", "origin/mainline")
        self.assertEqual(self.hook("git push origin other"), "")
        self.assertEqual(self.hook("git push --all"), "ask")
        self.assertEqual(self.hook("git merge topic && git push origin other"), "ask")
        self.git("switch", "-q", "topic")
        self.git("push", "-q", "origin", "topic")
        self.commit("more", "b.txt")
        self.assertEqual(self.hook("git push origin topic"), "")

    def test_a_commit_and_a_push_to_mainline_in_one_command(self) -> None:
        self.assertEqual(self.hook("git commit -m x && git push origin HEAD:mainline"), "deny")
        self.assertEqual(self.hook("git push origin HEAD:mainline"), "")

    def test_a_skip_committed_in_the_same_command(self) -> None:
        self.commit("work", "a.txt")
        line = "Review-Skip: simplify; owner: no need"
        self.assertEqual(self.hook(f"git commit -m x -m '{line}' && git push"), "ask")
        (self.work / "message").write_text(f"x\n\n{line}\n")
        self.assertEqual(self.hook("git commit -F message && git push"), "ask")
        command = f"cd {self.work} && git commit -F message && git push"
        self.assertEqual(self.hook(command, cwd=self.root), "ask")
        command = f"git -C {self.work} commit -F message && git -C {self.work} push"
        self.assertEqual(self.hook(command, cwd=self.root), "ask")
        self.assertEqual(self.hook("git commit -m x && git push"), "")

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
        ):
            self.assertEqual(self.hook(command), "", command)

    def test_the_branch_as_it_was_pushed_counts(self) -> None:
        self.pull_request("work")
        self.git("switch", "-q", "topic")
        self.commit(f"not pushed\n\n{ALL}")
        self.assertEqual(self.hook("gh pr merge --merge"), "deny")
        self.git("push", "-q", "origin", "topic")
        self.assertEqual(self.hook("gh pr merge --merge"), "")

    def test_a_merge_that_cannot_be_read_is_asked_about(self) -> None:
        self.pull_request("work")
        query = "gh api graphql -f query='mutation{mergePullRequest(input:{})}'"
        self.assertEqual(self.hook(query), "ask")
        event = {"tool_name": "Bash", "cwd": str(self.work)}
        event["tool_input"] = {"command": "gh pr merge --squash=true 7"}  # argparse refuses it
        out, given = io.StringIO(), mock.patch("sys.stdin", io.StringIO(json.dumps(event)))
        with given, contextlib.redirect_stdout(out), contextlib.redirect_stderr(io.StringIO()):
            gate.main(["hook"])
        self.assertIn('"ask"', out.getvalue())

    def test_a_squash_message_keeps_the_lines(self) -> None:
        self.pull_request(f"work\n\n{ALL}")
        self.assertEqual(self.hook("gh pr merge 7 --squash --body 'Part of #1.'"), "deny")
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

    def test_a_pull_request_that_cannot_be_read_is_asked_about(self) -> None:
        self.assertEqual(self.hook("gh pr merge 99"), "ask")
        self.assertEqual(self.hook("git push origin HEAD:mainline", cwd=self.root), "ask")


if __name__ == "__main__":
    unittest.main()
