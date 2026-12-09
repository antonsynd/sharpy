"""A review page for the owner: the model, one card at a time, generated from the model's own data.

    python3 -m build_tools.semantic_model.review --out FILE [--groups decisions,tables]

Writes one self-contained HTML file (the explainer's style, inlined). Every number on it is computed
here from the model, the cache and the rule-table mapping when the page is generated, so the page
cannot drift from the code; nothing is cached in the repository. The sweep (every single-boolean
flip, judged at both stages) takes about a minute.

Groups are card builders, in GROUPS order: `decisions` (questions for the owner, hand-written, with
computed numbers) and `tables` (one card per row of SCOPE_KINDS, BINDING_KINDS, ORDERS and REGIONS).
Claims, resolutions and findings are later builders of the same shape: a function from the context
to a list of Cards.
"""

from __future__ import annotations

import argparse
import html
import json
import math
import re
import subprocess
from dataclasses import dataclass, field, replace
from pathlib import Path
from typing import Callable, Dict, List, Optional, Sequence, Tuple

from . import binding
from .binding import (
    BINDING_KINDS,
    CLAIMS,
    ORDERS,
    REGIONS,
    SCOPE_KINDS,
    STAGES,
    UNWRITTEN,
    Claim,
    Config,
    Resolution,
    configs,
    facts,
    judge,
    refuse,
)
from .experiment import compare, sweep
from .measure import load
from .render import _region, predict, render
from .ruletable import EXTENSIONS, MAPPING
from .variants import VARIANTS, Variant, apply

REPO = Path(__file__).resolve().parents[2]
TITLE = "Sharpy Semantic Model Review"
ISSUE = "https://github.com/antonsynd/sharpy/issues/{}"
WORDS_PER_MINUTE = 150  # a careful reading of short technical prose, with the examples

# ------------------------------------------------------------------------------------------------
# The context: everything a card may read, computed once per page.
# ------------------------------------------------------------------------------------------------


@dataclass
class Context:
    shapes: List[Config]
    seen: Dict[str, Dict[str, str]]
    meta: Dict[str, object]
    flips: Dict[str, Dict[str, object]]  # flip name -> {stage: Comparison}
    commit: str


def context(flipped: Optional[Dict[str, Dict[str, object]]] = None) -> Context:
    cache = load()
    shapes = list(configs())
    if flipped is None:
        flipped = {v.name: by_stage for v, by_stage in sweep(shapes)}
    try:
        commit = subprocess.run(
            ["git", "rev-parse", "--short=8", "HEAD"],
            cwd=REPO, capture_output=True, text=True, check=True,
        ).stdout.strip()  # fmt: skip
    except (OSError, subprocess.CalledProcessError):
        commit = "unknown"
    meta = {k: v for k, v in cache.items() if k != "observations"}
    return Context(shapes, cache["observations"], meta, flipped, commit)


@dataclass
class Card:
    id: str  # stable: the group and the row's name, never a position
    title: str
    body: str  # html
    rows: Tuple[str, ...] = ()  # the table rows the card covers ("TABLE.row")
    numbers: Dict[str, int] = field(
        default_factory=dict
    )  # every computed number, by name


def esc(text: object) -> str:
    return html.escape(str(text), quote=True)


def num(name: str, value: int, card: Card) -> str:
    """A computed number, tagged so a test can find it and check it against the model."""
    card.numbers[name] = value
    return f'<span class="n" data-n="{esc(name)}">{value:,}</span>'


def code(text: str) -> str:
    return f"<pre><code>{esc(text)}</code></pre>"


def smallest(shapes: Sequence[Config]) -> Config:
    """The example a card shows: fewest frames, then the shortest program, then the key."""
    return min(shapes, key=lambda c: (len(c.frames), len(render(c)), c.key()))


def observation(text: Optional[str]) -> str:
    """A measurement or a prediction, in words."""
    if not text:
        return "no single answer"
    kind, _, rest = text.partition(":")
    if kind == "runs":
        return (
            "runs and prints <code>"
            + esc(rest.strip().replace("\n", " · "))
            + "</code>"
        )
    if kind == "refused":
        return "refuses it (" + esc(rest) + ")"
    if kind == "raises":
        return "raises " + esc(rest)
    return esc(text)


def example(ctx: Context, c: Config, rows: Sequence[Tuple[str, str]]) -> str:
    """A rendered program with the observations and derivations about it."""
    seen = ctx.seen.get(c.key(), {})
    out = [
        '<div class="example">',
        '<p class="src">Sharpy</p>',
        code(render(c).rstrip()),
        '<p class="src">Python twin</p>',
        code(render(c, py=True).rstrip()),
        '<ul class="facts">',
        f"<li>Today's compiler (measured): {observation(seen.get('sharpy'))}</li>",
        f"<li>Python (measured): {observation(seen.get('python'))}</li>",
    ]
    out += [f"<li>{label}: {value}</li>" for label, value in rows]
    out += ["</ul>", "</div>"]
    return "\n".join(out)


# ------------------------------------------------------------------------------------------------
# Group 1: decisions. The questions are hand-written; every number is computed.
# ------------------------------------------------------------------------------------------------

RKX = ISSUE.format(2425)


def past_later_enclosing(c: Config, f) -> bool:
    """A read in a nested function past a binding its enclosing function makes below the nested
    def, with no region before it; a read above its own function's binding is R-KX's own class."""
    if (
        c.use != "read"
        or any(fr.region for fr in c.frames)
        or f.own_visible
        or f.own_below
    ):
        return False
    seen = f.visible_enclosing[0] if f.visible_enclosing else -1
    return any(
        i > seen and f.bound(b) and not f.has(b, "precedes") for i, b in f.enclosing
    )


