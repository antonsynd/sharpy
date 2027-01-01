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
written (shell_commands.py splits them), so not what a script, an alias or a variable set elsewhere
holds, nor what is piped into a shell. If it cannot read what looks like a push to mainline or a
merge, it asks.

The same file is in each of the owner's repositories, and so is shell_commands.py, which comes from
sharpy; change them in all. Python 3.9+, standard library only. Tests: test_review_gate.py.
"""

from __future__ import annotations

import argparse
import contextlib
import fnmatch
import functools
import json
import os
import re
import subprocess
import sys
import time
import uuid
from dataclasses import dataclass, field

INTEGRATION = ("mainline", "dev")  # the branches that take pull requests only
KEYS = {"Simplify": "simplify", "Code": "code-review", "Codex": "codex-review"}
REVIEWS = tuple(KEYS.values())
SKIPPABLE = (*REVIEWS, "pr")
DIRECT = f"{' and '.join(INTEGRATION)} take changes by pull request only"
LINE = re.compile(r"^Review-(Simplify|Code|Codex|Skip):[ \t]*(.*?)[ \t]*$", re.MULTILINE)
# A skip in the text of a command, however it is quoted.
WRITTEN = re.compile(r"(?:^|['\"]|\\n)Review-Skip[:=][a-z, \t-]+;[ \t]*owner:", re.MULTILINE)
SKIP = re.compile(r"(?P<what>[a-z, \t-]+);[ \t]*owner:[ \t]*(?P<words>.*\w.*)")
BOT = ("dependabot[bot]@users.noreply.github.com", "noreply@github.com")  # author, committer
FENCED = re.compile(r"^(```|~~~).*?^\1", re.MULTILINE | re.DOTALL)  # an example, not a record
# What a command that could not be split has to look like for the hook to ask about it.
RISKY = re.compile(
    r"\bgit\b[^\n;|&]*\bpush\b|\bpr\s+merge\b|/merges?\b|/contents/|mergePullRequest|auto_?merge",
    re.IGNORECASE,
)
HOW = (
    "Run what is missing, settle its findings, and record it in the message of the last commit "
    "(`git commit --allow-empty` if nothing is left to commit). CLAUDE.md has the format. Only "
    "the owner can skip a requirement."
)


class GitError(Exception):
    pass


class ShallowError(GitError):
    def __init__(self) -> None:
        super().__init__("this clone is shallow and lacks the fork point: git fetch --unshallow")


class Limits:
    end: float | None = None  # on the monotonic clock; a hook that is late lets the command through


def git(*args: str) -> str:
    left = None if Limits.end is None else max(0.1, Limits.end - time.monotonic())
    done = subprocess.run(
        ["git", *args],
        capture_output=True,
        text=True,
        errors="replace",
        check=False,
        timeout=left,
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
        for key, value in LINE.findall(FENCED.sub("", message)):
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


@dataclass
class Range:
    """The commits of `tip` that `exclude` does not have."""

    tip: str
    exclude: list[str]
    own: list[str] = field(default_factory=list)  # those that change files, newest first
    records: Records = field(default_factory=Records)  # of all of them

    def uncovered(self, name: str) -> list[str]:
        """The changes that came after the requirement's best record; all without a record."""
        left, mine = self.own, set(self.own)
        for commit in self.records.done.get(name, []):
            late = [c for c in commits(self.tip, [*self.exclude, commit]) if c in mine]
            left = min(left, late, key=len)
            if not left:
                break
        return left

    def missing(self, *names: str) -> list[str]:
        problems: list[str] = []
        for name in names:
            late = self.uncovered(name)
            if late and name in self.records.done:
                problems.append(f"{name}: recorded, but {late[0][:9]} changed files after it")
            elif late:
                problems.append(f"{name}: {DIRECT if name == 'pr' else 'no record'}")
        return problems


