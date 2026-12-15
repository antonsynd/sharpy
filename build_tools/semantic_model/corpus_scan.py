"""A textual scan of the .spy corpus for the three-designs card (owner question, 2026-12-12): bare walruses
on a name nothing visible binds, binder targets that reuse a visible name, and reads of a binder target after
its block.

Heuristic: indentation scopes, no parser. Strings and comments are blanked; a statement spans its open
brackets; a scope is a def, a class body or a block; a module variable (any module-level assignment or
declaration) is visible everywhere; a class body's names are not visible in its methods. A one-line block
body (`for x in y: f(x)`) and `case` captures are not scanned.

    python3 -m build_tools.semantic_model.corpus_scan    # prints the counts
"""

import functools
import re
import subprocess
from pathlib import Path
from typing import Dict, List, Optional

# The corpus the review page's scans count: the .spy sources at this commit of `dev`, read from git, so the
# counts are a dated record that no later fixture change moves (and no CI path filter has to watch). The
# working tree is read only where `at` is None. Re-pinned by hand, with the page's numbers re-derived.
CORPUS_AT = "73ac98cf28c9f4a5a783c1a23ac65f7924040ddc"  # dev, 2026-12-11 (#2857)
REPO = Path(__file__).resolve().parents[2]


class Snapshot:
    """The repository's files at a commit (`at`), or in the working tree (None)."""

    def __init__(self, repo: Path = REPO, at: Optional[str] = CORPUS_AT):
        self.repo, self.at = Path(repo), at
        self._listing: Optional[List[str]] = None
        self._text: Dict[str, str] = {}

    def _git(self, *args: str, data: Optional[bytes] = None) -> bytes:
        return subprocess.run(["git", *args], cwd=self.repo, input=data, capture_output=True, check=True).stdout

    def listing(self) -> List[str]:
        """Every file at `at` (git mode only)."""
        if self._listing is None:
            self._listing = sorted(self._git("ls-tree", "-r", "--name-only", self.at).decode().split("\n")[:-1])
            self._listed = set(self._listing)
        return self._listing

    def files(self, root: str, suffix: str = ".spy") -> List[str]:
        """The files under `root` (repo-relative) ending in `suffix`, sorted."""
        if self.at is None:
            return sorted(str(p.relative_to(self.repo)) for p in (self.repo / root).rglob("*" + suffix))
        prefix = root.rstrip("/") + "/"
        return [f for f in self.listing() if f.startswith(prefix) and f.endswith(suffix)]

    def exists(self, path: str) -> bool:
        if self.at is None:
            return (self.repo / path).is_file()
        self.listing()
        return path in self._listed

    def text(self, path: str) -> str:
        if path not in self._text:
            if self.at is None:
                self._text[path] = (self.repo / path).read_text(encoding="utf-8", errors="replace")
            elif path.endswith(".spy"):  # the first .spy read brings every .spy at the commit, in one batch
                self.preload([f for f in self.listing() if f.endswith(".spy")])
            else:
                self._text[path] = self._git("show", f"{self.at}:{path}").decode("utf-8", errors="replace")
        return self._text[path]

    def preload(self, paths: List[str]) -> None:
        """Read `paths` in one `git cat-file --batch` (thousands of `git show` would take a minute)."""
        todo = [p for p in paths if p not in self._text]
        if self.at is None or not todo:
            return
        out = self._git("cat-file", "--batch", data="".join(f"{self.at}:{p}\n" for p in todo).encode())
        i = 0
        for path in todo:
            header_end = out.index(b"\n", i)
            size = int(out[i:header_end].split()[2])
            self._text[path] = out[header_end + 1 : header_end + 1 + size].decode("utf-8", errors="replace")
            i = header_end + 1 + size + 1


@functools.lru_cache(maxsize=None)
def snapshot(at: Optional[str] = CORPUS_AT) -> Snapshot:
    """One Snapshot per commit for the process: the corpus is read once however many scans read it."""
    return Snapshot(REPO, at)