def _claim(cid: str) -> Claim:
    return next(c for c in CLAIMS if c.id == cid)


def rkx_options() -> Dict[str, Variant]:
    """The three answers to decision 1, as variants judged at `ruled`."""
    reaches = Claim(
        "read-past-later-enclosing-binding", "R-KX", "option (a) of the review's decision 1",
        ("read",), past_later_enclosing, lambda c, f: refuse("*"), stage="always",
    )  # fmt: skip
    return {
        "a": Variant(
            "rkx-reaches-nested",
            "R-KX reaches a nested function's read",
            stage="ruled",
            add=(reaches,),
            resolve=tuple(
                Resolution(loser, (reaches.id,), "text", "option (a)")
                for loser in ("read-module", "read-enclosing", "read-unbound")
            ),
        ),
        "b": Variant(
            "interim-kept",
            "R-KX stays same-scope; the interim rule's nested half stays",
            stage="ruled",
            add=(replace(_claim("interim-no-module-below"), stage="always"),),
        ),
        "c": VARIANTS["pending-rulings-landed"],
    }


def decision_rkx(ctx: Context) -> Card:
    card = Card(
        "decisions-rkx-nested", "Does R-KX reach a read in a nested function?", ""
    )
    today = {c.key(): judge(c) for c in ctx.shapes if c.use == "read"}
    affected = [
        c for c in ctx.shapes
        if c.use == "read" and past_later_enclosing(c, facts(c))
        and (ctx.seen[c.key()]["sharpy"].startswith("runs:")
             or {cl.id for cl, _ in today[c.key()].fired} >= {"interim-no-module-below"}
             and predict(today[c.key()]).startswith("refused:"))
    ]  # fmt: skip
    running = [c for c in affected if ctx.seen[c.key()]["sharpy"].startswith("runs:")]
    raises = [c for c in affected if ctx.seen[c.key()]["python"].startswith("raises:")]
    options = rkx_options()
    verdicts = {
        k: {c.key(): predict(judge(c, stage="ruled", model=apply(v))) for c in affected}
        for k, v in options.items()
    }

    def counts(k: str) -> Tuple[int, int, int]:
        runs = [c for c in affected if verdicts[k][c.key()].startswith("runs:")]
        wrong = [c for c in runs if verdicts[k][c.key()] != ctx.seen[c.key()]["python"]
                 and not ctx.seen[c.key()]["python"].startswith("raises:")]  # fmt: skip
        return len(affected) - len(runs), len(runs), len(wrong)

    a, b, c_ = counts("a"), counts("b"), counts("c")
    ex = smallest(running)
    body = f"""
<p><b>R-KX</b> is a pending ruling (<a href="{RKX}">#2425</a>): reading a name above its own
function's declaration of it, while an outer binding exists, is a compile error. As written it
covers a read in the same function only. The case here is its sibling: a nested function reads a
name that the <em>enclosing</em> function binds below the nested def. Sharpy reads the outer
binding (the module's); Python reads the enclosing one, because it is bound by the time the nested
function runs. The <b>interim rule</b> (variable_scoping.md, "Interim refusal, until N5") refuses
some of these today, where the module's variable is declared below the functions.</p>
<p>{num("rkx.affected", len(affected), card)} shapes are at stake:
{num("rkx.running", len(running), card)} run today and
{num("rkx.interim", len(affected) - len(running), card)} are refused by the interim rule. Python
raises NameError in {num("rkx.python_raises", len(raises), card)} of them (the nested function runs
first) and prints the enclosing value in the rest.</p>
<ul class="options">
<li><b>(a)</b> R-KX covers it, as <a href="{RKX}#issuecomment-7462820377">#2425's comment</a> proposes:
{num("rkx.a.refused", a[0], card)} refused as ruled, {num("rkx.a.runs", a[1], card)} run.</li>
<li><b>(b)</b> R-KX stays same-scope and the interim rule's nested half stays:
{num("rkx.b.refused", b[0], card)} refused, {num("rkx.b.runs", b[1], card)} run,
{num("rkx.b.wrong", b[2], card)} of them printing a value Python does not.</li>
<li><b>(c)</b> R-KX stays same-scope and the interim rule retires as planned:
{num("rkx.c.refused", c_[0], card)} refused, {num("rkx.c.runs", c_[1], card)} run,
{num("rkx.c.wrong", c_[2], card)} of them printing a value Python does not.</li>
</ul>
<div class="callout"><p><b>Model author's recommendation, not a fact: (a).</b> The first
tie-break in CLAUDE.md is "no silently wrong value". Options (b) and (c) keep programs running that
print a different value from Python's; (a) turns every one into a compile error, which the second
tie-break prefers over Python's run-time NameError too.</p></div>
<details><summary>The smallest example, and what each option does with it</summary>
{example(ctx, ex, [(f"Option ({k}), derived", observation(verdicts[k][ex.key()])) for k in "abc"])}
</details>"""
    card.body = body
    return card