def read_range(tip: str, exclude: list[str]) -> Range:
    """A merge counts as a change when it has more than git would have merged."""
    shallow = git("rev-parse", "--is-shallow-repository") == "true"
    if shallow and not any(related(tip, ref) for ref in exclude):
        raise ShallowError
    found = Range(tip, exclude)
    mark = uuid.uuid4().hex  # no message holds it
    form = f"--format={mark}%H%x00%P%x00%ae %ce%x00%B%x00"
    how = ("--topo-order", "--root", "--remerge-diff", "--name-only", form)
    for entry in git("log", *how, tip, "--not", *exclude).split(mark)[1:]:
        commit, parents, people, message, files = entry.split("\0")
        found.records.read(commit, message)
        both = parents.split()
        if shallow and len(both) == 2 and not related(*both):
            raise ShallowError  # git would take the whole merge for a conflict
        octopus = len(both) > 2  # git cannot redo one to compare
        bot = people.endswith(" ".join(BOT))
        if not bot and (octopus or files.strip()):
            found.own.append(commit)
    return found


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
    found = read_range(head, known)
    return report(found.missing(*REVIEWS), found.records, warn=draft)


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
    found = read_range(after, exclude)
    alone, late = [], set(found.uncovered("pr"))
    for commit in git("rev-list", "--first-parent", after, "--not", before).split() if late else ():
        parent = resolve(f"{commit}^1")
        if late & set(commits(commit, [*exclude, *([parent] if parent else [])])):
            alone.append(commit)
    for wait in (0, 5, 15):  # GitHub can take a moment to connect a commit to its pull request
        if alone:
            time.sleep(wait)
            alone = [c for c in alone if not has_pull_request(c)]
    direct = [f"pr: {commit[:9]} landed without a pull request" for commit in alone]
    return report(found.missing(*REVIEWS) + direct, found.records)


# -- the hook ---------------------------------------------------------------------------


@dataclass
class Verdict:
    decision: str  # deny or ask
    reason: str


@dataclass
class Change:
    """What the earlier parts of a command do to a clone before its push runs."""

    branch: str = ""  # the branch switched to
    before: str = ""  # and the one it was on
    tip: str = "HEAD"  # where it is
    brought: list[str] = field(default_factory=list)  # the commits they merge or pick


@dataclass
class Before:
    """What the earlier parts of a command do, taken together."""

    clones: dict[str, Change] = field(default_factory=dict)
    commits: bool = False  # they may add commits or move branches: any git command may
    skip: bool = False  # a message of theirs may hold a Review-Skip line
    pushed: bool = False


@dataclass
class Part:
    """One simple command, and where it runs."""

    words: list[str]  # as written, without the quotes
    folder: str | None  # None when the text does not say
    env: dict
    command: str  # the whole text that it is part of

    def value(self, word: str) -> str:
        """The word with its variables filled in, or as it is if the text does not set them."""
        known = shell().expand(word, self.env, self.folder)
        return word if known is None else known

    def read(self, name: str) -> str | None:
        """What a file holds that the command names."""
        path = shell().resolve(name, self.folder, self.env)
        try:
            if path is None or not os.path.isfile(path):  # a pipe or a device may never end
                return None
            with open(path, errors="replace") as file:
                return file.read(1_000_000)
        except (OSError, ValueError):
            return None

    def may_be_integration(self, word: str) -> bool:
        """Whether a variable that the text does not settle could hold an integration branch."""
        names, branches = "|".join(re.findall(r"\$\{?(\w+)", word)), "|".join(INTEGRATION)
        given = rf"\b({names})(=|\s+in\s)[^;&|\n]*\b({branches})\b"
        default = re.search(rf"\$\{{\w+:?[-=]({branches})\}}", word)
        return bool(names and (default or re.search(given, self.command)))


def shell():  # the module that splits commands; CI does not need it
    here = os.path.dirname(os.path.abspath(__file__))
    if here not in sys.path:
        sys.path.insert(0, here)
    import shell_commands

    return shell_commands


def unquote(word: str) -> str:
    """A message with the line breaks that $'...', printf, JSON or a here-document gives it."""
    return re.sub(r"\\n|<<< ['\"]", "\n", word)


def skips_of(texts: list[str]) -> set[str]:
    """The valid Review-Skip lines of messages."""
    found = Records()
    for text in texts:
        found.read("", text)
    return set(found.skips)


def files_named(part: Part) -> list[str]:
    """What the files hold that the command names, wherever it does."""
    words = {re.sub("^-[a-zA-Z]*F", "", w) for w in re.split(r"[\s<>&|;()'\"=@]+", part.command)}
    return [text for text in map(part.read, words - {""}) if text]


def may_skip(part: Part) -> bool:
    """Whether a message that the command writes could hold a Review-Skip line."""
    return bool(WRITTEN.search(FENCED.sub("", part.command)) or skips_of(files_named(part)))


