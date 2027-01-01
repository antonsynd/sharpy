#!/usr/bin/env python3
"""The review gate: every change lands by pull request, and every pull request was reviewed.

CLAUDE.md has the rule. The record is in the commit messages, one line each, from column 0:

    Review-Simplify: done; <what came of it>
    Review-Code: done; <what came of it>
    Review-Codex: done; <model>; <what came of it>
    Review-Codex: unavailable; <why: out of usage, not installed, ...>
    Review-Skip: <requirement>[, <requirement>]; owner: <the owner's words>

The requirements that the owner can skip are `simplify`, `code-review`, `codex-review` and `pr`.
A line covers the change up to the commit that carries it, a skip like a review. A later commit that
changes a file makes it stale; an empty commit or a clean merge does not. A malformed line counts
as no line. Commits by Dependabot need no record.

    review_gate.py check --head <commit> --not <ref>... [--draft]      CI, on a pull request
    review_gate.py landed --before <commit> --after <commit>           CI, on a push to mainline
    review_gate.py hook                                                Claude Code, PreToolUse

The hook refuses a push to mainline or dev, and a merge of a pull request without its records, and
has the owner confirm every Review-Skip line before it is pushed. This is a guard against
mistakes, not a control: it cannot tell who wrote a line, and it reads commands as they are
written, so not what a script, an alias or a variable holds.

The same file is in each of the owner's repositories; change it in all of them. Python 3.9+,
standard library only. Tests: test_review_gate.py beside it.
"""

from __future__ import annotations

import argparse
import json
import os
import re
import shlex
import subprocess
import sys
import time
from dataclasses import dataclass, field
from pathlib import Path

INTEGRATION = ("mainline", "dev")  # the branches that take pull requests only
KEYS = {"Simplify": "simplify", "Code": "code-review", "Codex": "codex-review"}
REVIEWS = tuple(KEYS.values())
SKIPPABLE = (*REVIEWS, "pr")
LINE = re.compile(r"^Review-(Simplify|Code|Codex|Skip):[ \t]*(.*?)[ \t]*$", re.MULTILINE)
SKIP = re.compile(r"(?P<what>[a-z, \t-]+);[ \t]*owner:[ \t]*(?P<words>.*\w.*)")
BOT = ("dependabot[bot]@users.noreply.github.com", "noreply@github.com")  # author, committer
PREFIXES = {"env", "command", "exec", "time", "nohup", "sudo", "nice", "!", "{"}
PREFIXES |= {"do", "then", "else", "elif", "if", "while", "until"}
HOW = (
    "Run what is missing, settle its findings, and record it in the message of the last commit "
    "(`git commit --allow-empty` if nothing is left to commit). CLAUDE.md has the format. Only "
    "the owner can skip a requirement."
)


class GitError(Exception):
    pass


def git(*args: str) -> str:
    done = subprocess.run(
        ["git", *args], capture_output=True, text=True, errors="replace", check=False
    )
    if done.returncode:
        raise GitError(f"git {' '.join(args)}: {done.stderr.strip()}")
    return done.stdout.strip()


def resolve(name: str) -> str | None:
    try:
        return git("rev-parse", "--verify", "--quiet", f"{name}^{{commit}}")
    except GitError:
        return None


def integration(remote: str) -> list[str]:
    """The integration branches that this clone knows of a remote."""
    names = [f"refs/remotes/{remote}/{branch}" for branch in INTEGRATION]
    return [name for name in names if resolve(name)]


# -- what the messages say --------------------------------------------------------------