def decision_capture(ctx: Context) -> Card:
    card = Card("decisions-s2-case-capture", "Does S2 cover a case x: capture?", "")
    flip = ctx.flips["REGIONS.match-capture.target=True"]["ruled"]
    moved = [after.config for pairs in flip.classes.values() for _, after in pairs]
    captures = [
        c
        for c in ctx.shapes
        if c.use == "read" and any(f.region == "match-capture" for f in c.frames)
    ]
    wrong = [c for c in captures if ctx.seen[c.key()]["sharpy"].startswith("runs:")
             and ctx.seen[c.key()]["sharpy"] != ctx.seen[c.key()]["python"]]  # fmt: skip
    model = apply(
        Variant("capture-is-a-target", "", regions={"match-capture": {"target": True}})
    )
    ex = smallest(wrong)
    card.body = f"""
<p><b>S2</b> is a pending part of rule N5 (<a href="{RKX}">#2425</a>): a <code>for</code>,
<code>except</code> or <code>with</code> target that reuses a name already visible, and is read
after the construct, is a compile error. Sharpy scopes the target to the construct, so the read
after it sees the outer binding, where Python sees the target's last value. A <code>case x:</code>
capture behaves the same way, but S2's sentence does not name it
(<a href="{RKX}#issuecomment-6664438945">#2425's comment</a> lists these cells).</p>
<p>The model has {num("s2.captures", len(captures), card)} shapes that read after a capture;
{num("s2.wrong", len(wrong), card)} of them run today and print a value Python does not.</p>
<ul class="options">
<li><b>(a)</b> Yes, a capture is a construct target: {num("s2.a.moved", len(moved), card)} shapes
change as ruled, every one to a refusal.</li>
<li><b>(b)</b> No, and a <code>docs/deviations.yaml</code> row states it:
{num("s2.b.wrong", len(wrong), card)} shapes keep running, printing the outer value.</li>
</ul>
<div class="callout"><p><b>Model author's recommendation, not a fact: (a).</b> It is the same
program shape S2 already refuses for <code>for</code>, <code>except</code> and <code>with</code>, so
one rule covers every binder (the fourth tie-break), and (b) keeps a silently different value (the
first).</p></div>
<details><summary>The smallest example</summary>
{example(ctx, ex, [("As ruled with (a), derived", observation(predict(judge(ex, stage="ruled", model=model)))),
                   ("As ruled with (b), derived", observation(predict(judge(ex, stage="ruled"))))])}
</details>"""  # fmt: skip
    return card


RTI_FILES = (
    ("docs/process/rulings/rulings.yaml", "the R-TI record"),
    ("docs/process/rulings/axes.yaml", "an axes family for the store it decides"),
    (
        "docs/process/rounds/remediation-round-2026-09-20-batching.md",
        "a charter row beside R-TB",
    ),
    (
        "docs/process/rounds/index.md",
        "regenerated by python3 -m build_tools.process_index --write",
    ),
    ("build_tools/tests/test_check_rulings.py", "the record's pin"),
)


def decision_rti(ctx: Context) -> Card:
    card = Card("decisions-land-r-ti", "Land the R-TI ruling record?", "")
    undo = VARIANTS["parameters-stay-declarable"]
    moved = {
        s: [
            a.config
            for p in compare(undo, s, ctx.shapes).classes.values()
            for _, a in p
        ]
        for s in STAGES
    }
    ex = smallest(moved["ruled"])
    files = "".join(f"<li><code>{esc(p)}</code>: {esc(w)}</li>" for p, w in RTI_FILES)
    card.body = f"""
<p><b>R-TB</b> (<a href="{ISSUE.format(2153)}">#2153</a>) makes a parameter <code>let</code>-like
once it lands. On 2026-12-09 you ruled that a bare store from a nested function to an enclosing
parameter is then refused with SPY0225, "like a let". That ruling has no record yet; the drafts
(called R-TI) are ready. The model already applies it at the <code>ruled</code> stage:
{num("rti.ruled", len(moved["ruled"]), card)} shapes move from SPY0621 to SPY0225 as ruled and
{num("rti.today", len(moved["today"]), card)} today.</p>
<p>Landing it touches:</p>
<ul>{files}</ul>
<p>Yes or no. A yes is a small process commit; nothing in the compiler changes.</p>
<details><summary>The smallest shape it decides</summary>
{example(ctx, ex, [("As ruled (the model, derived)", observation(predict(judge(ex, stage="ruled"))))])}
</details>"""
    return card


EXTENSION_SHAPES: Dict[str, Callable[[Config], bool]] = {
    # one new shape per existing read shape that a twin of the extension would duplicate
    "class-member-below": lambda c: c.use == "read" and bool(c.frames) and c.frames[0].kind == "class"
    and c.frames[0].binding in ("static", "const"),
    "module-let-above": lambda c: c.use == "read" and c.module == "var",
}  # fmt: skip


def decision_extensions(ctx: Context) -> Card:
    card = Card("decisions-bound-extensions", "Extend the bound next?", "")
    mapping = json.loads(MAPPING.read_text())
    items = []
    for ext, what in EXTENSIONS.items():
        cost = sum(1 for c in ctx.shapes if EXTENSION_SHAPES[ext](c))
        rows = [
            e
            for e in mapping.values()
            if e["category"] == "outside" and e.get("gains", {}).get(ext)
        ]
        cells = sum(e["gains"][ext] for e in rows)
        lines = ", ".join(str(e["line"]) for e in sorted(rows, key=lambda e: e["line"]))
        items.append(
            f"<li><b>{esc(what[0].upper() + what[1:])}.</b> About "
            f"{num(f'ext.{ext}.shapes', cost, card)} new shapes to measure (a few minutes); "
            f"{num(f'ext.{ext}.rows', len(rows), card)} rule-table rows that are outside today "
            f"come in, with {num(f'ext.{ext}.cells', cells, card)} cells (lines {lines}).</li>"
        )  # fmt: skip
    card.body = f"""
<p>The model enumerates program shapes up to a bound. Slice 4 compared it with the C# rule table
(<code>name-resolution-rules.txt</code>): 8 of the table's Read rows are derived and the rest are
outside the bound. Two small extensions bring whole rows in. Each keeps every existing shape and
measurement as it is.</p>
<ul class="options">{"".join(items)}</ul>
<p>Yes or no for each. The first would also measure directly that a member declared below its
method does not change what the method reads.</p>"""
    return card