def repository(url: str) -> list[str]:
    """Owner and name, from any form of a repository's address."""
    return re.split("[:/]", re.sub(r"(\.git)?/*$", "", url.lower()))[-2:]


def same_repository(name: str) -> bool:
    if re.search(r"[{$]|^:owner", name):
        return True
    return repository(git("remote", "get-url", "origin")) == repository(name)


def branch_name(ref: str) -> str:
    return re.sub(r"^\+?((refs/)?heads/)?", "", ref)


def ask_which() -> Verdict:
    return Verdict("ask", "It cannot read which pull request this merges. Is it reviewed?")


def refuse_direct() -> Verdict:
    return Verdict("deny", f"{DIRECT}.")


def push_alone() -> Verdict:
    return Verdict("deny", "Push in a command of its own: the owner has to confirm the skip.")


def merge_alone() -> Verdict:
    return Verdict("deny", "Merge in a command of its own, to let what was pushed be read.")


def confirm(skips: set[str]) -> Verdict | None:
    if not skips:
        return None
    return Verdict("ask", "\n".join(["Did you, the owner, allow this?", *sorted(skips)]))


# -- pushes --


@dataclass
class Push:
    remote: str
    pairs: list[tuple[str, str]] = field(default_factory=list)  # source ("" deletes), branch
    forced: bool = False


def pushed(args: list[str], change: Change) -> Push:
    """What the arguments of `git push` say."""
    words, flags, rest = [], set(), iter(args)
    for arg in rest:
        if arg in ("-o", "--push-option", "--receive-pack", "--exec", "--repo"):
            next(rest, None)
        elif arg.startswith("-"):
            flags.add(arg)
        else:
            words.append(arg)
    push, specs = Push(words[0] if words else "origin"), words[1:]
    if flags & {"-n", "--dry-run"}:
        return push
    push.forced = "--mirror" in flags or any(
        re.match(r"--force|-[a-np-z]*f", flag) for flag in flags
    )
    if flags & {"-d", "--delete"}:
        specs = [f":{spec}" for spec in specs]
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
    for spec in specs:
        push.forced = push.forced or spec.startswith("+")
        source, colon, target = spec.lstrip("+").partition(":")
        variable = "$" in source or "`" in source
        if not target:
            target = here if variable or source in ("HEAD", "@") else source
        target = branch_name(target)
        if source in ("HEAD", "@") or (variable and target not in INTEGRATION):
            source = change.tip
        if target or not colon:
            push.pairs.append((source, target))
    return push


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


def unread_push(part: Part, args: list[str]) -> Verdict | None:
    """Ask about a push whose text leaves open whether it goes to an integration branch."""
    for arg in args:
        target = arg.partition(":")[2] if ":" in arg else arg
        name = branch_name(target)
        fits = any(fnmatch.fnmatchcase(branch, name) for branch in INTEGRATION)
        several = "*" in name or arg in (":", "+:")  # the last: every branch that both sides have
        unclear = (fits and part.folder is None) or (several and (fits or not name))
        if unclear or part.may_be_integration(target):
            return Verdict("ask", f"It cannot read what `git push ... {arg}` does. Is it right?")
    return None


def judge_push(part: Part, args: list[str], change: Change, before: Before) -> Verdict | None:
    push = pushed(args, change)
    remote = known_remote(push.remote)
    if remote is None:
        return None
    for source, branch in push.pairs:
        if branch not in INTEGRATION:
            continue
        if not resolve(f"refs/remotes/{remote}/{branch}"):
            try:
                spec = f"+refs/heads/{branch}:refs/remotes/{remote}/{branch}"
                git("fetch", "--quiet", "--no-tags", remote, spec)
            except GitError:
                if not git("ls-remote", "--heads", remote, branch):
                    continue  # the branch is new
                raise
        if push.forced or not source:
            return Verdict("deny", f"{branch} is never deleted or pushed with force.")
        if before.commits:
            return Verdict("deny", f"Push to {branch} in a command of its own, to let it be read.")
        if not resolve(source):
            return Verdict("deny", f"Write out what goes to {branch}: {source} cannot be read.")
        problems = read_range(source, integration(remote)).missing("pr", *REVIEWS)
        if problems:
            return Verdict("deny", "\n".join(["Not pushed:", *problems, HOW]))
    if push.pairs and before.skip:
        return push_alone()
    skips = set()
    if push.pairs:  # the lines that the remote does not have yet
        sources = [source for source, _ in push.pairs if source]
        for at, source in enumerate(sources):
            if source == change.branch or not resolve(source):  # the command makes or moves it
                sources[at] = change.tip
        new = ("log", "--ignore-missing", "--format=%B%x00", *dict.fromkeys(sources))
        landed = [f"--remotes=*/{branch}" for branch in INTEGRATION]  # on any remote
        new = (*new, *change.brought, "--not", f"--remotes={remote}", *landed, "--")
        skips = skips_of(git(*new).split("\0")) if sources else skips
    return confirm(skips) or unread_push(part, args)


