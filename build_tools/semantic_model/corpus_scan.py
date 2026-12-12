"""A textual scan of the .spy corpus for the three-designs card (owner question, 2026-12-12): bare walruses
on a name nothing visible binds, binder targets that reuse a visible name, and reads of a binder target after
its block.

Heuristic: indentation scopes, no parser. Strings and comments are blanked; a statement spans its open
brackets; a scope is a def, a class body or a block; a module variable (any module-level assignment or
declaration) is visible everywhere; a class body's names are not visible in its methods. A one-line block
body (`for x in y: f(x)`) and `case` captures are not scanned.

    python3 -m build_tools.semantic_model.corpus_scan    # prints the counts
"""

import re
from pathlib import Path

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


def scan(path: Path):
    lines = clean(path.read_text(errors="replace"))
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


def main(roots):
    tot = {}
    files = 0
    for root in roots:
        for p in sorted(Path(root).rglob("*.spy")):
            files += 1
            r = scan(p)
            for k, v in r.items():
                if isinstance(v, list):
                    tot.setdefault(k, []).extend(v)
                else:
                    tot[k] = tot.get(k, 0) + v
    return files, tot


ROOTS = {
    "stdlib": ("src/Sharpy.Stdlib/spy",),
    "fixtures": (
        "src/Sharpy.Compiler.Tests/Integration/TestFixtures",
        "src/Sharpy.Compiler.Tests/Conformance",
    ),
}


def corpus(repo: Path) -> dict:
    """{corpus: {"files": n, key: count or list of "path:line:name"}} over ROOTS."""
    out = {}
    for name, roots in ROOTS.items():
        files, tot = main([repo / r for r in roots])
        out[name] = {"files": files, **tot}
    return out


if __name__ == "__main__":
    for name, r in corpus(Path(__file__).resolve().parents[2]).items():
        print(name, {k: (len(v) if isinstance(v, list) else v) for k, v in r.items()})