def build_decisions(ctx: Context) -> List[Card]:
    return [
        decision_rkx(ctx),
        decision_capture(ctx),
        decision_rti(ctx),
        decision_extensions(ctx),
    ]


# ------------------------------------------------------------------------------------------------
# Group 2: the property tables, one card per row.
# ------------------------------------------------------------------------------------------------

TABLES = {
    "SCOPE_KINDS": SCOPE_KINDS,
    "BINDING_KINDS": BINDING_KINDS,
    "ORDERS": ORDERS,
    "REGIONS": REGIONS,
}


@dataclass(frozen=True)
class Row:
    name: str  # how a sentence names the row: "a function body"
    heading: str  # the card's heading
    example: str  # two lines of what it is


ROWS: Dict[str, Dict[str, Row]] = {
    "SCOPE_KINDS": {
        "def": Row("a function body", "A function body (def)", "def f() -> None:\n    x: int = 1"),
        "lambda": Row("a lambda", "A lambda", "g: () -> int = lambda: x\nprint(g())"),
        "comp": Row("a comprehension", "A comprehension", "ys: list[int] = [x for x in [1, 2]]\nzs: list[int] = [x + k for k in [0]]"),
        "block": Row("a block body", "A block body (if, while, for, try, except, match, with)", "if ready:\n    x: int = 1"),
        "class": Row("a class body", "A class body", "class C:\n    x: int = 0"),
    },
    "BINDING_KINDS": {
        "var": Row("a variable", "A variable", "x: int = 1\nx = 2"),
        "let": Row("a let", "A let", "let x: int = 1\nprint(x)"),
        "param": Row("a parameter", "A parameter", "def f(x: int) -> None:\n    print(x)"),
        "field": Row("a field", "A field (an instance member)", "class C:\n    x: int = 0"),
        "static": Row("a static member", "A static member", "class C:\n    @static\n    x: int = 0"),
        "const": Row("a constant", "A constant", "const x: int = 1\nprint(x)"),
        "def": Row("a function name", "A function name", "def x() -> None:\n    pass"),
        "class": Row("a class name", "A class name", "class x:\n    pass"),
    },
    "ORDERS": {
        "above": Row("a binding placed above", "A binding placed above its use", "x: int = 1\nprint(x)"),
        "below": Row("a binding placed below", "A binding placed below its use", "def f() -> None:\n    print(x)\nx: int = 1"),
    },
    "REGIONS": {r: Row("", "", "") for r in REGIONS},  # built from render.py and the groups below
}  # fmt: skip

REGION_NAMES = {
    "for-target": "a for target", "except-as": "an except ... as name", "with-as": "a with ... as name",
    "match-capture": "a case capture", "comp-target": "a comprehension's target",
    "comp-walrus": "a walrus in a comprehension",
}  # fmt: skip
SLOT = "slot"  # REGIONS' Layer S pointer: evidence for a test, not a property of the language


def yes(v: bool) -> str:
    return "yes" if v else "no"


@dataclass(frozen=True)
class Template:
    gloss: str  # the column, defined once (the glossary card)
    say: Callable[
        [str, object], str
    ]  # (row name, value) -> a sentence about the language


def _code(v: object) -> str:
    return "no sentence names a code" if v == "*" else f"{v}"