KW = {
    "False",
    "None",
    "True",
    "and",
    "as",
    "assert",
    "async",
    "await",
    "break",
    "class",
    "const",
    "continue",
    "def",
    "del",
    "elif",
    "else",
    "except",
    "finally",
    "for",
    "from",
    "global",
    "if",
    "import",
    "in",
    "is",
    "lambda",
    "let",
    "nonlocal",
    "not",
    "or",
    "pass",
    "raise",
    "return",
    "try",
    "var",
    "while",
    "with",
    "yield",
    "match",
    "case",
    "struct",
    "interface",
    "enum",
    "print",
    "self",
}
STR = re.compile(
    r'''(?s)[rbfRBF]{0,2}("""|\'\'\').*?\1|[rbfRBF]{0,2}"(?:\\.|[^"\\\n])*"|[rbfRBF]{0,2}'(?:\\.|[^'\\\n])*\''''
)
NAME = r"[A-Za-z_]\w*"


def clean(src: str) -> list:
    src = STR.sub(lambda m: '""' + "\n" * m.group(0).count("\n"), src)
    return [re.sub(r"#.*", "", l).rstrip() for l in src.split("\n")]


def logical(lines):
    """Join lines inside open brackets: (indent, text, first line no)."""
    out, buf, depth, start = [], "", 0, 0
    for i, l in enumerate(lines):
        if not buf:
            if not l.strip():
                continue
            start = i
        buf += (" " if buf else "") + (l if not buf else l.strip())
        depth += sum(l.count(c) for c in "([{") - sum(l.count(c) for c in ")]}")
        if depth <= 0 and not l.endswith("\\"):
            ind = len(buf) - len(buf.lstrip())
            out.append((ind, buf.strip(), start + 1))
            buf, depth = "", 0
    return out


def targets(t: str):
    return [n for n in re.findall(NAME, t) if n not in KW]


def binds(stmt: str):
    """Names a simple statement binds (not binders): declarations and assignments."""
    m = re.match(rf"(?:@\w+\s+)*(?:let|var|const)\s+({NAME})", stmt)
    if m:
        return [m.group(1)]
    m = re.match(rf"({NAME})\s*:\s*[^=]", stmt)
    if m and m.group(1) not in KW and not stmt.endswith(":"):
        return [m.group(1)]
    m = re.match(
        rf"((?:{NAME}\s*,\s*)*{NAME})\s*(?:[-+*/%&|^@]|//|\*\*|<<|>>)?=(?!=)", stmt
    )
    if m:
        return targets(m.group(1))
    return []