@dataclass
class Records:
    # requirement -> the commits that record it, as done or as skipped
    done: dict[str, list[str]] = field(default_factory=dict)
    skips: list[str] = field(default_factory=list)  # the lines
    notes: list[str] = field(default_factory=list)

    def read(self, commit: str, message: str) -> None:
        for key, value in LINE.findall(message):
            line = f"Review-{key}: {value}"
            if key == "Skip":
                m = SKIP.fullmatch(value)
                names = [n.strip() for n in m["what"].split(",")] if m else []
                if names and all(n in SKIPPABLE for n in names):
                    self.skips.append(line)
                    self.add(commit, line, names)
                    continue
            else:
                status, _, rest = value.partition(";")
                allowed = ("done", "unavailable") if key == "Codex" else ("done",)
                if status.strip() in allowed and rest.strip():
                    self.add(commit, line, [KEYS[key]])
                    continue
            self.notes.append(f"{commit[:9]} malformed, not counted: {line}")

    def add(self, commit: str, line: str, names: list[str]) -> None:
        self.notes.append(f"{commit[:9]} {line}")
        for name in names:
            self.done.setdefault(name, []).append(commit)


# -- what a range of commits brings -----------------------------------------------------


def commits(tip: str, exclude: list[str]) -> list[str]:
    return git("rev-list", "--topo-order", tip, "--not", *exclude).split()


def related(a: str, b: str) -> bool:
    try:
        return bool(git("merge-base", a, b))
    except GitError:
        return False


def read_range(tip: str, exclude: list[str]) -> tuple[list[str], Records, list[str]]:
    """The commits that change files (a merge: more than git would have merged), newest first,
    the records of the whole range, and what is missing."""
    shallow = git("rev-parse", "--is-shallow-repository") == "true"
    if shallow and not any(related(tip, ref) for ref in exclude):
        raise GitError("this clone is shallow and lacks the fork point: git fetch --unshallow")
    own, records = [], Records()
    form = "--format=%x01%H%x00%P%x00%ae %ce%x00%B%x00"
    how = ("--topo-order", "--root", "--remerge-diff", "--name-only", form)
    for entry in git("log", *how, tip, "--not", *exclude).split("\x01")[1:]:
        commit, parents, people, message, files = entry.split("\0")
        records.read(commit, message)
        octopus = len(parents.split()) > 2  # git cannot redo one to compare
        bot = people.endswith(" ".join(BOT))
        if not bot and (octopus or files.strip()):
            own.append(commit)
    return own, records, missing_reviews(tip, exclude, own, records)


def missing_reviews(tip: str, exclude: list[str], own: list[str], records: Records) -> list[str]:
    problems: list[str] = []
    after: dict[str, list[str]] = {}  # a commit with a record -> the changes it does not cover
    for review in REVIEWS if own else ():
        found = records.done.get(review, [])
        if not found:
            problems.append(f"{review}: no record")
            continue
        for commit in found:
            if commit not in after:
                mine = set(own)
                after[commit] = [c for c in commits(tip, [*exclude, commit]) if c in mine]
            if not after[commit]:
                break
        else:
            late = min((after[c] for c in found), key=len)[0]
            problems.append(f"{review}: recorded, but {late[:9]} changed files after it")
    return problems


# -- CI ---------------------------------------------------------------------------------


def report(problems: list[str], records: Records, *, warn: bool = False) -> int:
    for line in records.notes:
        print(f"  {line}")
    if not problems:
        print("review gate: ok")
        return 0
    level = "warning" if warn else "error"
    for problem in problems:
        print(f"::{level}::review gate: {problem}")
    print(HOW)
    return 0 if warn else 1


def check(head: str, exclude: list[str], draft: bool) -> int:
    known = [r for r in exclude if resolve(r)]
    if not known:
        raise GitError(f"none of {', '.join(exclude)} is in this clone")
    _, records, problems = read_range(head, known)
    return report(problems, records, warn=draft)


def has_pull_request(commit: str) -> bool:
    url = f"repos/{os.environ['GITHUB_REPOSITORY']}/commits/{commit}/pulls"
    done = subprocess.run(
        ["gh", "api", url, "--jq", "any(.[]; .merged_at != null)"],
        capture_output=True,
        text=True,
        check=False,
    )
    if done.returncode:
        raise GitError(f"gh api {url}: {done.stderr.strip()}")
    return done.stdout.strip() == "true"