TEMPLATES: Dict[Tuple[str, str], Template] = {
    ("SCOPE_KINDS", "function"): Template(
        "A store written here belongs here: the scope is a function's (N6).",
        lambda v: "It is a function scope: a plain store in it makes a local of its own." if v
        else "It is not a function scope: a plain store (x = 1) in it is judged as a store of the "
        "nearest function around it."),
    ("SCOPE_KINDS", "closed"): Template(
        "Its names are hidden from the bodies nested in it (N1's methods rule).",
        lambda v: "It is closed: code nested in it cannot reach its names by bare name." if v
        else "It is open: code nested in it reaches its names by bare name."),
    ("SCOPE_KINDS", "declares"): Template(
        "A global or nonlocal statement can be written directly in it.",
        lambda v: "It may hold global x or nonlocal x directly." if v
        else "It may not hold global x or nonlocal x directly."),
    ("SCOPE_KINDS", "statements"): Template(
        "It holds statements, not just one expression. Read by the enumeration only.",
        lambda v: "It holds statements." if v else "It holds one expression and no statements."),
    ("SCOPE_KINDS", "ordered"): Template(
        "A name declared in it is visible from its declaration on (N5), not throughout (N1).",
        lambda v: "A name declared in it is visible only from its declaration down." if v
        else "A name declared in it is visible throughout it, above its declaration too."),
    ("SCOPE_KINDS", "late"): Template(
        "A function made here reads an enclosing binding when it runs, not when it is made.",
        lambda v: "It reads an enclosing function's variable when it runs (by reference, as a C# "
        "closure does), not when it is made." if v
        else "It runs where it is written, so it reads an enclosing variable at that moment."),
    ("SCOPE_KINDS", "hides"): Template(
        "A binding that belongs to it is not visible after it ends.",
        lambda v: "A name bound in it is not visible after it ends." if v
        else "A name bound in it stays visible after it ends."),
    ("BINDING_KINDS", "variable"): Template(
        "It holds a value a store can write. A function or class name does not (SPY0622).",
        lambda v: "It holds a value a store can write." if v
        else "It is not a variable: a store to it is refused (SPY0622)."),
    ("BINDING_KINDS", "rebindable"): Template(
        "A store after its declaration may write it.",
        lambda v: "A store after its declaration may write it again." if v
        else "Nothing writes it again after its declaration."),
    ("BINDING_KINDS", "declarable"): Template(
        "Another function may write it after declaring it global or nonlocal, so a bare store "
        "from there is a crossing (SPY0621), not SPY0225.",
        lambda v: "Another function may write it after declaring it global or nonlocal." if v
        else "No other function ever writes it, declared or not."),
    ("BINDING_KINDS", "fixed_code"): Template(
        "The code a store over it is refused with, where it cannot be written. * means no "
        "sentence names one.",
        lambda v: "Where it cannot be written, no sentence names the code a store over it gets." if v == "*"
        else f"Where it cannot be written, a store over it is refused with {v}."),
    ("ORDERS", "precedes"): Template(
        "The binding is written before the use, or before the nested function that holds it.",
        lambda v: "It is written before the use, or before the nested function that holds the use." if v
        else "It is written after the use: below the read in its own function, below the nested "
        "function that holds the read, or below the functions at module level."),
    ("REGIONS", "holder"): Template(
        "The scope the construct's binding belongs to: a block, a comprehension, or the function.",
        lambda v: {"block": "The x it binds belongs to its block.",
                   "comp": "The x it binds belongs to the comprehension.",
                   "": "The x it binds belongs to the function itself: a walrus has no scope of "
                   "its own (R-QS)."}[v]),
    ("REGIONS", "certain"): Template(
        "Every run of the construct to its end binds x, so a read after it has a value.",
        lambda v: "Every run of it to its end binds x." if v
        else "A run of it can end without binding x (its body may not run)."),
    ("REGIONS", "target"): Template(
        "x is the construct's own target, the name rule S2 is about.",
        lambda v: "x is its own target, a name rule S2 is about." if v
        else "x is not a target that S2 names."),
    ("REGIONS", "unbinds"): Template(
        "Python deletes the binding when the construct ends.",
        lambda v: "Python deletes x when it ends." if v else "Python keeps x after it ends."),
    ("REGIONS", "python_local"): Template(
        "Python makes the name a local of the whole function. The interim refusal rests on it.",
        lambda v: "Python makes x a local of the whole function." if v
        else "Python keeps x out of the function's locals."),
    ("REGIONS", SLOT): Template(
        "The grammar slot that binds. Evidence for a test; no rule reads it.",
        lambda v: f"Grammar slot: {v}."),
}  # fmt: skip

STAGE_RULINGS = {  # the ruling that changes a per-stage cell, and its issue
    ("let", "rebindable"): ("a let becomes immutable", 1974),
    ("param", "rebindable"): ("R-TB: a parameter becomes let-like", 2153),
    ("param", "declarable"): (
        'the owner\'s ruling of 2026-12-09, "SPY0225 like a let" (R-TI)',
        1974,
    ),
}


def flip_name(
    table: str, row: str, col: str, value: object, stage: Optional[str]
) -> str:
    at = f"@{stage}" if stage else ""
    return f"{table}.{row}.{col}{at}={not value}"


def changed(ctx: Context, name: str) -> Dict[str, int]:
    return {s: ctx.flips[name][s].changed for s in STAGES}


def cell_html(
    ctx: Context,
    card: Card,
    table: str,
    row: str,
    members: Sequence[str],
    col: str,
    name: str,
) -> Tuple[str, int, Optional[str]]:
    """A property line: the statement, its value, and how many shapes depend on it."""
    tpl = TEMPLATES[(table, col)]
    data = TABLES[table][row]
    v = data[col]
    tag = ""
    if any((r, col, s) in UNWRITTEN for r in members for s in STAGES):
        when = sorted({s for r in members for s in STAGES if (r, col, s) in UNWRITTEN})
        tag = f' <span class="pill gap">{"today: " if when == ["today"] else ""}no spec sentence says this; measured</span>'
    if isinstance(v, dict):  # one value per stage
        text = " ".join(
            f"<b>{esc(label)}:</b> {esc(tpl.say(v[s]))}"
            for s, label in (("today", "Today"), ("ruled", "As ruled"))
        )
        why, issue = STAGE_RULINGS[(row, col)]
        text += f' <span class="src">(as ruled: {esc(why)}; <a href="{ISSUE.format(issue)}">#{issue}</a>)</span>'
        pill = f'<span class="pill note">{esc(col)}: {yes(v["today"])}, then {yes(v["ruled"])}</span>'
        names = [flip_name(table, row, col, v[s], s) for s in STAGES]
    else:
        text = esc(tpl.say(v))
        pill = f'<span class="pill {"yes" if v is True else "no" if v is False else "note"}">' + (
            f"{esc(col)}: {yes(v)}" if isinstance(v, bool) else esc(v if v != "" else "function") ) + "</span>"  # fmt: skip
        names = (
            [flip_name(table, r, col, TABLES[table][r][col], None) for r in members]
            if isinstance(v, bool)
            else []
        )
    if not names:
        return f"<li>{pill} {text}{tag}</li>", -1, None
    weights = {n: changed(ctx, n) for n in names}
    top = max(weights, key=lambda n: max(weights[n].values()))
    total = sum(max(w.values()) for w in weights.values())
    key = f"{card.id}.{col}"
    if len(members) > 1:
        each = " · ".join(
            f"{esc(r)} {num(f'{key}.{r}', max(changed(ctx, flip_name(table, r, col, v, None)).values()), card)}"
            for r in members
        )
        weight = f"Flipping it in one member changes this many shapes: {each}."
    elif isinstance(v, dict):
        t, r = (
            num(f"{key}.{s}", weights[flip_name(table, row, col, v[s], s)][s], card)
            for s in STAGES
        )
        weight = f"Flipping today's value changes {t} shapes today; flipping the ruled value changes {r} as ruled."
    else:
        w = weights[top]
        weight = (
            f"Flipping it changes {num(f'{key}.today', w['today'], card)} shapes today and "
            f"{num(f'{key}.ruled', w['ruled'], card)} as ruled."
        )
    if total == 0:
        weight = (
            "Flipping it changes nothing: it decides nothing within the current bound."
        )
    return f'<li>{pill} {text}{tag}<span class="weight">{weight}</span></li>', total, top  # fmt: skip