def scan(path: Path, text: Optional[str] = None):
    lines = clean(path.read_text(errors="replace") if text is None else text)
    stmts = logical(lines)
    modvars = set()
    for ind, s, _ in stmts:
        if ind == 0 and not s.startswith(
            (
                "def ",
                "class ",
                "import ",
                "from ",
                "@",
                "struct ",
                "interface ",
                "enum ",
            )
        ):
            modvars.update(binds(s))
            m = re.match(r"for\s+(.+?)\s+in\s", s)
            if m:
                modvars.update(targets(m.group(1)))
    # scope stack: dict(indent, kind, names, binder_names, fn)
    res = {
        "walrus_new": [],
        "walrus_all": 0,
        "for_reuse": [],
        "for_all": 0,
        "binder_reuse": [],
        "binder_all": 0,
        "comp_reuse": [],
        "comp_all": 0,
        "read_after": [],
        "read_after_reused": [],
    }
    serial = iter(range(1, 10**9))
    stack = [
        {"indent": -1, "kind": "module", "names": set(modvars), "body": None, "sid": 0}
    ]
    ended = []  # (fn scope id, name, reused, line) binder targets whose block ended
    pending = None  # a block opener's scope to push for the next deeper line

    def visible(name):
        for sc in reversed(stack):
            if sc["kind"] == "class" and sc is not stack[-1]:
                continue
            if name in sc["names"]:
                return sc["kind"]
        return None

    def fn_scope():
        for sc in reversed(stack):
            if sc["kind"] in ("def", "module", "class"):
                return sc
        return stack[0]

    for ind, s, ln in stmts:
        if pending is not None:
            if ind > pending["opener"]:
                pending["indent"] = ind
                pending["sid"] = next(serial)
                stack.append(pending)
            pending = None
        while len(stack) > 1 and ind < stack[-1]["indent"]:
            sc = stack.pop()
            if sc["kind"] in ("def", "class"):
                ended[:] = [e for e in ended if e[0] != sc["sid"]]
            for n, reused in sc.get("binders", []):
                ended.append((fn_scope()["sid"], n, reused, sc["line"]))
        # reads of a binder target after its block, in the same function
        fid = fn_scope()["sid"]
        words = set(re.findall(rf"(?<![\w.])({NAME})", s))
        comp_targets = set()
        for cm in re.finditer(rf"\bfor\s+({NAME}(?:\s*,\s*{NAME})*)\s+in\b", s):
            comp_targets.update(targets(cm.group(1)))
        for lm in re.finditer(r"\blambda\b([^:]*):", s):
            comp_targets.update(targets(lm.group(1)))
        b_here = set(binds(s))
        fm = re.match(r"(?:async\s+)?for\s+(.+?)\s+in\s", s)
        if fm:
            b_here.update(targets(fm.group(1)))
        if re.match(r"(with|except|async with)\b", s):
            b_here.update(re.findall(rf"\bas\s+({NAME})", s))
        for e in list(ended):
            fsid, n, _reused, _line = e
            if fsid == fid and n in comp_targets:
                ended.remove(e)
            elif fsid == fid and n in words and n not in b_here:
                if not visible(n):
                    res["read_after"].append(f"{path}:{ln}:{n}")
                else:
                    res["read_after_reused"].append(f"{path}:{ln}:{n}")
                ended.remove(e)
            elif fsid == fid and n in b_here:
                ended.remove(e)
        # walruses
        for m in re.finditer(rf"(?<![.\w])({NAME})\s*:=", s):
            n = m.group(1)
            res["walrus_all"] += 1
            if not visible(n):
                res["walrus_new"].append(f"{path}:{ln}:{n}")
            fn_scope()["names"].add(n)
        # comprehension targets
        for m in re.finditer(
            rf"(?<=[^\s])\s+for\s+({NAME}(?:\s*,\s*{NAME})*)\s+in\s",
            " " + s if not s.startswith("for ") else s[4:],
        ):
            res["comp_all"] += 1
            if any(visible(n) for n in targets(m.group(1))):
                res["comp_reuse"].append(f"{path}:{ln}:{m.group(1)}")
        opener = s.endswith(":") and re.match(
            r"(def|class|struct|interface|enum|if|elif|else|for|async|while|try|except|finally|with|match|case)\b",
            s,
        )
        if s.startswith(("def ", "async def ")):
            m = re.match(rf"(?:async\s+)?def\s+({NAME})[^(]*\((.*)\)", s)
            params = set()
            if m:
                stack[-1]["names"].add(m.group(1))
                for p in re.split(r",(?![^\[]*\])", m.group(2)):
                    pm = re.match(rf"\s*\**({NAME})", p)
                    if pm:
                        params.add(pm.group(1))
            pending = {"opener": ind, "kind": "def", "names": params, "line": ln}
            continue
        if re.match(r"(class|struct|interface|enum)\b", s) and s.endswith(":"):
            pending = {"opener": ind, "kind": "class", "names": set(), "line": ln}
            continue
        binders = []
        m = re.match(r"(?:async\s+)?for\s+(.+?)\s+in\s", s)
        if m:
            binders = targets(m.group(1))
            res["for_all"] += 1
            if any(visible(n) for n in binders):
                res["for_reuse"].append(
                    f"{path}:{ln}:{','.join(n for n in binders if visible(n))}:{visible(binders[0])}"
                )
        for m in re.finditer(
            rf"\bas\s+({NAME})", s if re.match(r"(with|except|async with)\b", s) else ""
        ):
            binders.append(m.group(1))
            res["binder_all"] += 1
            if visible(m.group(1)):
                res["binder_reuse"].append(f"{path}:{ln}:{m.group(1)}")
        if opener:
            reused = {n: bool(visible(n)) for n in binders}
            pending = {
                "opener": ind,
                "kind": "block",
                "names": set(binders),
                "line": ln,
                "binders": [(n, reused[n]) for n in binders],
            }
            # a one-line block body (`for x in y: f(x)`) is not handled: rare
            continue
        stack[-1]["names"].update(b_here) if stack[-1]["kind"] != "module" else None
    return res


