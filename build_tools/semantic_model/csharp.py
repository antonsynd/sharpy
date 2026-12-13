"""The C# third oracle: each shape's C# twin, written as a C# programmer would write the same program.

    python3 -m build_tools.semantic_model.measure --csharp    # measures the `csharp` key, batched

The twin keeps every name (`x`, `f0`, `C0`, `print("r", x)`) and every value of the Sharpy program,
and spells each construct the way C# spells it: a module variable is a static field of `Program`, a
module function a static method, a nested function a local function, a block a block, a binder the
binder C# has (`foreach (var x ...)`, `catch (ArgumentException x)`, `using (var x = ...)`, `case
var x:`, a lambda parameter for a comprehension's target). It is not what the lowering emits: the
lowering renames (`x_1`) and reorders to keep Sharpy's meaning, where the twin keeps C#'s, so C#'s
own rules (CS0136, CS0841, CS0165, CS1656) show up as observations.

No twin, no vote: a shape whose program has no C# counterpart with the same meaning has no twin,
and `no_twin(c)` says why. Those shapes have no `csharp` observation and take no part in the
agreement classes.

The harness (`csharp/CsOracle.csproj`) compiles every twin with Roslyn in one process and runs the
ones that compile, in a collectible load context, through the serialized dotnet wrapper. An
observation is `runs:<stdout>`, `refused:CS0136|CS0841` (every error code, sorted) or
`raises:<type>`, as ruling_evidence's are.
"""

from __future__ import annotations

import hashlib
import json
import os
import shutil
import subprocess
import tempfile
from pathlib import Path
from typing import Dict, List, Optional, Tuple

from .binding import AFTER, BLOCK_FORMS, WALRUS_HEADERS, Config, split
from .render import MODULE_VALUE, frame_value, member_value, rebound_value, region_value

HERE = Path(__file__).resolve().parent
PROJECT = HERE / "csharp" / "CsOracle.csproj"
REPO = HERE.parents[1]
WRAPPER = REPO / ".claude" / "scripts" / "dotnet-serialized"

# Why a shape has no C# twin, by the construct that has none. Each is a difference of meaning, not
# of spelling: the twin would be a different program.
NO_TWIN = {
    "store": "a bare store declares or assigns by Python's rule; C# spells a declaration (`int x = 1;`) "
    "and an assignment (`x = 1;`) apart, and which one a C# programmer writes is the question under study",
    "walrus": "C# has no expression that declares a local (`(x := 1)`)",
    "declared": "C# has no declaration that names an outer variable (`global x`, `nonlocal x`); a method "
    "or closure writes it directly",
    "let-aug": "C# has no immutable local (`let`); `readonly` is for fields, so `x += 1` on one has no twin",
    "module-object": "the module's `x` is a function or a class; C# names a method group or a type, and "
    "printing one has no shared meaning",
}

# The print helper is Python's `print(tag, value)` for the values these programs print: an int, a
# list of ints, an exception (its message, as str() gives it), and any other object as `<type>`,
# which the agreement classes compare as one value (`normal`).
PRELUDE = """using System;
using System.Collections;
using System.IO;
using System.Linq;

static class Program
{
    static void print(string tag, object v) => Console.WriteLine(tag + " " + show(v));
    static string show(object v) => v switch
    {
        int i => i.ToString(),
        string s => s,
        Exception e => e.Message,
        IEnumerable e => "[" + string.Join(", ", e.Cast<object>().Select(show)) + "]",
        _ => "<" + v.GetType().Name + ">",
    };
"""


def no_twin(c: Config) -> Optional[str]:
    """Why `c` has no C# twin, or None where it has one."""
    if c.use in ("store", "walrus"):
        return NO_TWIN[c.use]
    if c.use in ("global", "nonlocal") or any(f.declared for f in c.frames):
        return NO_TWIN["declared"]
    if c.use == "aug" and any(split(f.binding)[0] == "let" for f in c.frames):
        return NO_TWIN["let-aug"]
    if split(c.module)[0] in ("def", "class"):
        return NO_TWIN["module-object"]
    if any(f.region == "comp-walrus" or f.region in WALRUS_HEADERS or f.form.endswith("-test") for f in c.frames):
        return NO_TWIN["walrus"]
    # Every other shape is a read or an augmented store in a def: no site in a class body or at
    # module level, and a class only at frame 0 (render_cs checks).
    return None