def flip_example(ctx: Context, name: str) -> Optional[str]:
    by_stage = ctx.flips[name]
    stage = "today" if by_stage["today"].changed else "ruled"
    pairs = [p for ps in by_stage[stage].classes.values() for p in ps]
    if not pairs:
        return None
    before, after = min(
        pairs,
        key=lambda p: (
            len(p[0].config.frames),
            len(render(p[0].config)),
            p[0].config.key(),
        ),
    )
    c = before.config
    cell, _, flipped = name.partition("=")
    rows = [
        (f"The model as written, {stage} (derived)", observation(predict(before))),
        (
            f"With {cell} flipped to {flipped.lower()} (derived, not measured)",
            observation(predict(after)),
        ),
    ]
    return f"<details><summary>What <code>{esc(cell)}</code> decides: the smallest shape</summary>\n{example(ctx, c, rows)}\n</details>"  # fmt: skip


def region_groups() -> List[Tuple[str, ...]]:
    """Region rows whose every property but the slot is the same share one card."""
    groups: Dict[Tuple, List[str]] = {}
    for (
        r,
        data,
    ) in REGIONS.items():  # a binder is its own card; block forms may share one
        shared = tuple((k, v) for k, v in data.items() if k != SLOT)
        groups.setdefault(shared if r in binding.BLOCK_FORMS else (r,), []).append(r)
    return [tuple(g) for g in groups.values()]


def region_row(members: Tuple[str, ...]) -> Row:
    if len(members) > 1:
        name = "a declaration in a " + "/".join(members) + " body"
        heading = "A declaration in a block body: " + ", ".join(members)
    elif members[0] in binding.BLOCK_FORMS:
        name = heading = f"a declaration in a {members[0]} body"
        heading = heading[0].upper() + heading[1:]
    else:
        name = REGION_NAMES[members[0]]
        heading = name[0].upper() + name[1:]
    return Row(name, heading, "\n".join(_region(members[0], 0)))


def table_card(
    ctx: Context, table: str, row: str, members: Tuple[str, ...], meta: Row
) -> Card:
    kind = {
        "SCOPE_KINDS": "scope",
        "BINDING_KINDS": "binding",
        "ORDERS": "order",
        "REGIONS": "region",
    }[table]
    card = Card(
        f"tables-{kind}-{row}", meta.heading, "", tuple(f"{table}.{m}" for m in members)
    )
    lines, weighted = [], []
    for col in TABLES[table][row]:
        if col == SLOT and len(members) > 1:
            continue  # each member's slot is listed below the properties
        line, total, top = cell_html(ctx, card, table, row, members, col, meta.name)
        lines.append(line)
        if top and total > 0:
            weighted.append((total, top))
    weighted.sort(key=lambda t: (-t[0], t[1]))
    examples = [e for _, top in weighted[:2] for e in [flip_example(ctx, top)] if e]
    slots = ""
    if len(members) > 1:
        slots = (
            '<p class="src">Grammar slots: '
            + ", ".join(f"{esc(m)} {esc(REGIONS[m][SLOT])}" for m in members)
            + "</p>"
        )
    card.body = f"""{code(meta.example)}
<ul class="props">{"".join(lines)}</ul>{slots}
{"".join(examples)}"""  # fmt: skip
    return card


def glossary(ctx: Context) -> Card:
    card = Card("tables-glossary", "The words the tables use", "")
    items = "".join(
        f"<dt><code>{esc(col)}</code> <span class=\"src\">{esc(table)}</span></dt><dd>{esc(t.gloss)}</dd>"
        for (table, col), t in TEMPLATES.items()
    )  # fmt: skip
    card.body = f"""<p>The model describes Sharpy with four small tables: kinds of scope, kinds of
binding, where a binding sits against its use, and constructs that bind a name inside themselves.
Each row is a kind; each column a yes/no property. A rule of the language may read a property; it
may never test which kind it is looking at. Each column, defined once:</p>
<dl class="gloss">{items}</dl>
<p>Other words on these cards. A <b>shape</b> is one generated program pattern; the model has
{num("shapes", len(ctx.shapes), card)}. <b>Today</b> is what has landed; <b>as ruled</b> applies the
rulings made but not yet implemented. <b>Flipping</b> a cell re-judges every shape with that one
value changed, and counts the shapes whose answer moves: 0 means the cell decides nothing within
the bound. A flipped answer is derived by the model, never measured.</p>"""
    return card