ROOTS = {
    "stdlib": ("src/Sharpy.Stdlib/spy",),
    "fixtures": (
        "src/Sharpy.Compiler.Tests/Integration/TestFixtures",
        "src/Sharpy.Compiler.Tests/Conformance",
    ),
}


@functools.lru_cache(maxsize=None)
def corpus(at: Optional[str] = CORPUS_AT) -> dict:
    """{corpus: {"files": n, key: count or list of "path:line:name"}} over ROOTS, at `at` (Snapshot)."""
    snap = snapshot(at)
    out = {}
    for name, roots in ROOTS.items():
        paths = [f for r in roots for f in snap.files(r)]
        snap.preload(paths)
        tot: dict = {}
        for path in paths:
            for k, v in scan(snap.repo / path, snap.text(path)).items():
                if isinstance(v, list):
                    tot.setdefault(k, []).extend(v)
                else:
                    tot[k] = tot.get(k, 0) + v
        out[name] = {"files": len(paths), **tot}
    return out


if __name__ == "__main__":
    for name, r in corpus().items():
        print(name, {k: (len(v) if isinstance(v, list) else v) for k, v in r.items()})


# ---- where a new-name walrus sits, and where its name is read (owner question, 2026-12-13) -----------------
# For each bare walrus on a name nothing visible binds (scan()'s `walrus_new`): the construct whose header or
# expression holds it, whether it is a short-circuit or conditional operand there, and where the name is read.
# Same heuristic as scan(): logical statements and indentation, no parser.
HEADERS = ("if", "elif", "while", "case")
POSITIONS = ("if", "elif", "while", "case", "comprehension", "lambda", "statement")
READS = ("same", "own", "earlier", "later-arm", "after")


def _enclosing_bracket(s: str, at: int):
    """(open, close) offsets of the innermost bracket around offset `at`, or None."""
    depth, opens = 0, []
    for i, ch in enumerate(s):
        if i == at:
            break
        if ch in "([{":
            opens.append(i)
        elif ch in ")]}" and opens:
            opens.pop()
    if not opens:
        return None
    start = opens[-1]
    depth = 0
    for j in range(start, len(s)):
        if s[j] in "([{":
            depth += 1
        elif s[j] in ")]}":
            depth -= 1
            if depth == 0:
                return start, j
    return start, len(s)


def _operand(s: str, at: int, lo: int) -> str:
    """How the walrus at `at` is evaluated within s[lo:]: "or" / "and" (a right operand of a short-circuit
    operator, at its own bracket depth or an enclosing one), "not", "ternary" (a branch of a conditional
    expression), or "" (always evaluated)."""
    found = ""
    depth = 0
    levels = []  # per offset: depth
    for i in range(lo, at):
        ch = s[i]
        if ch in "([{":
            depth += 1
        elif ch in ")]}":
            depth -= 1
        levels.append(depth)
    # walk back from the walrus: a token at a depth <= the walrus's own counts (it is in an enclosing group)
    own = depth
    for m in re.finditer(r"\b(and|or|not|else)\b", s[lo:at]):
        d = levels[m.start()] if m.start() < len(levels) else own
        if d <= own and all(levels[k] >= d for k in range(m.start(), len(levels))):
            word = m.group(1)
            found = {"else": "ternary"}.get(word, word)
    # the value before a conditional expression's `if`: evaluated only when its test holds
    depth = own
    for i in range(at, len(s)):
        ch = s[i]
        if ch in "([{":
            depth += 1
        elif ch in ")]}":
            depth -= 1
        elif depth < own and re.match(r"\bif\b", s[i:]) and re.search(r"\belse\b", s[i:]) and s[i - 1] == " ":
            return found or "ternary"
        if depth < own - 1 or (depth < own and ch == ":" and i == len(s) - 1):
            break
    return found