def landed(before: str, after: str) -> int:
    if not resolve(before):
        print(f"review gate: {before} is not in this clone (a new branch or a forced push)")
        return 0
    exclude = [before, *(ref for ref in integration("origin") if not ref.endswith("/mainline"))]
    own, records, problems = read_range(after, exclude)
    alone = []
    if "pr" not in records.done:
        for commit in git("rev-list", "--first-parent", after, "--not", before).split():
            parent = resolve(f"{commit}^1")
            if set(own) & set(commits(commit, [*exclude, *([parent] if parent else [])])):
                alone.append(commit)
    for wait in (0, 5, 15):  # GitHub can take a moment to connect a commit to its pull request
        if alone:
            time.sleep(wait)
            alone = [c for c in alone if not has_pull_request(c)]
    problems += [f"pr: {commit[:9]} landed without a pull request" for commit in alone]
    return report(problems, records)


# -- the hook ---------------------------------------------------------------------------


@dataclass
class Verdict:
    decision: str  # deny or ask
    reason: str


@dataclass
class Change:
    """What the earlier parts of a command do before its push runs."""

    branch: str = ""  # the branch switched to
    tip: str = "HEAD"  # where it is
    commits: bool = False  # whether they make commits
    brought: list[str] = field(default_factory=list)  # the commits they merge or pick


def segments(command: str) -> list[list[str]]:
    """The simple commands of a shell text, without here-documents and redirections."""
    text = re.sub(
        r"(?<!<)<<-?[ \t]*(['\"]?)(\w+)\1([^\n]*\n)(?:.*?\n)??[ \t]*\2[ \t]*(?=\n|\)|$)",
        r"\3",
        command.replace("\\\n", " "),
        flags=re.DOTALL,
    )
    text = re.sub(r"(?<=\s)\d+(?=[<>])", "", text)  # the number of a redirection
    lexer = shlex.shlex(text, posix=True, punctuation_chars="();<>|&\n")
    lexer.whitespace, lexer.commenters, lexer.whitespace_split = " \t\r", "", True
    try:
        tokens = list(lexer)
    except ValueError:  # an unclosed quote, such as an apostrophe in a comment
        tokens = re.findall(r"[;|&\n]+|[^\s;|&]+", text)
    out: list[list[str]] = [[]]
    skip, comment = False, False
    for token in tokens:
        operator = not token.strip("();<>|&\n") and bool(token)
        comment = (comment or token.startswith("#")) and not (operator and "\n" in token)
        if comment or skip:
            skip = False
        elif not operator:
            out[-1].append(token)
        elif "<" in token or ">" in token:
            skip = True
        else:
            out.append([])
    return [s for s in map(without_prefix, out) if s]


def without_prefix(words: list[str]) -> list[str]:
    """The words from the program's name on."""
    while words:
        if words[0] == "timeout":
            words = words[1:]
            while words and re.match(r"-|\d", words[0]):
                words = words[1:]
        elif words[0] in PREFIXES or re.match(r"\w+=", words[0]):
            words = words[1:]
        else:
            break
    return words


def at(folder: str, name: str) -> str:
    return os.path.join(folder, os.path.expanduser(os.path.expandvars(name)))


def message_files(command: str, folder: str) -> str:
    """What the files hold that the command takes a message from."""
    names = re.findall(r"@['\"]?([^\s'\"]+)", command)
    names += re.findall(r"(?:-F|--file|--body-file|--input)[ =]+['\"]?([^\s'\"]+)", command)
    text = ""
    for name in names:
        try:
            text += "\n" + Path(at(folder, name)).read_text(errors="replace")
        except (OSError, ValueError):
            continue
    return text.replace("\\n", "\n")


def repository(url: str) -> list[str]:
    """Owner and name, from any form of a repository's address."""
    return re.split("[:/]", re.sub(r"(\.git)?/*$", "", url.lower()))[-2:]


def same_repository(name: str) -> bool:
    if "{" in name or "$" in name:
        return True
    return repository(git("remote", "get-url", "origin")) == repository(name)