def build_tables(ctx: Context) -> List[Card]:
    cards = [glossary(ctx)]
    for table in ("SCOPE_KINDS", "BINDING_KINDS", "ORDERS"):
        for row in TABLES[table]:
            cards.append(table_card(ctx, table, row, (row,), ROWS[table][row]))
    for members in region_groups():
        cards.append(
            table_card(ctx, "REGIONS", members[0], members, region_row(members))
        )
    return cards


# ------------------------------------------------------------------------------------------------
# The page.
# ------------------------------------------------------------------------------------------------

GROUPS: Dict[str, Tuple[str, str, Callable[[Context], List[Card]]]] = {
    "decisions": ("Decisions", "Questions only you can answer. Each has its options, the numbers each moves, and the model author's recommendation.", build_decisions),
    "tables": ("The property tables", "What the model believes about each kind of scope, binding, order and construct, one card per row.", build_tables),
    # later: "claims", "resolutions", "findings"
}  # fmt: skip

CSS = r"""
:root {
  --paper: #f4f6f9;
  --surface: #ffffff;
  --ink: #18202c;
  --muted: #5a6677;
  --rule: #d6dce5;
  --accent: #2447c9;
  --accent-soft: #e6ebfb;
  --code-bg: #eef1f6;
  --good: #17734a;   --good-bg: #e0f3e9;
  --warn: #8a5a00;   --warn-bg: #fbefd2;
  --bad: #a52a2a;    --bad-bg: #fbe4e2;
  --display: "IBM Plex Sans Condensed", "Arial Narrow", system-ui, sans-serif;
  --body: "IBM Plex Sans", system-ui, -apple-system, "Segoe UI", sans-serif;
  --mono: "IBM Plex Mono", ui-monospace, "SF Mono", Menlo, Consolas, monospace;
}
@media (prefers-color-scheme: dark) {
  :root:not([data-theme="light"]) {
    color-scheme: dark;
    --paper: #11151c; --surface: #19202a; --ink: #e6eaf0; --muted: #9aa6b6; --rule: #2c3644;
    --accent: #8ea6ff; --accent-soft: #1f2a4d; --code-bg: #1e2632;
    --good: #6fd3a2; --good-bg: #133326; --warn: #f0c267; --warn-bg: #3a2c0c; --bad: #f29a94; --bad-bg: #40191a;
  }
}
:root[data-theme="dark"] {
  color-scheme: dark;
  --paper: #11151c; --surface: #19202a; --ink: #e6eaf0; --muted: #9aa6b6; --rule: #2c3644;
  --accent: #8ea6ff; --accent-soft: #1f2a4d; --code-bg: #1e2632;
  --good: #6fd3a2; --good-bg: #133326; --warn: #f0c267; --warn-bg: #3a2c0c; --bad: #f29a94; --bad-bg: #40191a;
}
* { box-sizing: border-box; }
html { -webkit-text-size-adjust: 100%; }
body { margin: 0; background: var(--paper); color: var(--ink); font: 17px/1.6 var(--body); }
main { max-width: 46rem; margin: 0 auto; padding: 3rem 1.25rem 5rem; }
h1, h2, h3 { font-family: var(--display); line-height: 1.15; text-wrap: balance; margin: 0; }
h1 { font-size: 2.5rem; letter-spacing: -0.01em; }
h2 { font-size: 1.65rem; margin-top: 3.25rem; padding-top: 1.25rem; border-top: 2px solid var(--ink); }
h3 { font-size: 1.15rem; margin-top: 1.75rem; }
p { margin: 0.9rem 0 0; }
.lede { font-size: 1.15rem; color: var(--muted); margin-top: 1rem; }
.meta { font: 0.8rem var(--mono); color: var(--muted); margin-top: 1.25rem; }
a { color: var(--accent); }
code { font: 0.88em var(--mono); background: var(--code-bg); padding: 0.1em 0.3em; border-radius: 3px; }
pre { font: 0.82rem/1.5 var(--mono); background: var(--code-bg); border: 1px solid var(--rule); border-radius: 6px;
      padding: 0.9rem 1rem; overflow-x: auto; margin: 1rem 0 0; }
pre code { background: none; padding: 0; font-size: inherit; }
.c { color: var(--muted); }
ul, ol { margin: 0.8rem 0 0; padding-left: 1.3rem; }
li + li { margin-top: 0.4rem; }
.pill { display: inline-block; font: 500 0.72rem var(--mono); text-transform: uppercase; letter-spacing: 0.04em;
        padding: 0.15rem 0.5rem; border-radius: 999px; vertical-align: 0.08em; white-space: nowrap; }
.derived { color: var(--good); background: var(--good-bg); }
.gap { color: var(--warn); background: var(--warn-bg); }
.clash { color: var(--bad); background: var(--bad-bg); }
.note { color: var(--accent); background: var(--accent-soft); }
.ex { background: var(--surface); border: 1px solid var(--rule); border-radius: 6px; margin-top: 1.25rem; overflow: hidden; }
.ex > header { display: flex; flex-wrap: wrap; gap: 0.5rem 0.75rem; align-items: baseline;
               padding: 0.7rem 1rem; border-bottom: 1px solid var(--rule); }
.ex > header h3 { margin: 0; font-size: 1.05rem; }
.ex .body { padding: 0.2rem 1rem 1rem; }
.ex pre { margin-top: 0.8rem; }
table { border-collapse: collapse; width: 100%; font-size: 0.93rem; }
.tablewrap { overflow-x: auto; margin-top: 1rem; }
th, td { text-align: left; padding: 0.5rem 0.75rem 0.5rem 0; border-bottom: 1px solid var(--rule); vertical-align: top; }
th { font: 600 0.78rem var(--body); text-transform: uppercase; letter-spacing: 0.05em; color: var(--muted); }
td.n { font: 500 0.95rem var(--mono); font-variant-numeric: tabular-nums; white-space: nowrap; text-align: right; padding-right: 1.25rem; }
th.n { text-align: right; padding-right: 1.25rem; }
.callout { border-left: 3px solid var(--accent); background: var(--accent-soft); padding: 0.75rem 1rem; margin-top: 1.25rem;
           border-radius: 0 6px 6px 0; font-size: 0.97rem; }
.callout p:first-child { margin-top: 0; }
.src { font: 0.78rem var(--mono); color: var(--muted); }
/* review cards: the explainer's worked-example box, one item each */
.ex > header a.anchor { margin-left: auto; font: 0.78rem var(--mono); color: var(--muted); text-decoration: none; }
.props { list-style: none; padding: 0; }
.props li { padding: 0.45rem 0; border-bottom: 1px solid var(--rule); margin: 0; }
.props li:last-child { border-bottom: 0; }
.props .pill { margin-right: 0.3rem; }
.yes { color: var(--good); background: var(--good-bg); }
.no { color: var(--muted); background: var(--code-bg); }
.weight { display: block; font-size: 0.84rem; color: var(--muted); margin-top: 0.15rem; }
.n { font-variant-numeric: tabular-nums; }
details { margin-top: 0.9rem; border-top: 1px dashed var(--rule); padding-top: 0.6rem; }
summary { cursor: pointer; color: var(--accent); font-size: 0.93rem; }
.example .src { margin-top: 0.8rem; }
.example pre { margin-top: 0.3rem; }
.facts { font-size: 0.93rem; }
.gloss dt { margin-top: 0.7rem; font-weight: 600; }
.gloss dd { margin: 0.1rem 0 0; color: var(--muted); font-size: 0.95rem; }
code, .src, .weight, li, dd, p { overflow-wrap: anywhere; }
@media (max-width: 520px) {
  body { font-size: 16px; } h1 { font-size: 2rem; }
}
"""