def follow(args: list[str], change: Change) -> None:
    """Note what a git command other than a push changes for a push after it."""
    words = [a for a in args[1:] if a == "-" or not a.startswith("-")]
    flags = {a for a in args[1:] if a.startswith("-")}
    if args[0] in ("merge", "cherry-pick", "rebase", "reset"):
        change.brought += words
    if args[0] not in ("switch", "checkout") or not words:
        return
    new = flags & {"-b", "-B", "-c", "-C", "--create", "--force-create", "--orphan"}
    files = flags & {"-p", "--patch", "--ours", "--theirs"} or "--" in args[:-1]
    if not new and (files or len(words) > 1):
        return  # it takes files from the other branch, and stays
    here, name = change.branch or git("branch", "--show-current"), words[0]
    if new:
        change.branch, change.tip = name, words[1] if len(words) > 1 else change.tip
    else:
        if any(re.match("-t$|--track", flag) for flag in flags):
            name = name.partition("/")[2]
        if name == "-":
            name = change.before or git("rev-parse", "--abbrev-ref", "@{-1}")
        remotes = git("for-each-ref", "--format=%(refname)", f"refs/remotes/*/{name}").split()
        if resolve(f"refs/heads/{name}"):
            change.branch = change.tip = name
        elif remotes:
            change.branch, change.tip = name, remotes[0]
        else:
            return  # a file, or a commit
    change.before = here


@functools.cache
def clone_of(folder: str) -> str:
    """What tells two clones, or two worktrees, apart."""
    try:
        return git("-C", folder, "rev-parse", "--absolute-git-dir")
    except GitError:
        return folder


def judge_git(part: Part, before: Before) -> Verdict | None:
    args = [part.value(word) for word in part.words[1:]]
    while args and args[0].startswith("-"):
        if args[0] == "-C" and len(args) > 1:
            part.folder = shell().resolve(args[1], part.folder, part.env)
        args = args[2:] if args[0] in ("-C", "-c", "--git-dir", "--work-tree") else args[1:]
    if not args:
        return None
    if part.folder is None or not os.path.isdir(part.folder):
        part.folder = None
    if args[0] == "push":
        before.pushed = True
    else:
        before.commits = True
        before.skip |= args[0] in ("commit", "merge", "am") and may_skip(part)
    if part.folder is None:
        if args[0] != "push":
            return None
        return push_alone() if before.skip else unread_push(part, args[1:])
    change = before.clones.setdefault(clone_of(part.folder), Change())
    os.chdir(part.folder)
    if args[0] == "push":
        return judge_push(part, args[1:], change, before)
    with contextlib.suppress(GitError):  # not a clone, for one; what follows says so
        follow(args, change)
    return None


# -- merges --


def judge_merge(
    target: str, squash: bool, message: str | None, sure: bool = True
) -> Verdict | None:
    """`target` is a number, a branch, or empty for the branch that is checked out; `message` is
    None when GitHub writes its own, which keeps the messages of the commits; without `sure` it is
    a guess."""
    known, head = integration("origin"), f"refs/review-gate/{uuid.uuid4().hex}"
    target = target or git("branch", "--show-current")
    specs = [f"+refs/heads/{ref.rpartition('/')[2]}:{ref}" for ref in known]
    source = f"refs/pull/{target}/head" if target.isdigit() else f"refs/heads/{target}"
    specs.append(f"+{source}:{head}")
    try:
        git("fetch", "--quiet", "--no-tags", "origin", *specs)
        found = read_range(head, known)
        problems = found.missing(*REVIEWS)
    finally:
        with contextlib.suppress(GitError):
            git("update-ref", "-d", head)
    if problems:
        return Verdict("deny", "\n".join(["Not merged:", *problems, HOW]))
    if found.own and squash and message is not None:
        kept = Records()
        kept.read("", unquote(message))
        lost = [f"Review-{key}" for key, review in KEYS.items() if review not in kept.done]
        if lost:
            what = f"the squash message drops {', '.join(lost)}"
            if not sure or "$" in message or "`" in message:
                return Verdict("ask", f"It looks as if {what}. Does it keep the Review lines?")
            return Verdict("deny", f"Not merged: {what}. Copy the lines.")
    return None