def pushed(args: list[str], change: Change) -> tuple[str, list[tuple[str, str]]]:
    """The remote and the (source, branch) pairs of the arguments of `git push`."""
    words, flags, rest = [], set(), iter(args)
    for arg in rest:
        if arg in ("-o", "--push-option", "--receive-pack", "--exec", "--repo"):
            next(rest, None)
        elif arg.startswith("-"):
            flags.add(arg)
        else:
            words.append(arg)
    remote, specs = (words[0] if words else "origin"), words[1:]
    if flags & {"-n", "--dry-run", "-d", "--delete"}:
        return remote, []
    here = change.branch or git("branch", "--show-current")
    if flags & {"--all", "--branches", "--mirror"}:
        specs = git("for-each-ref", "--format=%(refname:short)", "refs/heads").split()
    elif not specs and "--tags" not in flags:
        specs = ["HEAD"]
        try:
            if not change.branch:
                target = git("rev-parse", "--abbrev-ref", "@{push}")
                specs = [f"HEAD:{target.split('/', 1)[1]}"]
        except (GitError, IndexError):
            pass
    pairs = []
    for spec in specs:
        source, colon, target = spec.lstrip("+").partition(":")
        variable = "$" in source or "`" in source
        if colon and not source:
            continue  # deletes the branch
        if not target:
            target = here if variable or source in ("HEAD", "@") else source
        target = re.sub(r"^refs/heads/", "", target)
        if source in ("HEAD", "@") or (variable and target not in INTEGRATION):
            source = change.tip
        pairs.append((source, target))
    return remote, pairs


def known_remote(name: str) -> str | None:
    """The configured remote that a name or an address stands for; None for another repository."""
    remotes = git("remote").split()
    if name in remotes:
        return name
    if "$" in name:
        return "origin"
    for remote in remotes:
        if repository(git("remote", "get-url", remote)) == repository(name):
            return remote
    return None


def judge_push(args: list[str], text: str, change: Change) -> Verdict | None:
    name, pairs = pushed(args, change)
    remote = known_remote(name)
    if remote is None:
        return None
    for source, branch in pairs:
        if branch not in INTEGRATION:
            continue
        if change.commits:
            return Verdict("deny", f"Push to {branch} in a command of its own, to let it be read.")
        if not resolve(source):
            return Verdict("deny", f"Write out what goes to {branch}: {source} cannot be read.")
        if not resolve(f"refs/remotes/{remote}/{branch}"):
            try:
                spec = f"+refs/heads/{branch}:refs/remotes/{remote}/{branch}"
                git("fetch", "--quiet", "--no-tags", remote, spec)
            except GitError:
                continue  # the branch is new
        own, records, problems = read_range(source, integration(remote))
        if not own:
            continue  # only what an integration branch has already, as in a release merge
        if "pr" not in records.done:
            problems.insert(0, f"pr: {branch} takes changes by pull request only")
        if problems:
            return Verdict("deny", "\n".join(["Not pushed:", *problems, HOW]))
    skips = set(re.findall(r"Review-Skip:[^\n\"']*", text)) if change.commits else set()
    for source in [*(source for source, _ in pairs), *change.brought]:
        if pairs and resolve(source):  # the lines that no remote branch has yet
            new = Records()
            new.read("", git("log", "--format=%B", source, "--not", "--remotes"))
            skips |= set(new.skips)
    return confirm(skips)


def confirm(skips: set[str]) -> Verdict | None:
    if not skips:
        return None
    return Verdict("ask", "\n".join(["Did you, the owner, allow this?", *sorted(skips)]))