FONTS = (
    '<link rel="preconnect" href="https://fonts.googleapis.com">\n'
    '<link href="https://fonts.googleapis.com/css2?family=IBM+Plex+Mono:wght@400;500&family=IBM+Plex+Sans:'
    'wght@400;500;600&family=IBM+Plex+Sans+Condensed:wght@600&display=swap" rel="stylesheet">'
)


def words(markup: str) -> int:
    """The words a reader reads: collapsed evidence and code are skimmed, not read."""
    markup = re.sub(
        r"<details>.*?</details>|<pre>.*?</pre>", " ", markup, flags=re.DOTALL
    )
    return len(re.sub(r"<[^>]+>", " ", markup).split())


def card_html(group: str, card: Card) -> str:
    rows = f' data-rows="{esc(" ".join(card.rows))}"' if card.rows else ""
    return (
        f'<section class="ex card" id="{esc(card.id)}" data-group="{group}"{rows}>\n'
        f'<header><h3>{esc(card.title)}</h3><a class="anchor" href="#{esc(card.id)}">#{esc(card.id)}</a></header>\n'
        f'<div class="body">{card.body}</div>\n</section>'
    )


def page(ctx: Context, groups: Sequence[str]) -> Tuple[str, Dict[str, List[Card]]]:
    built = {g: GROUPS[g][2](ctx) for g in groups}
    outline = []
    sections = []
    for g in groups:
        title, intro, _ = GROUPS[g]
        body = "\n".join(card_html(g, c) for c in built[g])
        minutes = math.ceil(words(body) / WORDS_PER_MINUTE)
        outline.append(
            f'<tr><td><a href="#group-{g}">{esc(title)}</a></td>'
            f'<td class="n" data-n="cards.{g}">{len(built[g])}</td><td class="n">about {minutes} min</td></tr>'
        )
        sections.append(
            f'<h2 id="group-{g}">{esc(title)}</h2>\n<p>{esc(intro)}</p>\n{body}'
        )
    sha = str(ctx.meta.get("compiler_sha", "unknown"))[:9]
    doc = f"""<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{TITLE}</title>
{FONTS}
<style>{CSS}</style>
</head>
<body>
<main>
<h1>The Sharpy semantic model, for review</h1>
<p class="lede">One item per card. If you disagree with a card, or cannot follow it, comment on it;
its heading link is a stable address. You can stop anywhere and pick up from the outline.</p>
<div class="callout"><p><b>What to skip.</b> The model's machinery (how shapes are enumerated,
how claims are judged, the caches) is not on these cards: the compiler, Python and mutation tests
check it. The cards ask only whether the model says true things about the language.</p></div>
<div class="tablewrap"><table>
<thead><tr><th>Group</th><th class="n">Cards</th><th class="n">Reading</th></tr></thead>
<tbody>{"".join(outline)}</tbody></table></div>
<p class="meta" data-sha>generated from the model at {esc(ctx.commit)} on <code>claude/semantic-model</code> · measurements from sharpyc @ {esc(sha)} and CPython {esc(ctx.meta.get("python", "?"))}</p>
{"".join(sections)}
</main>
</body>
</html>
"""
    return doc, built


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--groups", default=",".join(GROUPS))
    args = parser.parse_args(argv)
    groups = [g for g in args.groups.split(",") if g]
    unknown = [g for g in groups if g not in GROUPS]
    if unknown:
        parser.error(
            f"unknown groups: {', '.join(unknown)} (known: {', '.join(GROUPS)})"
        )
    doc, built = page(context(), groups)
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text(doc)
    print(args.out, {g: len(c) for g, c in built.items()})
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