def _ind(lines: List[str], n: int = 1) -> List[str]:
    return ["    " * n + ln for ln in lines]


def _braced(head: str, body: List[str]) -> List[str]:
    return [head, "{"] + _ind(body) + ["}"]


def _block(form: str, body: List[str]) -> List[str]:
    """The C# block a C# programmer writes for each Sharpy block form, its body run exactly once."""
    if form in ("", "if"):
        return _braced("if (true)", body)
    if form == "else":
        return ["if (false)", "{", "}", "else", "{"] + _ind(body) + ["}"]
    if form == "while":
        return _braced("while (true)", body + ["break;"])
    if form == "for":
        return _braced("foreach (var _i in new[] { 0 })", body)
    if form == "try":
        return _braced("try", body) + ["catch (ArgumentException)", "{", "}"]
    if form == "except":
        return _braced("try", ['throw new ArgumentException("v");']) + _braced(
            "catch (ArgumentException)", body
        )
    if form == "finally":
        return ["try", "{", "}"] + _braced("finally", body)
    if form == "match":
        return ["switch (0)", "{", "    case 0:"] + _ind(body + ["break;"], 2) + ["}"]
    if form == "with":
        return _braced('using (var _fh = File.OpenRead("/dev/null"))', body)
    raise ValueError(form)


def _region(region: str, i: int, inner: str = "") -> List[str]:
    """The C# binder (or block declaration) of frame i, as render._region writes the Sharpy one."""
    v = region_value(i)
    body: List[str] = []
    if inner:
        if region == "comp-target":
            return [
                f"var _c = new[] {{ {v} }}.Select(x => new[] {{ {60 + i} }}.Select(x => x).ToList()).ToList();"
            ]
        body = [ln.replace(str(v), str(60 + i)) for ln in _region(inner, i)]
    if region == "for-target":
        return _braced(f"foreach (var x in new[] {{ {v} }})", body)
    if region == "except-as":
        return _braced("try", ['throw new ArgumentException("v");']) + _braced(
            "catch (ArgumentException x)", body
        )
    if region == "with-as":
        return _braced('using (var x = File.OpenRead("/dev/null"))', body)
    if region == "match-capture":
        return (
            [f"switch ({v})", "{", "    case var x:"]
            + _ind(body + ["break;"], 2)
            + ["}"]
        )
    if region == "comp-target":
        return [f"var _c = new[] {{ {v} }}.Select(x => x).ToList();"]
    if region in BLOCK_FORMS:
        return _block(region, [f"int x = {v};"])
    raise ValueError(region)


def _decl(kind: str, value: int, member: bool) -> List[str]:
    kind = split(kind)[0]
    if kind in (
        "var",
        "let",
    ):  # a `let` only where it is read: C# has no immutable local
        return [f"int x = {value};"]
    if kind == "field":
        return [f"public int x = {value};"]
    if kind == "const":
        return [f"{'public ' if member else ''}const int x = {value};"]
    if kind == "static":
        return [f"public static int x = {value};"]
    return []


def _site(use: str) -> List[str]:
    return {"read": ['print("r", x);'], "aug": ["x += 1;", 'print("site", x);']}[use]