def judge_merge(target: str, squash: bool, message: str | None) -> Verdict | None:
    """`target` is a number, a branch, or empty for the branch that is checked out; `message` is
    None when GitHub writes its own, which keeps the messages of the commits."""
    known, head = integration("origin"), "refs/review-gate/head"
    target = target or git("branch", "--show-current")
    specs = [f"+refs/heads/{ref.rpartition('/')[2]}:{ref}" for ref in known]
    source = f"refs/pull/{target}/head" if target.isdigit() else f"refs/heads/{target}"
    specs.append(f"+{source}:{head}")
    git("fetch", "--quiet", "--no-tags", "origin", *specs)
    own, _, problems = read_range(head, known)
    if problems:
        return Verdict("deny", "\n".join(["Not merged:", *problems, HOW]))
    if own and squash and message is not None:
        lost = [
            f"Review-{key}"
            for key, review in KEYS.items()
            if f"Review-{key}:" not in message
            and not re.search(rf"Review-Skip:[^\n;]*\b{review}\b", message)
        ]
        if lost:
            what = f"the squash message drops {', '.join(lost)}"
            if "$" in message or "`" in message:
                return Verdict("ask", f"It looks as if {what}. Does it keep the Review lines?")
            return Verdict("deny", f"Not merged: {what}. Copy the lines.")
    return None


def gh_pr_merge() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(add_help=False, allow_abbrev=False)
    parser.add_argument("target", nargs="?", default="")
    parser.add_argument("-R", "--repo", default="")
    parser.add_argument("-s", "--squash", action="store_true")
    parser.add_argument("-b", "--body", "-F", "--body-file")
    parser.add_argument("-t", "--subject", "-A", "--author-email", "--match-head-commit")
    return parser


def judge_gh(words: list[str], text: str) -> Verdict | None:
    joined = " ".join(words)
    place = re.search(r" (?:-R|--repo)[ =]?(\S+)", joined)
    if re.match(r"\S+ pr merge( |$)", joined.replace(place[0], "") if place else joined):
        given = gh_pr_merge().parse_known_intermixed_args(words[words.index("merge") + 1 :])[0]
        url = re.search(r"([\w.-]+/[\w.-]+)/pull/(\d+)", given.target)
        repo, target = (url[1], url[2]) if url else (place[1] if place else "", given.target)
        squash, custom = given.squash, given.body is not None
    elif words[1:2] != ["api"]:
        return None
    elif re.search("mergePullRequest|enablePullRequestAutoMerge", text):
        return Verdict(
            "ask", "It cannot read which pull request this merges. Has it been reviewed?"
        )
    else:
        writes = re.search(r" (-X|--method)[ =]?(PUT|POST|PATCH|DELETE)\b", joined) or (
            re.search(r" (-f|-F|--field|--raw-field|--input)\b", joined)
            and not re.search(r" (-X|--method)[ =]?GET\b", joined)
        )
        url = re.search(r"repos/([^/ ]+/[^/ ]+)/([^ ?]+)", joined)
        if not url or not writes or not same_repository(url[1]):
            return None
        if writes_directly(url[2], text):
            return Verdict(
                "deny", f"{' and '.join(INTEGRATION)} take changes by pull request only."
            )
        merge = re.match(r"pulls/([^/]+)/(merge|ccr/auto_merge)$", url[2])
        if not merge:
            return None
        repo, target = url[1], merge[1]
        squash = "merge_method=squash" in joined or '"squash"' in text
        custom = "commit_message" in text
    if repo and not same_repository(repo):
        return None
    return judge_merge(target, squash, text if custom else None)


def writes_directly(path: str, text: str) -> bool:
    """Whether a write to this path of GitHub's API changes an integration branch."""
    names = "|".join(INTEGRATION)
    if re.fullmatch(rf"git/refs/heads/({names})", path):
        return True
    key = {"merges": "base", "contents": "branch"}.get(path.split("/")[0])
    if not key:
        return False
    given = re.search(rf"\b{key}\"?[=:]\s*\"?([\w./-]+)", text)
    return not given or re.sub("^refs/heads/", "", given[1]) in INTEGRATION