def walrus_sites(path: Path, text: Optional[str] = None):
    """[(line, name, position, operand, reads)] for each new-name walrus in `path`; reads is a set of READS."""
    text = path.read_text(errors="replace") if text is None else text
    lines = clean(text)
    stmts = logical(lines)
    news = {(int(x.rsplit(":", 2)[1]), x.rsplit(":", 2)[2]) for x in scan(path, text)["walrus_new"]}
    out = []
    for k, (ind, s, ln) in enumerate(stmts):
        for m in re.finditer(rf"(?<![.\w])({NAME})\s*:=", s):
            n = m.group(1)
            if (ln, n) not in news:
                continue
            head = s.split(None, 1)[0] if s.split() else ""
            br = _enclosing_bracket(s, m.start())
            lam = re.search(r"\blambda\b[^:]*:", s[: m.start()])
            in_comp = br is not None and re.search(r"\bfor\b.+\bin\b", s[br[0] : br[1]]) is not None
            if in_comp:
                position = "comprehension"
            elif lam:
                position = "lambda"
            elif head in HEADERS and s.endswith(":"):
                position = head
            else:
                position = "statement"
            lo = len(head) if position in HEADERS else 0
            operand = _operand(s, m.start(), lo)
            word = re.compile(rf"(?<![.\w]){n}\b(?!\s*:=)")
            reads = set()
            rest = s[m.end() :]
            if position == "comprehension":
                inside = s[m.end() : br[1]]
                outside = s[br[1] :]
                if word.search(inside):
                    reads.add("same")
                if word.search(outside):
                    reads.add("after")
            elif word.search(rest if position not in HEADERS else rest.rsplit(":", 1)[0]):
                reads.add("same")
            # the enclosing function's extent
            fn_ind = next((i2 for i2, s2, _ in reversed(stmts[:k]) if i2 < ind and s2.startswith(("def ", "async def "))), -1)
            arm = "own" if position in HEADERS else None
            # earlier arms of the same if (for an elif)
            if position == "elif":
                j = k - 1
                while j >= 0 and stmts[j][0] >= ind:
                    if stmts[j][0] > ind and word.search(stmts[j][1]):
                        reads.add("earlier")
                    if stmts[j][0] == ind and stmts[j][1].startswith("if "):
                        break
                    j -= 1
            for ind2, s2, _ in stmts[k + 1 :]:
                if ind2 <= fn_ind:
                    break
                if position in HEADERS:
                    if ind2 == ind and re.match(r"(elif|else)\b", s2) and position in ("if", "elif") and arm != "after":
                        arm = "later-arm"
                        if word.search(s2):
                            reads.add("later-arm")
                        continue
                    if ind2 == ind and s2.startswith("else") and position == "while" and arm != "after":
                        arm = "later-arm"
                        continue
                    if ind2 == ind and position == "case" and s2.startswith("case "):
                        arm = "later-arm"
                        continue
                    if ind2 < ind or (ind2 == ind and not (position == "case" and s2.startswith("case "))):
                        arm = "after"
                    if word.search(s2):
                        reads.add(arm)
                else:
                    if word.search(s2):
                        reads.add("after")
            out.append((ln, n, position, operand, reads))
    return out


@functools.lru_cache(maxsize=None)
def walrus_positions(at: Optional[str] = CORPUS_AT) -> dict:
    """{corpus: [(path:line:name, position, operand, sorted reads, in an .error fixture)]} over ROOTS, at `at`."""
    snap = snapshot(at)
    out = {}
    for name, roots in ROOTS.items():
        rows = []
        paths = [f for r in roots for f in snap.files(r)]
        snap.preload(paths)
        for rel in paths:
            for ln, n, position, operand, reads in walrus_sites(snap.repo / rel, snap.text(rel)):
                error = snap.exists(rel[: -len(".spy")] + ".error")
                rows.append((f"{rel}:{ln}:{n}", position, operand, tuple(sorted(reads)), error))
        out[name] = rows
    return out