class Options(argparse.ArgumentParser):
    def error(self, message: str) -> None:
        raise ValueError(message)


def options(*flags: str, **values: str) -> Options:
    parser = Options(add_help=False, allow_abbrev=False)
    parser.add_argument("words", nargs="*", default=[])
    for names in flags:
        parser.add_argument(*names.split(), action="store_true")
    for name, names in values.items():
        parser.add_argument(*names.split(), dest=name)
    return parser


PR_MERGE = options(
    *("-h --help", "--disable-auto", "-s --squash", "-m --merge", "-r --rebase"),
    *("-d --delete-branch", "--auto", "--admin"),
    repo="-R --repo",
    body="-b --body",
    file="-F --body-file",
    other="-t --subject -A --author-email --match-head-commit",
)
API = options(
    *("-i --include", "--paginate", "--silent", "--slurp", "--verbose"),
    method="-X --method",
    input="--input",
    other="-H --header -q --jq -t --template -p --preview --cache --hostname",
)
API.add_argument("-f", "--raw-field", dest="raw", action="append", default=[])
API.add_argument("-F", "--field", dest="typed", action="append", default=[])


def judge_gh(part: Part, before: Before) -> Verdict | None:
    words = part.words[1:]
    if "api" in words[:1]:
        return judge_api(part, API.parse_known_intermixed_args(words[1:])[0], before)
    if "pr" not in words or "merge" not in words:
        return None
    given, unknown = PR_MERGE.parse_known_intermixed_args(words)
    if given.words[:2] != ["pr", "merge"] or given.help or given.disable_auto:
        return None
    if unknown:  # some versions of Python lose the words after an unknown option
        return ask_which()
    repo = part.value(given.repo or part.env.get("GH_REPO") or "")
    target = part.value(given.words[2]) if len(given.words) > 2 else ""
    url = re.search(r"([\w.-]+/[\w.-]+)/pull/(\d+)", target)
    if url:
        repo, target = url[1], url[2]
    message, sure = given.body, True
    if given.file is not None:
        message = part.read(given.file)
        if message is None:  # the command may be what writes it
            message, sure = part.command, False
    if repo and not same_repository(repo):
        return None
    if before.pushed:
        return merge_alone()
    return judge_merge(target, given.squash, message, sure)


def judge_api(part: Part, given: argparse.Namespace, before: Before) -> Verdict | None:
    """Writes through `gh api` that merge a pull request or change a branch."""
    fields = dict(f.partition("=")[::2] for f in given.raw)
    for name, _, value in (f.partition("=") for f in given.typed):
        fields[name] = (value.startswith("@") and part.read(value[1:])) or value
    text = part.read(given.input) if given.input is not None else ""
    unread = text is None
    text = part.command if unread else text  # a here-document, perhaps
    for name, value in re.findall(r'\b(\w+)"?\s*:\s*"((?:[^"\\]|\\.)*)"', text):
        fields.setdefault(name, value)
    method = (given.method or ("POST" if fields or text else "GET")).upper()
    paths = [part.value(word) for word in given.words]
    path = next(
        (p for p in paths if "repos/" in p or p.strip("/") == "graphql"), "".join(paths[:1])
    )
    if path.strip("/") == "graphql":
        query = fields.get("query", "")
        hidden = query.startswith("@") and f"query={query}" in given.typed  # not there yet
        if hidden or re.search("mergePullRequest|enablePullRequestAutoMerge", f"{fields} {text}"):
            return ask_which()
        return None
    url = re.search(r"\brepos/(.+?)/(pulls|merges|contents|git)\b/?([^?]*)", path)
    if method in ("GET", "HEAD"):
        return None
    if not url:
        if method != "DELETE" and re.search(r"\$.*/(auto_)?merge$", path):
            return ask_which()
        return None
    repo, kind, rest = url.groups()
    if kind == "pulls":
        merge = re.fullmatch(r"([^/]+)/(merge|ccr/auto_merge)", rest)
        if not merge or method == "DELETE" or not same_repository(repo):
            return None
        if before.pushed:
            return merge_alone()
        squash = fields.get("merge_method") == "squash"
        return judge_merge(merge[1], squash, fields.get("commit_message"))
    verdict = None
    if kind == "git":
        branch = branch_name(rest) if rest.startswith("refs/heads/") else None
    else:
        key = "base" if kind == "merges" else "branch"
        if unread and key not in fields:
            return Verdict("ask", f"It cannot read which branch {given.input} names.")
        branch = branch_name(part.value(fields.get(key, INTEGRATION[0])))
        texts = [unquote(value) for value in fields.values()]
        if re.search("[$`]|^@", fields.get("message", fields.get("commit_message", ""))):
            # one of them has what the message stands for
            texts += [unquote(part.command), *files_named(part)]
        verdict = confirm(skips_of(texts))
    if branch in INTEGRATION:
        verdict = refuse_direct()
    elif branch and part.may_be_integration(branch):
        verdict = Verdict("ask", f"It cannot read which branch {branch} is. Is it right?")
    return verdict if verdict and same_repository(repo) else None