def render_cs(c: Config) -> str:
    """The C# twin of `c` (a whole program); only for a shape `no_twin` gives no reason for."""
    reason = no_twin(c)
    if reason:
        raise ValueError(f"{c.key()} has no C# twin: {reason}")
    frames = c.frames
    if not frames or frames[-1].kind == "class" or any(f.kind == "class" for f in frames[1:]):
        raise ValueError(f"{c.key()}: a site in a class body, at module level or under a nested class")

    def inside(i: int) -> List[str]:
        frame = frames[i]
        last = i == len(frames) - 1
        below = frame.binding.endswith(AFTER)
        lines: List[str] = []
        if frame.kind == "class":
            member = _decl(frame.binding, member_value(i), member=True)
            definition, _ = child(i + 1, in_class=True)
            return ([] if below else member) + definition + (member if below else [])
        if (
            frame.kind == "def"
            and split(frame.binding)[0] in ("var", "let")
            and not below
        ):
            lines += _decl(frame.binding, frame_value(i), member=False)
        if frame.region:
            lines += _region(frame.region, i, frame.inner)
        if last:
            lines += _site(c.use)
            if below:
                lines += _decl(frame.binding, frame_value(i), member=False)
        else:
            definition, call = child(i + 1, in_class=False)
            lines += definition
            if below:
                lines += _decl(frame.binding, frame_value(i), member=False)
            if frame.rebound:
                lines += [f"x = {rebound_value(i)};"]
            lines += call
        if frame.kind == "def" and frame.binding != "none":
            lines += [f'print("f{i}", x);']
        return lines

    def child(i: int, in_class: bool) -> Tuple[List[str], List[str]]:
        frame = frames[i]
        if frame.kind == "def":
            param = "int x" if frame.binding == "param" else ""
            args = str(frame_value(i)) if frame.binding == "param" else ""
            if i == 0:
                head = f"static void f{i}({param})"
            elif in_class:
                head = f"public void f{i}({param})"
            else:
                head = f"void f{i}({param})"  # a local function
            return _braced(head, inside(i)), [f"f{i}({args});"]
        if frame.kind == "class":
            return _braced(f"class C{i}", inside(i)), []
        if frame.kind == "block":
            return _block(frame.form, inside(i)), []
        if frame.kind == "lambda":
            return ["Func<int> g = () => x;"], ['print("r", g());']
        if frame.kind == "comp":
            return ["var r = new[] { 0 }.Select(_k => x).ToList();"], ['print("r", r);']
        raise ValueError(frame.kind)

    members: List[str] = []
    module_kind, _ = split(c.module)  # a static member's place does not matter in C#
    if module_kind == "var":
        members += [f"static int x = {MODULE_VALUE};"]
    elif module_kind == "const":
        members += [f"const int x = {MODULE_VALUE};"]
    elif module_kind == "let":  # assign-once with a value known only at run time: C#'s readonly
        members += [f"static readonly int x = {MODULE_VALUE};"]
    calls: List[str] = []
    definition, call = child(0, in_class=False)
    members += definition
    if frames[0].kind == "def":
        calls += call
    else:
        args = str(frame_value(1)) if frames[1].binding == "param" else ""
        calls += [f"new C0().f1({args});"]
    if module_kind in ("var", "const", "let"):
        calls += ['print("mod", x);']
    members += _braced("static void Main()", calls)
    return PRELUDE + "\n".join(_ind(members)) + "\n}\n"


def normal(observation: Optional[str]) -> Optional[str]:
    """An observation as the agreement classes compare it: an object other than an int, a list or an
    exception prints as `<object>` in all three languages (python's repr names its own type)."""
    if observation is None:
        return None
    import re

    return re.sub(r"<[^<>\n]*>", "<object>", observation)


_ORACLE: Optional[Path] = None


def oracle_sources() -> List[str]:
    """CsOracle's sources: every file git tracks, or would track, in its directory (relative paths,
    sorted). A file added there changes the build's digest and is copied with the rest."""
    done = subprocess.run(
        ["git", "ls-files", "--cached", "--others", "--exclude-standard", "--", "."],
        cwd=PROJECT.parent, capture_output=True, text=True, check=True,
    )
    return sorted(set(done.stdout.split()))


def oracle_digest(root: Path, files: List[str]) -> str:
    """The digest of `files` under `root`: each one's relative path and bytes."""
    h = hashlib.sha256()
    for name in files:
        h.update(name.encode() + b"\0" + (root / name).read_bytes() + b"\0")
    return h.hexdigest()[:16]