def judge_command(command: str, cwd: str) -> Verdict | None:
    """The first refusal of the command's parts, or else the first question."""
    text = command.replace("\\n", "\n") + message_files(command, cwd)
    question, change = None, Change()
    for words in segments(command):
        program, args, where = os.path.basename(words[0]), words[1:], cwd
        if program == "cd" and args:
            if os.path.isdir(at(cwd, args[0])):
                cwd = at(cwd, args[0])
                text += message_files(command, cwd)
            continue
        verdict = None
        if program == "git":
            while args and args[0].startswith("-"):
                if args[0] == "-C" and len(args) > 1:
                    where = at(where, args[1])
                    text += message_files(command, where)
                args = args[2:] if args[0] in ("-C", "-c", "--git-dir", "--work-tree") else args[1:]
            if not args or not os.path.isdir(where):
                continue
            os.chdir(where)
            if args[0] == "push":
                verdict = judge_push(args[1:], text, change)
            else:
                follow(args, change)
        elif program == "gh":
            os.chdir(where)
            verdict = judge_gh(words, text)
        if verdict and verdict.decision == "deny":
            return verdict
        question = question or verdict
    return question


def follow(args: list[str], change: Change) -> None:
    """Note what a git command other than a push changes for a push after it."""
    words = [a for a in args[1:] if not a.startswith("-")]
    if args[0] in ("switch", "checkout"):
        new = any(re.fullmatch("-[bBcC]", a) for a in args)
        if words and new:
            change.branch, change.tip = words[0], words[1] if len(words) > 1 else change.tip
        elif words and resolve(f"refs/heads/{words[0]}"):
            change.branch = change.tip = words[0]
    elif args[0] in ("commit", "merge", "cherry-pick", "revert", "am", "rebase", "pull"):
        change.commits = True
        if args[0] in ("merge", "cherry-pick", "rebase"):
            change.brought += words


def judge(event: dict) -> Verdict | None:
    tool, given = event.get("tool_name", ""), event.get("tool_input") or {}
    cwd = event.get("cwd") or os.getcwd()
    if tool == "Bash":
        command = str(given.get("command", ""))
        return judge_command(command, cwd) if re.search("push|merge|gh api", command) else None
    writes = re.fullmatch(r"mcp__.*__(push_files|create_or_update_file|delete_file)", tool)
    if not writes and not re.fullmatch(r"mcp__.*(merge_pull_request|enable_pr_auto_merge)", tool):
        return None
    os.chdir(cwd)
    if not same_repository(f"{given.get('owner')}/{given.get('repo')}"):
        return None
    if writes:
        if given.get("branch", INTEGRATION[0]) in INTEGRATION:
            return Verdict(
                "deny", f"{' and '.join(INTEGRATION)} take changes by pull request only."
            )
        new = Records()
        new.read("", str(given.get("message", "")))
        return confirm(set(new.skips))
    number = str(given.get("pullNumber") or given.get("pull_number") or "")
    squash = str(given.get("merge_method") or given.get("mergeMethod") or "").lower()
    message = given.get("commit_message") or given.get("commitBody")
    return judge_merge(number, squash == "squash", message)


def hook() -> int:
    try:
        verdict = judge(json.load(sys.stdin))
    except (GitError, OSError, SystemExit) as error:  # only reached for a push or a merge
        verdict = Verdict("ask", f"It could not read this push or merge, so look yourself: {error}")
    except Exception as error:  # a fault here must not stop all work
        print(f"review gate: not checked: {error}", file=sys.stderr)
        return 0
    if verdict:
        out = {
            "hookEventName": "PreToolUse",
            "permissionDecision": verdict.decision,
            "permissionDecisionReason": f"Review gate. {verdict.reason}",
        }
        print(json.dumps({"hookSpecificOutput": out}))
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="The review gate; CLAUDE.md has the rule.")
    modes = parser.add_subparsers(dest="mode", required=True)
    pr = modes.add_parser("check")
    pr.add_argument("--head", required=True)
    pr.add_argument("--not", dest="exclude", nargs="+", required=True)
    pr.add_argument("--draft", action="store_true")
    push = modes.add_parser("landed")
    push.add_argument("--before", required=True)
    push.add_argument("--after", required=True)
    modes.add_parser("hook")
    args = parser.parse_args(argv)
    try:
        if args.mode == "check":
            return check(args.head, args.exclude, args.draft)
        return landed(args.before, args.after) if args.mode == "landed" else hook()
    except GitError as error:
        print(f"::error::review gate: {error}")
        return 2


if __name__ == "__main__":
    sys.exit(main())