# -- what Claude Code hands over --


def judge_command(command: str, cwd: str) -> Verdict | None:
    """The first refusal of the command's parts, or else the first question."""
    parts: list[Part] = []
    shell().walk(
        command,
        cwd,
        lambda words, at, env, own: parts.append(Part(words, at, {**env, **own}, command)),
        opaque=lambda folder, what: None,
    )
    question, before = None, Before()
    for part in parts:
        try:
            verdict = judge_part(part, before)
        except ShallowError as error:
            verdict = mend(error)
        except Exception as error:  # a push, a merge or a write, or it would not get that far
            verdict = ask_about(error)
        if verdict and verdict.decision == "deny":
            return verdict
        question = question or verdict
    return question


def judge_part(part: Part, before: Before) -> Verdict | None:
    program = os.path.basename(part.words[0])
    if program == "git":
        return judge_git(part, before)
    if program == "gh":
        os.chdir(part.folder if part.folder and os.path.isdir(part.folder) else "/")
        return judge_gh(part, before)
    return None


def mend(error: ShallowError) -> Verdict:  # the session can do that itself
    return Verdict("deny", f"{error}, then try again.")


def ask_about(error: Exception) -> Verdict:
    return Verdict("ask", f"It could not read this push or merge, so look yourself: {error}")


WRITES = r"mcp__.*__(push_files|create_or_update_file|delete_file)"
MERGES = r"mcp__.*__(merge_pull_request|enable_pr_auto_merge)"


def judge(tool: str, given: dict, cwd: str) -> Verdict | None:
    if tool == "Bash":
        return judge_command(str(given.get("command", "")), cwd)
    if not re.fullmatch(f"{WRITES}|{MERGES}", tool):
        return None
    os.chdir(cwd)
    repo = f"{given.get('owner')}/{given.get('repo')}"
    if re.fullmatch(WRITES, tool):
        direct = branch_name(given.get("branch", INTEGRATION[0])) in INTEGRATION
        skips = skips_of([str(given.get("message", ""))])
        verdict = refuse_direct() if direct else confirm(skips)
        return verdict if verdict and same_repository(repo) else None
    if not same_repository(repo):
        return None
    number = str(given.get("pullNumber") or given.get("pull_number") or "")
    squash = str(given.get("merge_method") or given.get("mergeMethod") or "").lower()
    message = given.get("commit_message") or given.get("commitBody")
    return judge_merge(number, squash == "squash", message)


def hook() -> int:
    Limits.end = time.monotonic() + 45  # the settings allow 60
    event = json.load(sys.stdin)
    tool, given = event.get("tool_name", ""), event.get("tool_input") or {}
    try:
        verdict = judge(tool, given, event.get("cwd") or os.getcwd())
    except ShallowError as error:
        verdict = mend(error)
    except Exception as error:
        if tool == "Bash" and not RISKY.search(str(given.get("command", ""))):
            return 0
        verdict = ask_about(error)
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