def oracle() -> Path:
    """CsOracle.dll, built once per version of its sources and reused (by every call in a process, and
    by later processes): the project is copied out of the repository and built there, so no `obj/` lands
    in the tree and the repository's Directory.Build.props (warnings as errors, the git-hash target)
    does not apply to it. The cache is SHARPY_CSORACLE_CACHE, else the system temp directory."""
    global _ORACLE
    if _ORACLE is not None and _ORACLE.is_file():
        return _ORACLE
    sources = oracle_sources()
    digest = oracle_digest(PROJECT.parent, sources)
    root = Path(os.environ.get("SHARPY_CSORACLE_CACHE") or tempfile.gettempdir()) / f"sharpy-csoracle-{digest}"
    dll = root / "bin" / "CsOracle.dll"
    if not dll.is_file():
        work = Path(tempfile.mkdtemp(prefix="sharpy-csoracle-build-"))
        try:
            for name in sources:
                (work / name).parent.mkdir(parents=True, exist_ok=True)
                shutil.copy(PROJECT.parent / name, work / name)
            _dotnet(["build", str(work / PROJECT.name), "-c", "Release", "-o", str(work / "bin"), "--nologo", "-v", "q"])
            root.mkdir(parents=True, exist_ok=True)
            try:
                os.replace(work / "bin", root / "bin")  # the first finished build wins
            except OSError:
                if not dll.is_file():
                    raise
        finally:
            shutil.rmtree(work, ignore_errors=True)
    _ORACLE = dll
    return dll


def measure_csharp(programs: Dict[str, str]) -> Dict[str, str]:
    """Compile and run each program with Roslyn in one process; {key: observation}."""
    built = oracle()
    with tempfile.TemporaryDirectory(prefix="semantic-model-cs-") as tmp:
        src, out = Path(tmp) / "in.json", Path(tmp) / "out.json"
        src.write_text(json.dumps(programs), encoding="utf-8")
        _dotnet(["exec", str(built), str(src), str(out)])
        return json.loads(out.read_text(encoding="utf-8"))


def _dotnet(args: List[str]) -> None:
    done = subprocess.run(
        [str(WRAPPER)] + args, cwd=REPO, capture_output=True, text=True
    )
    if done.returncode != 0:
        raise RuntimeError(
            f"dotnet {' '.join(args[:2])} exited {done.returncode}:\n{(done.stdout + done.stderr)[-2000:]}"
        )


def roslyn_version() -> str:
    text = PROJECT.read_text(encoding="utf-8")
    import re

    return re.search(r'Microsoft\.CodeAnalysis\.CSharp" Version="([^"]+)"', text).group(
        1
    )


# ---- The agreement classes -------------------------------------------------------------------
AGREE = "all three agree"
WITH_CS = "Sharpy = C# != Python"
WITH_PY = "Sharpy = Python != C#"
ALONE = "Sharpy alone"
APART = "all three differ"
CLASSES = (AGREE, WITH_CS, WITH_PY, ALONE, APART)


def same(a: Optional[str], b: Optional[str]) -> bool:
    """Two observations agree: both refused (whatever the codes), both raise, or both run and print
    the same (`normal`). A refusal and a raise do not agree: one is a compile error."""
    if a is None or b is None:
        return False
    if a.split(":", 1)[0] != b.split(":", 1)[0]:
        return False
    return not a.startswith("runs:") or normal(a) == normal(b)


def agreement(sharpy: Optional[str], python: str, csharp: str) -> str:
    """The class of one shape: which of the three agree."""
    sp, sc, pc = same(sharpy, python), same(sharpy, csharp), same(python, csharp)
    if sp and sc:
        return AGREE
    if sc:
        return WITH_CS
    if sp:
        return WITH_PY
    if pc:
        return ALONE
    return APART


def twins(shapes) -> List[Config]:
    return [c for c in shapes if no_twin(c) is None]


def classes(shapes, seen: Dict[str, Dict[str, str]], stage: str = "today", model=None) -> Dict[str, List[Config]]:
    """The twin shapes by agreement class, Sharpy measured (`today`, the baseline) or derived (else)."""
    from .binding import judge
    from .render import predict

    out: Dict[str, List[Config]] = {k: [] for k in CLASSES}
    for c in twins(shapes):
        o = seen[c.key()]
        if stage == "today" and model is None:
            sharpy = o["sharpy"]
        else:
            sharpy = predict(judge(c, stage=stage, model=model))
        out[agreement(sharpy, o["python"], o["csharp"])].append(c)
    return out


# Where a ruled Sharpy refusal is a C# rule: the claim that refuses, and the C# codes that refuse the
# twin. Each pair is counted over the twin shapes the claim refuses at `ruled`.
RULE_MATCHES = (
    ("read-above-own-binding", ("CS0841", "CS0844"), "R-KX: a read above the function's own binding is "
     "refused, as C# refuses a local used before its declaration (CS0841; CS0844 where it hides a field)"),
    ("read-past-later-enclosing-binding", ("CS0841", "CS0844"), "R-KX's nested extension (option (a)): C# "
     "refuses a local function's read of a local its enclosing method declares below it the same way"),
)  # fmt: skip


def rule_matches(shapes, seen) -> Dict[str, Tuple[int, int]]:
    """{claim: (twin shapes it refuses at `ruled`, of which C# refuses with one of the codes)}."""
    from .binding import judge

    out = {}
    for claim, codes, _ in RULE_MATCHES:
        fired = [c for c in twins(shapes) if claim in {cl.id for cl, _ in judge(c, stage="ruled").fired}]
        hit = [c for c in fired if set(seen[c.key()]["csharp"].split(":", 1)[1].split("|")) & set(codes)]
        out[claim] = (len(fired), len(hit))
    return out


def variant_agreement(variant, shapes, seen, against: str = "today") -> Tuple[int, int, int]:
    """(twin shapes the variant changes against the baseline at `against`, of which it brings into
    C#'s agreement, of which it takes out of it). A what-if of a ruling compares against `ruled`."""
    from .binding import judge
    from .render import predict
    from .variants import apply

    model = apply(variant)
    stage = variant.stage or "today"
    changed = toward = away = 0
    for c in twins(shapes):
        before = predict(judge(c, stage=against))
        after = predict(judge(c, stage=stage, model=model))
        if before == after:
            continue
        changed += 1
        cs = seen[c.key()]["csharp"]
        toward += same(after, cs) and not same(before, cs)
        away += same(before, cs) and not same(after, cs)
    return changed, toward, away


# ---- Programs written by hand --------------------------------------------------------------
# The twin of a construct no shape has (a store in a binder's body) and of the mental model's rows
# whose shape has no twin (a C# programmer spells the declaration, or writes the closure variable
# directly). Each is measured with the twins and cached under "csharp_hand" with its source.
def _program(members: List[str], main: List[str]) -> str:
    return PRELUDE + "\n".join(_ind(members + _braced("static void Main()", main))) + "\n}\n"


HAND: Dict[str, str] = {
    "rebind:for-target": _program([], _braced("foreach (var x in new[] { 1, 2 })", ["x = x * 10;", 'print("x", x);'])),
    "rebind:except-as": _program([], _braced("try", ['throw new ArgumentException("a");'])
                                 + _braced("catch (ArgumentException e)", ['e = new ArgumentException("b");', 'print("e", e);'])),
    "rebind:match-capture": _program([], ["switch (3)", "{", "    case var v:"]
                                     + _ind(["v = v * 2;", 'print("v", v);', "break;"], 2) + ["}"]),
    "rebind:with-as": _program([], _braced('using (var fh = File.OpenRead("/dev/null"))', ['fh = File.OpenRead("/dev/null");'])),
    "rebind:comp-target": _program([], ['print("r", new[] { 1, 2 }.Select(x => x = x + 1).ToList());']),
    # The mental model's rows 1, 3 and 7 (review.MENTAL_ROWS), as a C# programmer writes them.
    "mental:declare": _program(["static int x = 10;"] + _braced("static void f0()", ["int x = 1;", 'print("site", x);']),
                               ["f0();", 'print("mod", x);']),
    "mental:closure-write": _program(_braced("static void f0()", ["int x = 20;"] + _braced("void f1()", ["x = 1;", 'print("site", x);'])
                                             + ["f1();", 'print("f0", x);']), ["f0();"]),
    "mental:param": _program(_braced("static void f0(int x)", ["x = 1;", 'print("site", x);', 'print("f0", x);']), ["f0(20);"]),
}  # fmt: skip

# A mental-model row's shape -> the hand program that is its C# twin, where the shape has none.
MENTAL_HAND = {
    "store @ module:var/def": "mental:declare",
    "nonlocal @ module:none/def:var/def": "mental:closure-write",
    "store @ module:none/def:param": "mental:param",
}
