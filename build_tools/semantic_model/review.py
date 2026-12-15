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
    configs,
    facts,
    judge,
)
from .experiment import readers, sweep
from .measure import load
from .render import _region, predict, render
from .ruletable import EXTENSIONS, MAPPING
from .corpus_scan import CORPUS_AT
from .csharp import MENTAL_HAND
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
    status: str = ""  # a decision card's status line (STATUS)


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
    if kind == "crashes":
        return "crashes the compiler (" + esc(rest) + ")"
    if kind == "unmeasured":
        return "not measured (" + esc(rest.strip()[:120]) + ")"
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
    """R-KX's nested sibling (Facts.past_later_enclosing), for a read."""
    return c.use == "read" and f.past_later_enclosing


def _claim(cid: str) -> Claim:
    return next(c for c in CLAIMS if c.id == cid)


def rkx_options() -> Dict[str, Variant]:
    """The three answers to decision 1, judged at `ruled`: (a) is the model as ruled since the
    owner chose it on 2026-12-10; (b) and (c) are the rejected what-ifs."""
    same_scope = VARIANTS["rkx-same-scope-only"]
    return {
        "a": VARIANTS["pending-rulings-landed"],
        "b": replace(same_scope, name="interim-kept",
                     add=(replace(_claim("interim-no-module-below"), stage="always"),),
                     disable=same_scope.disable + ("interim-no-module-below",)),
        "c": same_scope,
    }  # fmt: skip


def residue(ctx: Context, card: Card) -> str:
    """What still runs and prints other than Python once every ruling to date lands."""
    def wrong(c: Config, o: str) -> bool:
        return o.startswith("runs:") and o != ctx.seen[c.key()]["python"]

    reads = [c for c in ctx.shapes if c.use == "read"]
    today = [c for c in reads if wrong(c, ctx.seen[c.key()]["sharpy"])]
    left = [c for c in reads if wrong(c, predict(judge(c, stage="ruled")))]
    ran = {c.key() for c in today}
    kept = [c for c in left if c.key() in ran]
    block = [c for c in left if any(fr.region in binding.BLOCK_FORMS for fr in c.frames)]
    return f"""<p><b>What still differs from Python once every ruling to date lands</b> (this one,
the binders ruling, no-global, and the interim rule retired): of the {num("residue.today", len(today), card)}
reads that run today and print something other than Python,
{num("residue.kept", len(kept), card)} still do, and {num("residue.joined", len(left) - len(kept), card)}
reads refused today join them: {num("residue.left", len(left), card)} in all.
{num("residue.block", len(block), card)} are block-scoping: a declaration in a block shadows a local
of the enclosing function, or a module variable, and ends with the block, which ruling 1 decides is right (see
<a href="#decisions-block-shadow">its card</a>). {num("residue.binder", len(left) - len(block), card)}
are a read after a binder that reuses a visible name: as ruled (design B, 2026-12-13) the binder's
target is a fresh binding of its construct, so the read after it sees the outer binding, where Python's
binder wrote the function's local (the binders card).</p>"""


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
<p class="src">Counted as ruled, with no-global (2026-12-12): a function reads a module variable
bare, as when (a) was chosen, so (b) refuses the interim shapes and runs those that run today. Under
ruling 2 (2026-12-11, withdrawn 2026-12-12) the module variable was not seen, and (b) was (c).</p>
<div class="callout"><p><b>Chosen: (a)</b> (owner, 2026-12-10), as the model author recommended:
the first tie-break is "no silently wrong value", and (b) and (c) keep programs running that print
a different value from Python's; (a) turns every one into a compile error, which the second
tie-break prefers over Python's run-time NameError too. (a) is now the model as ruled; (b) and (c)
are what-ifs.</p></div>
{residue(ctx, card)}
<details><summary>The smallest example, and what each option does with it</summary>
{example(ctx, ex, [(f"Option ({k}), derived", observation(verdicts[k][ex.key()])) for k in "abc"])}
</details>"""
    card.body = body
    return card


# Measured by hand with sharpyc @ fdb5a69b and CPython 3.15.2 (build_tools has no shape that stores
# in a binder's body): what a store to each binder's target inside its body does today, and whether
# the parser has room for `var` in the binder's slot.
BINDER_REBIND = (
    ("for x in [1, 2]: x = x * 10; print(x)", "runs, prints 10 20", "prints 10 20"),
    ("except ValueError as e: e = ValueError(\"b\"); print(e)", "runs, prints b", "prints b"),
    ("case v: v = v * 2; print(v)", "runs, prints 6", "prints 6"),
    ("with open(...) as fh: fh = open(...)", "crashes: SPY0908, C#'s CS1656 (a <code>using</code> variable is read-only)", "runs"),
    ("[(x := x + 1) for x in [1, 2]]", "refused SPY0704", "SyntaxError (cannot rebind a comprehension iteration variable)"),
)
BINDER_PARSE = (
    ("for var x in [1, 2]:", "SPY0104 Expected In, got Identifier"),
    ("with open(...) as var fh:", "SPY0104 Expected Colon, got Identifier"),
    ("except ValueError as var e:", "SPY0104 Expected Colon, got Identifier"),
    ("case var v:", "SPY0104 Expected Colon, got Identifier"),
    ("[x for var x in [1, 2]]", "SPY0104 Expected In, got Identifier"),
)


def decision_binders(ctx: Context) -> Card:
    card = Card("decisions-s2-case-capture", "Binder targets: always a fresh binding (design B)", "")
    base = apply(VARIANTS["baseline"])
    binders = [c for c in ctx.shapes if any(fr.region and base.regions[fr.region]["target"] for fr in c.frames)
               and not any(fr.declared for fr in c.frames)]  # a declared binder is R-MI's (SPY0623)

    def tally(key, model, stage):
        out = {c.key(): predict(judge(c, stage=stage, model=model)) for c in binders}
        runs = {k: o for k, o in out.items() if o.startswith("runs:")}
        wrong = sum(o != ctx.seen[k]["python"] for k, o in runs.items())
        return (num(f"s2.{key}.refused", sum(o.startswith("refused:") for o in out.values()), card),
                num(f"s2.{key}.same", len(runs) - wrong, card), num(f"s2.{key}.wrong", wrong, card))

    options = [
        ("1", "Today: S2 not landed. A binder's target is scoped to its construct; the read after it sees the outer binding.", base, "today"),
        ("2", "S2 as #2425 wrote it, extended to a <code>case</code> capture: a statement binder's target that reuses a visible name (the module's included) is refused where the name is read after the construct.", apply(VARIANTS["s2-extended-to-case"]), "ruled"),
        ("3", "Superseded: binders never reuse a visible name (2026-12-11, extended to the module the morning of 2026-12-12): a bare binder target that reuses a local or parameter of its function or an enclosing one, a binder's target in scope, or a module variable is refused, read after or not. Class members do not count. The counter-variant <code>binders-no-reuse</code>.", apply(VARIANTS["binders-no-reuse"]), "ruled"),
        ("3b", "Superseded: (3) as decided on 2026-12-11, where a module variable does not count, so a binder over one shadows it (<code>binders-ignore-module</code>).", apply(VARIANTS["binders-ignore-module"]), "ruled"),
        ("4", "Keyworded <code>for var x</code>: a new binding that may shadow. Gone with design B (2026-12-13): a binder always declares, so the keyword says nothing.", None, None),
        ("5", "Superseded 2026-12-13 (ruled 2026-12-12, for consistency): a bare statement binder target behaves like a walrus. On an unbound name it declares; on a visible <code>var</code> it writes that binding; on a <code>let</code> or <code>const</code> it is a compile error; a comprehension's target as (3). Design C, the counter-variant <code>binders-write</code>.", apply(VARIANTS["binders-write"]), "ruled"),
        ("6", "As ruled (design B, owner, 2026-12-13: \"B\"): every binder target, a comprehension's included, is a declaring position: a fresh binding of its construct that shadows any visible name and never writes it. The read after the construct sees what it saw before, as today.", base, "ruled"),
    ]
    rows = []
    for key, text, model, stage in options:
        if model is None:
            rows.append(f"<tr><td>({key})</td><td>{text}</td><td class=\"n\">—</td><td class=\"n\">—</td><td class=\"n\">—</td></tr>")
            continue
        refused, same, wrong = tally(key, model, stage)
        rows.append(f"<tr><td>({key})</td><td>{text}</td><td class=\"n\">{refused}</td><td class=\"n\">{same}</td><td class=\"n\">{wrong}</td></tr>")
    rebind = "".join(f"<tr><td><code>{esc(p)}</code></td><td>{s}</td><td>{esc(py)}</td></tr>" for p, s, py in BINDER_REBIND)
    parse = "".join(f"<tr><td><code>{esc(p)}</code></td><td>{esc(o)}</td></tr>" for p, o in BINDER_PARSE)
    nested = [c for c in binders if c.frames[0].inner]
    bare = apply(VARIANTS["binders-ignore-module"])
    before = {c.key(): predict(judge(c, stage="ruled", model=bare)) for c in binders}
    module_left = [c for c in binders if before[c.key()].startswith("runs:")
                   and before[c.key()] != ctx.seen[c.key()]["python"]]  # fmt: skip
    module_same = [c for c in binders if before[c.key()].startswith("runs:")
                   and before[c.key()] == ctx.seen[c.key()]["python"]]  # fmt: skip
    ex = smallest(module_left)
    card.body = f"""
<ol>
<li>A binder target (<code>for</code>, <code>with … as</code>, <code>except … as</code>, a
<code>case</code> capture, a comprehension's <code>for</code>) is a declaring position (design B,
2026-12-13): it always makes a fresh binding for its construct, which shadows any visible name, and
never writes one. A bare walrus is the store position: it never declares.</li>
<li>The binding is var-like: a store in the body writes it (2026-12-11; REGIONS <code>rebindable</code>),
a comprehension's target included, which a walrus writes (2026-12-13, superseding the compile error kept
on 2026-12-12; Python's SyntaxError, SPY0704 today).</li>
<li>It is fresh per pass (owner, 2026-12-13: <q>fresh per pass yes</q>): a closure made in the body
captures that pass's binding, as C#'s <code>foreach</code> and Rust's <code>for</code>, and as
today's compiler does (Python shares one binding per loop: a deviation).</li>
<li>No keyword in a binder slot: <code>for var x</code> is gone (owner: <q>that means `for var` is gone
because there's no need, it always declares a fresh binding</q>); <code>for let x</code> is not offered
(open, additive later).</li>
<li>It replaces S2, and supersedes the binders rulings of 2026-12-11 (no reuse) and 2026-12-12 (a bare
binder writes like a walrus), kept as counter-variants.</li>
</ol>
<p>Over the {num("s2.binders", len(binders), card)} shapes that read after a binder
({num("s2.nested", len(nested), card)} of them after a binder nested in another):</p>
<div class="tablewrap"><table>
<thead><tr><th>Option</th><th>What it does</th><th class="n">Refused</th><th class="n">Runs, prints python's</th><th class="n">Runs, prints something else</th></tr></thead>
<tbody>{"".join(rows)}</tbody></table></div>
<p><b>What (3b) left:</b> {num("s2.module_left", len(module_left), card)} reads print a value
Python does not. Each reuses a <em>module</em> variable's name, which the 2026-12-11 ruling did not
count; S2 refused them. With {num("s2.module_same", len(module_same), card)} that print Python's
value (a comprehension's target, which Python also keeps from the function), the morning of
2026-12-12 refused them (<code>binders-no-reuse</code>), (5) wrote the module's variable, and as ruled
(6) each shadows it, as (3b) and today. Design B prints Python's value for every reuse Python keeps
from the function (a comprehension's target) and the outer value where Python's statement binder wrote
the function's local: (6)'s last column. The declare-or-write card on the start page compares the three
designs.</p>
<details><summary>The smallest read (3b) leaves different from Python</summary>
{example(ctx, ex, [("(3b), derived", observation(before[ex.key()])),
                   ("(5), binders write, derived", observation(predict(judge(ex, stage="ruled", model=apply(VARIANTS["binders-write"]))))),
                   ("As ruled (6), derived", observation(predict(judge(ex, stage="ruled"))))])}
</details>
<details><summary>A store to the target in the body, today (measured by hand)</summary>
<p>The specification says otherwise in three places: the #1974 B4 note ("A write to a
<code>for</code> target in the loop body is an error"), R-QS ("A name slot in a statement header …
is always a new <code>let</code> for that construct's body") and variable_scoping.md's N5 (targets
are "fresh bindings, fresh per iteration"). The compiler already treats most targets as var-like:</p>
<div class="tablewrap"><table><thead><tr><th>Program</th><th>sharpyc</th><th>Python</th></tr></thead>
<tbody>{rebind}</tbody></table></div>
<p>The <code>with</code> crash is a compiler bug under either reading. The comprehension's refusal is
retired as ruled (2026-12-13, B's exception dropped): the walrus writes the target, as C# runs its twin
(a lambda parameter reassigned).</p>
</details>
<details><summary>A keyword in a binder slot: gone (design B)</summary>
<p><code>var</code> is not a keyword today: <code>for var in [1, 2]: print(var)</code> runs and
prints 1 2, and <code>var = 3</code> is an ordinary store. <b>Decided 2026-12-12</b> (owner:
<q>yes</q>): <code>var</code> is #1974 B11's hard keyword, so both programs stop parsing, and a backtick
escape names the identifier. Under design B no binder slot takes it: a binder already declares, so
<code>for var x</code> stays the parse error it is today:</p>
<div class="tablewrap"><table><thead><tr><th>Program</th><th>sharpyc today</th></tr></thead>
<tbody>{parse}</tbody></table></div>
</details>"""  # fmt: skip
    return card


EXTENSION_SHAPES: Dict[str, Callable[[Config], bool]] = {
    # one new shape per existing read shape that a twin of the extension would duplicate
    "module-let-above": lambda c: c.module == "let",  # landed: the shapes it added
}  # fmt: skip


MODULE_LET = "let x: int = 1\ndef main() -> None:\n    print(x)\n"
# measured by hand (sharpyc fdb5a69b): the cache's excluded["module/let"] is the same refusal
MODULE_LET_SEEN = ("refused:SPY0340", "`let` declares a local binding and is not allowed at module level; "
                   "module-scope bindings are `const`: use 'const NAME[: T] = ...'")  # fmt: skip


def decision_extensions(ctx: Context) -> Card:
    card = Card("decisions-bound-extensions", "The bound's extensions", "")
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
            f"<li><b>{inline_md(what[0].upper() + what[1:])}.</b> "
            f"{num(f'ext.{ext}.shapes', cost, card)} shapes (every read and store shape a module "
            f"<code>const</code> has); {num(f'ext.{ext}.rows', len(rows), card)} rule-table rows, outside in the "
            f"committed mapping, would map {num(f'ext.{ext}.cells', cells, card)} cells (lines {lines}; "
            f"<code>MayRefuse</code> SPY0340). The mapping is not regenerated here: that needs the table's dump, "
            f"a C# test run.</li>"
        )  # fmt: skip
    landed = sorted((c for c in ctx.shapes if any(f.binding in ("static_after", "const_after") for f in c.frames)),
                    key=lambda c: (len(c.frames), len(render(c)), c.key()))  # fmt: skip
    ex = landed[0]
    excluded = ctx.meta.get("excluded", {}).get("module/let", "")
    card.body = f"""
<p>The model enumerates program shapes up to a bound. Slice 4 compared it with the C# rule table
(<code>name-resolution-rules.txt</code>): {num("ext.derived_rows", sum(e["category"] == "derived" for e in mapping.values()), card)} of the table's Read rows are derived and the rest are
outside the bound. A small extension brings whole rows in and keeps every existing shape.</p>
<p><b>Extension 1, a class member declared below its method: landed</b> (slice 5,
{num("ext.landed.shapes", len(landed), card)} shapes; model equals compiler on every one). The
smallest, and what today's compiler does:</p>
{example(ctx, ex, [])}
<p><b>Extension 2, a module <code>let</code>: landed</b> with the owner's ruling of 2026-12-11
(<q>{esc(RULING_CONST_WORDS)}</q>), which gives it a purpose: as ruled a module <code>let</code> is the
assign-once binding with a computed initializer, read bare (the module-const card).</p>
<ul class="options">{"".join(items)}</ul>
{code(MODULE_LET.rstrip())}
<p>Today's compiler (measured): {observation(MODULE_LET_SEEN[0])}, SPY0340 "Statement in a
declaration-only position": <q>{inline_md(MODULE_LET_SEEN[1])}</q>. The cache records the same for
<code>module/let</code> ({esc(excluded)}), and every added shape is refused today (measured); as
ruled each is its module-<code>const</code> twin.</p>"""
    return card


PARAMS_ORIGIN = (
    "**Parameters are `let`-like.** Reassigning one is an error. The escape is a shadow: "
    "`let s = s.strip()` or `var n = n`."
)


def inline_md(text: str) -> str:
    """A quoted comment's own emphasis and code spans, as html."""
    out = re.sub(r"`([^`]+)`", r"<code>\1</code>", esc(text))
    return re.sub(r"\*\*(.+?)\*\*", r"<b>\1</b>", out)


def decision_params(ctx: Context) -> Card:
    card = Card("decisions-params", "Are parameters let-like?", "")
    rejected = VARIANTS["parameters-let-like-now"]
    by_stage = {s: compare_variant(rejected, s, ctx) for s in STAGES}
    nums = {s: (num(f"params.b.{s}.changed", c.changed, card), num(f"params.b.{s}.refuse", c.count("run->refuse"), card),
                num(f"params.b.{s}.other", c.count("refuse->other"), card)) for s, c in by_stage.items()}  # fmt: skip
    card.body = f"""
<p>R-GV's B3 (<a href="{ISSUE.format(1974)}#issuecomment-6159692382">#1974</a>, the owner,
2026-10-14): <q>{inline_md(PARAMS_ORIGIN)}</q> No reason is recorded beyond the escape; the comment's
preamble says only that the October 2026 syntax review moved the binding model.</p>
<ul class="options">
<li><b>(a) Reassignable, as in C# and Python</b> (chosen): {num("params.a.changed", 0, card)}
shapes change at either stage; a parameter's cells are one value at every stage.</li>
<li><b>(b) <code>let</code>-like</b> (the variant <code>parameters-let-like-now</code>): today
{nums["today"][0]} shapes change ({nums["today"][1]} that run would be refused, {nums["today"][2]}
refused with another code); as ruled {nums["ruled"][0]} ({nums["ruled"][1]} and {nums["ruled"][2]}).</li>
</ul>
<p>The R-TI drafts (the parameter questions of 2026-12-09) were withdrawn.</p>"""
    return card


# ---- the owner's rulings of 2026-12-11: ruling 1 (a block declaration shadows) and ruling 2 -------
RULING1_WORDS = ("yes this should run, and it prints 10, because the x inside the block scope is "
                 "declared and shadows and then dies at the end of the scope, like Rust")
RULING1_SPEC = (
    ("statements.md:122", "annotated <code>x: T = e</code> declares a new variable (shadowing any existing one)"),
    ("variable_scoping.md:144", "In Stage 1 an annotated declaration (<code>x: T = ...</code>) also shadows (#1974)"),
    ("variable_scoping.md:147", "Block Scoping: all compound statement bodies introduce a new scope"),
)


def _residue(ctx: Context, model=None) -> List[Config]:
    return [c for c in ctx.shapes if c.use == "read"
            and (r := predict(judge(c, stage="ruled", model=model))).startswith("runs:")
            and r != ctx.seen[c.key()]["python"]]  # fmt: skip


def decision_block_shadow(ctx: Context) -> Card:
    from . import csharp

    card = Card("decisions-block-shadow", "A declaration in a block shadows, and ends with the block", "")
    left = [c for c in _residue(ctx) if any(fr.region in binding.BLOCK_FORMS for fr in c.frames)]
    local = [c for c in left if any(fr.binding != binding.NONE for fr in c.frames)]
    twins = [c for c in left if not csharp.no_twin(c)]
    cs0136 = [c for c in twins if ctx.seen[c.key()].get("csharp") == "refused:CS0136"]
    cs_same = [c for c in twins if csharp.same(predict(judge(c, stage="ruled")), ctx.seen[c.key()].get("csharp"))]
    changed = sum(predict(judge(c)) != ctx.seen[c.key()]["sharpy"] for c in left)
    ex = smallest(left)
    spec = "".join(f"<li><code>{esc(where)}</code>: {what}.</li>" for where, what in RULING1_SPEC)
    card.body = f"""
<p>A block declaration of a name an enclosing function already binds is a new binding that hides
the outer one to the end of the block; after the block the outer one is seen again. Owner: <q>{esc(RULING1_WORDS)}</q>.</p>
<p>It is today's behaviour: {num("blk.changed", changed, card)} verdicts change. The spec already says
it, so no table cell is unwritten:</p>
<ul>{spec}</ul>
<p>It stays a stated deviation from Python (<code>block-scoping-*</code> in
<code>docs/deviations.yaml</code>): Python prints the block's value. As ruled,
{num("blk.left", len(left), card)} reads after a block declaration print other than Python:
{num("blk.local", len(local), card)} shadow a local of the enclosing function and
{num("blk.module", len(left) - len(local), card)} a module variable (ruling 2 had made those unbound
reads; no-global, 2026-12-12, makes them read the module variable after the block again, as today).
{num("blk.twins", len(twins), card)} have a C# twin: C# refuses {num("blk.cs0136", len(cs0136), card)}
(a local that reuses an enclosing local's name, CS0136) and prints Sharpy's value for
{num("blk.cs_same", len(cs_same), card)} (a block local may hide a static field).</p>
<details><summary>The smallest one</summary>
{example(ctx, ex, [("As ruled, derived", observation(predict(judge(ex, stage="ruled")))),
                   ("C# twin (measured)", observation(ctx.seen[ex.key()].get("csharp")))])}
</details>"""  # fmt: skip
    return card


RULING2_WORDS = ("yes for `global x` for both reads and writes of module variables, binders counting "
                 "only module variables the function has declared")
RULING2_LEAN = ("if an outer function declaring `global x` makes `x` in its body refer to the global "
                "one, then a nested def sees the global by default. this kind of extends from a def "
                "being an open scope that its bindings are read as such from the nested ones")
RULING2_SPEC = (  # the sentences ruling 2 contradicts, outside the model
    ("variable_scoping.md:16", "N1: module-level names are visible throughout their scope"),
    ("variable_scoping.md:21", "N5's interim refusal: its premise is a module variable read bare"),
    ("variable_scoping.md:22", "N6: <code>global x</code> is for writing a binding outside the function"),
    ("variable_scoping.md:32", "\"To write a module variable from a function, declare <code>global x</code>\""),
    ("variable_scoping.md:269", "\"A module variable declared above the function is unaffected: the read binds it, as N1 describes\""),
    ("variable_scoping.md:305", "\"Reads need no declaration\""),
    ("variable_scoping.md:353", "\"A function reads a module variable declared below it\", and its example"),
    ("variable_scoping.md:369", "\"A store from a function to a module variable ... needs <code>global</code>\""),
    ("module_system.md:288", "a method reads a module variable its own field shadows"),
)
# Estimated by hand with a regex scan of the .spy sources (functions and methods that read a
# non-const module-level binding with no `global x` in them or a def around them), at 1ac62e77d.
REAL_CODE = {
    "stdlib": (61, 5, 21, 51, "math (<code>pi</code>), re (<code>IGNORECASE</code>, ...), random and socket "
               "(<code>_lock</code>, <code>_random</code>, <code>_default_timeout</code>), subprocess (<code>PIPE</code>)"),
    "fixtures": (4122, 93, 108, 289, "67 run (<code>.expected</code>), 25 <code>.error</code>; 35 under "
                 "<code>scoping/</code>, 11 <code>classes/</code>, 10 <code>basics/</code>"),
}
DEFERRED_QUALIFIER = (
    "new syntax", "a collision with an imported module of the same name", "no Python twin",
)


REACH_KEYS = frozenset(c.key() for c in binding.reach_configs())  # open item 21's shapes (2026-12-13)


def dated(ctx: Context) -> Context:
    """A decision card is the record of its day's models: its numbers are over the shapes before open item
    21's family (binding.reach_configs, appended 2026-12-13 after every decision on the page was taken).
    The current cards (where the rulings leave the language, the mental model, the three oracles, the
    tables) count every shape."""
    return replace(ctx, shapes=[c for c in ctx.shapes if c.key() not in REACH_KEYS])


def _workaround(c: Config) -> Config:
    """The program with `global x` added to the innermost def at or around the use."""
    fn = max(i for i, f in enumerate(c.frames) if f.kind in ("def", "lambda"))
    j = max(i for i in range(fn + 1) if c.frames[i].kind == "def")
    frames = list(c.frames)
    frames[j] = replace(frames[j], declared="global")
    return Config(c.module, tuple(frames), c.use)


def decision_global_reads(ctx: Context) -> Card:
    card = Card("decisions-global-reads", "Superseded: a module variable is read under global x too", "")
    shapes = ctx.shapes  # build_decisions passes the dated shapes
    bare = apply(VARIANTS["module-writes-need-global"])
    kept = apply(VARIANTS["global-kept"])  # the model as ruled from 2026-12-11 to 2026-12-12
    ruled = {c.key(): predict(judge(c, stage="ruled", model=kept)) for c in shapes}
    before = {c.key(): predict(judge(c, stage="ruled", model=bare)) for c in shapes}
    moved = [c for c in shapes if ruled[c.key()] != before[c.key()]]

    def runs(o: Optional[str]) -> bool:
        return bool(o) and o.startswith("runs:")

    refused = [c for c in moved if runs(before[c.key()]) and not runs(ruled[c.key()])]
    ran = [c for c in refused if runs(ctx.seen[c.key()]["sharpy"])]
    ran_py = [c for c in ran if ctx.seen[c.key()]["sharpy"] == ctx.seen[c.key()]["python"]]
    new = [c for c in moved if not runs(before[c.key()]) and runs(ruled[c.key()])]
    new_py = [c for c in new if ruled[c.key()] == ctx.seen[c.key()]["python"]]
    methods = [c for c in refused if c.use == "read" and c.frames[0].kind == "class"]
    binder = [c for c in refused if c.use == "read" and any(fr.region in binding.BINDERS for fr in c.frames)]
    binder_py = [c for c in binder if before[c.key()] == ctx.seen[c.key()]["python"]]
    rkx_id = "read-above-own-binding"
    rkx_now = [c for c in shapes if c.use == "read" and rkx_id in {cl.id for cl, _ in judge(c, stage="ruled", model=kept).fired}]
    rkx_before = [c for c in shapes if c.use == "read" and c not in rkx_now
                  and rkx_id in {cl.id for cl, _ in judge(c, stage="ruled", model=bare).fired}]  # fmt: skip
    rkx_module = [c for c in rkx_now if facts(c, "ruled", kept).outer[1] is None]
    seen_nested = [c for c in shapes if c.use == "read" and runs(ruled[c.key()])
                   and any(f.declared == "global" for f in c.frames[: facts(c).fn or 0])]  # fmt: skip
    work = {c.key(): _workaround(c) for c in ran}
    ok = [k for k, w in work.items() if runs(ctx.seen[w.key()]["sharpy"])
          and ctx.seen[w.key()]["sharpy"] == ctx.seen[w.key()]["python"]]  # fmt: skip
    blocked = [work[k] for k in work if k not in ok]
    w_block = [w for w in blocked if any(f.region in binding.BLOCK_FORMS for f in w.frames)]
    w_codes = sorted({ctx.seen[w.key()]["sharpy"] for w in blocked})
    changed, toward, away = models_agreement(ctx, kept, bare)
    rows = json.loads(MAPPING.read_text())
    table = sorted({e["line"] for t, e in rows.items() if e["category"] == "derived"
                    for k in e["shapes"] if k in before and before[k] != ruled[k]})  # fmt: skip
    table_shapes = sum(1 for t, e in rows.items() if e["category"] == "derived"
                       for k in e["shapes"] if k in before and before[k] != ruled[k])  # fmt: skip
    ex = smallest([c for c in ran_py if c.use == "read" and len(c.frames) == 1])
    wex = work[ex.key()]
    spec = "".join(f"<li><code>{esc(w)}</code>: {t}.</li>" for w, t in RULING2_SPEC)
    real = "".join(
        f"<li><b>{'The spy-sourced stdlib' if k == 'stdlib' else 'The integration fixtures'}:</b> "
        f"{num(f'r2.real.{k}.files', v[1], card)} of {v[0]:,} <code>.spy</code> files, "
        f"{num(f'r2.real.{k}.functions', v[2], card)} functions, {num(f'r2.real.{k}.sites', v[3], card)} "
        f"read sites; {v[4]}.</li>"
        for k, v in REAL_CODE.items()
    )
    card.body = f"""
<div class="callout"><p><b>Superseded 2026-12-12</b> by no-global (owner: <q>yes</q>): a function reads
a module variable bare again, and with Stage 2 writes it bare (the no-global card). This card is the
record of ruling 2 as decided. Its numbers compare the model as it was ruled then (the counter-variant
<code>global-kept</code>) with the same model reading the module variable bare
(<code>module-writes-need-global</code>). None of it is in the model as ruled; its read migration, its
spec sentences and its rule-table rows are off the work list.</p></div>
<p>A mutable module variable is seen in a function only after <code>global x</code>. Without it a
bare <code>x</code> never names the module's variable (with nothing else in scope, the read is a
plain unbound-name error, SPY0200). Module functions, classes, constants and imports stay bare.
Owner: <q>{inline_md(RULING2_WORDS)}</q>; and, of a nested def: <q>{inline_md(RULING2_LEAN)}</q>.</p>
<ul>
<li><b>A def nested in one that declares <code>global x</code></b>, and its lambdas and
comprehensions, read the module's variable through the ordinary open-scope rule: the declaration
makes <code>x</code> a name of the declaring def's scope. No special case:
{num("r2.nested_seen", len(seen_nested), card)} reads in a function nested in a declaring def run
and read the module. (The what-if "each def declares its own" went with the ruling.)</li>
<li><b>A binder</b> reusing a module variable the function declared <code>global</code> is refused
(R-MI, today's SPY0623); an undeclared one does not count.</li>
</ul>
<p><b>What it moves</b> (as ruled, against the same model with the module variable read bare):
{num("r2.changed", len(moved), card)} shapes. {num("r2.refused", len(refused), card)} that run are
refused; {num("r2.ran", len(ran), card)} of them run today and {num("r2.ran_py", len(ran_py), card)}
of those print Python's output. {num("r2.new", len(new), card)} refused become new locals
({num("r2.new_py", len(new_py), card)} print Python's output): a walrus that crossed into the module
(SPY0621) now makes a local of its own function, as Python's does; a bare store there needs
<code>let</code> once Stage 2 lands (ruling A). The rest change only the code.
Among the refused reads, {num("r2.methods", len(methods), card)} are in a method, and
{num("r2.binders", len(binder), card)} read after a binder that reuses the module name: the
{num("r2.binders.other", len(binder) - len(binder_py), card)} the binders ruling left printing another
value than Python, and {num("r2.binders.same", len(binder_py), card)} that printed Python's.</p>
<p><b>R-KX</b> is now simply use-before-declaration: {num("r2.rkx_before", len(rkx_before), card)}
reads above their own declaration with a module variable outside become plain unbound reads. R-KX
fires on {num("r2.rkx_now", len(rkx_now), card)} shapes as ruled; its module half survives only for
module constants and module <code>let</code>s ({num("r2.rkx_module", len(rkx_module), card)}).</p>
<p><b>The workaround</b> for every class it refuses is to add <code>global x</code> to the function.
Rendered and measured for the {len(ran)} refused reads that run today:
{num("r2.work.ok", len(ok), card)} run today and print Python's output.
{num("r2.work.blocked", len(blocked), card)} do not: {num("r2.work.block", len(w_block), card)} declare
<code>x</code> in a block and {len(blocked) - len(w_block)} reuse it as a binder's target, and
today's compiler refuses both under <code>global x</code> ({esc(", ".join(c.replace("refused:", "") for c in w_codes))};
R-MI and R-RK); Python refuses the annotated ones too.</p>
<p><b>C#.</b> This ruling moves Sharpy away from C#: C# reads a static field by bare name. Of the
{num("r2.cs.changed", changed, card)} twins it changes, {num("r2.cs.away", toward, card)} agreed with
C# and no longer do, and {num("r2.cs.toward", away, card)} move toward C#.</p>
<p><b>Unchanged:</b> a read at module level or in a class body is outside the model's bound (it is
not in a function). <code>mod.x</code> as a qualifier was considered and deferred: {esc("; ".join(DEFERRED_QUALIFIER))}.</p>
<p><b>No longer needed then:</b> the resolution <code>read-module &lt; binder-reuses-local</code> (no
module variable was seen where a binder reuses a local; no-global restores it). One claim was added,
<code>binding-under-declaration</code>: today's SPY0623 for a binder target or a block declaration
of a name declared <code>global</code> (R-MI, R-RK).</p>
<p><b>Outside the model, what it contradicts.</b> The spec:</p>
<ul>{spec}</ul>
<p>The rule table: {num("r2.table.shapes", table_shapes, card)} mapped shapes in
{num("r2.table.rows", len(table), card)} MustRun rows (lines {", ".join(map(str, table))}) say a
function reads the module variable bare.</p>
<div class="callout"><p><b>Real code</b> (estimated: a regex scan, not a compile):</p><ul>{real}</ul>
<p>Each needs <code>global x</code>, or the binding made a <code>const</code> where nothing writes it:
ruling C makes the stdlib's never-written ones <code>const</code> (its card).</p></div>
<details><summary>The smallest read it refuses, and its workaround</summary>
{example(ctx, ex, [("As ruled, derived", observation(ruled[ex.key()]))])}
{example(ctx, wex, [("As ruled, derived", observation(ruled[wex.key()]))])}
</details>"""  # fmt: skip
    return card


NESTED_WRITE = {"store": "x = 1", "aug": "x += 1", "global": "global x; x = 1", "nonlocal": "nonlocal x; x = 1"}
RULING_A_WORDS = "retire"
RULING_B_WORDS = "bare store writes. it's consistent"
RULING_C_WORDS = "const"


def decision_nested_write(ctx: Context) -> Card:
    card = Card("decisions-nested-global-write", "Writing a module variable from a def nested in one that declares it", "")
    keys = {u: f"{u} @ module:var/def+global/def" for u in NESTED_WRITE}
    shapes = {c.key(): c for c in ctx.shapes}
    rows = "".join(
        f"<tr><td><code>{esc(spelled)}</code></td><td>{observation(ctx.seen[keys[u]]['sharpy'])}</td>"
        f"<td>{observation(predict(judge(shapes[keys[u]], stage='ruled')))}</td>"
        f"<td>{observation(ctx.seen[keys[u]]['python'])}</td></tr>"
        for u, spelled in NESTED_WRITE.items()
    )
    b = compare_variant(VARIANTS["nonlocal-reaches-declared-global"], "ruled", ctx)
    card.body = f"""
<p>A nested def reads a module variable its enclosing function declared <code>global</code>.
Ruling B: it <em>writes</em> it with a bare store. Owner: <q>{esc(RULING_B_WORDS)}</q>. <b>Subsumed
2026-12-12</b> by no-global: with Stage 2 a bare store writes a module variable from any function,
declared or not, so the enclosing declaration no longer decides it. In
<code>def f0(): global x; def f1(): ...</code>:</p>
<div class="tablewrap"><table><thead><tr><th>f1's write</th><th>sharpyc today</th><th>As ruled (derived)</th><th>Python</th></tr></thead>
<tbody>{rows}</tbody></table></div>
<ul class="options">
<li><b>(c) A bare store writes through</b> (chosen; in the model as ruling A's claim
<code>bare-store-writes-through</code>, whose nearest visible binding is here the module's, seen
through the enclosing declaration). A redundant <code>global x</code> in the nested def is allowed
and means the same (the table's third row: one program, one answer). <code>nonlocal x</code> over it
stays refused (SPY0623), as Python refuses it (SyntaxError); during its deprecation
<code>nonlocal</code> keeps today's meaning (ruling A).</li>
<li><b>(a) It needs its own <code>global x</code></b>, as Python (rejected; moot since no-global, whose
bare store needs no declaration anywhere).</li>
<li><b>(b) <code>nonlocal x</code> reaches it</b> (rejected; <code>nonlocal-reaches-declared-global</code>):
{num("nw.b.changed", b.changed, card)} shape changes, refused to runs; Python refuses it.</li>
</ul>
<p>The two programs it lets run print other than Python (Python makes a new local for
<code>x = 1</code>, or raises UnboundLocalError for <code>x += 1</code>); both are refused today
(SPY0621), so no program that runs today changes meaning.</p>"""  # fmt: skip
    return card


def declaration_decides(model, decl: str, shapes: Sequence[Config]) -> Tuple[int, int, int]:
    """(shapes whose verdict differs with and without the `decl` declaration, of which the declared
    program runs, of which reads): the declaration as a use (`nonlocal x; x = 1` against
    `x = 1`), and a declaration over a read (against the same read with no declaration)."""
    def verdict(c: Config):
        j = judge(c, stage="ruled", model=model)
        return j.verdicts[0] if j.status == "derived" else None

    differs = runs = reads = 0
    for c in shapes:
        if c.use == decl:
            without = replace(c, use="store")
        elif c.use == "read" and any(f.declared == decl for f in c.frames):
            without = replace(c, frames=tuple(replace(f, declared="") for f in c.frames))
        else:
            continue
        v, w = verdict(c), verdict(without)
        if v != w:
            differs += 1
            runs += v[0] == "run"
            reads += v[0] == "run" and c.use == "read"
    return differs, runs, reads


def _fired(c: Config, cid: str, stage: str = "ruled", model=None) -> bool:
    return cid in {cl.id for cl, _ in judge(c, stage=stage, model=model).fired}


def decision_stage2(ctx: Context) -> Card:
    from . import csharp

    card = Card("decisions-stage2-nonlocal", "nonlocal is retired with Stage 2", "")
    old = VARIANTS["nonlocal-required"]
    cmp = compare_variant(old, "ruled", ctx)
    unstaged = compare_variant(VARIANTS["stage2-not-landed"], "ruled", ctx)
    through = [c for c in ctx.shapes if _fired(c, "bare-store-writes-through")]
    raises = sum(ctx.seen[c.key()]["python"].startswith("raises:") for c in through)
    walrus = sum(c.use == "walrus" for c in through)
    changed, toward, away = csharp.variant_agreement(old, ctx.shapes, ctx.seen, "ruled")
    nl = declaration_decides(binding.BASE, "nonlocal", ctx.shapes)
    gl = declaration_decides(binding.BASE, "global", ctx.shapes)
    nl_runs = sum(1 for c in ctx.shapes if (c.use == "nonlocal" or (c.use == "read" and any(f.declared == "nonlocal" for f in c.frames)))
                  and judge(c, stage="ruled").status == "derived" and judge(c, stage="ruled").verdicts[0][0] == "run")  # fmt: skip
    crossing = [c for c in ctx.shapes if _fired(c, "crossing")]
    needs_let = [c for c in ctx.shapes if _fired(c, "bare-store-needs-let")]
    card.body = f"""
<p>Owner: <q>{esc(RULING_A_WORDS)}</q>. Once Stage 2 (<a href="{ISSUE.format(1974)}">#1974</a>)
requires <code>let</code> (or an annotated declaration) for a new name, a bare store
(<code>x = e</code>, <code>x += e</code>, a walrus) never declares. In a nested def, a lambda (a
walrus) or a comprehension it writes the nearest visible binding of an enclosing function, with no
marker; a bare store to a name no visible binding holds is refused (a new name needs
<code>let</code>). That is #1974's own design (<q>bare <code>=</code> writes through to the nearest
existing binding</q>). Since 2026-12-12 (no-global) a module variable is written the same way, with
no <code>global x</code>; <code>global</code> is deprecated like <code>nonlocal</code>, and ruling B (a
nested def writes what its enclosing def declared) is subsumed.</p>
<p><b>In the model</b> (pending: nothing changes today): <code>bare-store-writes-through</code> fires on
{num("ra.through", len(through), card)} shapes, every one refused today (SPY0621), none printing
Python's output ({num("ra.walrus", walrus, card)} walruses; Python makes a new local, or raises for
{num("ra.raises", raises, card)} <code>x += 1</code>); <code>bare-store-needs-let</code> refuses
{num("ra.needs_let", len(needs_let), card)} bare stores to a name nothing visible binds.</p>
<ul class="options">
<li><b>Retire it</b> (chosen): <code>nonlocal</code> gets a deprecation path like
<code>auto</code>'s (a compiler work item; its diagnostics are not designed here). During the
deprecation a program that still writes <code>nonlocal x</code> is accepted with today's meaning
(and refused where today refuses it), so in the model its claims stay as they are: in all
{num("ra.nl.running", nl_runs, card)} shapes where <code>nonlocal</code> runs as ruled, the program
without it runs the same ({num("ra.nl.runs", nl[1], card)} differ). Where the two differ
({num("ra.nl.differs", nl[0], card)} shapes) the <code>nonlocal</code> is itself refused (no enclosing
binding, the function binds <code>x</code> itself, a <code>let</code>, or a binding below the def).</li>
<li><b>Keep it required</b> (the old rule, rejected; <code>nonlocal-required</code>):
{num("ra.old.changed", cmp.changed, card)} shapes refused (SPY0621) that run as ruled. C#:
{num("ra.cs.changed", changed, card)} twins change, {num("ra.cs.away", away, card)} away from C#'s
answer and {num("ra.cs.toward", toward, card)} toward it (a C# local function or lambda writes its
captured local with no marker).</li>
</ul>
<p><b>Stage 2 itself</b> (<code>stage2-not-landed</code> undoes it with A, B and no-global's writes):
{num("ra.s2.changed", unstaged.changed, card)} shapes, {num("ra.s2.run", unstaged.count("run->refuse"), card)}
of them refused without it, {num("ra.s2.new", unstaged.count("refuse->run"), card)} new locals (each
Python's answer) that it refuses, {num("ra.s2.other", unstaged.count("refuse->other"), card)} codes.</p>
<p><b><code>global x</code> still decides {num("ra.gl.runs", gl[1], card)}</b> that run with it and
differ without it ({num("ra.gl.reads", gl[2], card)} reads, {gl[1] - gl[2]} writes): where the
function, or one enclosing it, binds <code>x</code> too, the declaration names the module's variable
past it. Deprecated with Stage 2 (no-global), it keeps that meaning until it is removed.</p>
<p><b>Left deciding little:</b> <code>crossing</code> (SPY0621) keeps
{num("ra.crossing", len(crossing), card)} shapes, a bare store from a nested def past a binding an
enclosing function makes below it (R-KX's store half; Python makes a new local);
<code>cannot-declare-crossing</code> fires on one, beside <code>crossing</code> and with its code (a
lambda's walrus over a module variable past a later enclosing binding). <b>Not modelled</b> of Stage 2: its refusal code
(no sentence names one); tuple and star targets; a type that changes on write-through.</p>"""  # fmt: skip
    return card


# ---- ruling C (2026-12-11): the stdlib's never-written module variables become `const` ----------
# Measured at 1ac62e77d (src/ unchanged since). The 16 a stdlib function reads by bare name (ruling 2's
# scope), with whether a function writes it under `global x` and the probe that compiles it as const.
STDLIB_READ_BARE = (  # file, name, initializer, written under global (line), const probe
    ("math_module.spy", "pi", "3.141592653589793", None, "literal"),
    ("re_module.spy", "IGNORECASE", "2", None, "literal"),
    ("re_module.spy", "MULTILINE", "8", None, "literal"),
    ("re_module.spy", "DOTALL", "16", None, "literal"),
    ("re_module.spy", "VERBOSE", "64", None, "literal"),
    ("subprocess_module.spy", "PIPE", "-1", None, "literal"),
    ("socket_module.spy", "AF_INET", "AddressFamily.InterNetwork as! int", None, "enum-cast"),
    ("socket_module.spy", "SOCK_STREAM", "SocketType.Stream as! int", None, "enum-cast"),
    ("socket_module.spy", "IPPROTO_IP", "ProtocolType.IP as! int", None, "enum-cast"),
    ("socket_module.spy", "IPPROTO_TCP", "ProtocolType.Tcp as! int", None, "enum-cast"),
    ("socket_module.spy", "IPPROTO_UDP", "ProtocolType.Udp as! int", None, "enum-cast"),
    ("socket_module.spy", "SOL_SOCKET", "SocketOptionLevel.Socket as! int", None, "enum-cast"),
    ("socket_module.spy", "_lock", "Lock()", None, "call"),
    ("random_module.spy", "_lock", "Lock()", None, "call"),
    ("socket_module.spy", "_default_timeout", "None", 581, None),
    ("random_module.spy", "_random", "SysRandom()", 16, None),
)
STDLIB_DIR = "src/Sharpy.Stdlib/spy"
# Every module-level variable of the spy-sourced stdlib (a regex scan for `NAME: T = e` at column 0):
# files with one, variables, never written, written under `global x`; and the whole-stdlib compile.
STDLIB_ALL = {"files": 61, "with": 17, "vars": 114, "never": 112, "written": 2}
STDLIB_COMPILE = (
    "All 112 never-written variables made <code>const</code> in a scratch copy of the stdlib, and "
    "<code>global x</code> added to every function that reads one of the 2 written ones: "
    "<code>sharpyc project stdlib.spyproj</code> compiles it, 0 errors and the same 21 warnings as "
    "the unchanged stdlib. In the emitted C#, 78 become a C# <code>const</code> (a literal) and 34 a "
    "guarded <code>ref readonly</code> static property (a computed initializer)"
)
# The fixtures' 172 module variables some function reads by bare name, classified (counts only).
FIXTURE_CONST = (
    ("never written: a literal", 66), ("never written: a call", 57), ("never written: another expression", 21),
    ("never written: a collection literal", 2), ("never rebound, mutated in place (a collection)", 5),
    ("written under <code>global x</code>: a literal", 14), ("written under <code>global x</code>: a collection", 5),
    ("not an annotated declaration (two <code>.error</code> fixtures)", 2),
)
CONST_SPEC = ("statements.md:303", "Constants are declared with <code>const</code> and are assign-once. The "
              "initializer may be any expression: a compile-time constant lowers to C# <code>const</code>, "
              "anything else to <code>static readonly</code>")
CONST_PROBES = (  # what, program, measured with sharpyc @ 1ac62e77d
    ("a literal (math.pi)", "const pi: float = 3.141592653589793\ndef f() -> float:\n    return pi * 2.0\ndef main() -> None:\n    print(f())\n", "runs:6.283185307179586\n"),
    ("an enum cast (socket.AF_INET)", "from system.net.sockets import AddressFamily\nconst AF_INET: int = AddressFamily.InterNetwork as! int\ndef f() -> int:\n    return AF_INET\ndef main() -> None:\n    print(f())\n", "runs:2\n"),
    ("a constructor call used by <code>with</code> (_lock)", "from threading import Lock\nconst _lock: Lock = Lock()\ndef f() -> int:\n    with _lock:\n        return 1\ndef main() -> None:\n    print(f())\n", "runs:1\n"),
    ("a mutable list, mutated through a method", "const calls: list[int] = []\ndef f() -> None:\n    calls.append(1)\ndef main() -> None:\n    f()\n    f()\n    print(calls)\n", "runs:[1, 1]\n"),
    ("a mutable dict, mutated by a subscript store", "const cache: dict[str, int] = {}\ndef f() -> None:\n    cache[\"a\"] = 1\ndef main() -> None:\n    f()\n    print(cache)\n", "runs:{'a': 1}\n"),
    ("rebinding a const under <code>global</code>", "const n: int = 1\ndef f() -> None:\n    global n\n    n = 2\ndef main() -> None:\n    f()\n", "refused:SPY0225"),
    ("rebinding a const bare", "const calls: list[int] = []\ndef main() -> None:\n    calls = [2]\n", "refused:SPY0225"),
)


RULING_CONST_WORDS = "give const its usual meaning"
# The ruling as put to the owner (option 3, the coordinator's words) and the two it was chosen over.
# Options 1 and 2 are this page's reconstruction: only option 3's wording was relayed.
CONST_OPTIONS = (
    ("Keep <code>const</code> as it is (assign-once, any initializer): all 112 never-written stdlib "
     "variables become <code>const</code>, as ruling C was first recorded.", False),
    ("<code>const</code> is a compile-time constant only, and the 34 with a computed initializer stay module "
     "variables, read under <code>global x</code> (ruling 2).", False),
    ("<code>const</code> is a compile-time constant (immutable value and binding); <code>let</code> is an "
     "assign-once binding at any level, the module's included, whose object may be mutable; every existing "
     "<code>const</code> with a computed initializer becomes <code>let</code>; a module-level <code>let</code> is "
     "read bare like a <code>const</code> (neither can be rebound).", True),
)
# Measured with sharpyc @ 1ac62e77d (src/ unchanged since): what each position takes today.
LET_PROBES = (
    ("a module <code>let</code>, read by a function", "let x: int = 1\ndef main() -> None:\n    print(x)\n", "refused:SPY0340"),
    ("a module <code>let</code>, stored to bare from a function", "let x: int = 1\ndef main() -> None:\n    x = 2\n", "refused:SPY0621"),
    ("a class-body <code>let</code>", "class C:\n    let k: int = 1\ndef main() -> None:\n    print(C.k)\n", "refused:SPY0340"),
    ("a class-body <code>const</code> with a computed initializer", "def seven() -> int:\n    return 7\nclass C:\n    const K: int = seven()\ndef main() -> None:\n    print(C.K)\n", "runs:7\n"),
    ("a local <code>const</code> with a literal initializer", "def main() -> None:\n    const k: int = 3\n    print(k)\n", "runs:3\n"),
    ("a local <code>const</code> with a computed initializer", "def main() -> None:\n    const k: int = len([1, 2])\n    print(k)\n", "runs:2\n"),
    ("a local <code>const</code> rebound", "def main() -> None:\n    const k: int = 3\n    k = 4\n", "refused:SPY0225"),
)  # fmt: skip
# The spec's and the compiler's definition of a compile-time constant (what lowers to C# `const`).
CONST_DEFINITION = (  # (file, text): the page shows the line the text is found on (cite)
    ("function_default_parameters.md", "A `const` declaration is a compile-time constant only when its "
     "**declared type** is C#-const-eligible"),
    ("src/Sharpy.Compiler/Semantic/ConstEligibility.cs", "A <c>const</c> is a C# compile-time constant iff"),
)
# Every existing `const` declaration in the fixtures (Integration/TestFixtures and Conformance; the
# spy-sourced stdlib has none), by position and by whether its initializer is a compile-time constant:
# for a fixture that compiles, what sharpyc emits (a C# `const`, or not); for one that is refused, the
# initializer read by hand (a call, lambda, comprehension or collection is computed; a literal is not).
# "cycle": a fixture refused for a cyclic initializer (SPY0278), so it has no answer.
FIXTURE_CONSTS = {  # position: (compile-time constant, computed, cycle or unknown)
    "module": (77, 26, 6),
    "class body": (74, 20, 11),
    "function body": (10, 1, 0),
}
STDLIB_SPLIT = (78, 34)  # the 112 never-written stdlib variables: a C# `const` / a computed initializer

# ---- a class-body `let` (owner, 2026-12-12) --------------------------------------------------------
CLASS_LET_WORDS = ("class-body should be instance, because we have `@static` and that would mean `let` is "
                   "implicitly static in class bodies. at module level it makes sense because the way we model "
                   "modules is a class with only static readonly or const members or nested def/classes.")
CLASS_OPTIONS = (  # the class-body choice as put (the module-const card, 2026-12-11), and the one chosen
    ("a class-body <code>let</code> is an assign-once <b>static</b> member (C# <code>static readonly</code>), as "
     "at module level", False),
    ("a class-body <code>let</code> is an assign-once <b>instance</b> member (C# <code>readonly</code>)", True),
    ("computed class constants keep another spelling: a <code>@static</code> field (rebindable, so assign-once "
     "is lost) or a read-only static property", False),
    ("a class-body <code>const</code> keeps any initializer (the ruling holds at module and function level "
     "only)", False),
)  # fmt: skip
# Measured with sharpyc @ 1ac62e77d (src/ unchanged since), for what the ruling leaves open: "spell"
# (what `@static` takes), "assign" (where an instance member may be assigned today: a plain field, and
# `@final`, today's assign-once instance field), "static" (a class-body `const` is a static member) and
# "host" (the other type bodies the 20 computed class constants sit in).
CLASS_PROBES = (
    ("spell", "<code>@static</code> on a field, stored through the class", "class C:\n    @static\n    x: int = 1\ndef main() -> None:\n    C.x = 2\n    print(C.x)\n", "runs:2\n"),
    ("spell", "<code>@static</code> on a computed field", "def seven() -> int:\n    return 7\nclass C:\n    @static\n    x: int = seven()\ndef main() -> None:\n    print(C.x)\n", "runs:7\n"),
    ("spell", "<code>@static</code> on a <code>const</code>", "class C:\n    @static\n    const K: int = 1\ndef main() -> None:\n    print(C.K)\n", "refused:SPY0105"),
    ("spell", "<code>@static</code> on a <code>let</code>", "class C:\n    @static\n    let k: int = 1\ndef main() -> None:\n    print(C.k)\n", "refused:SPY0105"),
    ("spell", "a class-body <code>let</code>, read through an instance", "class C:\n    let k: int = 1\ndef main() -> None:\n    print(C().k)\n", "refused:SPY0203"),
    ("spell", "<code>@static @final</code> on a computed field", "def seven() -> int:\n    return 7\nclass C:\n    @static\n    @final\n    x: int = seven()\ndef main() -> None:\n    print(C.x)\n", "runs:7\n"),
    ("spell", "<code>@static @final</code> on a computed field, stored through the class", "def seven() -> int:\n    return 7\nclass C:\n    @static\n    @final\n    x: int = seven()\ndef main() -> None:\n    C.x = 2\n    print(C.x)\n", "crashes:SPY0908"),
    ("assign", "a field reassigned in <code>__init__</code>", "class C:\n    x: int = 1\n    def __init__(self) -> None:\n        self.x = 2\ndef main() -> None:\n    print(C().x)\n", "runs:2\n"),
    ("assign", "a field without an initializer, set in <code>__init__</code>", "class C:\n    x: int\n    def __init__(self) -> None:\n        self.x = 2\ndef main() -> None:\n    print(C().x)\n", "runs:2\n"),
    ("assign", "a field without an initializer, never set", "class C:\n    x: int\ndef main() -> None:\n    print(C().x)\n", "runs:0\n"),
    ("assign", "a field set twice in <code>__init__</code>", "class C:\n    x: int\n    def __init__(self) -> None:\n        self.x = 2\n        self.x = 3\ndef main() -> None:\n    print(C().x)\n", "runs:3\n"),
    ("assign", "a field stored in a method", "class C:\n    x: int = 1\n    def bump(self) -> None:\n        self.x = 9\ndef main() -> None:\n    c = C()\n    c.bump()\n    print(c.x)\n", "runs:9\n"),
    ("assign", "a field stored from outside, after construction", "class C:\n    x: int = 1\ndef main() -> None:\n    c = C()\n    c.x = 5\n    print(c.x)\n", "runs:5\n"),
    ("assign", "a <code>@final</code> field reassigned in <code>__init__</code>", "class C:\n    @final\n    x: int = 1\n    def __init__(self) -> None:\n        self.x = 2\ndef main() -> None:\n    print(C().x)\n", "runs:2\n"),
    ("assign", "a <code>@final</code> field without an initializer, set twice in <code>__init__</code>", "class C:\n    @final\n    x: int\n    def __init__(self) -> None:\n        self.x = 2\n        self.x = 3\ndef main() -> None:\n    print(C().x)\n", "runs:3\n"),
    ("assign", "a <code>@final</code> field stored in a method", "class C:\n    @final\n    x: int = 1\n    def bump(self) -> None:\n        self.x = 9\ndef main() -> None:\n    c = C()\n    c.bump()\n    print(c.x)\n", "refused:SPY0440"),
    ("assign", "a <code>@final</code> field stored from outside, after construction", "class C:\n    @final\n    x: int = 1\ndef main() -> None:\n    c = C()\n    c.x = 2\n    print(c.x)\n", "crashes:SPY0908"),
    ("static", "a class-body <code>const</code>, read through the class", "class C:\n    const K: int = 1\ndef main() -> None:\n    print(C.K)\n", "runs:1\n"),
    ("static", "a class-body <code>const</code>, read through an instance", "class C:\n    const K: int = 1\ndef main() -> None:\n    print(C().K)\n", "crashes:SPY0908"),
    ("static", "a class-body <code>const</code>, stored through <code>self</code> in <code>__init__</code>", "class C:\n    const K: int = 1\n    def __init__(self) -> None:\n        self.K = 2\ndef main() -> None:\n    print(C().K)\n", "crashes:SPY0908"),
    ("static", "a class-body <code>const</code>, stored through the class", "class C:\n    const K: int = 1\ndef main() -> None:\n    C.K = 2\n", "crashes:SPY0908"),
    ("host", "an interface <code>const</code>, computed", "def seven() -> int:\n    return 7\ninterface I:\n    const K: int = seven()\ndef main() -> None:\n    print(I.K)\n", "runs:7\n"),
    ("host", "an interface <code>@static</code> field, computed", "def seven() -> int:\n    return 7\ninterface I:\n    @static\n    v: int = seven()\ndef main() -> None:\n    print(I.v)\n", "crashes:SPY0908"),
    ("host", "an interface <code>let</code>", "interface I:\n    let k: int = 1\ndef main() -> None:\n    print(I.k)\n", "refused:SPY0340"),
    ("host", "a struct <code>let</code>", "struct P:\n    let k: int = 1\ndef main() -> None:\n    print(P().k)\n", "refused:SPY0203"),
)  # fmt: skip
# The fixtures' 20 class-body `const`s with a computed initializer (FIXTURE_CONSTS["class body"][1]):
# (file under src/Sharpy.Compiler.Tests, line, the declaration as written, its host type's keyword).
# The last three are in fixtures refused for another reason (SPY0619), the initializer read by hand.
CLASS_COMPUTED = (
    ("Integration/TestFixtures/constants/const_class_level_chain_runs_1728.spy", 5, "const B: int = C.A + 1", "class"),
    ("Integration/TestFixtures/constants/const_given_clr_static_computed_2432.spy", 8, "const P: bool = not BitConverter.is_little_endian", "class"),
    ("Integration/TestFixtures/constants/const_bare_static_prop_sibling_2432.spy", 8, "const c: int = x", "class"),
    ("Integration/TestFixtures/classes/class_body_sibling_reads_2384.spy", 43, "const C2: int = s", "class"),
    ("Integration/TestFixtures/classes/class_body_sibling_reads_2384.spy", 75, "const C2: int = s", "struct"),
    ("Integration/TestFixtures/classes/class_body_sibling_reads_2384.spy", 105, "const C2: int = s", "class"),
    ("Integration/TestFixtures/classes/static_prop_in_static_init_2396.spy", 14, "const C: int = sp", "class"),
    ("Integration/TestFixtures/classes/static_prop_in_static_init_2396.spy", 31, "const K: int = later()", "class"),
    ("Integration/TestFixtures/classes/static_init_source_order_0001.spy", 11, "const C: int = Host.sp", "class"),
    ("Integration/TestFixtures/scoping/nested_type_read_controls_2423.spy", 54, "const A: int = T.v", "interface"),
    ("Integration/TestFixtures/scoping/nested_type_read_controls_2423.spy", 55, "const D: int = U.v", "interface"),
    ("Integration/TestFixtures/scoping/interface_const_forward_read_2423.spy", 4, "const B: int = [v0 for v0 in [K]][0]", "interface"),
    ("Integration/TestFixtures/scoping/interface_const_forward_read_2423.spy", 5, "const C: int = [v0 for v0 in [T.v]][0]", "interface"),
    ("Integration/TestFixtures/scoping/interface_const_forward_read_2423.spy", 6, "const D: int = (lambda: T.v)()", "interface"),
    ("Integration/TestFixtures/scoping/interface_const_forward_read_2423.spy", 7, "const E: int = [T.v for v0 in [1]][0]", "interface"),
    ("Conformance/NameResolutionSeed/C11.spy", 7, "const K: int = seven()", "class"),
    ("Conformance/NameResolutionSeed/C12.spy", 5, "const K: int = s + one()", "class"),
    ("Integration/TestFixtures/scoping/nested_type_read_at_or_after_2423.spy", 38, "const B: int = [v0 for v0 in [T.v]][0]", "interface"),
    ("Integration/TestFixtures/scoping/nested_type_read_at_or_after_2423.spy", 39, "const C: int = (lambda p: int = T.v: p)()", "interface"),
    ("Conformance/NameResolutionSeed/C08.spy", 10, "const K: int = seven()", "class"),
)  # fmt: skip
CLASS_MEMBERS = ("field", "static", "const")
# The owner's answers to the four questions the class-body ruling left (2026-12-12): (words, what was decided).
CLASS_ANSWERS = (
    ("keep let only", "a class-body <code>let</code> replaces <code>@final</code> on a field, which is deprecated "
     "(the path of <code>auto</code> and <code>nonlocal</code>); <code>@final</code> on a class or a method is untouched"),
    ("i would do strict once-only", "an instance <code>let</code> is assigned in its initializer or in "
     "<code>__init__</code>, exactly once; a second assignment is a compile error. A stated departure from the "
     "CLR default (a C# <code>readonly</code> field, and today's <code>@final</code>, may be set any number of "
     "times in a constructor); the defect it names: a member declared assign-once that a constructor sets twice "
     "is not what its declaration says"),
    ("`@static let` yep", "a computed class constant is <code>@static let</code>; <code>@static @final</code> "
     "keeps working during the deprecation"),
    ("sure. make sure it's tracked", "the 8 computed interface <code>const</code>s stay computed "
     "<code>const</code>s until #2383 is fixed, and the diagnostic for a non-constant <code>const</code> waits "
     "on the same fix for an interface"),
)  # fmt: skip
# "Exactly once" on the paths through `__init__` (ruling 2's investigation): each case measured with
# today's `@final` (sharpyc @ 1ac62e77d, src/ unchanged since), and a PROPOSED verdict (not ruled).
# Ruled 2026-12-12 (owner: "accept"): every row of CLASS_ONCE as proposed, the rule as put, and its basis.
ONCE_WORDS = "accept"
ONCE_RULE = ("On every path through `__init__`, the member is assigned exactly once, by a plain `self.x = …` "
             "written directly in `__init__`'s own body, and it is not read before that. An initializer at the "
             "declaration counts as the one assignment.")
ONCE_BASIS = ("The instance `let` lowers to C# `readonly`, but `readonly` backstops only \"never written after "
              "construction\"; \"assigned on every path\" and \"assigned at most once\" are enforced by Sharpy's own "
              "analysis alone, which is conservative: when it cannot prove exactly once it refuses, so the failure "
              "mode is refusing a correct program, not admitting a wrong one.")
# The diagnostics (owner, 2026-12-12: "sure"): (what is refused, its code). The new code's number is the
# implementation's to allocate, in the semantic range.
CODES_WORDS = "sure"
CODES_FOLD_WORDS = "fold it into SPY0252, and leave deprecation to the implementation plan"  # owner, 2026-12-12
CLASS_CODES = (
    ("assigned outside <code>__init__</code>", "SPY0440 (stays)"),
    ("not assigned on every path", "SPY0252 (reused: the analysis a struct's <code>__init__</code> already runs)"),
    ("read in <code>__init__</code> before its assignment", "SPY0252 (the same fact, seen from the read; owner: "
     "\"fold it into SPY0252\")"),
    ("assigned more than once", "a new code in the semantic range, its number allocated by the implementation"),
)
CLASS_ONCE = (  # (case, program, today's @final, the verdict (ruled 2026-12-12), why)
    ("<code>if</code>/<code>else</code>, each branch assigns once", "class C:\n    @final\n    x: int\n    def __init__(self, f: bool) -> None:\n        if f:\n            self.x = 1\n        else:\n            self.x = 2\ndef main() -> None:\n    print(C(False).x)\n", "runs:2\n", "accept", "once on every path"),
    ("<code>if</code> without <code>else</code>: the other path assigns nothing", "class C:\n    @final\n    x: int\n    def __init__(self, f: bool) -> None:\n        if f:\n            self.x = 1\ndef main() -> None:\n    print(C(False).x)\n", "runs:0\n", "refuse", "a path leaves it unassigned; today it reads the CLR default, a silently wrong value"),
    ("a loop assigns in its body", "class C:\n    @final\n    x: int\n    def __init__(self) -> None:\n        for i in range(3):\n            self.x = i\ndef main() -> None:\n    print(C().x)\n", "runs:2\n", "refuse", "the back edge reaches the store again (and the loop may not run)"),
    ("an early <code>return</code> before the assignment", "class C:\n    @final\n    x: int\n    def __init__(self, f: bool) -> None:\n        if f:\n            return\n        self.x = 1\ndef main() -> None:\n    print(C(True).x)\n", "runs:0\n", "refuse", "the return leaves it unassigned"),
    ("an early <code>return</code> after the assignment", "class C:\n    @final\n    x: int\n    def __init__(self, f: bool) -> None:\n        self.x = 1\n        if f:\n            return\ndef main() -> None:\n    print(C(True).x)\n", "runs:1\n", "accept", "once before every exit"),
    ("a helper method called from <code>__init__</code> assigns", "class C:\n    @final\n    x: int\n    def __init__(self) -> None:\n        self.setup()\n    def setup(self) -> None:\n        self.x = 1\ndef main() -> None:\n    print(C().x)\n", "refused:SPY0440", "refuse", "only <code>__init__</code>'s own body assigns (today's rule)"),
    ("the initializer and an <code>__init__</code> assignment", "class C:\n    @final\n    x: int = 1\n    def __init__(self) -> None:\n        self.x = 2\ndef main() -> None:\n    print(C().x)\n", "runs:2\n", "refuse", "the initializer is the first assignment"),
    ("two assignments in <code>__init__</code>", "class C:\n    @final\n    x: int\n    def __init__(self) -> None:\n        self.x = 2\n        self.x = 3\ndef main() -> None:\n    print(C().x)\n", "runs:3\n", "refuse", "the second assignment (the ruling's own case)"),
    ("an augmented assignment after the first", "class C:\n    @final\n    x: int\n    def __init__(self) -> None:\n        self.x = 2\n        self.x += 1\ndef main() -> None:\n    print(C().x)\n", "runs:3\n", "refuse", "an augmented store is a second assignment"),
    ("an augmented assignment in a method", "class C:\n    @final\n    x: int = 1\n    def bump(self) -> None:\n        self.x += 1\ndef main() -> None:\n    c = C()\n    c.bump()\n    print(c.x)\n", "refused:SPY0440", "refuse", "outside <code>__init__</code> (today's rule)"),
    ("a subclass's <code>__init__</code> assigns the base's member", "class B:\n    @final\n    x: int = 1\nclass D(B):\n    def __init__(self) -> None:\n        super().__init__()\n        self.x = 2\ndef main() -> None:\n    print(D().x)\n", "refused:SPY0440", "refuse", "only the declaring type assigns it (today's rule)"),
    ("a subclass's <code>__init__</code> leaves it to the base", "class B:\n    @final\n    x: int\n    def __init__(self) -> None:\n        self.x = 1\nclass D(B):\n    def __init__(self) -> None:\n        super().__init__()\ndef main() -> None:\n    print(D().x)\n", "runs:1\n", "accept", "the base's <code>__init__</code> assigns it once"),
    ("a def nested in <code>__init__</code> assigns", "class C:\n    @final\n    x: int\n    def __init__(self) -> None:\n        def set_it() -> None:\n            self.x = 1\n        set_it()\ndef main() -> None:\n    print(C().x)\n", "crashes:SPY0908", "refuse", "a nested def is not <code>__init__</code>'s body (today C#'s CS0191)"),
    ("no initializer, never assigned", "class C:\n    @final\n    x: int\ndef main() -> None:\n    print(C().x)\n", "runs:0\n", "refuse", "no path assigns it (a struct's field is SPY0252 today)"),
    ("read in <code>__init__</code> before the assignment", "class C:\n    @final\n    x: int\n    def __init__(self) -> None:\n        print(self.x)\n        self.x = 1\ndef main() -> None:\n    print(C().x)\n", "runs:0\n1\n", "refuse", "the read sees the CLR default (as SPY0600 for a local)"),
    ("<code>try</code> assigns, its handler assigns", "class C:\n    @final\n    x: int\n    def __init__(self, s: str) -> None:\n        try:\n            self.x = int(s)\n        except ValueError:\n            self.x = 0\ndef main() -> None:\n    print(C(\"z\").x)\n", "runs:0\n", "refuse (conservative)", "an exception edge may leave the try after its store, so the handler's store may be a second one; C# accepts it"),
    ("<code>__init__</code> assigns another instance's member", "class C:\n    @final\n    x: int\n    def __init__(self, n: int) -> None:\n        self.x = n\n        if n > 0:\n            o = C(0)\n            o.x = 5\ndef main() -> None:\n    print(C(1).x)\n", "crashes:SPY0908", "refuse", "only <code>self.x</code> (today C#'s CS0191)"),
    ("a struct's <code>__init__</code> assigns twice", "struct P:\n    @final\n    x: int\n    def __init__(self) -> None:\n        self.x = 2\n        self.x = 3\ndef main() -> None:\n    print(P().x)\n", "runs:3\n", "refuse", "the same rule in a struct, once in each <code>__init__</code>"),
)  # fmt: skip
# What the compiler's flow analysis gives today, by probe: a local `let` takes no deferred assignment, and a
# bare local declaration read on a path that does not assign it is SPY0600 (DefiniteAssignmentAnalysis).
CLASS_FLOW = (
    ("a local <code>let</code> without an initializer", "def main() -> None:\n    let k: int\n    k = 1\n    print(k)\n", "refused:SPY0104"),
    ("a bare local assigned on one branch, then read", "def f(b: bool) -> None:\n    k: int\n    if b:\n        k = 1\n    print(k)\ndef main() -> None:\n    f(True)\n", "refused:SPY0600"),
)  # fmt: skip
# `@final` on a field (what the deprecation migrates): fixture lines, none in the spy-sourced stdlib (whose
# three `@final`s are on classes). The C# tests' inline sources are not counted.
FINAL_FIELDS = (
    ("Integration/TestFixtures/nested_validator_lookup_1461.spy", (65,)),
    ("Integration/TestFixtures/structs/final_field_struct.spy", (2, 5)),
    ("Integration/TestFixtures/classes/final_field_invalid_method.spy", (2,)),
    ("Integration/TestFixtures/classes/final_field_valid.spy", (2, 5)),
    ("Integration/TestFixtures/classes/final_field_derived.spy", (2,)),
    ("Integration/TestFixtures/builtins/constructor_reference_user_class.spy", (47, 50)),
)


def final_fields(text: str) -> List[int]:
    """The lines of `text` that hold a bare `@final` decorating a field (the next line that is not a
    decorator or blank declares `name: T`, not a def, type, property or event)."""
    lines = text.split("\n")
    found = []
    for i, line in enumerate(lines):
        if line.strip() != "@final":
            continue
        j = i + 1
        while j < len(lines) and (not lines[j].strip() or lines[j].strip().startswith("@")):
            j += 1
        nxt = lines[j].strip() if j < len(lines) else ""
        if re.match(r"\w+\s*:", nxt) and not re.match(r"(async\s+)?(def|class|struct|interface|enum|union|property|event)\b", nxt):
            found.append(i + 1)
    return found


def class_member_groups(shapes: Sequence[Config]) -> Tuple[int, int]:
    """The shapes whose class body binds a member, grouped by everything but which member (a field, a
    `@static` field or a `const`; above or below the method is kept): (the groups of two members or
    more, the groups whose members differ in verdict or output at either stage)."""
    groups: Dict[tuple, Dict[str, tuple]] = {}
    for c in shapes:
        i = next((i for i, f in enumerate(c.frames) if f.kind == "class"), None)
        if i is None or c.frames[i].binding.replace(binding.AFTER, "") not in CLASS_MEMBERS:
            continue
        member = c.frames[i].binding.replace(binding.AFTER, "")
        after = binding.AFTER if c.frames[i].binding.endswith(binding.AFTER) else ""
        rest = c.frames[:i] + (replace(c.frames[i], binding="*" + after),) + c.frames[i + 1:]
        groups.setdefault((c.module, c.use, rest), {})[member] = tuple(predict(judge(c, stage=s)) for s in STAGES)
    multi = [g for g in groups.values() if len(g) > 1]
    return len(multi), sum(len(set(g.values())) > 1 for g in multi)


def decision_module_const(ctx: Context) -> Card:
    card = Card("decisions-module-const", "const means a compile-time constant; let is assign-once at any level", "")
    rows = "".join(
        f"<tr><td><code>{esc(f)}</code></td><td><code>{esc(n)}</code></td><td><code>{esc(init)}</code></td>"
        f"<td>{'line ' + str(w) if w else 'no'}</td><td>{'yes (' + esc(p) + ')' if p else 'not a candidate'}</td></tr>"
        for f, n, init, w, p in STDLIB_READ_BARE
    )
    never = [r for r in STDLIB_READ_BARE if not r[3]]
    probes = "".join(f"<tr><td>{what}</td><td>{observation(seen)}</td></tr>" for what, _, seen in CONST_PROBES + LET_PROBES)
    fixtures = "".join(f"<li>{num(f'rc.fix.{i}', n, card)}: {what}</li>" for i, (what, n) in enumerate(FIXTURE_CONST))
    options = "".join(f"<li>{'<b>(chosen)</b> ' if chosen else ''}{text}</li>" for text, chosen in CONST_OPTIONS)
    lets = [c for c in ctx.shapes if c.module == "let"]
    seen = [ctx.seen[c.key()]["sharpy"] for c in lets]
    twin = lambda c: replace(c, module="const")  # noqa: E731
    same = sum(
        judge(c, stage="ruled").verdicts == judge(twin(c), stage="ruled").verdicts
        and predict(judge(c, stage="ruled")) == predict(judge(twin(c), stage="ruled"))
        for c in lets
    )
    props = sorted(p for p in BINDING_KINDS["const"]
                   if binding.value_at(BINDING_KINDS["const"][p], "ruled") != binding.value_at(BINDING_KINDS["module_let"][p], "ruled"))  # fmt: skip
    ruled = [predict(judge(c, stage="ruled")) for c in lets]
    groups, differ = class_member_groups(ctx.shapes)
    class_options = "".join(f"<li>{'<b>(chosen)</b> ' if chosen else ''}{text}</li>" for text, chosen in CLASS_OPTIONS)
    class_probes = {
        q: "<div class=\"tablewrap\"><table><thead><tr><th>Probe</th><th>sharpyc today</th></tr></thead><tbody>"
        + "".join(f"<tr><td>{what}</td><td>{_cell(seen)}</td></tr>" for k, what, _, seen in CLASS_PROBES if k == q)
        + "</tbody></table></div>"
        for q in ("spell", "assign", "static", "host")
    }
    hosts = {h: sum(row[3] == h for row in CLASS_COMPUTED) for h in ("class", "struct", "interface")}
    computed = "".join(
        f"<tr><td><code>{esc(f.rsplit('/', 1)[1])}:{line}</code></td><td>{host}</td><td><code>{esc(decl)}</code></td>"
        + (f"<td><code>@static let {esc(decl.split(' ', 1)[1])}</code></td></tr>" if host != "interface"
           else "<td>stays a <code>const</code> until #2383</td></tr>")
        for f, line, decl, host in CLASS_COMPUTED
    )
    answers = "".join(f"<li><q>{esc(words)}</q>: {what}.</li>" for words, what in CLASS_ANSWERS)
    once = "".join(
        f"<tr><td>{case}</td><td>{_cell(today)}</td><td>{verdict}</td><td>{why}</td></tr>"
        for case, _, today, verdict, why in CLASS_ONCE
    )
    flow = "".join(f"<tr><td>{what}</td><td>{_cell(seen)}</td></tr>" for what, _, seen in CLASS_FLOW)
    codes = "".join(f"<li>{what}: {code}</li>" for what, code in CLASS_CODES)
    finals = sum(len(lines) for _, lines in FINAL_FIELDS)
    fx = "".join(
        f"<tr><th scope=\"row\">{pos}</th><td>{num(f'cl.fix.{i}.const', a, card)}</td>"
        f"<td>{num(f'cl.fix.{i}.computed', b, card)}</td><td>{num(f'cl.fix.{i}.other', c, card)}</td></tr>"
        for i, (pos, (a, b, c)) in enumerate(FIXTURE_CONSTS.items())
    )
    card.body = f"""
<p>Owner, 2026-12-11: <q>{esc(RULING_CONST_WORDS)}</q>. It refines ruling C (<q>{esc(RULING_C_WORDS)}</q>,
the same day): the stdlib's never-written module variables become <code>const</code> where the
initializer is a compile-time constant ({num("cl.split.const", STDLIB_SPLIT[0], card)}) and
<code>let</code> otherwise ({num("cl.split.let", STDLIB_SPLIT[1], card)}, e.g. <code>_lock = Lock()</code>).
No stdlib source is edited by this branch.</p>
<p><b>The options as put</b> (only option 3's wording was relayed; 1 and 2 are this page's reading of
the alternatives):</p><ol>{options}</ol>
<p><b>Why 3</b> (this page's summary): <code>const</code> keeps C#'s meaning, a value known when the
program is compiled (so it can be inlined, used as a parameter default, an attribute argument or a
<code>case</code> constant); a computed value keeps assign-once (a lock is never rebound) and stays
bare, where option 2 would make it mutable module state behind <code>global x</code> (under ruling 2,
withdrawn 2026-12-12); and
<code>let</code> means one thing at every level, an assign-once binding (once #1974 B1 makes a
function's <code>let</code> immutable).</p>
<p><b>A compile-time constant, today</b> (<code>{esc(cite(*CONST_DEFINITION[0]))}</code>): <q>{inline_md(CONST_DEFINITION[0][1])}</q>
(a numeric primitive, <code>char</code>, <code>str</code>, <code>bool</code> or an enum) <q>and its
<b>initializer</b> folds to a constant expression without runtime calls</q>; the compiler's one
seam is <code>{esc(cite(*CONST_DEFINITION[1]))}</code>. <code>statements.md:303</code> lets a
<code>const</code> take any initializer: a constant one lowers to C# <code>const</code>, anything else
to <code>static readonly</code>. That second half is what the ruling moves to <code>let</code>.</p>
<p><b>In the model</b>: a module binding <code>let</code> (row <code>module_let</code> of
BINDING_KINDS), immutable, bare, not declarable, enumerated at every read and store shape a module
<code>const</code> has: {num("cl.shapes", len(lets), card)} shapes. <b>Today</b> every one is refused
(measured: {num("cl.today.refused", sum(o.startswith("refused:") for o in seen), card)};
<code>module-let-refused</code>, SPY0340); {num("cl.today.first", sum(o == "refused:SPY0340" for o in seen), card)}
report SPY0340 first, and {num("cl.today.checker", sum(o != "refused:SPY0340" for o in seen), card)} report a
checker code first, because today's checker reads a module <code>let</code> as a module variable
before the validator refuses it (a bare store from a function is SPY0621 with the steer
<q>declare 'global x'</q>, a misleading steer for a <code>let</code>). <b>As ruled</b> each of the
{len(lets)} gives what its module-<code>const</code> twin gives: {num("cl.ruled.same", same, card)} the same
verdict and output ({num("cl.ruled.runs", sum(o.startswith("runs:") for o in ruled), card)} run).
<b>Limit:</b> the two rows differ in no property of the model ({", ".join(props) or "none"}); what
tells them apart is the initializer (a compile-time constant or not), which the model does not
represent: every shape's module initializer is the literal 10.</p>
<p><b>Measured today</b>, by position:</p>
<div class="tablewrap"><table><thead><tr><th>Probe</th><th>sharpyc today</th></tr></thead>
<tbody>{probes}</tbody></table></div>
<p><b>The existing <code>const</code>s with a computed initializer</b> (what must become
<code>let</code>): the spy-sourced stdlib declares none. The fixtures and the conformance seeds
declare {num("cl.fix.total", sum(sum(v) for v in FIXTURE_CONSTS.values()), card)}:</p>
<div class="tablewrap"><table><thead><tr><th>Position</th><th>a compile-time constant</th><th>computed (becomes <code>let</code>)</th><th>a cycle (SPY0278) or unknown</th></tr></thead>
<tbody>{fx}</tbody></table></div>
<p><b>A class body: decided 2026-12-12, (b).</b> Owner: <q>{esc(CLASS_LET_WORDS)}</q> A class-body
<code>let</code> is an assign-once <b>instance</b> member (C# <code>readonly</code>); the module's
<code>let</code> stays static, a module being a class of static members. The choice as put (today a
class-body <code>const</code> is implicitly static and takes any initializer, a computed one a
<code>static readonly</code> member; a class-body <code>let</code> is refused, SPY0340,
<code>statements.md:165</code>):</p><ol type="a">{class_options}</ol>
<p><b>Derived, not ruled: a computed class constant is <code>@static let</code></b> (static and
assign-once, what the module's <code>let</code> is). Today <code>@static</code> is accepted on a field and
refused on a <code>let</code> and on a <code>const</code> (SPY0105: decorators apply to functions, types,
properties, events and field declarations), and a class-body <code>let</code> is refused, so it needs both
accepted. <b>A spelling exists today:</b> <code>@final</code> on a field is the assign-once instance field
(feature_roadmap.md 1.3, C# <code>readonly</code>, SPY0440 outside <code>__init__</code>), and
<code>@static @final x: int = seven()</code> runs (a guarded <code>ref readonly</code> static property).</p>
<p><b>The owner's four answers, 2026-12-12</b> (to the questions this card left open):</p><ol>{answers}</ol>
{class_probes["spell"]}
<p><b>In the model: nothing changes, and nothing is added.</b> A method never reads a class member bare
(the class body is closed: <code>member-not-bare</code>, SPY0606), and no shape stores through
<code>self.x</code> or <code>C.x</code> or has an <code>__init__</code>. Of the
{num("cb.groups", groups, card)} groups of shapes that differ only in which member the class body binds
(a field, a <code>@static</code> field or a <code>const</code>, above or below the method),
{num("cb.differ", differ, card)} differ in verdict or output at either stage: the member's kind decides
no shape, so a class-body <code>let</code>, instance or static, would decide none either. Modelling it
would add cells no shape tests.</p>
<p><b>(1) Where an instance <code>let</code> may be assigned</b> (decided: its initializer or
<code>__init__</code>, exactly once). Today a plain field is writable anywhere; a <code>@final</code> field
is assignable in its initializer and in <code>__init__</code>, any number of times there (as C#
<code>readonly</code> is in a constructor), refused in a method (SPY0440), and a store from outside the class
crashes the compiler (C#'s CS0191 behind SPY0908; #2435's class):</p>
{class_probes["assign"]}
<p><b>What "exactly once" means on the paths through <code>__init__</code>: ruled 2026-12-12</b>
(owner: <q>{esc(ONCE_WORDS)}</q>, every row as proposed, the <code>try</code> and its handler refused
included). The rule: <q>{inline_md(ONCE_RULE)}</q> Structs follow the same rule. <b>Its basis</b>, as
accepted: {inline_md(ONCE_BASIS)}</p>
<div class="tablewrap"><table><thead><tr><th>Case</th><th><code>@final</code> today</th><th>Ruled (2026-12-12)</th><th>Why</th></tr></thead>
<tbody>{once}</tbody></table></div>
<p><b>The diagnostics</b> (owner: <q>{esc(CODES_WORDS)}</q>, then <q>{esc(CODES_FOLD_WORDS)}</q>,
2026-12-12):</p><ul>{codes}</ul>
<p>The deprecation warnings (for <code>@final</code> on a field, and for <code>nonlocal</code>), their code
and timeline, are left to the implementation plan: not an owner question.</p>
<p><b>What the compiler already has.</b> <code>FinalFieldValidator</code> (SPY0440) is a walk of
statements, with no flow: it refuses <code>self.x = ...</code> to a <code>@final</code> member in any
method but the declaring type's <code>__init__</code>, and in a subclass's <code>__init__</code>; it does
not enter a nested def (the crash above) and checks only <code>self.x</code>. The flow engine (#1042's
CFG, <code>MustAssignDataflow</code>) has two must-assign analyses: <code>DefiniteAssignmentAnalysis</code>
(SPY0600: a bare local read where some path has not assigned it) and
<code>DefiniteFieldAssignmentAnalysis</code> (a struct's <code>__init__</code> must assign each field on
every path, SPY0252). "At least once on every path" is the second one, run for a class too; "at most
once" has no analysis today: it is the may-assign (union) twin over the same CFG, a store refused where
the member may already be assigned (a loop's back edge, a second store, the initializer). A local
<code>let</code> offers nothing to reuse: it must have an initializer.</p>
<div class="tablewrap"><table><thead><tr><th>Probe</th><th>sharpyc today</th></tr></thead><tbody>{flow}</tbody></table></div>
<p><b>The migration of <code>@final</code> on a field</b> (deprecated): {num("cb.final.fields", finals, card)}
uses in {num("cb.final.files", len(FINAL_FIELDS), card)} fixture files; none in the spy-sourced stdlib (its
three <code>@final</code>s are on classes). The C# tests' inline sources are not counted.</p>
<p><b>(2) A class-body <code>const</code> stays static</b> under the compile-time-constant meaning: it has
one value for every instance, C# has no instance <code>const</code>, statements.md:321 says class-level
constants are implicitly <code>@static</code>, and <code>@static const</code> is refused (SPY0105). Reading
one through an instance crashes today, where statements.md:345 says it works (#2147); a store to one
through <code>self</code> or the class crashes (#2435):</p>
{class_probes["static"]}
<p><b>(3) The 20 computed class-body <code>const</code>s</b>: {num("cb.host.class", hosts["class"], card)} in a
class and {num("cb.host.struct", hosts["struct"], card)} in a struct become <code>@static let</code> (static
and assign-once, read through its type as today); the {num("cb.host.interface", hosts["interface"], card)} in
an interface stay computed <code>const</code>s until #2383 is fixed (owner: <q>sure. make sure it's
tracked</q>). An interface's <code>@static</code> field crashes today (C#'s CS0120, #2383) and a
<code>let</code> in an interface or a struct is refused; a computed interface <code>const</code> runs
today.</p>
{class_probes["host"]}
<div class="tablewrap"><table><thead><tr><th>Fixture</th><th>Host</th><th>Today</th><th>Derived</th></tr></thead>
<tbody>{computed}</tbody></table></div>
<p><b>A function body:</b> a local <code>const</code> is allowed today (variable_declaration.md:10) and
takes any initializer; a computed one becomes <code>let</code> (1 in the fixtures), which keeps
assign-once only once #1974 B1 makes <code>let</code> immutable.</p>
<p><b>The generated C#</b> (regenerated by <code>regenerate_spy_stdlib.sh</code>, never by hand):
the {STDLIB_SPLIT[0]} become a C# <code>public const</code>, inlined into a consumer assembly (a new value
needs the consumer rebuilt) and renamed by the constant convention (<code>math.pi</code> is
<code>public const double Pi</code>, where the variable was a writable <code>public static ref double
Pi</code>); the {STDLIB_SPLIT[1]} become a module <code>let</code>, which has no lowering yet: as the
measured <code>const</code> experiment emits them, a guarded <code>ref readonly</code> static property
(<code>ref</code> before), and under the constant convention <code>_lock</code> was emitted as a public
<code>Lock</code> (the variable was <code>_Lock</code>); a <code>let</code> is not a constant, so its
name can keep the variable's convention (a compiler decision).</p>
<p><b>Ruling C, measured.</b> The {num("rc.read_bare", len(STDLIB_READ_BARE), card)} stdlib variables a
function reads by bare name: {num("rc.never", len(never), card)} are never written;
{num("rc.written", len(STDLIB_READ_BARE) - len(never), card)} are written under <code>global x</code> and stay
variables. Under ruling 2 their readers needed <code>global x</code>; under no-global (2026-12-12) they read
them bare, and with Stage 2 the two writers' <code>global x</code> is deprecated.</p>
<div class="tablewrap"><table><thead><tr><th>File</th><th>Name</th><th>Initializer</th><th>Written under <code>global</code></th><th><code>const</code> compiles today</th></tr></thead>
<tbody>{rows}</tbody></table></div>
<p><b>All of the stdlib:</b> {num("rc.all.vars", STDLIB_ALL["vars"], card)} module variables in
{num("rc.all.with", STDLIB_ALL["with"], card)} of {STDLIB_ALL["files"]} files;
{num("rc.all.never", STDLIB_ALL["never"], card)} never written. {STDLIB_COMPILE}. A user can no longer
rebind <code>math.pi</code>, which Python allows.</p>
<p><b>The fixtures</b> (counts only; a regex scan): of {num("rc.fix.total", sum(n for _, n in FIXTURE_CONST), card)}
module variables some function reads by bare name:</p><ul>{fixtures}</ul>
<p>Many of these fixtures test module-variable semantics, so <code>const</code> or <code>let</code> is
not always their migration; under no-global they need none: a module variable is read bare.</p>"""  # fmt: skip
    return card


# ---- R-QS amended (owner, 2026-12-11) ------------------------------------------------------------
RQS_WORDS = ("yeah the proposed values in the examples make sense, so that amounts to amending R-QS as your "
             "last message")
RQS_COMP_WORDS = "keep the exception, comprehension target stays a compile error"  # owner, 2026-12-12
# owner, 2026-12-13, to four questions as put: a keyword walrus's name has construct scope, with reads
# after the construct refused; an `elif` name starts at its own test and runs downward; a `while` test's
# name is fresh per pass; and B's one exception is dropped (superseding RQS_COMP_WORDS)
SCOPE_WORDS = "i agree to all"
# owner, 2026-12-13, confirming the option as put: a keyword walrus in a plain statement (no construct
# header around it) lives in the enclosing block, not in the statement itself
STMT_SCOPE_WORDS = "yes enclosing block"
# R-QS today / as amended, row by row, as put to the owner; and the claims (or cells) that carry each
# row as ruled, with what of the row the model does not exercise. A test checks each tie.
RQS_ROWS = (
    ("a walrus on a new name declares a <code>let</code> in the block of its statement",
     "superseded 2026-12-13 (design B): a bare walrus never declares; on a name nothing visible binds it is a "
     "compile error that steers to <code>(let x := e)</code> or <code>(var x := e)</code>, both of which exist "
     "(2026-12-13: \"var x := e yes\"). Their name lives in the construct whose header or test it sits in (an "
     "<code>if</code> with its <code>elif</code>/<code>else</code> arms, a <code>while</code> with its "
     "<code>else</code>, a comprehension, a lambda body; in an ordinary statement, the enclosing block) and is "
     "read only where definitely assigned; reads after the construct are refused. An <code>elif</code> test's "
     "name starts at that test and runs downward; a <code>while</code> test's is fresh per pass (2026-12-13)",
     ("claim:bare-store-needs-let", "claim:comp-walrus-needs-let"),
     "applied as ruled: the walrus is a store position, so <code>bare-store-needs-let</code> refuses it on a new "
     "name, and <code>comp-walrus-needs-let</code> in a comprehension. The keyword forms are not shapes: no "
     "shape spells them, so neither their construct scope, the <code>elif</code> and per-pass rules, nor "
     "<code>(let x := e)</code>'s immutability is exercised."),
    ("on an existing <code>var</code> it writes", "unchanged",
     ("claim:own-rebindable", "cell:BINDING_KINDS.var.rebindable=True"),
     "applied at both stages (<code>walrus-follows-store</code> gives the same run)."),
    ("on a <code>let</code> or a parameter it is a compile error", "on a <code>let</code> an error, on a parameter it writes",
     ("claim:walrus-on-fixed", "claim:own-fixed", "cell:BINDING_KINDS.param.rebindable=True"),
     "applied as ruled: a function's <code>let</code> is immutable (#1974 B1), so <code>own-fixed</code> and "
     "<code>walrus-on-fixed</code> refuse; a parameter is rebindable at every stage, so "
     "<code>own-rebindable</code> writes it. Today a walrus onto a parameter in a block is refused "
     "(SPY0600, #2844: a bug)."),
    ("across a function boundary it follows N6",
     "writes the nearest visible binding as a plain <code>=</code> does once Stage 2 lands, a module variable "
     "included (no-global, 2026-12-12; from 2026-12-11 it read \"visible only under <code>global x</code>\")",
     ("claim:bare-store-writes-through", "claim:bare-store-writes-module", "cell:BINDING_KINDS.var.bare=True"),
     "applied as ruled: the walrus is a bare store, so <code>bare-store-writes-through</code> writes an "
     "enclosing function's variable (ruling A, or the module's under an enclosing def's <code>global x</code>) "
     "and <code>bare-store-writes-module</code> the module's (no-global). On a name nothing visible binds it is "
     "refused (row 1), so a module variable added later turns a refusal into a write, never a run into another "
     "run: the hazard accepted on 2026-12-12 (\"iii\") is gone."),
    ("a name in a statement header is always a new <code>let</code> for that body",
     "a fresh, var-like binding for that body, which shadows any visible name and never writes one, every "
     "binder alike, a comprehension's <code>for</code> target included (design B, 2026-12-13); fresh per pass "
     "(2026-12-13). A comprehension's target is reassignable too: a walrus onto it writes it (2026-12-13, "
     "superseding 2026-12-12's compile error). No keyword in the slot: <code>for var x</code> is not a form",
     ("cell:SCOPE_KINDS.block.hides=True", "cell:SCOPE_KINDS.comp.hides=True", "claim:binding-under-declaration",
      "cell:REGIONS.for-target.rebindable=True", "cell:REGIONS.comp-target.rebindable=True",
      "claim:binder-body-store"),
     "applied as ruled: no claim treats a binder specially, so the read after it is an ordinary read of what it "
     "saw before (<code>block.hides</code>, <code>comp.hides</code>); under a declared name R-MI refuses it "
     "(<code>binding-under-declaration</code>, SPY0623). Var-like is recorded (REGIONS <code>rebindable</code>) "
     "and read by <code>binder-body-store</code> (open item 21: a store in a binder's body writes its target; "
     "a <code>with</code> target's crashes the compiler today, SPY0908). A comprehension's target is var-like as ruled (REGIONS <code>comp-target</code>, "
     "false today, true as ruled): the exception kept on 2026-12-12 is dropped (2026-12-13), so B's rules need "
     "none; today it is SPY0704, Python's SyntaxError, and C# runs the twin. Per pass is not a shape."),
    ("\"where either would print something other than Python does, the program is a compile error\"", "removed",
     (),
     "applied: no claim compares with Python. As ruled, the shapes that run and print other than Python "
     "are what this sentence would have refused (the residue on the rulings card)."),
)
# Measured with sharpyc @ 1ac62e77d and python 3.15.2: three programs for each of the five binders.
RQS_PROGRAMS = (
    ("reassign", "Reassigning the target in its body"),
    ("reuse", "A target reusing a visible local, read after"),
    ("var", "<code>var</code> over a visible local, read after"),
)
RQS_BINDERS = (("for", "for-target"), ("with", "with-as"), ("except", "except-as"), ("case", "match-capture"),
               ("comp", "comp-target"))
RQS_PROBES = {  # (program, binder): (Sharpy source, sharpyc today, python ("-": no twin))
    ("reassign", "for"): ("def main() -> None:\n    for x in [1, 2]:\n        x = x + 10\n        print(x)\n", "runs:11\n12\n", "runs:11\n12\n"),
    ("reassign", "with"): ("def main() -> None:\n    with open(\"/dev/null\") as x:\n        x = open(\"/dev/null\")\n        print(x.name)\n", "crashes:SPY0908", "runs:/dev/null\n"),
    ("reassign", "except"): ("def main() -> None:\n    try:\n        raise ValueError(\"a\")\n    except ValueError as x:\n        x = ValueError(\"b\")\n        print(x)\n", "runs:b\n", "runs:b\n"),
    ("reassign", "case"): ("def main() -> None:\n    match 1:\n        case x:\n            x = x + 10\n            print(x)\n", "runs:11\n", "runs:11\n"),
    ("reassign", "comp"): ("def main() -> None:\n    print([(x := x + 10) for x in [1, 2]])\n", "refused:SPY0704", "refused:SyntaxError"),
    ("reuse", "for"): ("def main() -> None:\n    x = 0\n    for x in [1, 2]:\n        pass\n    print(x)\n", "runs:0\n", "runs:2\n"),
    ("reuse", "with"): ("def main() -> None:\n    x = open(\"/etc/hostname\")\n    with open(\"/dev/null\") as x:\n        pass\n    print(x.name)\n", "runs:/etc/hostname\n", "runs:/dev/null\n"),
    ("reuse", "except"): ("def main() -> None:\n    x = ValueError(\"a\")\n    try:\n        raise ValueError(\"b\")\n    except ValueError as x:\n        pass\n    print(x)\n", "runs:a\n", "raises:UnboundLocalError"),
    ("reuse", "case"): ("def main() -> None:\n    x = 0\n    match 3:\n        case x:\n            pass\n    print(x)\n", "runs:0\n", "runs:3\n"),
    ("reuse", "comp"): ("def main() -> None:\n    x = 0\n    ys = [x for x in [1, 2]]\n    print(x)\n", "runs:0\n", "runs:0\n"),
    ("var", "for"): ("def main() -> None:\n    x = 0\n    for var x in [1, 2]:\n        pass\n    print(x)\n", "refused:SPY0104", "-"),
    ("var", "with"): ("def main() -> None:\n    x = open(\"/etc/hostname\")\n    with open(\"/dev/null\") as var x:\n        pass\n    print(x.name)\n", "refused:SPY0104", "-"),
    ("var", "except"): ("def main() -> None:\n    x = ValueError(\"a\")\n    try:\n        raise ValueError(\"b\")\n    except ValueError as var x:\n        pass\n    print(x)\n", "refused:SPY0104", "-"),
    ("var", "case"): ("def main() -> None:\n    x = 0\n    match 3:\n        case var x:\n            pass\n    print(x)\n", "refused:SPY0104", "-"),
    ("var", "comp"): ("def main() -> None:\n    x = 0\n    ys = [x for var x in [1, 2]]\n    print(x)\n", "refused:SPY0104", "-"),
}  # fmt: skip
COMPILE_ERROR = "compile error"


RQS_FRESH = "a fresh binding: the read after sees the visible local"
# a walrus onto a binder Python refuses to rebind (a comprehension's target): as ruled it writes it
RQS_WRITES = ("writes the target, as a walrus writes any var-like binder: prints [11, 12] (Python refuses it, a "
              "SyntaxError; C# runs the twin, a lambda parameter reassigned)")


def rqs_derived(program: str, binder: str, region: str) -> Tuple[str, str]:
    """(R-QS as written, as amended) for one probe, derived from the rows (not measured). As amended,
    reassigning reads REGIONS `rebindable` as ruled; a bare reuse is the model's own verdict for the
    region shape that reuses a function's `var`: as ruled (design B) no claim reads the binder, so the read
    after it sees the visible local (`read-own`), and it prints what today's compiler prints; `var` in a
    binder slot is not a form."""
    _, today, python = RQS_PROBES[(program, binder)]
    if program == "reassign":
        written = COMPILE_ERROR + " (a <code>let</code> is rebound)"
        rebindable = binding.value_at(REGIONS[region]["rebindable"], "ruled")
        amended = (python if python.startswith("runs:") else RQS_WRITES) if rebindable else COMPILE_ERROR
    elif program == "reuse":
        written = today if today == python else COMPILE_ERROR + " (prints other than Python)"
        c = Config(binding.NONE, (binding.Frame("def", "var", region=region),), "read")
        fired = {cl.id for cl, _ in judge(c, stage="ruled").fired}
        amended = RQS_FRESH if fired == {"read-own"} else COMPILE_ERROR
    else:
        written = COMPILE_ERROR + " (no <code>var</code> binder)"
        amended = COMPILE_ERROR + " (not a form: a binder always declares)"
    return written, amended


def _cell(text: str) -> str:
    if text.startswith("crashes:"):
        return f"the compiler crashes ({esc(text.split(':', 1)[1])})"
    return text if not text.startswith(("runs:", "refused:", "raises:")) else observation(text)


def decision_rqs(ctx: Context) -> Card:
    card = Card("decisions-rqs-amendment", "R-QS amended: the walrus across functions and the binder headers", "")
    rows = "".join(
        f"<tr><td>{i}</td><td>{today}</td><td>{amended}</td><td>{model} <span class=\"src\">"
        f"{esc('; '.join(t.split(':', 1)[1] for t in ties)) or 'no claim'}</span></td></tr>"
        for i, (today, amended, ties, model) in enumerate(RQS_ROWS, 1)
    )
    tables = []
    for program, title in RQS_PROGRAMS:
        body = []
        for binder, region in RQS_BINDERS:
            src, today, python = RQS_PROBES[(program, binder)]
            written, amended = rqs_derived(program, binder, region)
            body.append(
                f"<tr><th scope=\"row\">{binder}</th><td>{_cell(today)}</td><td>{_cell(written)}</td>"
                f"<td>{_cell(amended)}</td><td>{'no twin' if python == '-' else _cell(python)}</td></tr>"
            )
        src = RQS_PROBES[(program, "for")][0]
        tables.append(
            f"<p><b>{title}</b> (the <code>for</code> form; the other four bind the same name the same way):</p>"
            f"{code(src.rstrip())}<div class=\"tablewrap\"><table><thead><tr><th>Binder</th>"
            f"<th>Compiler today (measured)</th><th>R-QS as written (derived)</th><th>As amended (derived)</th>"
            f"<th>Python (measured)</th></tr></thead><tbody>{''.join(body)}</tbody></table></div>"
        )
    card.body = f"""
<p>Owner, 2026-12-11: <q>{esc(RQS_WORDS)}</q>. R-QS (<code>rulings.yaml</code>, 2026-11-24) is amended
row by row as below, and restated under design B (2026-12-13), which supersedes rows 1 and 5 as
amended: a bare walrus no longer declares, and a binder never writes. The model carries every row as
ruled through the parameters, write-through (A, B), no-global and design B rulings; the last column
names what carries each row and what of it the model does not exercise.</p>
<div class="tablewrap"><table><thead><tr><th>#</th><th>R-QS today</th><th>As amended</th><th>In the model, as ruled</th></tr></thead>
<tbody>{rows}</tbody></table></div>
<p><b>The header-name row, by example.</b> Each program for each binder: today's compiler (measured),
R-QS as written and as amended (derived from their rows), and Python (measured).</p>
{"".join(tables)}
<p>Today every bare binder shadows (a new binding for its body), so the reuse programs print the
outer local where Python prints the binder's value (or raises, for <code>except</code>). As amended on
2026-12-11 they were refused; on 2026-12-12 a bare statement binder wrote the visible variable; as
restated under design B (2026-12-13) every binder shadows, as today, so they print what today's compiler
prints, which for a comprehension's target is Python's too. <code>var</code> in a binder slot is not a
form. A comprehension's target
reassigned by a walrus was kept a compile error on 2026-12-12 (owner: <q>{esc(RQS_COMP_WORDS)}</q>;
Python's SyntaxError, SPY0704 today); <b>superseded 2026-12-13</b> (owner: <q>{esc(SCOPE_WORDS)}</q>):
it is var-like like every binder, and the walrus writes it, as C# lets a lambda parameter be
reassigned (its twin runs: <code>x =&gt; x = x + 1</code>); a <code>with</code>
target reassigned crashes today's compiler (SPY0908), and as amended it runs, as in Python.</p>"""  # fmt: skip
    return card


def compare_variant(variant: Variant, stage: str, ctx: Context):
    from .experiment import compare

    return compare(variant, stage, ctx.shapes)


STATUS = {  # a decision card's status line: what was decided, and when
    "decisions-rkx-nested": "<b>Decided 2026-12-10: (a).</b> R-KX reaches a nested function's read: the "
    "pending claim <code>read-past-later-enclosing-binding</code>. Nothing changes today.",
    "decisions-s2-case-capture": "<b>Decided 2026-12-11</b> (owner: \"<code>for var x</code> only, var-like by "
    "default\"; and \"the nested comprehension needs <code>for var x</code> too\"). It replaces S2 "
    f"(<a href=\"{RKX}\">#2425</a>) and extends it to a <code>case</code> capture and a comprehension's "
    "target. Pending in the model: nothing changes today. <b>Superseded 2026-12-12</b> (owner: \"i would go "
    "for consistency. simpler language and mental model\"): a bare statement binder behaves like a walrus, "
    "and writes a visible <code>var</code> (option 5). That reverses the no-reuse rule and the morning's "
    "\"maybe compile error\" over a module variable (counter-variants <code>binders-no-reuse</code>, "
    "<code>binders-ignore-module</code>). <b>Superseded 2026-12-13</b> by design B (owner: \"B\"): every binder "
    "target, a comprehension's included, is a fresh binding that shadows and never writes (option 6); "
    "<code>for var x</code> is gone (\"it always declares a fresh binding\"); the binders-write ruling and the "
    "comprehension target's no-reuse compile error are counter-variants (<code>binders-write</code>). Fresh per "
    "pass (2026-12-13: \"fresh per pass yes\").",
    "decisions-params": "<b>Decided 2026-12-11: (a)</b> reassignable, as in C# and Python (owner: "
    "\"keep params reassignable\").",
    "decisions-bound-extensions": "<b>Both landed.</b> Extension 1 with slice 5; extension 2 (a module "
    "<code>let</code>) with the owner's ruling of 2026-12-11, \"give const its usual meaning\".",
    "decisions-block-shadow": "<b>Decided 2026-12-11</b> (ruling 1): a block declaration shadows and ends with "
    "the block. Today's behaviour; nothing changes.",
    "decisions-global-reads": "<b>Decided 2026-12-11</b> (ruling 2); <b>superseded 2026-12-12</b> by no-global "
    "(owner: \"yes\"): a module variable is read bare, as today, and with Stage 2 written bare. Not in the "
    "model as ruled; the counter-variant <code>global-kept</code> keeps it.",
    "decisions-nested-global-write": "<b>Decided 2026-12-11: (c)</b> (ruling B; owner: \"bare store writes. it's "
    "consistent\"). <b>Subsumed 2026-12-12</b> by no-global: with Stage 2 a bare store writes a module variable "
    "from any function. Pending with Stage 2: nothing changes today.",
    "decisions-stage2-nonlocal": "<b>Decided 2026-12-11</b> (ruling A; owner: \"retire\"). With Stage 2 (#1974) a "
    "bare store writes the nearest visible binding; <code>nonlocal</code> is deprecated like <code>auto</code>. "
    "Pending in the model: nothing changes today. <b>Decided 2026-12-12:</b> write-through lands with Stage 2, "
    "not before it.",
    "decisions-module-const": "<b>Decided 2026-12-11</b> (ruling C, owner: \"const\"; refined the same day: "
    "\"give const its usual meaning\"). <code>const</code> is a compile-time constant; a module <code>let</code> "
    "(pending: SPY0340 today) is the assign-once binding read bare. <b>Decided 2026-12-12: (b)</b> (owner: "
    "\"class-body should be instance\"): a class-body <code>let</code> is an assign-once instance member; a "
    "computed class constant is <code>@static let</code>. The owner's four answers, the same day: <code>let</code> "
    "only (<code>@final</code> on a field deprecated), exactly once in its initializer or <code>__init__</code> "
    "(stricter than C#), <code>@static let</code>, and the 8 interface <code>const</code>s wait on #2383; then "
    "the 18 \"exactly once\" verdicts (owner: \"accept\") and the diagnostics (SPY0440, SPY0252 reused, one new "
    "code; owner: \"sure\"), a read before the assignment folded into SPY0252 and the deprecation warnings "
    "left to the implementation plan. Nothing changes in the model.",
    "decisions-rqs-amendment": "<b>Decided 2026-12-11</b> (owner: \"yeah the proposed values in the examples make "
    "sense\"). R-QS is amended in rows 3 to 6; the model already applies them as ruled, except what the "
    "card's last column names. <b>Row 5's exception decided 2026-12-12</b> (owner: \"keep the exception, "
    "comprehension target stays a compile error\"): a comprehension's <code>for</code> target is not "
    "reassignable. <b>Rows 1 and 5 restated 2026-12-13</b> under design B (owner: \"B\"): a bare walrus no "
    "longer declares (<code>(let x := e)</code> and <code>(var x := e)</code> do), and a binder never reuses a "
    "visible binding: it is fresh and shadows. <b>Restated again 2026-12-13</b> (owner: \"i agree to all\"): "
    "row 1's keyword walrus name lives in its construct (reads after it refused; an <code>elif</code>'s from "
    "its own test down; a <code>while</code>'s fresh per pass), superseding \"ends with its (enclosing) "
    "block\"; and row 5's exception is dropped, superseding 2026-12-12: a walrus writes a comprehension's "
    "target like any binder. B has no exception.",
}  # fmt: skip


def build_decisions(ctx: Context) -> List[Card]:
    ctx = dated(ctx)  # records: the shapes of their day
    cards = [decision_stage2(ctx), decision_nested_write(ctx), decision_module_const(ctx), decision_rqs(ctx),
             decision_global_reads(ctx), decision_block_shadow(ctx), decision_rkx(ctx), decision_binders(ctx),
             decision_params(ctx), decision_extensions(ctx)]
    for card in cards:
        card.status = STATUS[card.id]
    return cards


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
        "module_let": Row("a module let", "A module let", "let x: int = 1\ndef main() -> None:\n    print(x)"),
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
    # the walrus headers (open item 21): today a bare `(x := e)`, as ruled `(let x := e)` (`(var x := e)`)
    "if-walrus": "a walrus in an if test", "elif-walrus": "a walrus in an elif test",
    "and-walrus": "a walrus right of `and` in an if test", "or-walrus": "a walrus right of `or` in an if test",
    "while-walrus": "a walrus in a while test", "stmt-walrus": "a walrus in a plain statement",
    "stmt-walrus-var": "a `(var x := e)` in a plain statement",
}  # fmt: skip
SLOT = "slot"  # REGIONS' Layer S pointer: evidence for a test, not a property of the language


def yes(v: bool) -> str:
    return "yes" if v else "no"


@dataclass(frozen=True)
class Template:
    gloss: str  # the column, defined once (the glossary card)
    say: Callable[[object], str]  # value -> a sentence about the language
    # The example a card shows for the column must illustrate it: a shape whose use is one of `uses`
    # and that has `feature` (`needs` says it in words), where the observable result (the output,
    # or run against refuse) differs between the cell's value and its flip. `shows` is the sentence
    # on what that difference demonstrates. No uses: nothing a shape can show.
    uses: Tuple[str, ...] = ()
    feature: Optional[Callable[[Config], bool]] = None
    needs: str = ""
    shows: str = ""


def _code(v: object) -> str:
    return "no code named" if v == "*" else f"{v}"


STORES = ("store", "aug", "walrus")
USES_ALL = binding.USES


def _below(c: Config) -> bool:
    """A binding placed below its use (or below the nested function that holds it)."""
    return c.module.endswith(binding.AFTER) or any(fr.binding.endswith(binding.AFTER) for fr in c.frames)


def _rebound_through_nested(c: Config) -> bool:
    """An enclosing binding rebound after the nested function that reads it is made."""
    return any(fr.rebound for fr in c.frames[:-1])


def _nested(c: Config) -> bool:
    return len(c.frames) >= 2


def _region_before(c: Config) -> bool:
    return any(fr.region for fr in c.frames)


ILLUSTRATIONS = {  # (table, column) -> (uses, feature, needs, shows)
    ("SCOPE_KINDS", "function"): (STORES, None, "a store",
        "whether the store makes a local of this scope or is judged as a store of the function around it"),
    ("SCOPE_KINDS", "closed"): (("read", "store", "aug", "walrus", "nonlocal", "global"), _nested,
        "a scope nested in this one reaching an outer name", "whether the nested code reaches this scope's binding"),
    ("SCOPE_KINDS", "declares"): (("global", "nonlocal"), None, "a global or nonlocal statement",
        "whether the declaration may stand here"),
    ("SCOPE_KINDS", "ordered"): (("read",), _below, "a read above a binding",
        "whether a binding placed below the read is seen"),
    ("SCOPE_KINDS", "late"): (("read",), _rebound_through_nested, "a rebound enclosing binding read through a nested function",
        "whether the nested function reads the value when it runs or when it was made"),
    ("SCOPE_KINDS", "hides"): (("read",), _region_before, "a read after the construct",
        "whether the name bound inside is seen after it ends"),
    ("BINDING_KINDS", "variable"): (STORES + ("global", "nonlocal"), None, "a store or declaration",
        "whether the name holds a value a store can write"),
    ("BINDING_KINDS", "rebindable"): (STORES, None, "a store after the declaration",
        "whether a later store may write it"),
    ("BINDING_KINDS", "declarable"): (STORES + ("global", "nonlocal"), _nested, "a store from another function",
        "whether another function may write it, so a bare store there is a crossing"),
    ("BINDING_KINDS", "bare"): (("read",), None, "a read of the module's binding from a function",
        "whether the function sees it with no global x"),
    ("BINDING_KINDS", "module"): (USES_ALL, None, "any use, with the binding at module level",
        "whether the module may bind it at all"),
    ("ORDERS", "precedes"): (("read",), _below, "a read above a binding",
        "whether the binding is written before the read"),
    ("REGIONS", "certain"): (("read",), _region_before, "a read after the construct",
        "whether a read after the construct is sure to find a value"),
    ("REGIONS", "target"): (("read",), _region_before, "a read after a binder that reuses a visible local",
        "whether reusing the name in the binder refuses the program once ruled"),
    ("REGIONS", "rebindable"): (STORES, _region_before, "a store to the target inside the construct's body", ""),
    ("REGIONS", "unbinds"): (("read",), _region_before, "a read after the construct",
        "whether python's deletion of the name at the end shows"),
    ("REGIONS", "python_local"): (("read",), _region_before, "a read above or after the construct",
        "whether python treats the name as the function's local (the interim refusal)"),
}  # fmt: skip


TEMPLATES: Dict[Tuple[str, str], Template] = {
    ("SCOPE_KINDS", "function"): Template(
        "A store written here belongs here: the scope is a function's (N6).",
        lambda v: "It is a function scope: a plain store in it makes a local of its own." if v
        else "It is not a function scope: a plain store (x = 1) in it is judged as a store of the "
        "nearest function around it."),
    ("SCOPE_KINDS", "closed"): Template(
        "Its names are hidden from the bodies nested in it (N1's methods rule). Closed today: "
        + ", ".join(k for k, row in SCOPE_KINDS.items() if row["closed"]).replace("class", "the class body") + ".",
        lambda v: "It is closed: the scopes nested in it cannot reach its names by bare name." if v
        else "It is open: the scopes nested in it reach its names by bare name."),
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
        "A function made here reads an enclosing binding when it runs, not when it is made. A separate "
        "axis from ordered and ORDERS.precedes, which say where a binding must sit to be seen; late "
        "says when a nested function reads it.",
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
    ("BINDING_KINDS", "bare"): Template(
        "A function names it by bare name with no global x. Every kind has it at every stage: ruling 2 "
        "(2026-12-11) took it from a module variable as ruled, and no-global (2026-12-12) gave it back.",
        lambda v: "A function names it by bare name, with no declaration." if v
        else "A function sees it only under global x (in itself or in a def around it); without one, "
        "a bare x does not name it."),
    ("BINDING_KINDS", "module"): Template(
        "The module may bind it. A module let is refused today (SPY0340) and accepted once the owner's ruling "
        "of 2026-12-11 (\"give const its usual meaning\", #1974 B9) lands.",
        lambda v: "The module may bind it." if v
        else "The module may not bind it: the program is refused (SPY0340)."),
    ("BINDING_KINDS", "fixed_code"): Template(
        "The code a store over it is refused with, where it cannot be written; \"no code named\" "
        "where no sentence names one (the model then accepts any code).",
        lambda v: "Where it cannot be written, no code named: no sentence says which code a store over it gets." if v == "*"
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
        "x is a binder's own target: the name the binders ruling (2026-12-11, which replaces S2) is about.",
        lambda v: "x is its own target: reusing a visible local's name is refused once ruled." if v
        else "x is not a binder's target."),
    ("REGIONS", "rebindable"): Template(
        "A store to x in the construct's body writes the binding.",
        lambda v: "A store to x in its body writes it." if v
        else "A store to x in its body is refused (or, for the with target today, crashes)."),
    ("REGIONS", "fixed_code"): Template(
        "The code a store to x in the construct's body is refused with, where it cannot be written; "
        "\"no code named\" where no sentence names one.",
        lambda v: "Where a store in its body cannot write x, no code named." if v == "*"
        else f"Where a store in its body cannot write x, it is refused with {v}."),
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
TEMPLATES = {
    key: replace(t, uses=ILLUSTRATIONS[key][0], feature=ILLUSTRATIONS[key][1],
                 needs=ILLUSTRATIONS[key][2], shows=ILLUSTRATIONS[key][3])
    if key in ILLUSTRATIONS else t
    for key, t in TEMPLATES.items()
}  # fmt: skip

STAGE_RULINGS = {  # the ruling that changes a per-stage cell: its words, and its issue or source
    ("let", "rebindable"): ("a let becomes immutable", 1974),
    ("with-as", "rebindable"): ("a binder target is var-like", "owner, 2026-12-11"),
    ("comp-target", "rebindable"): ("a walrus writes a comprehension's target, like any binder (B's one exception dropped)", "owner, 2026-12-13"),
    ("comp-walrus", "rebindable"): ("(let x := e) declares a let; a bare walrus never declares (design B)", "owner, 2026-12-13"),
    **{(r, "holder"): ("a keyword walrus's name lives in the construct whose header or test it sits in", "owner, 2026-12-13")
       for r in ("if-walrus", "elif-walrus", "and-walrus", "or-walrus", "while-walrus")},
    **{(r, "holder"): ("in a plain statement, its name lives in the enclosing block (\"yes enclosing block\")", "owner, 2026-12-13")
       for r in ("stmt-walrus", "stmt-walrus-var")},
    **{(r, "rebindable"): ("a walrus header's new name is (let x := e), immutable (design B, \"var x := e yes\")", "owner, 2026-12-13")
       for r in ("if-walrus", "elif-walrus", "and-walrus", "or-walrus", "while-walrus", "stmt-walrus")},
    ("module_let", "rebindable"): ("a module let is assign-once (give const its usual meaning)", "owner, 2026-12-11"),
    ("module_let", "declarable"): ("a module let is never written from a function (give const its usual meaning)", "owner, 2026-12-11"),
    ("module_let", "module"): ("a module let is accepted (give const its usual meaning; #1974 B9)", "owner, 2026-12-11"),
}


NESTED_NAMES = {"def": "a def", "block": "a block body", "lambda": "a lambda", "comp": "a comprehension", "class": "a class"}


def cell_note(table: str, row: str, col: str) -> str:
    """Computed wording a sentence needs on one row: which scopes nest in it (FRAME_GRAMMAR)."""
    if (table, col) == ("SCOPE_KINDS", "closed"):
        kinds = binding.FRAME_GRAMMAR.get(row, ())
        if not kinds:
            return " Nothing can be nested in it."
        return " The scopes that can be nested in it: " + ", ".join(NESTED_NAMES[k] for k in kinds) + "."
    return ""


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
        where = f'<a href="{ISSUE.format(issue)}">#{issue}</a>' if isinstance(issue, int) else esc(issue)
        text += f' <span class="src">(as ruled: {esc(why)}; {where})</span>'
        word = lambda x: yes(x) if isinstance(x, bool) else (x or "function")  # noqa: E731
        pill = f'<span class="pill note">{esc(col)}: {word(v["today"])}, then {word(v["ruled"])}</span>'
        # a holder that moves (a walrus header's: the function, then its construct) is no boolean to flip
        names = [flip_name(table, row, col, v[s], s) for s in STAGES] if isinstance(v["today"], bool) else []
    else:
        text = esc(tpl.say(v)) + cell_note(table, row, col)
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


def observable(text: Optional[str]) -> str:
    """What a reader can observe of a prediction or a measurement: the output, a refusal (any code),
    or what is raised."""
    if not text:
        return "no single answer"
    if text.startswith("refused:"):
        return "refused"
    return text


def illustrating(ctx: Context, name: str, tpl: Template) -> Optional[Tuple[str, object, object]]:
    """The smallest shape of the flip whose use is one of the template's, that has its feature, and
    whose observable result differs between the cell's value and its flip: (stage, before, after)."""
    for stage in STAGES:
        pairs = [
            (before, after)
            for ps in ctx.flips[name][stage].classes.values()
            for before, after in ps
            if before.config.use in tpl.uses
            and (tpl.feature is None or tpl.feature(before.config))
            and observable(predict(before)) != observable(predict(after))
        ]
        if pairs:
            before, after = min(pairs, key=lambda p: (len(p[0].config.frames), len(render(p[0].config)), p[0].config.key()))
            return stage, before, after
    return None


def flip_example(ctx: Context, name: str, tpl: Template) -> str:
    cell, _, flipped = name.partition("=")
    col = cell.split(".")[2].split("@")[0]
    found = illustrating(ctx, name, tpl) if tpl.uses else None
    if found is None:
        return (f'<details class="flipex" data-cell="{esc(cell)}" data-none><summary>What <code>{esc(col)}</code> '
                f"decides: no example</summary><p>No enumerated shape shows this ({esc(tpl.needs or 'nothing a shape can show')}, "
                "with a different result): it decides nothing observable within the bound.</p></details>")  # fmt: skip
    stage, before, after = found
    c = before.config
    label = "today" if stage == "today" else "as ruled"
    rows = [
        (f"The model, {label}, with the cell as it is (derived)", observation(predict(before))),
        (f"If {cell} were {flipped.lower()} (derived, not measured)", observation(predict(after))),
    ]
    say = (f"<p>The use here is {esc(tpl.needs)}. The difference shows {esc(tpl.shows)}: "
           f"{observation(predict(before))} as it is, {observation(predict(after))} if flipped.</p>")  # fmt: skip
    return (
        f'<details class="flipex" data-cell="{esc(cell)}" data-key="{esc(c.key())}" data-stage="{stage}" '
        f'data-use="{esc(c.use)}" data-before="{esc(observable(predict(before)))}" data-after="{esc(observable(predict(after)))}">'
        f"<summary>What <code>{esc(col)}</code> decides: the smallest shape that shows it</summary>\n"
        f"{say}\n{example(ctx, c, rows)}\n</details>"
    )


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
        f"tables-{kind}-{row.replace('_', '-')}", meta.heading, "", tuple(f"{table}.{m}" for m in members)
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
    examples = [flip_example(ctx, top, TEMPLATES[(table, top.split(".")[2].split("@")[0].split("=")[0])])
                for _, top in weighted]  # fmt: skip
    slots = ""
    if len(members) > 1:
        slots = (
            '<p class="src">Grammar slots: '
            + ", ".join(f"{esc(m)} {esc(REGIONS[m][SLOT])}" for m in members)
            + "</p>"
        )
    blocks = blocks_paragraph() if (table, row) in (("SCOPE_KINDS", "def"), ("SCOPE_KINDS", "block")) else ""
    card.body = f"""{code(meta.example)}
<ul class="props">{"".join(lines)}</ul>{slots}{blocks}
{"".join(examples)}"""  # fmt: skip
    return card


# The glossary's examples: hand-written, measured by hand with sharpyc (fdb5a69b; src as 1ac62e77d)
# and CPython 3.15.2, and re-measured by test_the_glossary_examples_are_measured where a compiler
# is built. "-" is a program python cannot run (let, const). The word "shape" is shown from the
# cache instead (GLOSSARY_SHAPE).
GLOSSARY_EXAMPLES: Dict[Tuple[str, str], Tuple[str, str, str]] = {
    ("SCOPE_KINDS", "function"): ("def main() -> None:\n    x: int = 1\n    if True:\n        x = 2\n    print(x)\n", "runs:2\n", "runs:2\n"),
    ("SCOPE_KINDS", "closed"): ("class C:\n    x: int = 1\n    def m(self) -> int:\n        return x\ndef main() -> None:\n    print(C().m())\n", "refused:SPY0200", "raises:NameError"),
    ("SCOPE_KINDS", "declares"): ("def main() -> None:\n    n: int = 0\n    def inc() -> None:\n        nonlocal n\n        n += 1\n    inc()\n    print(n)\n", "runs:1\n", "runs:1\n"),
    ("SCOPE_KINDS", "statements"): ("def main() -> None:\n    g = lambda: 1 + 1\n    print(g())\n", "runs:2\n", "runs:2\n"),
    ("SCOPE_KINDS", "ordered"): ("def main() -> None:\n    print(x)\n    x: int = 1\n", "refused:SPY0200", "raises:UnboundLocalError"),
    ("SCOPE_KINDS", "late"): ("def main() -> None:\n    y: int = 1\n    g = lambda: y\n    y = 10\n    print(g())\n", "runs:10\n", "runs:10\n"),
    ("SCOPE_KINDS", "hides"): ("def main() -> None:\n    if True:\n        z: int = 1\n    print(z)\n", "refused:SPY0200", "runs:1\n"),
    ("BINDING_KINDS", "variable"): ("def f() -> None:\n    pass\ndef main() -> None:\n    f = 1\n", "refused:SPY0622", "runs:"),
    ("BINDING_KINDS", "rebindable"): ("def main() -> None:\n    let x: int = 1\n    x = 2\n    print(x)\n", "runs:2\n", "-"),
    ("BINDING_KINDS", "declarable"): ("def main() -> None:\n    n: int = 0\n    def inc() -> None:\n        n = 1\n    inc()\n", "refused:SPY0621", "runs:"),
    ("BINDING_KINDS", "fixed_code"): ("const K: int = 1\ndef main() -> None:\n    global K\n    K = 2\n", "refused:SPY0225", "-"),
    ("BINDING_KINDS", "module"): ("let x: int = 1\ndef main() -> None:\n    print(x)\n", "refused:SPY0340", "-"),
    ("BINDING_KINDS", "bare"): ("x: int = 10\ndef main() -> None:\n    print(x)\n", "runs:10\n", "runs:10\n"),
    ("ORDERS", "precedes"): ("def main() -> None:\n    print(x)\nx: int = 1\n", "runs:1\n", "runs:1\n"),
    ("REGIONS", "holder"): ("def main() -> None:\n    ys: list[int] = [k for k in [1, 2]]\n    print(k)\n", "refused:SPY0200", "raises:NameError"),
    ("REGIONS", "certain"): ("def main() -> None:\n    ys: list[int] = [(w := k) for k in [1, 2]]\n    print(w)\n", "refused:SPY0200", "runs:2\n"),
    ("REGIONS", "target"): ("def main() -> None:\n    x: int = 10\n    for x in [1, 2, 3]:\n        pass\n    print(x)\n", "runs:10\n", "runs:3\n"),
    ("REGIONS", "rebindable"): ("def main() -> None:\n    for x in [1, 2]:\n        x = x * 10\n        print(x)\n", "runs:10\n20\n", "runs:10\n20\n"),
    ("REGIONS", "fixed_code"): ("def main() -> None:\n    print([(x := x + 10) for x in [1, 2]])\n", "refused:SPY0704", "refused:SyntaxError"),
    ("REGIONS", "unbinds"): ("def main() -> None:\n    try:\n        raise ValueError(\"v\")\n    except ValueError as e:\n        pass\n    print(e)\n", "refused:SPY0200", "raises:UnboundLocalError"),
    ("REGIONS", "python_local"): ("x: int = 1\ndef main() -> None:\n    print(x)\n    for x in [2]:\n        pass\n", "runs:1\n", "raises:UnboundLocalError"),
    ("REGIONS", "slot"): ("for x in [1]:\n    pass\n", "", ""),
}  # fmt: skip
GLOSSARY_NOTES = {
    ("SCOPE_KINDS", "function"): "An if body is not a function: the store writes main's x.",
    ("SCOPE_KINDS", "closed"): "A method does not see a class member by bare name.",
    ("SCOPE_KINDS", "declares"): "A def body may hold nonlocal; a lambda cannot.",
    ("SCOPE_KINDS", "statements"): "A lambda holds one expression.",
    ("SCOPE_KINDS", "ordered"): "A def body is ordered: x is not seen above its declaration.",
    ("SCOPE_KINDS", "late"): "The lambda reads y when it runs, after y = 10.",
    ("SCOPE_KINDS", "hides"): "z belongs to the if body and ends with it.",
    ("BINDING_KINDS", "variable"): "A function name is not a variable.",
    ("BINDING_KINDS", "rebindable"): "A let is rebound today; ruled, it is refused (#1974).",
    ("BINDING_KINDS", "declarable"): "n is declarable, so the bare store from inc is a crossing; nonlocal n would write it.",
    ("BINDING_KINDS", "fixed_code"): "A const is not declarable: the store is refused with its code.",
    ("BINDING_KINDS", "module"): "A module let is refused today; as ruled it is read bare like a const.",
    ("BINDING_KINDS", "bare"): "main reads the module's x bare, today and as ruled (no-global, 2026-12-12; under ruling 2 x was an unbound name in main until main declared global x).",
    ("ORDERS", "precedes"): "The module's x is below main (precedes: no), but the module is unordered, so main reads it.",
    ("REGIONS", "holder"): "k belongs to the comprehension.",
    ("REGIONS", "certain"): "The comprehension may not run, so w is not sure to have a value after it.",
    ("REGIONS", "target"): "The for target reuses x: today the read after sees main's x; ruled, it is refused.",
    ("REGIONS", "rebindable"): "A store to the for target in its body writes it.",
    ("REGIONS", "fixed_code"): "A comprehension's target is not rebindable today: the walrus onto it is refused with its code.",
    ("REGIONS", "unbinds"): "Python deletes e when the except ends.",
    ("REGIONS", "python_local"): "Python makes x local to all of main, so the print raises; Sharpy reads the module's.",
    ("REGIONS", "slot"): "Not run: x here is the ForStatement.Target slot.",
}  # fmt: skip
GLOSSARY_SHAPE = "read @ module:var/def"  # "shape": one generated program, measured from the cache

# One program for both halves of what a block is (owner's comment A), measured by hand as above.
BLOCKS_EXAMPLE = ("def main() -> None:\n    n: int = 0\n    if True:\n        n = 1\n        m: int = 2\n    print(n)\n", "runs:1\n", "runs:1\n")
BLOCKS_AFTER = ("def main() -> None:\n    if True:\n        m: int = 2\n    print(m)\n", "refused:SPY0200", "runs:2\n")
BLOCKS_TEXT = (
    "A block body (an if, while, for, try, except, match or with body) is not a function boundary: "
    "a store in it is a store of the enclosing function's variable, and code in it reaches the "
    "function's names with no declaration. And a name declared inside a block is visible only "
    "inside that block (hides)."
)


def measured_example(snippet: str, sharpy: str, python: str, note: str = "") -> str:
    """A hand-written example with its hand measurement."""
    if not sharpy:
        return code(snippet.rstrip()) + (f'<p class="src">{esc(note)}</p>' if note else "")
    py = "no python twin (let, const)" if python == "-" else observation(python)
    return (code(snippet.rstrip()) + f'<p class="src">measured by hand: sharpyc {observation(sharpy)}; '
            f"python {py}.{(' ' + esc(note)) if note else ''}</p>")  # fmt: skip


def blocks_paragraph() -> str:
    after = BLOCKS_AFTER
    return (f"<p>{esc(BLOCKS_TEXT)}</p>" + measured_example(*BLOCKS_EXAMPLE, note="n = 1 writes main's n.")
            + f'<p class="src">Adding <code>print(m)</code> after the block: sharpyc {observation(after[1])} '
            f"(m ended with the block); python {observation(after[2])}.</p>")  # fmt: skip


def glossary(ctx: Context) -> Card:
    card = Card("tables-glossary", "The words the tables use", "")
    items = "".join(
        f"<dt><code>{esc(col)}</code> <span class=\"src\">{esc(table)}</span></dt><dd>{esc(t.gloss)}"
        + measured_example(*GLOSSARY_EXAMPLES[(table, col)], note=GLOSSARY_NOTES[(table, col)])
        + (LATE_CONTRAST if (table, col) == ("SCOPE_KINDS", "late") else "")
        + "</dd>"
        for (table, col), t in TEMPLATES.items()
    )  # fmt: skip
    shape = Config("var", (binding.Frame("def"),), "read")
    assert shape.key() == GLOSSARY_SHAPE
    card.body = f"""<p>The model describes Sharpy with four small tables: kinds of scope, kinds of
binding, where a binding sits against its use, and constructs that bind a name inside themselves.
Each row is a kind; each column a property. A rule of the language may read a property; it
may never test which kind it is looking at. Each column, defined once, with an example (written by
hand and measured with the compiler and Python):</p>
<dl class="gloss">{items}
<dt>block</dt><dd>{blocks_paragraph()}</dd></dl>
<p>Other words on these cards. A <b>shape</b> is one generated program pattern; the model has
{num("shapes", len(ctx.shapes), card)}. This one is <code>{esc(GLOSSARY_SHAPE)}</code>, a read in a
function of a variable the module binds (measured, from the cache: sharpyc
{observation(ctx.seen[GLOSSARY_SHAPE]["sharpy"])}; python {observation(ctx.seen[GLOSSARY_SHAPE]["python"])}):</p>
{code(render(shape).rstrip())}
<p><b>Today</b> is what has landed; <b>as ruled</b> applies the rulings made but not yet
implemented (the <code>let</code> example above runs today and is refused as ruled).
<b>Flipping</b> a cell re-judges every shape with that one value changed, and counts the shapes
whose answer moves: 0 means the cell decides nothing within the bound. A flipped answer is derived
by the model, never measured (flipping <code>lambda.late</code> to no makes the model read a
variable when the lambda is made: the lambda card's <code>late</code> example shows the
difference).</p>"""
    return card


LATE_CONTRAST = (
    '<p class="src">Two lines of contrast. ordered: <code>print(y)</code> above <code>y: int = 1</code> '
    "in one function is refused (where y sits). late: <code>g = lambda: y</code> above <code>y = 10</code> "
    "prints 10 when g runs (when y is read).</p>"
)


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
# Group 0: the mental model. Three questions and one table; Sharpy's cells come from the model and a
# measured shape, Python's from the same shape's twin, C#'s from its C# twin; Rust is not measured.
# ------------------------------------------------------------------------------------------------

NOT_MEASURED = "(not measured)"
MENTAL_ROWS = (  # question, shape, property, Python, C#, Rust, Sharpy today, Sharpy as ruled
    ("What makes a new name; may it shadow?", "store @ module:var/def", "crossing (N6); bare-store-needs-let (Stage 2)",
     "Any assignment, function-wide; yes.", "A declaration; may hide a field, not an enclosing local (CS0136).",
     "<code>let</code>; yes, even in one scope.",
     "A declaration; yes. A bare store to an outer name is refused.",
     "Only a declaring position: <code>let</code> or <code>var</code> (#1974 B1; <code>var</code> a hard keyword, "
     "B11), a parameter, a binder target, <code>(let x := e)</code> or <code>(var x := e)</code> (design B, "
     "2026-12-13); a store (<code>=</code>, a bare walrus) on a new name is a compile error (Stage 2), and the "
     "keywordless <code>x: int = 1</code> is retired (2026-12-12), a compile error with a fix-it to <code>let</code> "
     "or <code>var</code>. Yes, always: "
     "every declaration is fresh, a binder's too."),
    ("What does a read find?", "read @ module:var/def:var_after", "read-own, read-enclosing, read-module; R-KX; no-global",
     "The local if assigned anywhere in the function; else enclosing, module, builtins.",
     "The nearest declaration in scope, even one below (then CS0841, CS0844 over a field).", "The nearest <code>let</code> above.",
     "The nearest visible: own, enclosing, module. Above its own declaration, the outer one.",
     "The nearest visible: own, enclosing, module, a module variable included (no-global, 2026-12-12). Above "
     "its own declaration: refused."),
    ("What does a write reach?", "nonlocal @ module:none/def:var/def",
     "declaration-writes (N6); bare-store-writes-through (rulings A, B); bare-store-writes-module (no-global)",
     "The local, unless <code>global</code> / <code>nonlocal</code>.", "The nearest variable, from closures too.",
     "The nearest binding, if <code>mut</code>.",
     "Its own variable; an outer one only under <code>global</code> / <code>nonlocal</code>.",
     "The nearest visible binding, from a nested def, lambda or comprehension too, a module variable "
     "included, with no marker (ruling A, no-global; <code>nonlocal</code> and <code>global</code> deprecated), "
     "by a bare store or walrus, never by a declaration (design B); never a <code>let</code> (#1974)."),
    ("Declared in a block: visible after it?", "read @ module:none/def<if>", "block.hides (N5)",
     "Yes.", "No.", "No.", "No.", "No."),
    ("Does a closure see a later rebinding?", "read @ module:none/def:var+rebound/lambda", "lambda.late",
     "Yes.", "Yes: it captures the variable.", "No: a borrowing closure blocks the rebinding.", "Yes.", "Yes."),
    ("Read before its declaration?", "read @ module:none/def:var_after", "def.ordered (N5); R-KX",
     "Raises UnboundLocalError.", "Compile error (CS0841).", "Compile error.",
     "Compile error; with an outer binding, reads it (row 2).", "Compile error either way."),
    ("Is a parameter reassignable?", "store @ module:none/def:param", "param.rebindable",
     "Yes.", "Yes.", "Only a <code>mut</code> parameter.", "Yes.", "Yes (owner, 2026-12-11)."),
)  # fmt: skip


MENTAL_CAPTION = (
    "A bare name in a function is something local (a local, parameter, enclosing local, binder) or a "
    "module-level name: a function, class, import, <code>const</code> (a compile-time constant), <code>let</code> "
    "(assign-once; its object may be mutable) or a module variable, the outermost scope, which a function reads "
    "and (with Stage 2) writes bare (no-global, 2026-12-12). A class member is always marked: <code>self.x</code>, "
    "<code>C.x</code>."
)


def brief(text: Optional[str]) -> str:
    """An observation in a few words: the first line printed, a code, or what is raised."""
    if not text:
        return "no single answer"
    kind, _, rest = text.partition(":")
    if kind == "runs":
        return "prints <code>" + esc(rest.strip().split("\n")[0]) + "</code>"
    if kind == "refused":
        return "refused, no code named" if rest == "*" else "refused " + esc(rest)
    return "raises " + esc(rest)


def csharp_cell(ctx: Context, key: str) -> str:
    """What the C# twin of a shape does: the cached twin's, or the hand program's where the shape has
    none (csharp.MENTAL_HAND)."""
    if key in MENTAL_HAND:
        return brief(ctx.meta["csharp_hand"][MENTAL_HAND[key]]["csharp"])
    return brief(ctx.seen[key]["csharp"])


def mental_model(ctx: Context) -> Card:
    card = Card("start-mental-model", "The mental model, in three questions", "")
    shapes = {c.key(): c for c in ctx.shapes}
    rows = []
    for i, (q, key, prop, py, cs, rust, today, ruled) in enumerate(MENTAL_ROWS):
        c = shapes[key]
        seen = ctx.seen[key]
        derived = predict(judge(c, stage="ruled"))
        cs_seen = csharp_cell(ctx, key)
        rows.append(
            f"<tr><th scope=\"row\">{i + 1}. {esc(q)}</th>"
            f"<td>{py} <span class=\"src\" data-obs=\"python\">{brief(seen['python'])}</span></td>"
            f"<td>{cs} <span class=\"src\" data-obs=\"csharp\">{cs_seen}</span></td><td>{rust}</td>"
            f"<td>{today} <span class=\"src\" data-obs=\"today\">{brief(seen['sharpy'])}</span></td>"
            f"<td>{ruled} <span class=\"src\" data-obs=\"ruled\">{brief(derived)}</span></td></tr>"
        )
    sources = "; ".join(f"{i + 1}: <code>{esc(r[1])}</code> ({esc(r[2])})" for i, r in enumerate(MENTAL_ROWS))
    card.body = f"""
<p>Three questions decide what a bare name means: <b>what makes a new name</b>, <b>what a read
finds</b>, <b>what a write reaches</b>; four more follow from them. Each Sharpy cell is the model's,
with what one measured program does (small print: today measured, as ruled derived); each Python
cell has that program's twin, run by CPython, and each C# cell its C# twin, written as a C# programmer
writes it and compiled and run with Roslyn (rows 1, 3 and 7 by hand: C# spells the declaration, or
writes the closure variable directly). Rust is not measured: its cells say only what the language
reference guarantees.</p>
<div class="tablewrap"><table class="mental">
<thead><tr><th></th><th>Python</th><th>C#</th><th>Rust {NOT_MEASURED}</th><th>Sharpy today</th><th>Sharpy as ruled</th></tr></thead>
<tbody>{"".join(rows)}</tbody></table></div>
<div class="callout"><p>{MENTAL_CAPTION}</p></div>
<p class="src">The programs, by row (each a shape of the model): {sources}.</p>"""
    return card


def three_oracles(ctx: Context) -> Card:
    from . import csharp

    card = Card("start-three-oracles", "Sharpy beside Python and C#, shape by shape", "")
    reasons: Dict[str, int] = {}
    for c in ctx.shapes:
        why = csharp.no_twin(c)
        if why:
            reasons[why] = reasons.get(why, 0) + 1
    twins = csharp.twins(ctx.shapes)
    by = {st: csharp.classes(ctx.shapes, ctx.seen, st) for st in ("today", "ruled")}
    rows = "".join(
        f"<tr><th scope=\"row\">{esc(name)}</th><td>{num(f'cs.today.{i}', len(by['today'][name]), card)}</td>"
        f"<td>{num(f'cs.ruled.{i}', len(by['ruled'][name]), card)}</td></tr>"
        for i, name in enumerate(csharp.CLASSES)
    )
    no = "".join(f"<li>{num(f'cs.no_twin.{i}', n, card)}: {inline_md(why)}</li>"
                 for i, (why, n) in enumerate(sorted(reasons.items(), key=lambda kv: -kv[1])))  # fmt: skip
    matches = csharp.rule_matches(ctx.shapes, ctx.seen)
    hand = {k: v["csharp"] for k, v in ctx.meta["csharp_hand"].items()}
    m = "".join(
        f"<li><code>{claim}</code>: {num(f'cs.match.{claim}.hit', matches[claim][1], card)} of "
        f"{num(f'cs.match.{claim}.of', matches[claim][0], card)}. {esc(text)}.</li>"
        for claim, _, text in csharp.RULE_MATCHES
    )
    left = [c for c in twins if (r := predict(judge(c, stage="ruled"))).startswith("runs:")
            and r != ctx.seen[c.key()]["python"]]  # fmt: skip
    left_cs = [c for c in left if csharp.same(predict(judge(c, stage="ruled")), ctx.seen[c.key()]["csharp"])]
    alone = by["ruled"][csharp.ALONE]
    with_py = by["ruled"][csharp.WITH_PY]
    method = [c for c in with_py if c.frames[0].kind == "class"]
    kept = apply(VARIANTS["global-kept-b"])
    ng = models_agreement(ctx, kept, None)
    dc = models_agreement(ctx, apply(VARIANTS["binders-write"]), None)
    binders_apart = [c for c in by["ruled"][csharp.APART] if _residue_class(c) == "binder"]
    ra = csharp.variant_agreement(VARIANTS["nonlocal-required"], ctx.shapes, ctx.seen, "ruled")
    ra = (ra[0], ra[2], ra[1])  # undoing A takes them away: as ruled, they come toward C#
    card.body = f"""
<p>A third oracle: each shape's <b>C# twin</b>, the same program as a C# programmer writes it, with
the same names (a module variable is a static field, a nested function a local function, a binder
C#'s own binder), compiled and run with Roslyn. It is not what the lowering emits, so C#'s rules
show up as observations. {num("cs.twins", len(twins), card)} of the shapes have one; the rest have
none, because the program would mean something else in C#:</p>
<ul>{no}</ul>
<div class="tablewrap"><table>
<thead><tr><th>Which agree (a refusal agrees with a refusal)</th><th>Sharpy today</th><th>Sharpy as ruled</th></tr></thead>
<tbody>{rows}</tbody></table></div>
<p><b>Where a ruling is a C# rule.</b></p>
<ul>{m}
<li>A <code>with</code> target rebound in its body: C# refuses it ({esc(hand["rebind:with-as"].replace("refused:", ""))},
a <code>using</code> variable is read-only), as today's compiler crashes on it; so does a
<code>foreach</code> variable ({esc(hand["rebind:for-target"].replace("refused:", ""))}), which Sharpy and
Python rebind. A <code>catch</code> variable and a <code>case var</code> capture may be rebound in C#
as in Sharpy.</li></ul>
<p><b>Where Sharpy is not C#.</b> Of the {num("cs.with_py", len(with_py), card)} twins where Sharpy as
ruled prints Python's answer and C# another, {num("cs.with_py.method", len(method), card)} are reads in a
method of a class with a member <code>x</code>, which read the module's constant <code>x</code> in Sharpy
and Python and the member in C#. {num("cs.alone", len(alone), card)} reads that Python and C# both run and
agree on are refused. Design B (2026-12-13) against design C (binders write) moves
{num("cs.dc_changed", dc[0], card)} twins: {num("cs.dc_toward", dc[1], card)} to C#'s answer and
{num("cs.dc_away", dc[2], card)} away from it. A binder that reuses a visible name is fresh in B, as a
C# lambda parameter or a <code>foreach</code> variable over a static field is; over a local C# refuses it
(CS0136), so {num("cs.binders_apart", len(binders_apart), card)} reads after a binder differ from both
(Python writes the local, C# refuses, Sharpy shadows). No-global brings
{num("cs.ng_toward", ng[1], card)} twins to C#'s answer against ruling 2 in its place (<code>global-kept-b</code>)
and takes {num("cs.ng_away", ng[2], card)} away;
rulings A and B bring {num("cs.ra_toward", ra[1], card)} to it. Of the {num("cs.left", len(left), card)}
twins that still print other than Python once every ruling lands, {num("cs.left_cs", len(left_cs), card)}
print what C# prints: an augmented store in a nested def or a function writes the enclosing local or
the module's variable (rulings A and B, no-global), as a C# local function writes its capture or a
method a static field, and a block declaration that hides a module variable; and
{num("cs.left_apart", len(left) - len(left_cs), card)} differ from both: a declaration in a block that
reuses an enclosing local (ruling 1), which C# refuses (CS0136), a read after a binder that reuses a
visible name (design B), and a bare store or walrus that writes an enclosing binding where C# has no
twin of Python's new local.</p>"""
    return card


# ------------------------------------------------------------------------------------------------
# Start: where the rulings leave the language (rulings to 2026-12-12, all landed: `ruled`).
# ------------------------------------------------------------------------------------------------
# Each rule in force, with what in the model carries it: a claim (live as ruled: it fires and decides),
# a table cell (its value as ruled), or "outside" (not in the model's bound). A test checks each tie.
RULES = (
    ("Declaring positions make new names; stores write existing ones (design B, 2026-12-13). A new name is made "
     "only by a declaring position: <code>let</code> (immutable) or <code>var</code> (mutable; #1974 B1; a hard "
     "keyword, B11: backticks escape it), at any level, the module's too; <code>const</code>; a parameter; a "
     "binder target; and in an expression <code>(let x := e)</code> or <code>(var x := e)</code> (2026-12-13). "
     "A store position (<code>=</code>, <code>+=</code>, a bare walrus) never makes one: on a name nothing "
     "visible binds it is a compile error (#1974 Stage 2). The keywordless <code>x: int = 1</code> is retired "
     "everywhere with Stage 2, a compile error with a fix-it to <code>let</code> or <code>var</code> (2026-12-12). "
     "The shapes spell the <code>var</code> row keywordless, the one form today's compiler parses; as ruled their "
     "verdicts are the <code>var</code> spelling's (the #1974 audit). Likewise a walrus header's shapes spell "
     "today's bare <code>(x := e)</code>; as ruled their verdicts are <code>(let x := e)</code>'s, one row "
     "<code>(var x := e)</code>'s (open item 21).",
     ("claim:bare-store-needs-let", "claim:comp-walrus-needs-let", "cell:BINDING_KINDS.module_let.module=True",
      "claim:walrus-name-store", "cell:REGIONS.if-walrus.rebindable=False", "cell:REGIONS.stmt-walrus-var.rebindable=True",
      "outside:the spelling decides no verdict: one row, two spellings (render's spelling=\"var\")")),
    ("<code>const</code> is a compile-time constant; <code>let</code> is an assign-once binding whose object "
     "may be mutable, and a computed initializer takes <code>let</code>. Neither is rebound, from any function "
     "(2026-12-11, \"give const its usual meaning\").",
     ("cell:BINDING_KINDS.const.rebindable=False", "cell:BINDING_KINDS.module_let.rebindable=False",
      "cell:BINDING_KINDS.module_let.declarable=False",
      "outside:the initializer, a compile-time constant or not, is not in a shape")),
    ("A class-body <code>let</code> is an instance member assigned exactly once, in its initializer or in "
     "<code>__init__</code> (a second assignment is a compile error, stricter than C# <code>readonly</code>); it "
     "replaces <code>@final</code> on a field, which is deprecated. A class-body <code>const</code> is static, and "
     "a computed class constant is <code>@static let</code> (2026-12-12).",
     ("outside:a class member's kind decides no shape: no group of member twins differs (the module-const card)",)),
    ("A declaration is fresh: it shadows any visible name and ends with its block (ruling 1) or, for a binder "
     "target, with its construct, a comprehension's included (design B); a loop's target is fresh per pass "
     "(2026-12-13). No keyword goes in a binder slot (<code>for var x</code> is gone). A keyword walrus's name "
     "lives in the construct whose header or test it sits in (an <code>if</code> with its arms, a "
     "<code>while</code> with its <code>else</code>, a comprehension, a lambda body; in an ordinary statement, "
     "the enclosing block), read only where definitely assigned and refused after it; an <code>elif</code>'s "
     "from its own test downward; a <code>while</code> test's fresh per pass (2026-12-13).",
     ("cell:SCOPE_KINDS.block.hides=True", "cell:SCOPE_KINDS.comp.hides=True", "claim:binding-under-declaration",
      "cell:REGIONS.if-walrus.holder=block", "cell:REGIONS.elif-walrus.holder=block",
      "cell:REGIONS.while-walrus.holder=block", "cell:REGIONS.stmt-walrus.holder=block",
      "claim:walrus-name-unassigned",
      "outside:one binding per pass is not a shape: no shape calls a closure after its pass (the declare-or-write card)",
      "outside:an elif's own start and \"hides nothing\" decide no shape: a keyword walrus over a visible name has no "
      "program today, a bare walrus there being a store (the keyword walrus card)")),
    ("A read finds the innermost visible binding, outward: the function's own, an enclosing "
     "function's, then the module's.",
     ("claim:read-own", "claim:read-enclosing", "claim:read-module")),
    ("A module variable is the outermost scope: a function reads it bare, and with Stage 2 writes it bare "
     "(no-global, 2026-12-12; ruling 2 and N6's <code>global</code> half superseded).",
     ("cell:BINDING_KINDS.var.bare=True", "claim:read-module", "claim:bare-store-writes-module")),
    ("Module functions, classes, imports, <code>const</code>s and <code>let</code>s are read bare.",
     ("cell:BINDING_KINDS.def.bare=True", "cell:BINDING_KINDS.class.bare=True",
      "cell:BINDING_KINDS.const.bare=True", "cell:BINDING_KINDS.module_let.bare=True",
      "outside:an import is not a shape of the model")),
    ("A class member is never bare in a method: <code>self.x</code> or <code>C.x</code>.",
     ("cell:SCOPE_KINDS.class.closed=True", "claim:member-not-bare")),
    ("A store position writes the nearest visible binding, from a nested def, lambda or comprehension too, a "
     "module variable included (rulings A and B, no-global).",
     ("claim:own-rebindable", "claim:bare-store-writes-through", "claim:bare-store-writes-module")),
    ("<code>nonlocal</code> and <code>global</code> are deprecated with Stage 2: accepted, with today's "
     "meaning, until removed (ruling A; no-global). Until Stage 2, <code>global x</code> is still how a "
     "function writes a module variable.",
     ("claim:declaration-writes", "claim:global-names-a-variable", "claim:nonlocal-names-a-local")),
    ("Parameters and binder targets are reassignable (2026-12-11), a comprehension's <code>for</code> target "
     "included: a walrus onto it writes it (2026-12-13, superseding the compile error kept 2026-12-12).",
     ("cell:BINDING_KINDS.param.rebindable=True", "cell:REGIONS.for-target.rebindable=True",
      "cell:REGIONS.with-as.rebindable=True", "cell:REGIONS.except-as.rebindable=True",
      "cell:REGIONS.match-capture.rebindable=True", "cell:REGIONS.comp-target.rebindable=True",
      "claim:binder-body-store")),
    ("A <code>let</code> is immutable (#1974): no store, augmented store or walrus over it, from any "
     "function.",
     ("cell:BINDING_KINDS.let.rebindable=False", "claim:own-fixed", "claim:walrus-on-fixed",
      "claim:never-written-from-another-function")),
    ("No read above its declaration while an outer binding exists, including from a nested function "
     "past a binding its enclosing function makes later (R-KX); a bare store past one is refused too.",
     ("claim:read-above-own-binding", "claim:read-past-later-enclosing-binding", "claim:crossing")),
)
# The exceptions the rules above carry, each a sentence that a rule's own words do not give. As ruled
# under design C (2026-12-12) there were three more: a comprehension's target alone may not reuse a
# visible name, a walrus on a new name declares where `=` is refused (the accepted hazard), and a bare
# binder that writes an outer variable keeps an `except` target past its handler. Design B had one, a
# walrus onto a comprehension's target a compile error (kept 2026-12-12), dropped 2026-12-13.
RULE_EXCEPTIONS: Tuple[str, ...] = ()
DROPPED_EXCEPTION = ("A comprehension's <code>for</code> target was not reassignable: a walrus onto it was a "
                     "compile error (kept 2026-12-12; Python's SyntaxError), where rule 9 would write it. "
                     "Dropped 2026-12-13 (owner: \"i agree to all\").")

# Each ruling's own contribution: the variant that undoes it, judged at `ruled` (its words are on
# its decision card). Rulings 1 and C and the parameters ruling change no verdict.
CONTRIBUTIONS = (
    ("Ruling A: a bare store writes through; <code>nonlocal</code> retired", "nonlocal-required"),
    ("Stage 2 with A and B: a new name needs <code>let</code> (#1974)", "stage2-not-landed"),
    ("#1974 B1: a <code>let</code> is immutable", "let-stays-mutable"),
    ("R-KX, both halves (#2425)", "rkx-not-landed"),
    ("R-KX's nested half (2026-12-10)", "rkx-same-scope-only"),
    ("No-global (2026-12-12): a module variable read and written bare (against ruling 2)", "global-kept-b"),
    ("No-global's writes: N6's <code>global</code> half reversed (2026-12-12)", "module-writes-need-global-b"),
    ("Design B (2026-12-13): binders fresh, a bare walrus never declares (against design C, binders write)",
     "binders-write"),
    ("<code>const</code> its usual meaning: a module <code>let</code> (2026-12-11)", "module-let-not-landed"),
    # open item 21 (2026-12-13): the shapes that exercise three rulings no shape decided before
    ("Binder targets var-like (2026-12-11): a store to a <code>with</code> target in its body", "binders-not-landed"),
    ("B's one exception dropped (2026-12-13): a walrus onto a comprehension's target writes it",
     "comp-target-exception-kept"),
    ("A keyword walrus's name lives in its construct (2026-12-13), not the enclosing block",
     "walrus-scope-enclosing-block"),
)
# The ruling's direction (what it does to a shape that runs, or is refused, without it) is the
# counter variant's comparison read backwards.
CONTRIBUTION_KINDS = (("run_refuse", "refuse->run"), ("refuse_run", "run->refuse"),
                      ("code", "refuse->other"), ("output", "run->other"))

NOW, STAGE2 = "can land now", "only with Stage 2"
VS_MD = "variable_scoping.md"


def cited_path(file: str) -> Path:
    """A cited file: under the repository when it names a top folder, else a spec chapter."""
    return REPO / file if file.startswith(("src/", "docs/")) else REPO / "docs/language_specification" / file


def cite(file: str, quote: str) -> str:
    """`file:line`, the line `quote` starts on in the file as it is now; a quote no longer there
    fails the page (test_the_work_list_cites_what_is_there names it)."""
    text = cited_path(file).read_text(encoding="utf-8")
    at = text.find(quote)
    if at < 0:
        raise ValueError(f"{file} no longer says: {quote}")
    return f"{file}:{text.count(chr(10), 0, at) + 1}"
# The work outside the model, by group: (group, when, what, reference). A spec reference is
# "file|text": the page shows the file and the line the text is found on (cite).
WORK = (
    ("Spec sentences", STAGE2, "N6: <code>nonlocal x</code> for an enclosing function's local; a crossing bare store refused (A, B)",
     f"{VS_MD}|or `nonlocal x` (enclosing function)"),
    ("Spec sentences", STAGE2, "the <code>global</code>/<code>nonlocal</code> section's rule and its counter example",
     f"{VS_MD}|to write a local of an enclosing function, declare `nonlocal x`"),
    ("Spec sentences", STAGE2, "N6's <code>global</code> half: with Stage 2 a function writes a module variable "
     "bare, and <code>global</code> is deprecated (no-global, 2026-12-12, reversing #2424)",
     f"{VS_MD}|Writing a binding outside the current function takes `global x` (module)"),
    ("Spec sentences", STAGE2, "\"To write a module variable from a function, declare <code>global x</code>\": "
     "with Stage 2, a bare store (no-global)", f"{VS_MD}|To write a module variable from a function,"),
    ("Spec sentences", STAGE2, "\"A store from a function to a module variable ... needs <code>global</code>\": "
     "with Stage 2 it writes it", f"{VS_MD}|A *store* from a function to a module variable"),
    ("Spec sentences", STAGE2, "the keyword table's <code>global</code> row (deprecated)",
     "keywords.md|Write a module variable from a function"),
    ("Spec sentences", STAGE2, "the bare store that crosses (SPY0621) and its example: with Stage 2 it needs <code>let</code>",
     f"{VS_MD}|A bare store that would cross a function boundary is refused (SPY0621)"),
    ("Spec sentences", STAGE2, "the declaration bullets: <code>nonlocal</code>'s rules become its deprecation's (R-SZ)",
     f"{VS_MD}|`nonlocal x` names an enclosing local bound above the nested def"),
    ("Spec sentences", STAGE2, "\"over a <code>var</code> local it is SPY0621\": it writes through",
     f"{VS_MD}|over a `var` local it is SPY0621"),
    ("Spec sentences", STAGE2, "\"writes the outer local only under <code>nonlocal</code>\", and its example",
     f"{VS_MD}|writes the outer local only under `nonlocal`"),
    ("Spec sentences", STAGE2, "the keyword table's <code>nonlocal</code> row (deprecated)",
     "keywords.md|Write an enclosing function's local"),
    ("Spec sentences", STAGE2, "the index's <code>global</code>/<code>nonlocal</code> line",
     "README.md|`global` and `nonlocal` declarations"),
    ("Spec sentences", STAGE2, "the walrus over an enclosing local (R-QS): it writes through",
     "walrus_operator.md|refused without `global` / `nonlocal`"),
    ("Spec sentences", STAGE2, "the comprehension walrus note: the same",
     "comprehensions.md|refused without `global` / `nonlocal`"),
    ("Spec sentences", STAGE2, "the walrus's scoping: \"a new name it introduces belongs to the block of the "
     "statement it sits in\": a bare walrus introduces no name (design B, 2026-12-13); <code>(let x := e)</code> "
     "and <code>(var x := e)</code> do, in a scope still open",
     f"{VS_MD}|a new name it introduces belongs to the block of the statement it sits in"),
    ("Spec sentences", STAGE2, "the comprehension walrus: a new name is refused at the walrus (design B), not "
     "after the comprehension", "walrus_operator.md|A name that `:=` introduces inside a comprehension"),
    ("Spec sentences", NOW, "N5: \"reusing a name that is read after the construct is refused\" (S2) goes: a "
     "binder target is always fresh and shadows (design B, 2026-12-13); \"fresh per iteration\" stands "
     "(2026-12-13: \"fresh per pass yes\")",
     f"{VS_MD}|reusing a name that is read after the construct is refused"),
    ("Spec sentences", NOW, "the walrus's lifetime, \"readable in the loop's <code>else</code> clause and after "
     "the loop\": a keyword walrus's name lives in its construct (2026-12-13), so the <code>else</code> reads it "
     "and a read after the loop is refused; an <code>elif</code>'s name from its own test down; a "
     "<code>while</code> test's fresh per pass; the example becomes <code>(let n := probe(xs))</code> without "
     "the read after", "walrus_operator.md|readable in the loop's `else` clause and after the loop"),
    ("Spec sentences", NOW, "\"Rebinding the iteration variable with a walrus ... is also refused\" (SPY0704) "
     "and its example: retired, the walrus writes the target (2026-12-13, B's exception dropped)",
     "comprehensions.md|Rebinding the iteration variable with a walrus in the element or condition is also refused"),
    ("Spec sentences", NOW, "the same sentence and example in the walrus chapter",
     "walrus_operator.md|Rebinding the iteration variable with a walrus in the element or condition is also refused"),
    ("Spec sentences", NOW, "Stage 2's description: add that it retires <code>nonlocal</code> (a pending note)",
     "statements.md|Stage 2 (#1974) makes `let` required for a new local"),
    ("Spec sentences", NOW, "\"module scope <code>const</code>-only\": stale since #1974's B9 amendment (statements.md:171 says so)",
     "variable_declaration.md|module scope `const`-only"),
    ("Spec sentences", NOW, "the keywordless shadowing forms Stage 2 retires: a compile error with a fix-it to "
     "<code>let</code> or <code>var</code>, in a function, a block and at module level (2026-12-12)",
     f"{VS_MD}|Stage 1 also accepts the keywordless shadowing forms, which Stage 2 retires (#1974)"),
    ("Spec sentences", NOW, "the keyword table gains <code>var</code>, a hard keyword (#1974 B11; 2026-12-12), "
     "with the backtick escape", "keywords.md|Fresh block-scoped binding"),
    ("Spec sentences", NOW, "a module <code>let</code> is refused (SPY0340): it is accepted, assign-once and read "
     "bare (#1974 B9, and the const ruling)",
     "statements.md|`let` declares a local binding, so it is refused at module level"),
    ("Spec sentences", NOW, "a class-body <code>let</code> is refused, steering to a field or a <code>const</code>: "
     "it is an assign-once instance member (2026-12-12), and <code>@static let</code> a computed class constant "
     "(derived)",
     "statements.md|`let` is likewise refused in a class, struct or interface body"),
    ("Spec sentences", NOW, "\"no such thing as a per-instance constant\": the per-instance assign-once member is "
     "a class-body <code>let</code> (2026-12-12); \"<code>@final</code> field (if added in a future version)\" "
     "is stale, and <code>@final</code> on a field is deprecated",
     "statements.md|There is no such thing as a per-instance constant"),
    ("Spec sentences", NOW, "the <code>@final</code> field section: deprecated, replaced by a class-body "
     "<code>let</code>", "feature_roadmap.md|`@final` Field Decorator"),
    ("Spec sentences", NOW, "\"Maps directly to C# <code>readonly</code>\": a <code>let</code> is stricter "
     "(exactly once)", "feature_roadmap.md|Maps directly to C# `readonly` field modifier"),
    ("Spec sentences", NOW, "\"can only be assigned in <code>__init__</code> ... mirrors C# <code>readonly</code>\": "
     "a <code>let</code> is assigned exactly once, in its initializer or <code>__init__</code>",
     "feature_roadmap.md|it can only be assigned in `__init__`"),
    ("Spec sentences", NOW, "\"Class-level constants use <code>const</code>\": a computed one is "
     "<code>@static let</code>", "feature_roadmap.md|Class-level constants use `const`"),
    ("Spec sentences", NOW, "\"<code>@final</code> fields can be assigned in any constructor overload\": a "
     "struct's <code>let</code>, once in each", "feature_roadmap.md|can be assigned in any constructor overload"),
    ("Spec sentences", NOW, "\"the initializer may be any expression\": a <code>const</code> takes a compile-time "
     "constant; anything else is a <code>let</code>",
     "statements.md|Constants are declared with `const` and are assign-once"),
    ("Spec sentences", NOW, "the example <code>const ANSWER: int = compute()</code> becomes a <code>let</code>",
     "statements.md|const ANSWER: int = compute()"),
    ("Spec sentences", NOW, "the forms table: <code>let</code> \"Function bodies\" becomes any level; "
     "<code>const</code> a compile-time constant",
     "variable_declaration.md|Module, class, function"),
    ("Spec sentences", NOW, "\"<code>let</code> is refused at module level ...: module-scope bindings are "
     "<code>const</code>\"",
     "variable_declaration.md|module-scope bindings are `const`"),
    ("Spec sentences", NOW, "\"A module-level <code>let</code> is refused today\" (its section)",
     "variable_declaration.md|A module-level `let` is refused today"),
    ("Spec sentences", NOW, "the walrus over a parameter: it writes (R-QS row 3)",
     "walrus_operator.md|over a `let` or a parameter it is refused as any write to them is"),
    ("rulings.yaml and the charter", STAGE2, "R-SZ: <code>nonlocal</code> past a later binding; it retires with "
     "<code>nonlocal</code>, and its refusal becomes the bare store's (<code>crossing</code>, R-KX)", "R-SZ"),
    ("rulings.yaml and the charter", STAGE2, "R-QS amended (2026-12-11), row 4: the walrus across a function "
     "boundary writes the nearest visible binding, a module variable included (no-global, 2026-12-12)", "R-QS"),
    ("rulings.yaml and the charter", NOW, "R-QS amended (2026-12-11) and restated under design B (2026-12-13), "
     "row by row: a bare walrus never declares (row 1; <code>(let x := e)</code>, <code>(var x := e)</code>, "
     "whose name lives in its construct, read only where definitely assigned and refused after it, an "
     "<code>elif</code>'s from its own test down, a <code>while</code>'s fresh per pass: superseding \"ends with "
     "its (enclosing) block\", 2026-12-13); a walrus on a parameter writes (3); a header name is a fresh "
     "var-like binding that shadows, every binder alike, a comprehension's target included, which a walrus "
     "writes (5; 2026-12-13, superseding 2026-12-12's compile error); \"where either would print something "
     "other than Python does\" is removed (6). Row 2 is unchanged", "R-QS"),
    ("rulings.yaml and the charter", NOW, "R-RK: \"reading an outer name needs no declaration\" stands (ruling "
     "2 withdrawn); \"global, nonlocal or neither\" (ruling A, no-global)", "R-RK"),
    ("rulings.yaml and the charter", STAGE2, "R-KD (N6's <code>global</code> half, #2424): reversed by no-global "
     "(2026-12-12), which restates #1974 B9 as amended 2026-10-13", "R-KD"),
    ("rulings.yaml and the charter", NOW, "R-KX: its nested half (2026-12-10) and its store half", "R-KX"),
    ("rulings.yaml and the charter", NOW, "R-GV's B3 (parameters <code>let</code>-like: withdrawn) and B4 "
     "(binder targets <code>let</code>-like: the binders ruling)", "R-GV"),
    ("rulings.yaml and the charter", NOW, "R-TB: \"the rule that parameters are <code>let</code>-like stays "
     "P21c's\" (withdrawn)", "R-TB"),
    ("rulings.yaml and the charter", NOW, "R-MI: unchanged (the model's <code>binding-under-declaration</code>)", "R-MI"),
    ("rulings.yaml and the charter", NOW, "new rows: rulings 1, A, B (subsumed) and C (C refined: \"give const "
     "its usual meaning\"), no-global (2026-12-12; ruling 2 superseded, recorded as such), design B (2026-12-13: "
     "declaring positions make new names, stores write existing ones; it supersedes, each recorded as such, "
     "the binders ruling's no-reuse rule and <code>for var x</code> (2026-12-11), binders write and the "
     "comprehension target's no-reuse compile error (2026-12-12), and the accepted walrus hazard), a loop target "
     "fresh per pass and <code>(var x := e)</code> beside <code>(let x := e)</code> (2026-12-13), the keyword "
     "walrus's construct scope, the <code>elif</code> rule, a <code>while</code> test fresh per pass, and B's "
     "comprehension-target exception dropped (2026-12-13, superseding 2026-12-12's \"keep the exception\", "
     "recorded as such), the parameters "
     "ruling (2026-12-11), the keywordless declaration retired and <code>var</code> a hard keyword (2026-12-12); "
     "the class-body rulings (2026-12-12), with the stated departure from the CLR default (an instance "
     "<code>let</code> is assigned exactly once, where C# <code>readonly</code> allows more)", ""),
    ("rulings.yaml and the charter", NOW, "the charter: P21c (bindings under B1-B12: B3, B4) and P108 "
     "(#2153's emitter half)", "docs/process/rounds/index.md:87"),
    ("The rule table", NOW, "nothing: ruling 2's 6 MustRun rows stay as they are (no-global reads bare, as they "
     "say). Every row maps a read: no row maps a store, so A, B, no-global's writes and Stage 2 move none", ""),
    ("deviations.yaml", STAGE2, "new: a bare store in a nested scope writes the enclosing binding (A, B; Python "
     "makes a new local)", ""),
    ("deviations.yaml", STAGE2, "new: a bare store, augmented store or walrus in a function writes a module "
     "variable (no-global; Python makes a new local, or raises); a walrus on a new name is refused (design B), "
     "so a module variable added later turns a refusal into a write, never one run into another", ""),
    ("deviations.yaml", NOW, "<code>construct-target-reuses-outer-name</code>: confirmed by design B "
     "(2026-12-13): a binder over a visible name shadows it for its construct, as today, where Python's "
     "statement binder writes the function's local (a comprehension's target agrees with Python)", ""),
    ("deviations.yaml", NOW, "new (2026-12-13, \"fresh per pass yes\"): a loop target is a fresh binding per "
     "pass, as C#'s <code>foreach</code> and Rust's <code>for</code>: a closure made in the body sees its own "
     "pass's value, where Python's one binding per loop gives the last. Silent (both run); today's compiler "
     "already does it; no shape counts it", ""),
    ("deviations.yaml", NOW, "new beside it (2026-12-13): a <code>while</code> test's keyword-walrus name is fresh "
     "per pass: a closure made in the body sees its own pass's value, where Python's one binding gives the last. "
     "Silent (both run); a change from today's compiler (one hoisted local, the last value), so its row says "
     "so; no shape counts it", ""),
    ("deviations.yaml", NOW, "new: a stdlib constant (<code>math.pi</code>) or <code>let</code> "
     "(<code>_lock</code>) cannot be rebound (ruling C)", ""),
    ("deviations.yaml", NOW, "<code>block-scoping-*</code>: unchanged (ruling 1 confirms them)", ""),
    ("Issues", NOW, "#2425: amend its contract to design B (S2 replaced: a binder shadows, never refused for "
     "reuse) and R-KX's nested half", "#2425"),
    ("Issues", NOW, "#2844: stays open, a bug (a walrus onto the function's own parameter in a block); "
     "parameters stay reassignable", "#2844"),
    ("Issues", NOW, "#1974: amend B3 (withdrawn), B4 (binder targets fresh, as §2 had it, and "
     "<code>var</code>-like; design B, 2026-12-13) and B5 (a bare walrus on no binding is a compile error; "
     "<code>(let x := e)</code> and <code>(var x := e)</code> declare); Stage 2's list gains the "
     "<code>nonlocal</code> deprecation (§5 already says \"keep them out\")", "#1974"),
    ("Issues", NOW, "#1974 B9: a module <code>let</code> is assign-once and read bare (the const ruling); it "
     "can land before Stage 2. B9 as amended 2026-10-13 (a function writes a module <code>var</code> bare) is "
     "restated by no-global, with <code>global</code> deprecated rather than absent", "#1974"),
    ("Issues", NOW, "#1974: the keywordless declaration is retired everywhere with Stage 2 (a compile error with "
     "a fix-it), and B11 confirmed (<code>var</code> a hard keyword, backticks escape)", "#1974"),
    ("Issues", NOW, "#2424 (closed 2026-12-07): N6's <code>global</code> half, which it shipped, is reversed "
     "with Stage 2 (no-global, 2026-12-12)", "#2424"),
    ("Issues", NOW, "#2153: stays open (the name-keyed rewrite is a bug at every stage); its B3 premise "
     "(\"<code>let value = value</code> becomes the common idiom\") goes", "#2153"),
    ("Issues", NOW, "#2435 (a store through a qualified or <code>self</code> spelling): the two cells measured "
     "here are filed on it, a store to a <code>@final</code> field from outside its class (CS0191, "
     f"<a href=\"{ISSUE.format(2435)}#issuecomment-7641012941\">comment</a>) and to a <code>@static @final</code> one "
     f"through the class (CS0117, <a href=\"{ISSUE.format(2435)}#issuecomment-7641013154\">comment</a>), both behind "
     "SPY0908", "#2435"),
    ("Issues", NOW, "#2383 (an interface's non-method members): an interface's <code>@static</code> field "
     "crashes (CS0120); until it is fixed the 8 computed interface <code>const</code>s stay <code>const</code>, "
     "and the non-constant-<code>const</code> diagnostic does not apply in an interface (owner, 2026-12-12: "
     f"\"sure. make sure it's tracked\"; the dependency is <a href=\"{ISSUE.format(2383)}#issuecomment-7641013410\">"
     "commented on #2383</a>)", "#2383"),
    ("Issues", NOW, "#2147: a class-body <code>const</code> read through an instance (CS0176 behind SPY0908) is "
     "already a cell in its body", "#2147"),
    ("Issues", NOW, "#2858: a store to a <code>with</code> target in its body crashes the compiler (SPY0908, C#'s "
     "CS1656 on the lowered <code>using</code> variable; an IDisposable manager only, a dunder manager runs); "
     "binder targets var-like (2026-12-11) needs it fixed. Two shapes pin it (open item 21)", "#2858"),
    ("Compiler", STAGE2, "a bare store or walrus to a name no visible binding holds: a new diagnostic with the "
     "steer \"use <code>let</code>\" (#1974 §7), for a walrus a fix-it to <code>(let x := e)</code> or "
     "<code>(var x := e)</code> (design B)", ""),
    ("Compiler", STAGE2, "write-through from a nested def, lambda or comprehension (A) and to a module "
     "variable from any function (no-global; B subsumed); SPY0621 keeps only R-KX's store half", ""),
    ("Compiler", STAGE2, "<code>global</code>'s deprecation, like <code>nonlocal</code>'s: accepted with "
     "today's meaning until removed; until Stage 2 it stays required to write a module variable", ""),
    ("Compiler", STAGE2, "the keywordless <code>x: T = e</code> refused in a function, a block and at module "
     "level, with a fix-it to <code>let</code> or <code>var</code> (2026-12-12)", ""),
    ("Compiler", STAGE2, "<code>nonlocal</code>'s deprecation, like <code>auto</code>'s: its warning's code and "
     "timeline are left to the implementation plan (owner, 2026-12-12)", ""),
    ("Compiler", NOW, "#1974 B1: a <code>let</code> is immutable (SPY0225)", ""),
    ("Compiler", NOW, "a module <code>let</code> accepted (B9): SPY0340 and its steer (\"module-scope bindings are "
     "<code>const</code>\") retire at module level; it is read bare, never rebound, and lowers to a read-only "
     "static, named as a variable; today's checker reads it as a variable (SPY0621 first)", ""),
    ("Compiler", NOW, "a new diagnostic: a <code>const</code> whose initializer is not a compile-time constant, "
     "steering to <code>let</code> (ConstEligibility already records the cause)", ""),
    ("Compiler", NOW, "a class-body <code>let</code> accepted as an instance member (SPY0340 retires in a class "
     "or struct body), and <code>@static</code> on it (SPY0105 today)", ""),
    ("Compiler", NOW, "the at-most-once analysis (new): a may-assign twin of DefiniteFieldAssignmentAnalysis over "
     "<code>__init__</code>'s CFG; a store to an instance <code>let</code> where it may already be assigned (the "
     "declaration's initializer counts) is refused with the new code \"assigned more than once\"; conservative, "
     "so a <code>try</code> and its handler that both assign are refused (the module-const card's 18 cases, "
     "ruled 2026-12-12)", ""),
    ("Compiler", NOW, "the every-path analysis (DefiniteFieldAssignmentAnalysis, a struct's <code>__init__</code>) "
     "extended to a class's instance <code>let</code>s, reusing SPY0252 for \"not assigned on every path\", and a "
     "read in <code>__init__</code> before the assignment refused with SPY0252 too (owner, 2026-12-12: \"fold it "
     "into SPY0252\")", ""),
    ("Compiler", NOW, "the new \"assigned more than once\" code, its number allocated in the semantic range, with "
     "its DiagnosticExplanations entry", ""),
    ("Compiler", NOW, "FinalFieldValidator's gaps, carried to <code>let</code> (SPY0440 stays for \"assigned "
     "outside <code>__init__</code>\"): it does not enter a def nested in <code>__init__</code>, and checks only "
     "<code>self.x</code>, so a store through another receiver crashes (CS0191; #2435's class)", "#2435"),
    ("Compiler", NOW, "<code>@final</code> on a field deprecated, like <code>auto</code>; <code>@static @final</code> "
     "keeps working meanwhile; <code>@final</code> on a class or a method is untouched; the warning's code and "
     "timeline are left to the implementation plan (owner, 2026-12-12)", ""),
    ("Compiler", NOW, "R-KX: a read above its own declaration, or past a later enclosing binding", ""),
    ("Compiler", NOW, "<code>var</code> a hard keyword (#1974 B11): <code>var</code> as a name stops parsing "
     "(<code>var = 3</code> runs today), backticks escape it; the parser takes it in declarations and in "
     "<code>(var x := e)</code>, never in a binder slot (design B)", ""),
    ("Compiler", NOW, "the keyword walrus forms <code>(let x := e)</code> and <code>(var x := e)</code> "
     "(2026-12-13; both are parse errors today, SPY0100 and SPY0104): a fresh binding that shadows, whose name "
     "lives in its construct (2026-12-13); the binders need nothing: a fresh binding per construct and per pass "
     "is today's lowering", ""),
    ("Compiler", NOW, "the scope-end check: a read of a keyword walrus's name after its construct is refused "
     "(\"not in scope\", SPY0200), where today's hoisted name runs; inside it a read stays allowed only where "
     "definitely assigned (SPY0600)", ""),
    ("Compiler", NOW, "the <code>if</code> lowering wrapped in a block: a C# pattern variable in an "
     "<code>if</code> test lives in the enclosing block, so the emitted <code>if</code> (or its hoisted local) "
     "goes in its own block, ending the name with the statement", ""),
    ("Compiler", NOW, "the <code>elif</code> scope start: an <code>elif</code> test's name is declared at that "
     "test and runs downward (C#'s <code>else if</code>): an earlier arm does not see it (it reads an outer "
     "binding, if any; SPY0200 otherwise) and it hides nothing there", ""),
    ("Compiler", NOW, "a <code>while</code> test's walrus name fresh per pass: declared in the loop, not "
     "hoisted, so a closure made in the body captures its own pass (C#'s <code>while (e is var k)</code>); "
     "today one hoisted local, and closures print the last value", ""),
    ("Compiler", NOW, "SPY0704 on a comprehension's target retired (WalrusPositionValidator's rebinding check): "
     "<code>(x := e)</code> onto it writes it, as C# lets a lambda parameter be reassigned; SPY0704 stays for "
     "a walrus in the iterable", ""),
    ("Compiler", NOW, "a lambda in a <code>while</code> body capturing a walrus-made name under <code>and</code> "
     "(<code>while len(xs) &gt; 0 and (k := pop(xs)) &gt;= 0: fs.append(lambda: k)</code>) is refused SPY0600 "
     "though <code>k</code> is definitely assigned there (a plain <code>print(k)</code> in the same body runs; "
     "Python prints 2 2 2); it needs a walrus on the right of <code>and</code> and a closure read (a lambda or "
     "a nested def), in an <code>if</code> test too. Filed as a cell on the class tracker #2144 "
     f"(<a href=\"{ISSUE.format(2144)}#issuecomment-7665799163\">comment</a>)", "#2144"),
    ("Compiler", NOW, "a <code>with</code> target rebound in its body crashes today's compiler; as ruled it is "
     "reassignable", ""),
    ("Migration", NOW, "the stdlib: of its 112 never-written module variables, 78 become <code>const</code> and 34 "
     "<code>let</code> (16 of them read by bare name); regenerate the C#", ""),
    ("Migration", NOW, "the fixtures' existing <code>const</code>s with a computed initializer become "
     "<code>let</code>: 26 at module level, 1 local, and 12 in a class or struct body to <code>@static let</code>; "
     "the 8 in an interface stay <code>const</code> until #2383", ""),
    ("Migration", NOW, "<code>@final</code> on a field to <code>let</code>: 9 uses in 6 fixture files, none in "
     "the stdlib", ""),
    ("Migration", STAGE2, "<code>nonlocal</code>: 9 lines in 7 fixture files (3 of them <code>.error</code> "
     "fixtures); none in the stdlib", ""),
    ("Migration", STAGE2, "every bare first binding becomes <code>let</code> (#1974; not counted here)", ""),
    ("Migration", STAGE2, "every keywordless <code>x: T = e</code> becomes <code>let</code> or <code>var</code> by "
     "its write facts (#1974's codemod)", ""),
    ("Migration", STAGE2, "the keyword walrus's construct scope costs two running fixtures that read the name "
     "after the construct: <code>walrus_sibling_rebind_1560</code> (an <code>if</code>) and "
     "<code>walrus_while_else_declaring_read_1724</code> (a <code>while</code>; its <code>else</code> read "
     "stays); each is rewritten when the codemod makes it a keyword walrus", ""),
    ("Migration", NOW, "SPY0704 on the comprehension target retired: the <code>.error</code> fixture "
     "<code>walrus_rebinding_iter_var_1724</code> (<code>[x := x for x in range(5)]</code>) runs, printing "
     "[0, 1, 2, 3, 4]; with the two spec examples above", ""),
    ("Migration", STAGE2, "every bare walrus on a new name becomes <code>(let x := e)</code>, or "
     "<code>(var x := e)</code> where it is written again, by its write facts (#1974's codemod): 56 in the "
     "fixtures, none in the stdlib (the corpus scan); a binder needs nothing (design B keeps today's meaning)", ""),
    ("Migration", STAGE2, "<code>global</code>: 2 lines in the stdlib and 46 in 37 fixture files, deprecated; "
     "each keeps working until removed", ""),
)
WORK_GROUPS = ("Spec sentences", "rulings.yaml and the charter", "The rule table", "deviations.yaml", "Issues",
               "Compiler", "Migration")
DEPENDS = (  # step, what it needs first, why
    ("1. A module <code>let</code> accepted (#1974 B9); a class-body <code>let</code> (exactly once) and "
     "<code>@static let</code>, then <code>@final</code> on a field deprecated",
     "nothing", "the 34 computed stdlib variables and the fixtures' 12 computed class and struct constants "
     "need them; today they are refused (SPY0340, SPY0105)"),
    ("2. Ruling C in the stdlib (78 <code>const</code>, 34 <code>let</code>)", "1",
     "the 78 compile as <code>const</code> today (measured); it must precede step 4"),
    ("3. The fixtures' computed <code>const</code>s to <code>let</code>",
     "1; the 8 in an interface wait on #2383",
     "each fixture by what it tests; a local one keeps assign-once only with #1974 B1"),
    ("4. A <code>const</code> with a non-constant initializer refused, steering to <code>let</code>",
     "2, 3; #2383 for an interface's",
     "it refuses every computed <code>const</code> written today"),
    ("5. <code>var</code> a hard keyword (#1974 B11); <code>(let x := e)</code> and <code>(var x := e)</code> "
     "parsed (their scope ruled first); R-KX, #1974 B1, the <code>with</code> crash, #2844",
     "nothing", "each refuses or fixes on its own; <code>var</code> as a name stops parsing (backticks escape it); "
     "the keyword walrus forms parse nowhere today, so adding them changes no program"),
    ("6. Stage 2: a new name needs <code>let</code> or <code>var</code>; the keywordless <code>x: T = e</code> "
     "refused with a fix-it; a bare walrus on a new name refused (design B)", "5; the corpus migrated by #1974's "
     "codemod, the 56 fixture walruses on a new name respelled with a keyword",
     "every bare first binding, every keywordless declaration and every new-name walrus is refused"),
    ("7. Rulings A and no-global (and R-QS row 4): write-through to an enclosing function's variable and to a "
     "module variable; the spec's N6 <code>global</code> half reversed (#2424)", "6 (decided 2026-12-12)",
     "it lands with Stage 2 (the owner, 2026-12-12); today each of its store shapes is refused, so landing it "
     "earlier would change no running program, which was not chosen. Design B moves no binder: a binder is "
     "fresh today, so nothing waits on the codemod for it"),
    ("8. <code>nonlocal</code> and <code>global</code> deprecated, then removed", "7",
     "until write-through lands they are the only way to write an enclosing local or a module variable"),
)


def _decides(model, shapes: Sequence[Config], stage: str) -> int:
    def answer(j: binding.Judgement) -> Tuple[str, object]:
        return j.status, j.verdicts

    return sum(answer(judge(c, stage=stage)) != answer(judge(c, stage=stage, model=model)) for c in shapes)


def dead_at_ruled(ctx: Context) -> Dict[str, List[str]]:
    """What decides something today and nothing as ruled: claims that fire today and nowhere as ruled,
    resolutions whose removal moves a shape today and none as ruled, and table cells (one value at
    every stage) whose flip moves shapes today and none as ruled."""
    fires = {s: {cl.id for c in ctx.shapes for cl, _ in judge(c, stage=s).fired} for s in STAGES}
    claims = [cl.id for cl in CLAIMS if cl.id in fires["today"] and cl.id not in fires["ruled"]]
    resolutions = []
    reads = readers(ctx.shapes)  # a resolution moves only shapes where its loser fired
    for r in binding.RESOLUTIONS:
        model = apply(Variant("drop", "", drop=(r.key,)))
        where = {s: [c for c in ctx.shapes if c in reads.get((s, ("RESOLUTIONS", r.key, "")), ())] for s in STAGES}
        if _decides(model, where["ruled"], "ruled") == 0 and _decides(model, where["today"], "today") > 0:
            resolutions.append(r.key)
    cells = sorted(
        name for name, by in ctx.flips.items()
        if "@" not in name and by["today"].changed > 0 and by["ruled"].changed == 0
    )
    retiring = [cl.id for cl in CLAIMS if cl.uses == ("nonlocal",)]
    return {"claims": claims, "resolutions": resolutions, "cells": cells, "nonlocal": retiring}


def _verdict_kind(text: Optional[str]) -> str:
    if not text:
        return "no single answer"
    return {"runs": "runs", "refused": "refused", "raises": "raises"}[text.split(":", 1)[0]]


def where_the_rulings_leave(ctx: Context) -> Card:
    from . import csharp
    from .experiment import KINDS

    card = Card("start-rulings", "Where the rulings leave the language", "")
    rules = "".join(
        f"<li>{text} <span class=\"src\">{esc('; '.join(t.split(':', 1)[1] for t in ties))}</span></li>"
        for text, ties in RULES
    )
    pred = {s: {c.key(): predict(judge(c, stage=s)) for c in ctx.shapes} for s in STAGES}
    kinds = ("runs", "refused", "raises", "no single answer")
    by_kind = {s: {k: sum(_verdict_kind(p) == k for p in pred[s].values()) for k in kinds} for s in STAGES}
    totals = "".join(
        f"<tr><th scope=\"row\">{k}</th><td>{num(f'rl.today.{k}', by_kind['today'][k], card)}</td>"
        f"<td>{num(f'rl.ruled.{k}', by_kind['ruled'][k], card)}</td></tr>" for k in kinds
    )
    landed = compare_variant(VARIANTS["pending-rulings-landed"], "today", ctx)
    slug = {k: k.replace("->", "_") for k in KINDS}  # a number's name stays out of html escaping
    moves = "".join(
        f"<li>{esc(k)}: {num(f'rl.moved.{slug[k]}', landed.count(k), card)}</li>" for k in KINDS if landed.count(k)
    )
    # the residue: shapes that run as ruled and print other than python, by class
    left = [c for c in ctx.shapes if (r := pred["ruled"][c.key()]).startswith("runs:") and r != ctx.seen[c.key()]["python"]]
    block = [c for c in left if c.use == "read" and any(f.region in binding.BLOCK_FORMS for f in c.frames)]
    through = [c for c in left if c.use != "read" and _fired(c, "bare-store-writes-through")]
    module = [c for c in left if c.use != "read" and _fired(c, "bare-store-writes-module")]
    binders = [c for c in left if _residue_class(c) == "binder"]
    today_left = [c for c in ctx.shapes if (r := ctx.seen[c.key()]["sharpy"]).startswith("runs:") and r != ctx.seen[c.key()]["python"]]
    cs = {s: csharp.classes(ctx.shapes, ctx.seen, s) for s in STAGES}
    cs_rows = "".join(
        f"<tr><th scope=\"row\">{esc(name)}</th><td>{num(f'rl.cs.today.{i}', len(cs['today'][name]), card)}</td>"
        f"<td>{num(f'rl.cs.ruled.{i}', len(cs['ruled'][name]), card)}</td></tr>"
        for i, name in enumerate(csharp.CLASSES)
    )
    contrib = []
    for i, (what, name) in enumerate(CONTRIBUTIONS):
        cmp = compare_variant(VARIANTS[name], "ruled", ctx)
        changed, toward, away = csharp.variant_agreement(VARIANTS[name], ctx.shapes, ctx.seen, "ruled")
        cells = "".join(f"<td>{num(f'rl.c.{name}.{k}', cmp.count(v), card)}</td>" for k, v in CONTRIBUTION_KINDS)
        contrib.append(
            f"<tr><th scope=\"row\">{what} <span class=\"src\">{esc(name)}</span></th>"
            f"<td>{num(f'rl.c.{name}.changed', cmp.changed, card)}</td>{cells}"
            f"<td>{num(f'rl.c.{name}.cs_toward', away, card)} / {num(f'rl.c.{name}.cs_away', toward, card)}</td></tr>"
        )
    dead = dead_at_ruled(ctx)
    dn = {k: num(f"rl.dead.{k}", len(v), card) for k, v in dead.items()}
    crossing = sum(_fired(c, "crossing") for c in ctx.shapes)
    groups = []
    for g in WORK_GROUPS:
        items = "".join(
            f"<li><span class=\"tag\">{when}</span> {what}"
            + (f" <span class=\"src\">{esc(cite(*ref.split('|', 1)) if '|' in ref else ref)}</span>" if ref else "") + "</li>"
            for group, when, what, ref in WORK if group == g
        )
        groups.append(f"<p><b>{esc(g)}</b></p><ul>{items}</ul>")
    depends = "".join(f"<tr><td>{a}</td><td>{b}</td><td>{c}</td></tr>" for a, b, c in DEPENDS)

    def names(xs: Sequence[str]) -> str:
        return ", ".join(f"<code>{esc(x)}</code>" for x in xs) or "none"

    exceptions = f"<p><b>The exceptions:</b> {' '.join(RULE_EXCEPTIONS)}</p>" if RULE_EXCEPTIONS else ""

    card.body = f"""
<p>Every ruling to 2026-12-13, landed together (the model's <code>ruled</code> stage): R-KX with its
nested half, design B (2026-12-13: declaring positions make new names, stores write existing ones; a
binder is always fresh, a bare walrus never declares; it supersedes the binders rulings of 2026-12-11
and 2026-12-12), a loop target fresh per pass and <code>(var x := e)</code> beside
<code>(let x := e)</code> (2026-12-13; the walrus-header shapes of open item 21 decide them, spelled
today's bare way; per pass is not a shape), the parameters ruling, ruling 1, rulings A, B and C with #1974's Stage 2 (write-through lands with Stage 2, 2026-12-12),
no-global with Stage 2 (2026-12-12: module variables are the outermost scope, read and written bare;
it supersedes ruling 2 and N6's <code>global</code> half and subsumes B), C refined (<code>const</code> a
compile-time constant, a module <code>let</code>), R-QS as amended and restated under B (row 5's
comprehension exception kept 2026-12-12 and dropped 2026-12-13; row 1's keyword walrus name in its
construct, an <code>elif</code>'s from its own test down, a <code>while</code>'s fresh per pass, 2026-12-13;
the construct scope decides shapes, the <code>elif</code> start's hiding and the per-pass binding none), a class-body <code>let</code> an instance member (2026-12-12; no shape of the model
tells it apart), and the keywordless declaration retired with <code>var</code> a hard keyword
(2026-12-12; a spelling, which moves no verdict). Nothing here changes today's compiler.</p>
<p><b>The rules in force</b>: {num("rl.rules", len(RULES), card)} rules and
{num("rl.exceptions", len(RULE_EXCEPTIONS), card)} exceptions (design B had one, dropped 2026-12-13:
{DROPPED_EXCEPTION} As ruled on 2026-12-12, design C: 14 rules and four exceptions, that one and three
more: a comprehension's target alone could not reuse a visible name, a walrus on a new name declared where
<code>=</code> is refused, and an <code>except</code> target written into an outer variable outlived its
handler). Each line names what in the model carries it (a claim, a table
cell, or outside the model); a test holds each tie.</p>
<ol>{rules}</ol>
{exceptions}
<p><b>The {num("rl.shapes", len(ctx.shapes), card)} shapes, today and as ruled</b> (derived; today's
equal the compiler's, but for the two stores to a <code>with</code> target in its body, which crash it, SPY0908,
#2858):</p>
<div class="tablewrap"><table><thead><tr><th></th><th>Today</th><th>As ruled</th></tr></thead>
<tbody>{totals}</tbody></table></div>
<p>{num("rl.moved", landed.changed, card)} shapes move:</p><ul>{moves}</ul>
<p><b>Still not Python.</b> Today {num("rl.left.today", len(today_left), card)} shapes run and print
other than Python. As ruled, {num("rl.left.ruled", len(left), card)}:
{num("rl.left.block", len(block), card)} reads after a block declaration that shadows an enclosing
local or a module variable (ruling 1, <code>block-scoping-*</code>), {num("rl.left.through", len(through), card)}
bare stores that write an enclosing binding where Python makes a new local (rulings A and B), and
{num("rl.left.module", len(module), card)} that write a module variable from a function with no
declaration (no-global; Python makes a new local, or raises), and {num("rl.left.binder", len(binders), card)}
reads after a binder that reuses a visible name (design B: the binder is fresh, so the read sees the
outer binding, where Python's binder wrote the function's local); and
{num("rl.left.other", len(left) - len(block) - len(through) - len(module) - len(binders), card)} of open item 21's:
stores in a binder's body that write its fresh target (Python's target is the function's variable), and
walruses onto a comprehension's target, which Python refuses (SyntaxError).</p>
<div class="tablewrap"><table><thead><tr><th>Which agree (C# twins)</th><th>Today</th><th>As ruled</th></tr></thead>
<tbody>{cs_rows}</tbody></table></div>
<p><b>Each ruling's own share</b>, with every other ruling landed: what it does to the shapes it
moves (counted by its counter variant, named under it, against the model as ruled), and the C# twins
it brings toward / takes away from C#'s answer. Rulings 1 and C and the parameters ruling move none; R-QS's
amendment is carried by the rulings above it.</p>
<div class="tablewrap"><table><thead><tr><th>Ruling</th><th>Moves</th><th>runs, now refused</th><th>refused, now runs</th>
<th>code only</th><th>other output</th><th>C# toward / away</th></tr></thead>
<tbody>{"".join(contrib)}</tbody></table></div>
<p><b>Dead as ruled</b> (decides something today, nothing as ruled): {dn["claims"]} claims,
{names(dead["claims"])}; {dn["resolutions"]} resolutions, {names(dead["resolutions"])}; {dn["cells"]}
table cells, {names(dead["cells"])}. <code>crossing</code> (SPY0621) is left with
{num("rl.crossing", crossing, card)} shapes (R-KX's store half). When <code>nonlocal</code> is removed
after its deprecation, its {dn["nonlocal"]} own claims retire with it: {names(dead["nonlocal"])}.</p>
<p><b>The work outside the model</b> ({num("rl.work.now", sum(w[1] == NOW for w in WORK), card)} items
can land now, {num("rl.work.stage2", sum(w[1] == STAGE2 for w in WORK), card)} only with Stage 2):</p>
{"".join(groups)}
<p><b>In what order.</b></p>
<div class="tablewrap"><table><thead><tr><th>Step</th><th>Needs first</th><th>Why</th></tr></thead>
<tbody>{depends}</tbody></table></div>"""  # fmt: skip
    return card


# ------------------------------------------------------------------------------------------------
# #1974's October rulings, audited against the model's `ruled` stage (asked 2026-12-12 from the
# owner's comment on the mental model, "don't we also have var?"). An audit: it records no ruling.
# ------------------------------------------------------------------------------------------------
I1974 = ISSUE.format(1974) + "#issuecomment-{}"
AUDIT_SOURCES = {  # the comment each row quotes
    "B": (6159692382, "the B-table, 2026-10-13"),
    "B9": (6159729921, "B9 amended, 2026-10-13"),
    "B12": (6160760816, "B12, 2026-10-14"),
    "codemod": (6159692382, "the B-table's codemod, 2026-10-13"),
    "A": (5769046675, "rulings of 2026-09-21"),
}
AUDIT_VERDICTS = ("agrees", "restated", "tightened", "superseded", "contradicted", "open", "outside")
AUDIT_1974 = (  # row, source, what #1974 says, what came later (when), the model as ruled, verdicts
    ("B1", "B",
     "`let x = e` is a fresh, **immutable** binding; `var x = e` a fresh, mutable one; `const` keeps its role. "
     "`let` restricts the binding, not the value.",
     "Confirmed by N5 (2026-11-01, #2427: B1 to B8 and B10 to B12 unchanged), R-GV (the 2026-11-21 ruling audit: "
     "never re-asked) and "
     "R-QS (2026-11-24: \"the let binding is immutable\"). Refined 2026-12-11 (\"give const its usual meaning\"): "
     "`const` a compile-time constant, `let` assign-once at every level.",
     "`let` is not rebindable (`let.rebindable`). The mutable declaration is the `var` row; its ruled verdicts "
     "are about `var x: int = 1` (`binding.SPELLING`), which does not parse today (SPY0103, measured).",
     ("agrees",)),
    ("B2", "B",
     "Shadowing is unrestricted: `let` or `var` may shadow any binding, in the same block or an enclosing one, "
     "`var x = x` over a `let` or a parameter included.",
     "Confirmed by N5 (2026-11-01); restated by ruling 1 (2026-12-11: a block declaration shadows and ends with its "
     "block). Tightened by R-KX (#2425; its nested half 2026-12-10): no read above the shadowing declaration "
     "while an outer binding exists. Contradicted, read with B4, by the binders rulings (2026-12-11: a bare binder "
     "may not reuse a visible local; 2026-12-12: it writes a visible `var`, like a walrus), both superseded by "
     "design B (2026-12-13), which restates B2 for binders too: every declaring position is fresh and may "
     "shadow. R-LD (2026-11-05) refuses a same-scope re-declaration at module level (SPY0204), a scope B2 does "
     "not name.",
     "Declarations shadow (`block.hides`, `comp.hides`; `no-shadowing` is a variant, not in force); no claim "
     "treats a binder specially. `read-above-own-binding`, `read-past-later-enclosing-binding`.",
     ("restated", "tightened")),
    ("B3", "B",
     "Parameters are `let`-like: reassigning one is an error. The escape is a shadow (`let s = s.strip()`).",
     "R-QS (2026-11-24): a walrus on a parameter is an error; 2026-12-09: \"SPY0225 like a let\". Superseded "
     "2026-12-11: \"keep params reassignable\" (R-QS row 3 amended the same day: on a parameter the walrus writes).",
     "`param.rebindable` is true at every stage; `walrus-on-fixed` never fires for a parameter.",
     ("superseded",)),
    ("B4", "B",
     "A construct's binding (`for`, `with ... as`, `except ... as`, a `case` capture, `out let`) is owned by it and "
     "`let`-like; a write to a `for` target in the body is an error.",
     "R-QS (2026-11-24): a statement header's name is always a new `let`. Superseded 2026-12-11 by the binders "
     "ruling (var-like; `for var x` to shadow; R-QS row 5 amended), with one exception kept 2026-12-12: a "
     "comprehension's target is not reassignable (dropped 2026-12-13: a walrus writes it too). On 2026-12-12 a bare statement binder over a visible `var` "
     "wrote it, like a walrus. Restated 2026-12-13 by design B: the binding is owned by its construct, fresh "
     "and shadowing (#1974 §2's October \"binders are fresh\"), and fresh per pass; still var-like, and "
     "`for var x` is gone.",
     "No binder claim: a binder's read after it is an ordinary read (`block.hides`, `comp.hides`). REGIONS "
     "`rebindable` is true as ruled for every binder, `comp-target` included (2026-12-13).",
     ("restated", "superseded")),
    ("B5", "B",
     "The walrus: on an existing `var` it writes; on no binding it introduces a `let` (in a `while` condition, "
     "rebound each pass); on a `let` it is an error with a \"declare it with `var`\" fix-it. It never silently "
     "shadows, so that flipping a declaration between `let` and `var` cannot change whether a nested `:=` writes "
     "or shadows.",
     "Deferred by R-LR (2026-11-08); the clash was posted 2026-11-22; confirmed by R-QS (2026-11-24), which adds "
     "\"across a function boundary it follows N6\". Amended 2026-12-11 (R-QS row 4): it writes the nearest visible "
     "binding as `=` does once Stage 2 lands, a module variable only under `global x`; since 2026-12-12 "
     "(no-global) a module variable included, and its declaring on a new name kept as an accepted hazard (\"iii\"). "
     "Superseded 2026-12-13 for a new name by design B: a bare walrus never declares, and on no binding it is a "
     "compile error; `(let x := e)` and `(var x := e)` declare (\"var x := e yes\"). \"It never silently "
     "shadows\" holds: only a keyword form shadows. Its name lives in its construct (2026-12-13: read only "
     "where definitely assigned, refused after it; an `elif`'s from its own test down), and \"in a `while` "
     "condition, rebound each pass\" becomes fresh per pass.",
     "`walrus-follows-store`, `walrus-on-fixed`, `bare-store-needs-let` (refused on no binding). No shape spells a "
     "keyword walrus, so `(let x := e)` being a `let` is not exercised.",
     ("agrees", "superseded")),
    ("B6", "B",
     "Class and struct members need `let` (a C# `readonly` field), `var` (a plain field) or `const`; a keywordless "
     "`x: T` in a class body is retired; `@final` on a field is retired; `@static let`, `@static var`.",
     "Restated 2026-12-12: a class-body `let` is an instance member (\"keep let only\": `@final` on a field is "
     "deprecated, its deprecation left to the implementation plan; \"`@static let` yep\"). The keywordless field's "
     "retirement restated 2026-12-12, with every keywordless declaration's. Not re-asked: the `var` field.",
     "Outside: a member's kind decides no shape. A class frame binds a `field` (spelled `x: int = 1`, B6's "
     "`var x: int = 1`), a `static` or a `const`.",
     ("restated",)),
    ("B7", "B",
     "A `let` field with no initializer must be assigned in every `__init__`; a `var` field too, unless its type "
     "has a meaningful default.",
     "B12 (2026-10-14): for classes; structs differ. R-RM and R-RQ (2026-11-24/25) restate it as checks. Tightened "
     "2026-12-12 (\"accept\"): exactly once on every path, the initializer counting as the first; a read before it "
     "is SPY0252.",
     "Outside (the 18 measured cases of the exactly-once table).",
     ("tightened",)),
    ("B8", "B",
     "A `let` field and a `prop get` differ: a field can be passed by `ref` and is serialized by Unity; "
     "`[SerializeField]` on a `let` field is an error.",
     "Not re-asked.",
     "Outside.",
     ("outside",)),
    ("B9", "B9",
     "Module scope allows `let` (`static readonly`), `const` and, as amended the same day, `var`: \"A function writes "
     "a module `var` with bare `=`. There is no `global` keyword (it stays rejected).\" No function writes a module "
     "`let` or `const`; `const` narrows to what C# can make a `const`.",
     "The write half reversed by N6 (2026-11-01, #2424; recorded as R-KD 2026-11-03): a write across a function "
     "boundary needs `global` / `nonlocal`. R-RK (2026-11-24): reads need no declaration. Landed (P79, P79b; #2424 "
     "closed 2026-12-07). Contradicted further by ruling 2 (2026-12-11): `global x` for reads too. Restated "
     "2026-12-12 by no-global (owner: \"yes\"): with Stage 2 a function writes a module `var` with bare `=`; "
     "`global` is deprecated rather than absent; ruling 2 and N6's `global` half are superseded. Its `const` and "
     "`let` restated by \"give const its usual meaning\" and ruling C (2026-12-11).",
     "A module `var` is read bare and, with Stage 2, written bare (`var.bare` true; `bare-store-writes-module`); "
     "`global x` keeps today's meaning; a module `let` or `const` is read bare and never written.",
     ("restated",)),
    ("B10", "B",
     "Lints with fix-its: \"`let x` is reassigned; declare it with `var`\" (an error); \"`var x` is never "
     "reassigned; use `let`\" (a warning).",
     "Not re-asked.",
     "The error is `own-fixed` (the model's code is SPY0225; the fix-it is not modelled). The warning is outside.",
     ("agrees",)),
    ("B11", "B",
     "`var` is a hard keyword; backticks escape any keyword.",
     "Confirmed 2026-12-12 (owner: \"yes\"). R-MF (2026-11-08) records that `var` is not a keyword today. The "
     "binders card's contextual reading (a keyword only before an identifier, 2026-12-11) yields.",
     "A spelling: no verdict reads it. `var = 3` runs today (measured) and stops parsing as ruled; a backtick "
     "escape names the identifier.",
     ("agrees",)),
    ("B12", "B12",
     "In a struct, a `let` or `var` field of a non-nullable reference type needs an initializer (`net10.0`) or a "
     "nullable type (`netstandard2.1`); value-typed fields keep their zero default; B7 is for classes.",
     "R-RR (2026-11-25) adds two routes: assignment in every `__init__`, and `T?`. The exactly-once rule "
     "(2026-12-12) holds in a struct's `__init__` too.",
     "Outside.",
     ("outside",)),
    ("Codemod", "codemod",
     "Each declaration becomes `let` or `var` from its write facts: one written after it is declared (by `=`, an "
     "augmented assignment or `:=`) is a `var`, any other a `let`; a field written outside a constructor is a "
     "`var`. As B9 was amended: a module binding written from a function is a `var`.",
     "Refined 2026-12-11 (ruling C; \"give const its usual meaning\"): a never-written module binding with a "
     "compile-time-constant initializer becomes a `const`, any other a `let`.",
     "Outside.",
     ("restated",)),
    ("2026-09-21 A", "A",
     "\"Bare `x: int = 5` (no keyword) stops being a declaration\"; `let` and `const` at every scope. (The same "
     "day's final resolution: module scope `const`-only; no `var`, `global` or `nonlocal`.)",
     "The October table reverses \"module scope `const`-only\" and \"no `var`\"; N6 (2026-11-01) reverses \"no "
     "`global` / `nonlocal`\"; ruling A (2026-12-11) retires `nonlocal` again with Stage 2. The sentence on the "
     "keywordless form is reversed by nothing; restated 2026-12-12 (owner: \"no\", it does not survive Stage 2): "
     "retired in a function, a block and at module level (in a class body by B6), a compile error with a fix-it "
     "to `let` or `var`, not a typed store.",
     "As ruled, the keywordless program is refused (`binding.KEYWORDLESS_AS_RULED`); the `var` row's verdicts are "
     "about its `var` spelling (`binding.SPELLING`), the codemod's respelling of every shape that spells it.",
     ("restated",)),
)  # fmt: skip
AUDIT_FLAGS = (  # (kind, text): every place a later ruling restates, tightens or contradicts a row
    ("Restates", "B6, by the class-body rulings of 2026-12-12 (a `let` member, `@static let`), with \"retired\" "
     "softened to \"deprecated\". B2, by ruling 1, and for binders by design B (2026-12-13), with B4's "
     "construct-owned binding (#1974 §2's October \"binders are fresh\"). B9's `const` and `let`, by \"give const its usual meaning\". "
     "B9 as amended (a function writes a module `var` bare), by no-global (2026-12-12), with `global` deprecated "
     "rather than absent. 2026-09-21 A's keywordless sentence, by the retirement of 2026-12-12. B11, confirmed."),
    ("Tightens", "B7's \"assigned in every `__init__`\" (at least once on every path) becomes exactly once "
     "(2026-12-12). B2's shadowing, by R-KX: no read above the shadow while an outer binding exists."),
    ("Contradicts", "B2 read with B4 (a construct's binding is its own `let`, so it shadows) was contradicted by "
     "the binders rulings (2026-12-11: no reuse; 2026-12-12: a bare binder writes), both superseded by design B "
     "(2026-12-13), which restates them. B5's walrus on no binding (it introduced a `let`), by design B: a bare "
     "walrus never declares; `(let x := e)` says it. B9 as amended "
     "was contradicted by N6 (2026-11-01: writes need `global`) and by ruling 2 (2026-12-11: `global x` for reads "
     "and writes), both superseded by no-global (2026-12-12). B3, by \"keep params reassignable\" (said as a "
     "supersession). "
     "R-QS's compile errors for its cells 8 to 10, by ruling 2 and its row 4 as amended (cells 8 and 10 now run as "
     "Python; cell 9 writes the enclosing local), recorded 2026-12-11."),
    ("Stale spec", "B1 already contradicts statements.md:280-281 (\"There is no mutability axis\"; `var`, `val` "
     "and `let mut` \"are not Sharpy syntax\") and statements.md:279 and variable_declaration.md:15 (`let` \"a fresh, "
     "mutable, block-scoped local\"); B9 as amended contradicts variable_declaration.md:52-53 (\"Stage 2 makes ... module "
     "scope `const`-only\"). This branch does not edit the spec."),
)  # fmt: skip
AUDIT_OPEN = (  # the audit's questions, as the owner answered them on 2026-12-12; and what stays unexercised
    "Decided (\"no\"): the keywordless annotated declaration (`x: int = 1` in a function, a block or at the "
    "module) does not survive Stage 2. It is a compile error with a fix-it to `let` or `var`, not a typed store; "
    "class bodies already by B6.",
    "Meanwhile, in Stage 1 (the language today), it declares a new variable, shadowing any existing one "
    "(statements.md:121-123; measured below), and it is the only mutable declaration that parses, so the shapes "
    "spell the `var` row with it and today's verdicts are measured on it.",
    "Decided (\"yes\"): `var` is B11's hard keyword; backticks escape it.",
    "Decided 2026-12-13 (design B; \"var x := e yes\"): a bare walrus makes no name; `(let x := e)` makes a "
    "`let` and `(var x := e)` a `var`. Exercised since open item 21 (2026-12-13): a later store to a walrus "
    "header's name is refused as ruled for `(let x := e)` (SPY0225) and writes `(var x := e)`'s.",
)
VAR_PROBES = (  # measured today (sharpyc @ the cache's sha); re-measured by test_the_glossary_examples_are_measured
    ("a local <code>var</code>", "def main() -> None:\n    var x: int = 1\n    x = 2\n    print(x)\n", "refused:SPY0103"),
    ("a module <code>var</code>", "var x: int = 1\ndef main() -> None:\n    print(x)\n", "refused:SPY0103"),
    ("<code>var</code> as a name", "def main() -> None:\n    var = 3\n    print(var)\n", "runs:3\n"),
    ("a keywordless re-declaration in one block", "def main() -> None:\n    x: int = 1\n    x: int = 2\n    print(x)\n", "runs:2\n"),
)  # fmt: skip


def keywordless(shapes: Sequence[Config]) -> Dict[str, List[Config]]:
    """The shapes that spell a keywordless declaration: in a function (its own `var` binding, or a block's
    declaration), at the module (a module `var`), as a class-body field; and, of those in a function, the
    ones that re-declare a name already bound outside the declaration (an enclosing function's variable or
    parameter, an enclosing block's declaration, the function's own variable under a block's, or any module
    binding but a def or a class)."""
    variable = ("var", "let", "param")

    def sites(c: Config) -> List[int]:
        return [i for i, fr in enumerate(c.frames)
                if (fr.kind == "def" and binding.split(fr.binding)[0] == "var") or fr.region in binding.BLOCK_FORMS]

    def bound_outside(c: Config, i: int) -> bool:
        return (any(c.frames[j].kind == "def" and binding.split(c.frames[j].binding)[0] in variable for j in range(i))
                or any(c.frames[j].region in binding.BLOCK_FORMS for j in range(i))
                or (c.frames[i].region in binding.BLOCK_FORMS and binding.split(c.frames[i].binding)[0] in variable)
                or binding.split(c.module)[0] in ("var", "let", "const"))

    fn = [c for c in shapes if sites(c)]
    return {
        "function": fn,
        "module": [c for c in shapes if binding.split(c.module)[0] == "var"],
        "field": [c for c in shapes if any(fr.binding == "field" for fr in c.frames)],
        "static": [c for c in shapes if any(binding.split(fr.binding)[0] == "static" for fr in c.frames)],
        "redeclares": [c for c in fn if any(bound_outside(c, i) for i in sites(c))],
    }  # fmt: skip


def audit_1974(ctx: Context) -> Card:
    card = Card("start-1974-audit", "#1974's October rulings, against the model as ruled", "")
    card.status = ("<b>Decided 2026-12-12.</b> The owner answered the audit's questions: the keywordless "
                   "declaration does not survive Stage 2 (\"no\"), and <code>var</code> is B11's hard keyword "
                   "(\"yes\"); B9 as amended is restated by no-global (\"yes\"). Every row now has a verdict. "
                   "<b>2026-12-13:</b> design B restates B2 and B4 (binders are fresh) and supersedes B5's walrus "
                   "on no binding.")
    rows = []
    for row, src, says, later, model, verdicts in AUDIT_1974:
        cid, what = AUDIT_SOURCES[src]
        rows.append(
            f"<tr><th scope=\"row\"><a href=\"{I1974.format(cid)}\" title=\"{esc(what)}\">{esc(row)}</a></th>"
            f"<td>{inline_md(says)}</td><td>{inline_md(later)}</td><td>{inline_md(model)}</td>"
            f"<td>{esc(', '.join(verdicts))}</td></tr>"
        )
    flags = "".join(f"<li><b>{esc(k)}.</b> {inline_md(t)}</li>" for k, t in AUDIT_FLAGS)
    undecided = "".join(f"<li>{inline_md(t)}</li>" for t in AUDIT_OPEN)
    probes = "".join(f"<tr><td>{what}</td><td><code>{esc(p.strip())}</code></td><td>{observation(o)}</td></tr>"
                     for what, p, o in VAR_PROBES)  # fmt: skip
    kw = keywordless(ctx.shapes)
    spelled = {c.key() for k in ("function", "module", "field") for c in kw[k]}
    respelled = [c for c in ctx.shapes if render(c, spelling="var") != render(c)]
    statics = {c.key() for c in kw["static"]} - spelled
    redeclares = {k.key() for k in kw["redeclares"]}
    rex = smallest([c for c in kw["function"] if c.key() in redeclares])
    runs = [c for c in kw["redeclares"] if predict(judge(c, stage="ruled")).startswith("runs:")]
    card.body = f"""
<p>The owner, on the mental model's <q>Only <code>let</code>, an annotated declaration</q>: <q>don't we
also have var?</q> #1974's October table (<a href="{I1974.format(6159692382)}">B1 to B11</a>,
<a href="{I1974.format(6159729921)}">B9 as amended</a>, <a href="{I1974.format(6160760816)}">B12</a>)
has <code>var</code>; the model's <code>ruled</code> stage spells no <code>var</code> and uses the
annotated declaration as the mutable form. Each row, with what came after it (N6 and R-RK of
<a href="{ISSUE.format(2424)}">#2424</a>, R-KX, R-QS, and the rulings of 2026-12-09 to 2026-12-12) and
what the model does as ruled:</p>
<div class="tablewrap"><table>
<thead><tr><th>Row</th><th>#1974 says</th><th>Later (when)</th><th>The model as ruled</th><th>Verdict</th></tr></thead>
<tbody>{"".join(rows)}</tbody></table></div>
<p><b>Where a later ruling meets a row:</b></p>
<ul>{flags}</ul>
<p><b>The questions, answered:</b></p>
<ol>{undecided}</ol>
<div class="tablewrap"><table><thead><tr><th>Measured today</th><th>Program</th><th>sharpyc</th></tr></thead>
<tbody>{probes}</tbody></table></div>
<p><b><code>var</code> and the keywordless form in the model (decided 2026-12-12).</b> The model has
one mutable declaration, the <code>var</code> row. Today its shapes spell it <code>x: int = 1</code>, the
one form that parses (<code>var</code> is SPY0103), and today's verdicts are measured on that spelling.
As ruled the keywordless program is refused (<q>{esc(binding.KEYWORDLESS_AS_RULED)}</q>), and every ruled
verdict is about the <code>var</code> spelling, the program #1974's codemod writes
(<code>binding.SPELLING</code>; <code>render(c, spelling="var")</code>). That respells
{num("au.respelled", len(respelled), card)} of the {num("au.shapes", len(ctx.shapes), card)} shapes:
{num("au.spelled", len(spelled), card)} with a keywordless variable ({num("au.function", len(kw["function"]), card)}
in a function or a block, {num("au.module", len(kw["module"]), card)} at the module,
{num("au.field", len(kw["field"]), card)} a class-body field, B6's <code>var</code> field) and
{num("au.static", len(statics), card)} more whose only keywordless line is a <code>@static</code> field
(B6's <code>@static var</code>). {num("au.moved", 0, card)} verdicts move: there is one row, so no
shape can tell the spellings apart. The choice not taken, the keywordless form as a typed store, would
have turned the {num("au.redeclares", len(kw["redeclares"]), card)} in a function that re-declare a
name bound outside the declaration ({num("au.redeclares_run", len(runs), card)} of them run as ruled)
from a shadow into a store; retired, each is refused until respelled, and the codemod respells it
<code>var</code> (a shadow, the meaning it has today).</p>
<details><summary>A re-declaring shape in both spellings</summary>
{code(render(rex).rstrip())}
{code(render(rex, spelling="var").rstrip())}
<p>As ruled: the first is refused (the keywordless form); the second
{observation(predict(judge(rex, stage="ruled")))} (derived).</p>
</details>"""  # fmt: skip
    return card


# ------------------------------------------------------------------------------------------------
# No-global (owner, 2026-12-12): module variables as the outermost scope, the model's `ruled` stage; and
# binders write (owner, 2026-12-12, the same day).
# ------------------------------------------------------------------------------------------------
def _pair_key(c: Config, a, b) -> Tuple[str, ...]:
    va = a.verdicts[0] if a.status == "derived" else None
    vb = b.verdicts[0] if b.status == "derived" else None
    if va is None or vb is None:
        return ("no single answer",)
    if va[0] != vb[0]:
        return (f"{va[0]}->{vb[0]}", c.use)
    if va[0] == "run" and va != vb:
        return ("silent", c.use, str(va[1][0]), str(vb[1][0]))
    return ("same",)


def added_module_variable(shapes: Sequence[Config], model=None) -> Dict[Tuple[str, ...], List[Config]]:
    """Each shape with no module binding beside the same shape with a module variable (above, or below
    where the bed has the shape), judged at `ruled` under `model`. "silent": both run, and the use
    reaches another binding (a program that ran keeps running and means something else)."""
    keys = {c.key() for c in shapes}
    out: Dict[Tuple[str, ...], List[Config]] = {}
    for c in shapes:
        if c.module != binding.NONE:
            continue
        for module in ("var", "var" + binding.AFTER):
            added = replace(c, module=module)
            if added.key() in keys:
                key = _pair_key(c, judge(c, stage="ruled", model=model), judge(added, stage="ruled", model=model))
                out.setdefault(key, []).append(added)
    return out


def added_enclosing_variable(shapes: Sequence[Config], model=None) -> Dict[Tuple[str, ...], List[Config]]:
    """The same, one scope in: a function enclosing the use's own that binds nothing, beside it binding a
    variable above the nested scope."""
    keys = {c.key() for c in shapes}
    out: Dict[Tuple[str, ...], List[Config]] = {}
    for c in shapes:
        fn = facts(c, "ruled").fn
        for j in range(fn or 0):
            if c.frames[j].kind != "def" or c.frames[j].binding != binding.NONE:
                continue
            frames = list(c.frames)
            frames[j] = replace(frames[j], binding="var")
            added = replace(c, frames=tuple(frames))
            if added.key() in keys:
                key = _pair_key(c, judge(c, stage="ruled", model=model), judge(added, stage="ruled", model=model))
                out.setdefault(key, []).append(added)
    return out


def _count(pairs: Dict[Tuple[str, ...], List[Config]], first: str, use: Optional[str] = None) -> int:
    return sum(len(v) for k, v in pairs.items() if k[0] == first and (use is None or k[1] == use))


# `global` statements today (a scan of the .spy sources for `^\s*global\s`, at 81da6eae); each becomes
# deprecated under the experiment. Rescanned at corpus_scan.CORPUS_AT by test_the_no_global_card_is_the_models.
GLOBAL_LINES = {
    "stdlib": (2, 2, "socket_module.spy:581 (<code>_default_timeout</code>), random_module.spy:16 (<code>_random</code>)"),
    "fixtures": (46, 37, "28 files with <code>.expected</code>, 9 with <code>.error</code>"),
}
STDLIB_GLOBAL_READERS = 13  # docs/design/semantic-model.md, ruling C (ii): readers of the 2 written variables


def no_global(ctx: Context) -> Card:
    card = Card("start-no-global", "No global: module variables as the outermost scope", "")
    card.status = ("<b>Decided 2026-12-12</b> (owner: \"yes\"; the walrus hazard: \"iii\"). It lands with Stage 2 "
                   "and is in the model's <code>ruled</code> stage; ruling 2 is superseded. Its binder answer of the "
                   "morning (\"maybe compile error\") was superseded the same day (binders write), and both, with "
                   "the walrus hazard, by design B on 2026-12-13 (a binder is fresh; a bare walrus never declares). "
                   "This card is the record of the 2026-12-12 decision; its numbers are that day's models.")
    kept, sub = apply(VARIANTS["global-kept"]), apply(VARIANTS["binders-ignore-module"])
    morning = apply(VARIANTS["binders-no-reuse"])  # no-global as decided, before binders write
    models = {"main": morning, "sub": sub}
    cmp = {k: compare_models(ctx, kept, m) for k, m in models.items()}
    agree = {k: models_agreement(ctx, kept, m) for k, m in models.items()}
    r2 = models_agreement(ctx, kept, apply(VARIANTS["module-writes-need-global"]))
    resid = {k: _residue_all(ctx, m) for k, m in models.items()}
    toward = _toward_csharp(ctx, morning, kept)
    base = _residue_all(ctx, kept)
    base_keys = {b.key() for b in base}
    gained = {u: sum(1 for c in resid["main"] if c.use == u and c.key() not in base_keys)
              for u in ("walrus", "store", "aug", "read")}
    ruled_pairs = added_module_variable(ctx.shapes, kept)
    ng_pairs = added_module_variable(ctx.shapes, morning)
    enclosing = added_enclosing_variable(ctx.shapes, kept)
    silent = [c for k, v in ng_pairs.items() if k[0] == "silent" for c in v]
    kinds = sorted({k for k in ng_pairs if k[0] == "silent"})
    b_pairs = added_module_variable(ctx.shapes)
    ex = smallest(silent)
    enc_ex = smallest([c for k, v in enclosing.items() if k[:2] == ("silent", "walrus") and k[2] == "new" for c in v])
    n = {k: {kind: num(f"ng.{k}.{kind.replace('->', '_')}", cmp[k].count(kind), card)
             for kind in ("run->refuse", "refuse->run", "run->other", "refuse->other")} for k in models}
    real = REAL_CODE
    card.body = f"""
<p>The owner, 2026-12-12: module variables are just the outermost scope (<q>yes</q>). It lands with
Stage 2:</p>
<ul>
<li>A function reads a module variable by bare name, as today: ruling 2's read half (2026-12-11) is
withdrawn.</li>
<li>With Stage 2, a bare store, augmented store or walrus writes the nearest visible binding, a
module variable included, with no <code>global x</code>, as ruling A lets it write an enclosing
function's variable (<code>bare-store-writes-module</code>). Ruling B is subsumed.</li>
<li><code>global x</code> is deprecated with Stage 2, like <code>nonlocal</code>: accepted with
today's meaning until removed, so no shape that declares it moves; until Stage 2 it is still how a
function writes a module variable.</li>
<li>A bare binder target over a visible module variable: decided that morning as a compile error
(owner: <q>maybe compile error</q>, unsure: shadowing would leave <code>for var x</code> pointless, and
the module variable reachable in the loop only through another name); superseded the same day, when
the owner ruled that bare statement binders write, and that by design B (2026-12-13: a binder is always
fresh). This card's numbers are no-global
as decided that morning (the counter-variant <code>binders-no-reuse</code>); the binders that ignore
module variables are <code>binders-ignore-module</code>.</li>
</ul>
<p>It supersedes ruling 2 and N6's <code>global</code> half (<a href="{ISSUE.format(2424)}">#2424</a>,
P79/P79b, shipped 2026-12-07), and restates #1974's B9 as amended 2026-10-13 (<q>A function writes a
module <code>var</code> with bare <code>=</code>. There is no <code>global</code> keyword</q>), with
<code>global</code> deprecated rather than absent. Ruling 2's model is the counter-variant
<code>global-kept</code>; every number below compares it with no-global as decided that morning.</p>
<p><b>What it moved</b> ({num("ng.changed", cmp["main"].changed, card)} shapes):
{n["main"]["run->refuse"]} that ran are refused, {n["main"]["refuse->run"]} that were refused run,
{n["main"]["run->other"]} run and write another binding, {n["main"]["refuse->other"]} change only
their code. With binders that ignore module variables: {num("ng.sub.changed", cmp["sub"].changed, card)}
({n["sub"]["run->refuse"]}, {n["sub"]["refuse->run"]}, {n["sub"]["run->other"]}, {n["sub"]["refuse->other"]}).</p>
<p><b>Python.</b> Under ruling 2, {num("ng.resid.ruled", len(base), card)} shapes ran and printed other
than Python; as ruled {num("ng.resid", len(resid["main"]), card)}
({num("ng.resid.sub", len(resid["sub"]), card)} with binders that ignore module variables). The new
ones: {num("ng.resid.walrus", gained["walrus"], card)} walruses and {num("ng.resid.store", gained["store"], card)}
stores and {num("ng.resid.aug", gained["aug"], card)} augmented stores that write the module's variable
where Python makes a local (or raises), and {num("ng.resid.read", gained["read"], card)} reads after a
block declaration that shadows a module variable (ruling 1's deviation, which ruling 2 had made an
unbound read).</p>
<p><b>C#.</b> Of the {num("ng.cs.changed", agree["main"][0], card)} C# twins that moved, it brought
{num("ng.cs.toward", agree["main"][1], card)} to C#'s answer and took
{num("ng.cs.away", agree["main"][2], card)} away (with binders that ignore module variables
{num("ng.cs.sub.toward", agree["sub"][1], card)} and {num("ng.cs.sub.away", agree["sub"][2], card)}).
Ruling 2 had taken {num("ng.cs.r2", r2[1], card)} reads away from C#; no-global returns
{num("ng.cs.reads", toward["read"], card)} of them (the binders it refuses cost the rest: C# lets them
shadow) and brings {num("ng.cs.aug", toward["aug"], card)} augmented stores to C#'s answer, a
function's <code>x += 1</code> writing the static field.</p>
<p><b>Adding a module variable.</b> Over {num("ng.pairs", sum(len(v) for v in ng_pairs.values()), card)}
pairs, a shape with no module binding beside the same shape with a module variable:</p>
<ul>
<li><b>Under ruling 2</b>, {num("ng.pairs.ruled.silent", _count(ruled_pairs, "silent"), card)} changed silently;
{num("ng.pairs.ruled.refuse_run", _count(ruled_pairs, "refuse->run"), card)} that were refused ran
({num("ng.pairs.ruled.global", _count(ruled_pairs, "refuse->run", "global"), card)} <code>global x</code>
declarations and {num("ng.pairs.ruled.declared_reads", _count(ruled_pairs, "refuse->run", "read"), card)}
reads under one: the declaration names nothing until the variable exists); none that ran was refused.</li>
<li><b>Under no-global</b>, {num("ng.pairs.silent", len(silent), card)} change silently, all in
{num("ng.pairs.silent_classes", len(kinds), card)} class: a walrus on a name nothing else binds,
in a function (a def, a nested def, a method, a block body, an <code>if</code> or <code>while</code>
test, a lambda, a comprehension). Without the module variable it declares a new local (R-QS, and
Python's answer); with it, it writes the module's variable, which outlives the call. Loud:
{num("ng.pairs.walrus_refused", _count(ng_pairs, "run->refuse", "walrus"), card)} walruses past a later
enclosing binding are refused (SPY0621); {num("ng.pairs.stores", _count(ng_pairs, "refuse->run", "store") + _count(ng_pairs, "refuse->run", "aug"), card)}
stores refused without it (a new name needs <code>let</code>) write the module; and
{num("ng.pairs.reads", _count(ng_pairs, "refuse->run", "read"), card)} reads that ran into nothing read it.</li>
<li><b>One scope in, under ruling 2:</b> adding a variable to an enclosing function turned
{num("ng.enclosing.walrus", sum(len(v) for k, v in enclosing.items() if k[:2] == ("silent", "walrus") and k[2] == "new"), card)}
nested walruses from a new local into a write of that variable (ruling A). No-global extends that
class from the enclosing function, whose text holds both, to the module, where the variable may be
declared anywhere, below the function too (N1).</li>
<li>Outside the bed: a binder's body (that morning the binder over a module variable was refused,
which is loud; binders wrote it later that day; as ruled since 2026-12-13 the binder is fresh, and a
store in its body writes the binder);
an <code>out x</code> argument, if one on an unbound name declares (it would join the walrus's class);
and an import, which adds a module name too (not judged).</li>
</ul>
<p><b>The walrus: accepted.</b> B9's amendment argued <q>After Stage 2 a bare <code>=</code> never
declares, so this is unambiguous</q>. R-QS (2026-11-24) kept the walrus declaring a <code>let</code> on
a new name, so the walrus is the one store form the argument does not cover. The options were (i) a
walrus never declares once Stage 2 lands; (ii) a walrus on a module variable's name is refused (N6 kept
for the walrus alone); (iii) accepting it. <b>Decided: (iii)</b> (owner, 2026-12-12: <q>iii</q>), as for
nested functions: the {len(silent)} pairs were an accepted, stated hazard. <b>Superseded 2026-12-13</b>
by design B, which is (i): a bare walrus is a store position and never declares, so on a new name it
is a compile error (<code>(let x := e)</code> declares). As ruled now,
{num("ng.pairs.silent.b", _count(b_pairs, "silent"), card)} pairs change silently, and adding the module
variable turns {num("ng.pairs.walrus.b", _count(b_pairs, "refuse->run", "walrus"), card)} refused walruses
into writes of it, which is loud.</p>
<p><b>Real code.</b> It removes ruling 2's cost: {real["stdlib"][3]} read sites in {real["stdlib"][2]}
functions of {real["stdlib"][1]} stdlib files, and {real["fixtures"][3]} in {real["fixtures"][2]} functions
of {real["fixtures"][1]} fixture files, need no <code>global x</code>; with ruling C, the
{num("ng.stdlib_readers", STDLIB_GLOBAL_READERS, card)} stdlib functions that still would (the readers of
<code>_random</code> and <code>_default_timeout</code>) need none either. The
{num("ng.global.stdlib", GLOBAL_LINES["stdlib"][0], card)} <code>global</code> lines of the stdlib
({GLOBAL_LINES["stdlib"][2]}) and the {num("ng.global.fixtures", GLOBAL_LINES["fixtures"][0], card)} of
{num("ng.global.fixture_files", GLOBAL_LINES["fixtures"][1], card)} fixture files ({GLOBAL_LINES["fixtures"][2]})
become deprecated with Stage 2; each keeps working. What it adds: the accepted walrus class, and module
writes Python never makes.</p>
<details><summary>The smallest silent shape, and its enclosing-function twin under ruling 2</summary>
{example(ctx, ex, [("Under ruling 2 (global-kept), derived", observation(predict(judge(ex, stage="ruled", model=kept)))),
                   ("Under no-global, derived", observation(predict(judge(ex, stage="ruled", model=morning))))])}
{example(ctx, enc_ex, [("Under ruling 2 (global-kept), derived", observation(predict(judge(enc_ex, stage="ruled", model=kept))))])}
</details>"""  # fmt: skip
    return card


# ------------------------------------------------------------------------------------------------
# Binders write (owner, 2026-12-12, "consistency"): ruled. And the keyword walrus forms (needs the owner).
# ------------------------------------------------------------------------------------------------
BINDERS_WRITE_WORDS = ("me personally, i would go for consistency. simpler language and mental model. linters "
                       "can steer away from using them, but if someone wants to, they can")


def _written(j) -> object:
    """The binding a `binder-writes` verdict wrote: a frame index, "module", or None."""
    if j.status != "derived":
        return None
    v = j.verdicts[0]
    return v[1][1] if v[0] == "run" and v[1][0] == "binder" else None


def binders_write(ctx: Context) -> Card:
    card = Card("start-binders-write", "Binders write: a bare binder target behaves like a walrus", "")
    card.status = ("<b>Decided 2026-12-12</b> (owner: \"i would go for consistency\"); <b>superseded 2026-12-13</b> "
                   "by design B (owner: \"B\"): a binder target is always a fresh binding and never writes. This "
                   "card is the record of the 2026-12-12 ruling, design C (the counter-variant "
                   "<code>binders-write</code>), against the binders as ruled that morning; its open question, a "
                   "comprehension's target, is answered by B (fresh, as every binder).")
    morning = apply(VARIANTS["binders-no-reuse"])
    cm = apply(VARIANTS["binders-write"])
    cmp = compare_models(ctx, morning, cm)
    moved = [a for pairs in cmp.classes.values() for _, a in pairs]
    runs = [a for a in moved if predict(a).startswith("runs:")]
    mod = [a for a in runs if _written(a) == "module"]
    py = [a for a in runs if predict(a) == ctx.seen[a.config.key()]["python"]]
    typed = [a for a in moved if predict(a) == "refused:SPY0220"]
    cs = models_agreement(ctx, morning, cm)
    resid, resid_morning = _residue_all(ctx, cm), _residue_all(ctx, morning)
    pairs, pairs_morning = added_module_variable(ctx.shapes, cm), added_module_variable(ctx.shapes, morning)
    enc = added_enclosing_variable(ctx.shapes, cm)
    fired = [c for c in ctx.shapes if _fired(c, "binder-writes", model=cm)]

    def kind(o: str) -> str:
        return o.split(":", 1)[0]

    today = {c.key(): ctx.seen[c.key()]["sharpy"] for c in fired}
    ruled = {c.key(): predict(judge(c, stage="ruled", model=cm)) for c in fired}
    silent = [c for c in fired if kind(today[c.key()]) == kind(ruled[c.key()]) == "runs"
              and today[c.key()] != ruled[c.key()]]
    silent_py = [c for c in silent if ruled[c.key()] == ctx.seen[c.key()]["python"]]
    loud = [c for c in fired if kind(today[c.key()]) == "runs" and kind(ruled[c.key()]) == "refused"]
    ex = smallest([a.config for a in mod])
    card.body = f"""
<p>The owner, 2026-12-12: <q>{esc(BINDERS_WRITE_WORDS)}</q>. As ruled that day, a bare <code>for</code>,
<code>with … as</code>, <code>except … as</code> or <code>case</code> target behaves like a walrus:</p>
<ul>
<li>on a name nothing visible binds, it declares (a binding of its construct, as today);</li>
<li>on a visible <code>var</code> (its function's, bound above it; an enclosing function's; the
module's) it writes that binding (<code>binder-writes</code>), and the value's type must fit the
variable's;</li>
<li>on a visible <code>let</code> or <code>const</code> it is a compile error;</li>
<li><code>for var x</code> (and <code>case var x</code>, <code>with … as var x</code>,
<code>except … as var x</code>) makes a new binding that shadows, for its construct.</li>
</ul>
<p>It supersedes the 2026-12-11 no-reuse rule for these binders (locals included) and the same
morning's <q>maybe compile error</q> over a module variable; both are the counter-variants
<code>binders-no-reuse</code> and <code>binders-ignore-module</code>. Under a <code>global x</code> or
<code>nonlocal x</code> R-MI's refusal stays. A lint that steered away from a bare binder writing an
existing variable was to follow; design B needs none.</p>
<p><b>What it moves</b> (against the binders as ruled that morning):
{num("bw.changed", cmp.changed, card)} shapes. {num("bw.refuse_run", cmp.count("refuse->run"), card)}
refused then run now: {num("bw.own", len(runs) - len(mod), card)} write the function's own variable and
{num("bw.module", len(mod), card)} the module's. {num("bw.refuse_other", cmp.count("refuse->other"), card)}
change only their code: {num("bw.typed", len(typed), card)} are an <code>except … as</code> or
<code>with … as</code> over the bed's <code>int</code> variable, whose write is the assignment's type
error (SPY0220, measured for <code>x = ValueError("v")</code> and <code>x = open(...)</code>), and the
rest R-MI's code alone. None that ran is refused.</p>
<p><b>Python</b> prints the same for {num("bw.py", len(py), card)} of the {len(runs)} that run: every
same-function reuse (Python writes the function's own local too) and no module write (Python makes the
binder's name a local of the function). Shapes that run and print other than Python:
{num("bw.resid", len(resid), card)}, against {num("bw.resid.morning", len(resid_morning), card)} that
morning. <b>C#</b>: of {num("bw.cs.changed", cs[0], card)} twins that move, {num("bw.cs.toward", cs[1], card)}
come to C#'s answer and {num("bw.cs.away", cs[2], card)} leave it: C# refuses a binder over a local
(CS0136), as the no-reuse rule did, and lets a <code>foreach</code> variable hide a static field.</p>
<p><b>The accepted hazard.</b></p>
<ul>
<li><b>Adding a module variable</b> ({sum(len(v) for v in pairs.values())} pairs): in the bed
{num("bw.pairs.silent", _count(pairs, "silent"), card)} change silently, the walrus class of the no-global
card, unchanged; {num("bw.pairs.binders", _count(pairs, "refuse->run", "read") - _count(pairs_morning, "refuse->run", "read"), card)}
more reads that were refused run (without the module variable the binder's name ends with its block and
the read after it is unbound; with it the binder writes the module's). The bed reads only after the
binder, so it shows no silent binder pair, but the class is there: a <code>for x</code> over a new name
whose <code>x</code> is read only in the body runs both ways, and a module variable <code>x</code> added
anywhere in the module turns the loop into a write of module state. It is the walrus class (iii) for
every loop.</li>
<li><b>Adding an enclosing local</b>: {num("bw.enclosing.silent", sum(len(v) for k, v in enc.items() if k[0] == "silent" and k[2] == "binder"), card)}
binder pairs change silently: the binder's write moves from the module's variable to the new local
(the read prints the same; the module variable is no longer overwritten).</li>
<li><b>Against today</b>: <code>binder-writes</code> decides {num("bw.fired", len(fired), card)} shapes.
{num("bw.today.silent", len(silent), card)} run today and run as ruled with another output
({num("bw.today.silent_py", len(silent_py), card)} now print Python's, a for or case target over the
function's own variable; {len(silent) - len(silent_py)} write the module's variable): today's bare
binder shadows. Under the no-reuse rule each of them was refused, which is loud; under this ruling a
program that runs today keeps running and means something else. {num("bw.today.loud", len(loud), card)}
that run today are refused (the type error). So when it lands matters: with Stage 2, the codemod can
respell each bare binder that reuses a visible variable today as <code>for var x</code>, which keeps
today's meaning.</li>
</ul>
<p><b>Per binder.</b> <code>except … as</code>: Python unbinds the name when the handler ends (a later
read raises UnboundLocalError, measured on every such twin); written into an outer variable, the
exception would outlive the handler, so no <code>except</code> program agrees with Python whatever
the type, and the variable's type must hold the exception (in practice an <code>Exception?</code>
variable). <code>with … as</code>: the resource is disposed when the block ends but the outer
variable keeps it, as Python keeps the closed file; C# allows <code>using (x = e)</code> over an
existing variable, while today's compiler lowers the target to <code>using var</code> (a rebind in its
body crashes, SPY0908). A <code>case</code> capture: a capture in a pattern that fails after it
(<code>case [x, 0]</code>) may be left bound by Python (PEP 634 leaves it open); writing an outer
variable needs a rule, on a successful match only. A <code>for</code> target: an empty iterable leaves
the variable as it was, and after the loop it holds the last item, as in Python. A type mismatch
between the element and the variable is the assignment's compile error (SPY0220), where Python
rebinds to any type. Not in the bed: a binder in a nested function over an enclosing variable (it
writes it, as ruling A's store does), a binder over a <code>let</code> or <code>const</code>, a read in
the binder's body, and <code>for var x</code>.</p>
<p><b>Design B (2026-12-13)</b> takes every number above back to the morning's runs: a binder is
fresh, as today, so none of these shapes writes; where the morning refused a reuse, B runs it and the read
sees the outer binding. The declare-or-write card compares the three designs.</p>
<details><summary>The smallest binder that wrote the module's variable</summary>
{example(ctx, ex, [("That morning (binders-no-reuse), derived", observation(predict(judge(ex, stage="ruled", model=morning)))),
                   ("Binders write (2026-12-12), derived", observation(predict(judge(ex, stage="ruled", model=cm)))),
                   ("As ruled (design B), derived", observation(predict(judge(ex, stage="ruled"))))])}
</details>"""  # fmt: skip
    return card


# The keyword walrus forms the owner wondered about (2026-12-12): measured with sharpyc @ the cache's sha and
# CPython 3.15.2; re-measured by test_the_glossary_examples_are_measured. (position, program with {w}, bare
# walrus today, python's bare walrus, `let x := 5` today, `var x := 5` today)
KW_WALRUS = (
    ("an <code>if</code> test", "    if ({w}) > 0:\n        print(x)\n", "runs:5\n", "runs:5\n", "refused:SPY0100", "refused:SPY0104"),
    ("a <code>while</code> test", "    while ({w}) > 0:\n        print(x)\n        break\n", "runs:5\n", "runs:5\n", "refused:SPY0100", "refused:SPY0104"),
    ("a comprehension's condition", "    print([y for y in [1, 2] if ({w}) > 0])\n", "runs:[1, 2]\n", "runs:[1, 2]\n", "refused:SPY0100", "refused:SPY0104"),
    ("a call argument", "    print(({w}))\n", "runs:5\n", "runs:5\n", "refused:SPY0100", "refused:SPY0104"),
    ("a lambda's body", "    g: () -> int = lambda: ({w})\n    print(g())\n", "runs:5\n", "runs:5\n", "refused:SPY0100", "refused:SPY0104"),
    ("a statement of its own", "    ({w})\n    print(x)\n", "runs:5\n", "runs:5\n", "refused:SPY0100", "refused:SPY0104"),
    ("after the <code>if</code> whose test made it", "    if ({w}) > 0:\n        pass\n    print(x)\n", "runs:5\n", "runs:5\n", "refused:SPY0100", "refused:SPY0104"),
)  # fmt: skip
KW_WALRUS_FORMS = {"bare": "x := 5", "let": "let x := 5", "var": "var x := 5"}


def kw_walrus_program(body: str, form: str) -> str:
    return "def main() -> None:\n" + body.format(w=KW_WALRUS_FORMS[form])


KW_WALRUS_DECIDED = "var x := e yes"  # owner, 2026-12-13 (with "fresh per pass yes")
KW_SCOPE_LEAN = "i feel the construct block is better and safer/analogous to rust and swift"  # owner, 2026-12-13
# Where a walrus-made name can be read today, by position and read site: a bare walrus on a new name, one
# program per read site (`print(m)` there, `pass` elsewhere). Measured with sharpyc @ the cache's sha, CPython
# 3.15.2 and Roslyn (the C# twin declares `m` with `f() is var m`, C#'s expression variable); re-measured by
# test_the_walrus_scope_probes_are_measured and test_the_walrus_scope_twins_are_what_roslyn_does.
WALRUS_SCOPE_HEAD = "def f() -> int:\n    return 5\n\ndef t(b: bool) -> bool:\n    return b\n\ndef main() -> None:\n"
WALRUS_SCOPE_CASES = {  # case: (label, body of main with {site} slots, C# Main lines with {site} slots)
    "if": ("<code>if (m := f()) &gt; 0:</code>", "    if (m := f()) > 0:\n        {body}\n    else:\n        {else}\n    {after}\n",
           ("if (f() is var m && m > 0)", "{", "{body}", "}", "else", "{", "{else}", "}", "{after}")),
    "if-or": ("<code>if t(True) or (m := f()) &gt; 0:</code>", "    if t(True) or (m := f()) > 0:\n        {body}\n    else:\n        {else}\n    {after}\n",
              ("if (t(true) || (f() is var m && m > 0))", "{", "{body}", "}", "else", "{", "{else}", "}", "{after}")),
    "if-and": ("<code>if t(True) and (m := f()) &gt; 0:</code>", "    if t(True) and (m := f()) > 0:\n        {body}\n    else:\n        {else}\n    {after}\n",
               ("if (t(true) && f() is var m && m > 0)", "{", "{body}", "}", "else", "{", "{else}", "}", "{after}")),
    "if-not": ("<code>if not (m := f()) &gt; 9:</code>", "    if not (m := f()) > 9:\n        {body}\n    else:\n        {else}\n    {after}\n",
               ("if (!(f() is var m && m > 9))", "{", "{body}", "}", "else", "{", "{else}", "}", "{after}")),
    "elif": ("<code>if t(False): … elif (m := f()) &gt; 9: … elif t(True): … else: …</code>",
             "    if t(False):\n        {earlier}\n    elif (m := f()) > 9:\n        {own}\n    elif t(True):\n        {later}\n    else:\n        {else}\n    {after}\n",
             ("if (t(false))", "{", "{earlier}", "}", "else if (f() is var m && m > 9)", "{", "{own}", "}",
              "else if (t(true))", "{", "{later}", "}", "else", "{", "{else}", "}", "{after}")),
    "ternary": ("<code>y: int = 1 if t(True) else (m := f())</code>", "    y: int = 1 if t(True) else (m := f())\n    {after}\n",
                ("int y = t(true) ? 1 : (f() is var m ? m : 0);", "{after}")),
    "while": ("<code>while (m := f()) &gt; 0: … break</code>", "    while (m := f()) > 0:\n        {body}\n        break\n    {after}\n",
              ("while (f() is var m && m > 0)", "{", "{body}", "break;", "}", "{after}")),
    "while-or": ("<code>while n &lt; 1 or (m := f()) &gt; 9:</code>", "    n: int = 0\n    while n < 1 or (m := f()) > 9:\n        {body}\n        n += 1\n    {after}\n",
                 ("int n = 0;", "while (n < 1 || (f() is var m && m > 9))", "{", "{body}", "n += 1;", "}", "{after}")),
    "comp": ("a comprehension's condition", "    ys: list[int] = [y for y in [1, 2] if (m := f()) > 0]\n    {after}\n",
             ("var ys = new[] { 1, 2 }.Where(y => f() is var m && m > 0).ToList();", "{after}")),
    "arg": ("a call argument", "    print((m := f()))\n    {after}\n", ('print("a", f() is var m ? m : 0);', "{after}")),
}  # fmt: skip
WALRUS_SCOPE_SITES = ("earlier", "body", "own", "later", "else", "after")
WALRUS_SCOPE_SITE_NAMES = {"earlier": "an earlier arm", "body": "the body", "own": "its own arm", "later": "a later arm",
                           "else": "the <code>else</code>", "after": "after the statement"}  # fmt: skip
WALRUS_SCOPE_SEEN = {  # (case, site): (sharpyc, python, C#)
    ("if", "body"): ("runs:5\n", "runs:5\n", "runs:m 5\n"),
    ("if", "else"): ("runs:", "runs:", "runs:"),
    ("if", "after"): ("runs:5\n", "runs:5\n", "runs:m 5\n"),
    ("if-or", "body"): ("refused:SPY0600", "raises:UnboundLocalError", "refused:CS0165"),
    ("if-or", "else"): ("runs:", "runs:", "runs:"),
    ("if-or", "after"): ("refused:SPY0600", "raises:UnboundLocalError", "refused:CS0165"),
    ("if-and", "body"): ("runs:5\n", "runs:5\n", "runs:m 5\n"),
    ("if-and", "else"): ("refused:SPY0600", "runs:", "refused:CS0165"),
    ("if-and", "after"): ("refused:SPY0600", "runs:5\n", "refused:CS0165"),
    ("if-not", "body"): ("runs:5\n", "runs:5\n", "runs:m 5\n"),
    ("if-not", "else"): ("runs:", "runs:", "runs:"),
    ("if-not", "after"): ("runs:5\n", "runs:5\n", "runs:m 5\n"),
    ("elif", "earlier"): ("refused:SPY0200", "runs:", "refused:CS0103"),
    ("elif", "own"): ("runs:", "runs:", "runs:"),
    ("elif", "later"): ("runs:5\n", "runs:5\n", "runs:m 5\n"),
    ("elif", "else"): ("runs:", "runs:", "runs:"),
    ("elif", "after"): ("refused:SPY0600", "runs:5\n", "refused:CS0103"),
    ("ternary", "after"): ("refused:SPY0600", "raises:UnboundLocalError", "refused:CS0165"),
    ("while", "body"): ("runs:5\n", "runs:5\n", "runs:m 5\n"),
    ("while", "after"): ("runs:5\n", "runs:5\n", "refused:CS0103"),
    ("while-or", "body"): ("refused:SPY0600", "raises:UnboundLocalError", "refused:CS0165"),
    ("while-or", "after"): ("runs:5\n", "runs:5\n", "refused:CS0103"),
    ("comp", "after"): ("refused:SPY0200", "runs:5\n", "refused:CS0103"),
    ("arg", "after"): ("runs:5\n5\n", "runs:5\n5\n", "runs:a 5\nm 5\n"),
}  # fmt: skip
# A `while` test's walrus captured by a closure in the body: one binding per loop today (the lowering hoists
# one local to the enclosing block), as Python; C#'s `while (pop() is var k ...)` is fresh per pass (0 1 2,
# measured with the twin on the declare-or-write card's harness). (program, sharpyc, python)
WALRUS_WHILE_CLOSURE = (
    "def pop(xs: list[int]) -> int:\n    if len(xs) == 0:\n        return -1\n    return xs.pop(0)\n\n"
    "def main() -> None:\n    fs: list[() -> int] = []\n    xs: list[int] = [0, 1, 2]\n    while (k := pop(xs)) >= 0:\n"
    "        fs.append(lambda: k)\n    for g in fs:\n        print(g())\n",
    "runs:-1\n-1\n-1\n", "runs:-1\n-1\n-1\n")  # fmt: skip
WALRUS_WHILE_CLOSURE_CS = (
    ("static System.Collections.Generic.List<int> xs = new() { 0, 1, 2 };",
     "static int pop() { if (xs.Count == 0) return -1; var v = xs[0]; xs.RemoveAt(0); return v; }"),
    ("var fs = new System.Collections.Generic.List<Func<int>>();", "while (pop() is var k && k >= 0)", "{",
     "    fs.Add(() => k);", "}", "foreach (var g in fs)", "{", '    print("k", g());', "}"),
    "runs:k 0\nk 1\nk 2\n")  # fmt: skip


def walrus_scope_program(case: str, site: str) -> str:
    """A probe: `print(m)` at `site`, `pass` at the other sites."""
    body = WALRUS_SCOPE_CASES[case][1]
    return WALRUS_SCOPE_HEAD + body.format(**{s: ("print(m)" if s == site else "pass") for s in WALRUS_SCOPE_SITES})


def walrus_scope_python(program: str) -> str:
    """The python twin: annotations dropped, `main()` called."""
    for a, b in ((" -> int", ""), (" -> bool", ""), (" -> None", ""), ("b: bool", "b"), ("y: int =", "y ="),
                 ("n: int =", "n ="), ("ys: list[int] =", "ys =")):  # fmt: skip
        program = program.replace(a, b)
    return program + "\nmain()\n"


def walrus_scope_csharp(case: str, site: str) -> str:
    from .csharp import _program

    lines = []
    for ln in WALRUS_SCOPE_CASES[case][2]:
        if ln.startswith("{") and ln.endswith("}") and ln.strip("{}") in WALRUS_SCOPE_SITES:
            if ln.strip("{}") == site:
                lines.append('print("m", m);')
            continue
        lines.append(ln)
    return _program(["static int f() => 5;", "static bool t(bool b) => b;"], lines)


def _seen_short(o: str) -> str:
    kind, _, rest = o.partition(":")
    return "runs" if kind == "runs" else esc(rest if kind == "refused" else "raises " + rest)


def keyword_walrus(ctx: Context) -> Card:
    from .corpus_scan import walrus_positions

    card = Card("start-keyword-walrus", "Keyword walrus forms: (let x := e) and (var x := e)", "")
    card.status = ("<b>Decided 2026-12-13</b> (owner: \"B\"; \"var x := e yes\"): a bare walrus never declares, and "
                   "both <code>(let x := e)</code> and <code>(var x := e)</code> exist. <b>Scope decided 2026-12-13</b> "
                   "(owner: \"i agree to all\"): the name lives in its construct, reads after it are refused, a read "
                   "is allowed only where the name is definitely assigned, an <code>elif</code>'s name runs from its "
                   "own test downward, and a <code>while</code> test's is fresh per pass. Since open item 21 "
                   "(2026-12-13) the model has the walrus headers as shapes (spelled today's bare way; as ruled their "
                   "verdicts are the keyword forms'): the construct scope moves 7 of them (the rulings card). The "
                   "<code>elif</code> start's \"hides nothing\" and a <code>while</code> test per pass decide none: "
                   "a keyword walrus over a visible name has no program today, and no shape calls a closure later.")
    rows = "".join(
        f"<tr><td>{where}</td><td><code>{esc(kw_walrus_program(body, 'bare').strip())}</code></td>"
        f"<td>{observation(bare)}</td><td>{observation(py)}</td><td>{esc(let.replace('refused:', ''))}</td>"
        f"<td>{esc(var.replace('refused:', ''))}</td></tr>"
        for where, body, bare, py, let, var in KW_WALRUS
    )
    scope_rows = []
    for case, (label, _, _) in WALRUS_SCOPE_CASES.items():
        cells = []
        for site in WALRUS_SCOPE_SITES:
            seen = WALRUS_SCOPE_SEEN.get((case, site))
            cells.append("<td>—</td>" if seen is None else
                         "<td>" + " · ".join(_seen_short(o) for o in seen) + "</td>")
        scope_rows.append(f"<tr><td>{label}</td>{''.join(cells)}</tr>")
    head = "".join(f"<th>{WALRUS_SCOPE_SITE_NAMES[s]}</th>" for s in WALRUS_SCOPE_SITES)
    rows_fx = walrus_positions()["fixtures"]
    n_std = len(walrus_positions()["stdlib"])
    headers = ("if", "elif", "while", "case")
    in_header = [r for r in rows_fx if r[1] in headers]

    def count(pred) -> int:
        return sum(1 for r in rows_fx if pred(r))

    fx = {
        "all": num("kw.fx.all", len(rows_fx), card),
        "stdlib": num("kw.fx.stdlib", n_std, card),
        "header": num("kw.fx.header", len(in_header), card),
        "header.after": num("kw.fx.header.after", sum("after" in r[3] for r in in_header), card),
        "header.after.error": num("kw.fx.header.after.error", sum("after" in r[3] and r[4] for r in in_header), card),
        "header.inside": num("kw.fx.header.inside", sum("after" not in r[3] and bool(r[3]) for r in in_header), card),
        "header.none": num("kw.fx.header.none", sum(not r[3] for r in in_header), card),
        "later": num("kw.fx.later_arm", count(lambda r: "later-arm" in r[3]), card),
        "earlier": num("kw.fx.earlier_arm", count(lambda r: "earlier" in r[3]), card),
        "elif": num("kw.fx.elif", count(lambda r: r[1] == "elif"), card),
        "and": num("kw.fx.and", count(lambda r: r[2] == "and"), card),
        "or": num("kw.fx.or", count(lambda r: r[2] == "or"), card),
        "not": num("kw.fx.not", count(lambda r: r[2] == "not"), card),
        "ternary": num("kw.fx.ternary", count(lambda r: r[2] == "ternary"), card),
        "comp": num("kw.fx.comp", count(lambda r: r[1] == "comprehension"), card),
        "comp.after": num("kw.fx.comp.after", count(lambda r: r[1] == "comprehension" and "after" in r[3]), card),
        "stmt": num("kw.fx.stmt", count(lambda r: r[1] == "statement"), card),
        "stmt.after": num("kw.fx.stmt.after", count(lambda r: r[1] == "statement" and "after" in r[3]), card),
        "lambda": num("kw.fx.lambda", count(lambda r: r[1] == "lambda"), card),
    }
    clo, clo_s, clo_py = WALRUS_WHILE_CLOSURE
    card.body = f"""
<p><b>Decided 2026-12-13.</b> Under design B a bare walrus is a store position: it writes the nearest
visible binding and never declares, so on a new name it is a compile error. A fresh binding in an
expression is spelled with a keyword, and both exist (owner: <q>{esc(KW_WALRUS_DECIDED)}</q>):
<code>(let x := e)</code>, immutable, and <code>(var x := e)</code>, which a later store may write. Each
is fresh and shadows any visible name, as a <code>let</code> or <code>var</code> statement does. The
mirror of a binder is gone with <code>for var x</code>: a binder declares without a keyword.</p>
<p><b>Today</b> (measured): a bare walrus runs in every position Python allows one, with Python's
output; both keyword forms are parse errors (<code>let</code> SPY0100, <code>var</code> SPY0104, the
second because <code>var</code> is not a keyword yet).</p>
<div class="tablewrap"><table><thead><tr><th>Position</th><th>Program (bare)</th><th>sharpyc, bare</th>
<th>Python, bare</th><th><code>let x := 5</code></th><th><code>var x := 5</code></th></tr></thead>
<tbody>{rows}</tbody></table></div>
<p><b>Where the name lives: the construct (decided 2026-12-13</b>; owner: <q>{esc(SCOPE_WORDS)}</q>,
after leaning <q>{esc(KW_SCOPE_LEAN)}</q>). The two options as put, for a keyword walrus in a
statement's header (an <code>if</code>, <code>elif</code>, <code>while</code> test, a <code>case</code>
guard):</p>
<ol>
<li><b>The enclosing block</b> (R-QS row 1 as written, and today's bare walrus): the name lives from the
walrus to the end of the block holding the statement, so it is read after the <code>if</code> or the
loop. Today's lowering already does it: one C# local hoisted to the enclosing block
(<code>int m = default!;</code>), assigned in the test.</li>
<li><b>The construct</b> (ruled; Rust's <code>if let</code> and <code>while let</code>, Swift's
<code>if let</code>): the name lives in the statement's test and arms and ends with the statement. A
walrus in an ordinary statement (a call argument, an assignment's value) has no construct and lives in
the enclosing block in both options, as C# scopes an expression variable of an expression statement; in
a comprehension it is the comprehension's (both options; SPY0200 after it today).</li>
</ol>
<p><b>As ruled:</b> a keyword walrus's name lives in the construct whose header or test it sits in: an
<code>if</code> with its <code>elif</code> and <code>else</code> arms, a <code>while</code> with its
<code>else</code>, a comprehension, a lambda body; in an ordinary statement, the enclosing block (as the
option was put). A read is allowed only where the name is definitely assigned (SPY0600 covers the
short-circuits), and a read after the construct is refused. This supersedes R-QS row 1's "ends with
its (enclosing) block" for a walrus-made name. An <code>elif</code>'s name starts at its own test and
runs downward (C#'s <code>else if</code>): earlier arms do not see it, and it hides nothing there. A
<code>while</code> test's name is fresh per pass, like a <code>for</code> target. It costs two running
fixtures, which read the name after the construct: <code>walrus_sibling_rebind_1560</code> (an
<code>if</code>) and <code>walrus_while_else_declaring_read_1724</code> (a <code>while</code>).</p>
<p><b>What today's compiler does</b> with a bare walrus on a new name, read in each place (each cell:
sharpyc · Python · C#; the C# twin declares the name with <code>f() is var m</code>; a read in an arm
that does not run prints nothing):</p>
<div class="tablewrap"><table><thead><tr><th>Test</th>{head}</tr></thead>
<tbody>{"".join(scope_rows)}</tbody></table></div>
<ul>
<li><b>Scope today is the enclosing block</b>, and a read is allowed only where the name is definitely
assigned: SPY0600 (DefiniteAssignmentAnalysis, #1559) refuses a read after a short-circuit operand
(<code>or</code>'s right side in the body and after; <code>and</code>'s in the <code>else</code> and
after), after a conditional expression's branch, after an <code>elif</code> test (the <code>if</code>
arm skipped it), and in a <code>while … or</code> body. <code>not</code> does not short-circuit: its
name is assigned everywhere. An earlier arm is SPY0200: the name is not declared yet.</li>
<li><b>C#</b> agrees on every definite-assignment cell (CS0165 where Sharpy has SPY0600) and differs in
scope only: an expression variable in an <code>if</code> test lives in the enclosing block (read after
the <code>if</code>: runs, as today), in a <code>while</code> test only in the loop (CS0103 after it,
where today's compiler runs), and an <code>else if</code> is an <code>if</code> nested in the
<code>else</code>, so its name lives from that test downward (CS0103 in an earlier arm and after the
whole statement).</li>
<li><b>One sentence covers the short-circuit and <code>elif</code> cases</b>: "a keyword walrus's name
lives in its construct, and a read is allowed only where it is definitely assigned" (ruled). The existing
analysis already gives every cell inside the construct above (the short-circuit cells, the later arms
and the <code>else</code> of an <code>elif</code>). What it does not give, each ruled 2026-12-13 and on
the work list: (a) the scope's end, a new
check that refuses a read after the construct (SPY0200, "not in scope", where today's compiler runs, as
for <code>if</code> and <code>while</code> above); (b) where an <code>elif</code>'s name starts: the
whole <code>if</code> statement (an earlier arm's read is in scope but unassigned: SPY0600, and it hides
an outer binding of the same name there) or, as C# nests <code>else if</code>, from that test downward
(the earlier arm reads the outer binding, if any; SPY0200 otherwise): ruled from that test downward,
C#'s answer and the owner's note ("an <code>elif</code>-declared name lives only from that test
downward"); (c) a fresh binding per pass for a <code>while</code> test: ruled per pass.</li>
<li><b>Per pass.</b> Today a <code>while</code> test's walrus is one binding per loop: closures made in
the body all see its last value ({_printed(clo_s)}, as Python, {_printed(clo_py)}), because the lowering
hoists one local; C#'s <code>while (pop() is var k …)</code> is fresh per pass
({_printed(WALRUS_WHILE_CLOSURE_CS[2])}). Under the construct a <code>(let k := pop())</code> test is
naturally per pass (C#'s twin), and the lowering declares it in the loop; under the enclosing block it
is one binding, which ruling "fresh per pass" would not reach. Ruled per pass (2026-12-13): the
closures print C#'s values, where today's compiler and Python print the last one three times, a change
from today and a deviation from Python, beside the <code>for</code> target's.</li>
<li><b>The lowering.</b> Enclosing block: today's hoisted local, unchanged (a second
<code>(let m := …)</code> in the same block shadows, so it needs a second C# local, renamed). The
construct: a C# pattern variable (<code>e is var m</code>) gives C#'s own scoping, which is the
construct's for a <code>while</code> and an <code>else if</code> but the enclosing block for an
<code>if</code>, so the emitter wraps an <code>if</code> in a block (or declares the local inside
one); the semantic check, not C#, refuses a read after it. Both are work items.</li>
</ul>
<p><b>Real code.</b> The stdlib has {fx["stdlib"]} walruses on a new name; the fixtures
{fx["all"]} (each becomes <code>(let …)</code> or <code>(var …)</code> under B):
{fx["header"]} in a statement's header, of which {fx["header.after"]} are read after the statement
({fx["header.after.error"]} of them in an <code>.error</code> fixture that expects that read refused),
{fx["header.inside"]} only inside it and {fx["header.none"]} never; {fx["later"]} are read in a later arm
(an <code>else</code>, a later <code>elif</code> test, a <code>while … else</code>) and
{fx["earlier"]} in an earlier one; {fx["elif"]} sits in an <code>elif</code> test; under a short-circuit
operator {fx["and"]} (<code>and</code>) and {fx["or"]} (<code>or</code>), under <code>not</code>
{fx["not"]}, in a conditional expression's branch {fx["ternary"]}. Outside a header:
{fx["comp"]} in a comprehension ({fx["comp.after"]} read after it, both <code>.error</code> fixtures),
{fx["lambda"]} in a lambda, {fx["stmt"]} in an ordinary statement ({fx["stmt.after"]} read in a later
statement, which neither option changes). So the construct option refuses only the header names read
after their statement: the {fx["header.after"]} above, less the
{fx["header.after.error"]} already expected refused (a textual scan at <code>{CORPUS_AT[:8]}</code>, <code>corpus_scan.walrus_positions</code>):
the two named above. The ruling as relayed also said "the statement itself otherwise": read
literally, it would scope an ordinary
statement's name to that statement too, and refuse the {fx["stmt.after"]} read in a later statement as
well. <b>Confirmed 2026-12-13</b> (owner: <q>{esc(STMT_SCOPE_WORDS)}</q>): a keyword walrus in a plain
statement, with no construct header around it, lives in the enclosing block, so those
{fx["stmt.after"]} keep running.</p>"""  # fmt: skip
    return card


# ------------------------------------------------------------------------------------------------
# Declare or write (owner question, 2026-12-12, after ruling binders write): three designs, as variants
# against `ruled`. Nothing here is ruled.
# ------------------------------------------------------------------------------------------------
COMP_TARGET_EXCEPTION = "a walrus onto a comprehension's target is a compile error (2026-12-12)"
DESIGNS = (  # key, variant (None: as ruled), name, the rule in one line, exceptions the rule needs
    ("B", None, "positions (ruled)",
     "Declaring positions (<code>let</code>, <code>var</code>, a parameter, every binder target) always make a "
     "fresh, block-scoped binding that shadows; store positions (<code>=</code>, augmented <code>=</code>, the "
     "bare walrus) always write the nearest visible binding, and are a compile error on an unbound name. "
     "<code>(let x := e)</code> and <code>(var x := e)</code> declare in an expression.",
     ()),  # it had COMP_TARGET_EXCEPTION as put; dropped 2026-12-13 ("i agree to all")
    ("C", "binders-write", "binder = walrus (2026-12-12)",
     "A bare walrus or bare binder target declares on a name nothing visible binds and writes a visible "
     "<code>var</code>; <code>let</code>/<code>var</code> declare; <code>=</code> writes.",
     (COMP_TARGET_EXCEPTION, "a comprehension's target may not reuse a visible name",
      "<code>except … as</code> into an outer variable outlives the handler (Python unbinds it)",
      "a <code>case</code> capture in a pattern that fails after it (write on success only?)")),
    ("A", "keyword-only", "keyword-only",
     "As (B), but a binder declares only with the keyword (<code>for var x in</code>); a bare binder target is a "
     "store: it writes a visible <code>var</code> and is a compile error on an unbound name.",
     (COMP_TARGET_EXCEPTION, "<code>except … as</code> into an outer variable outlives the handler (as C)",
      "a <code>case</code> capture as a store in a pattern that fails after it (as C)")),
)  # fmt: skip
# Is a `for` target one binding stored to on each pass (Python) or a fresh binding per pass (C# `foreach`
# since C# 5)? Observable only through closures. Measured with sharpyc (this branch's build), CPython 3.15.2
# and Roslyn (csharp.measure_csharp); re-measured by test_the_closure_programs_are_measured. (label, the body
# of `def main() -> None:`, the C# twin's Main lines, sharpyc, python, C#)
CLOSURES = (
    ("(1) lambdas made in a <code>for</code> body, called after the loop",
     "    fs: list[() -> int] = []\n    for i in [0, 1, 2]:\n        fs.append(lambda: i)\n    for f in fs:\n        print(f())\n",
     ("var fs = new System.Collections.Generic.List<Func<int>>();", "foreach (var i in new[] { 0, 1, 2 })", "{",
      "    fs.Add(() => i);", "}", "foreach (var f in fs)", "{", "    Console.WriteLine(f());", "}"),
     "runs:0\n1\n2\n", "runs:2\n2\n2\n", "runs:0\n1\n2\n"),
    ("(2) the same with a nested def",
     "    fs: list[() -> int] = []\n    for i in [0, 1, 2]:\n        def g() -> int:\n            return i\n        fs.append(g)\n    for f in fs:\n        print(f())\n",
     ("var fs = new System.Collections.Generic.List<Func<int>>();", "foreach (var i in new[] { 0, 1, 2 })", "{",
      "    int g() => i;", "    fs.Add(g);", "}", "foreach (var f in fs)", "{", "    Console.WriteLine(f());", "}"),
     "runs:0\n1\n2\n", "runs:2\n2\n2\n", "runs:0\n1\n2\n"),
    ("(3) a comprehension of lambdas capturing its target",
     "    fs: list[() -> int] = [lambda: i for i in [0, 1, 2]]\n    for f in fs:\n        print(f())\n",
     ("var fs = new[] { 0, 1, 2 }.Select(i => (Func<int>)(() => i)).ToList();", "foreach (var f in fs)", "{",
      "    Console.WriteLine(f());", "}"),
     "runs:0\n1\n2\n", "runs:2\n2\n2\n", "runs:0\n1\n2\n"),
    ("(4) a <code>while</code> body's declaration, captured on each pass",
     "    fs: list[() -> int] = []\n    n: int = 0\n    while n < 3:\n        let k: int = n\n        fs.append(lambda: k)\n        n += 1\n    for f in fs:\n        print(f())\n",
     ("var fs = new System.Collections.Generic.List<Func<int>>();", "int n = 0;", "while (n < 3)", "{",
      "    int k = n;", "    fs.Add(() => k);", "    n += 1;", "}", "foreach (var f in fs)", "{", "    Console.WriteLine(f());", "}"),
     "runs:0\n1\n2\n", "runs:2\n2\n2\n", "runs:0\n1\n2\n"),
    ("(5) the target reassigned in the body before the capture",
     "    fs: list[() -> int] = []\n    for i in [0, 1, 2]:\n        i = i * 10\n        fs.append(lambda: i)\n    for f in fs:\n        print(f())\n",
     ("var fs = new System.Collections.Generic.List<Func<int>>();", "foreach (var i in new[] { 0, 1, 2 })", "{",
      "    i = i * 10;", "    fs.Add(() => i);", "}", "foreach (var f in fs)", "{", "    Console.WriteLine(f());", "}"),
     "runs:0\n10\n20\n", "runs:20\n20\n20\n", "refused:CS1656"),
)  # fmt: skip
PER_PASS_WORDS = "maybe it's better to match C#/Rust, as it is fresh per pass as mentioned above"
PER_PASS_DECIDED = "fresh per pass yes"  # owner, 2026-12-13
# C#'s own `for (int i = 0; i < 3; i++)` shares one variable: (1) written with it prints 3 3 3 (measured).
CS_FOR_LOOP = (("var fs = new System.Collections.Generic.List<Func<int>>();", "for (int i = 0; i < 3; i++)", "{",
                "    fs.Add(() => i);", "}", "foreach (var f in fs)", "{", "    Console.WriteLine(f());", "}"),
               "runs:3\n3\n3\n")  # fmt: skip


def _printed(o: str) -> str:
    """A closure program's observation on one line: what it prints, or the code that refuses it."""
    kind, _, rest = o.partition(":")
    return ("prints " + esc(" ".join(rest.split()))) if kind == "runs" else f"refused {esc(rest)}"


def closure_python(body: str) -> str:
    """The python twin of a CLOSURES program: the annotations and `let` dropped, `main()` called."""
    py = ("def main() -> None:\n" + body).replace(" -> None", "").replace(" -> int", "")
    return py.replace(": list[() -> int]", "").replace(": int", "").replace("let ", "") + "main()\n"


def _silent_class(key: Tuple[str, ...]) -> str:
    """A silent pair's class: a new name turned into a write (the hybrid's hazard), a write that moves to
    the added binding, or a read that does (both as in any lexical scoping that writes through)."""
    if key[2] == "new":
        return "declare"
    return "read" if key[1] == "read" and key[2] != "binder" else "write"


def _residue_class(c: Config) -> str:
    if c.use != "read":
        return "store"
    if any(fr.region and binding.REGIONS[fr.region]["target"] for fr in c.frames):
        return "binder"
    return "block" if any(fr.region for fr in c.frames) else "other"


DESIGN_LOUD = (  # a loud refusal's class: (num key, what, the claim that refuses it, the use it refuses)
    ("walrus-new", "a bare walrus on a new name", "bare-store-needs-let", "walrus"),
    ("comp-walrus-needs-let", "a comprehension's walrus on a new name", "comp-walrus-needs-let", None),
    ("bare-binder-needs-var", "a bare binder on a new name", "bare-binder-needs-var", None),
)


def _design_numbers(ctx: Context, key: str, model, base: Dict[str, str], card: Card) -> Dict[str, object]:
    from . import csharp

    js = {c.key(): judge(c, stage="ruled", model=model) for c in ctx.shapes}
    pr = {k: predict(j) for k, j in js.items()}
    py = {c.key(): ctx.seen[c.key()]["python"] for c in ctx.shapes}
    n: Dict[str, object] = {}

    def put(name: str, value: int) -> str:
        n[name] = num(f"dw.{key}.{name}", value, card)
        return n[name]

    put("today", sum(pr[k] != ctx.seen[k]["sharpy"] for k in pr))
    put("vs_b", sum(pr[k] != base[k] for k in pr))
    for side, pairs in (("mod", added_module_variable(ctx.shapes, model)),
                        ("enc", added_enclosing_variable(ctx.shapes, model))):  # fmt: skip
        for cls in ("declare", "write", "read"):
            put(f"{side}.{cls}", sum(len(v) for k, v in pairs.items() if k[0] == "silent" and _silent_class(k) == cls))
    resid = [c for c in ctx.shapes if pr[c.key()].startswith("runs:") and pr[c.key()] != py[c.key()]]
    put("resid", len(resid))
    for cls in ("store", "binder", "block", "other"):
        put(f"resid.{cls}", sum(_residue_class(c) == cls for c in resid))
    classes = csharp.classes(ctx.shapes, ctx.seen, "ruled", model)
    put("cs.agree", len(classes[csharp.AGREE]))
    put("cs.with_cs", len(classes[csharp.WITH_CS]))
    put("cs.with_py", len(classes[csharp.WITH_PY]))
    put("cs.alone", len(classes[csharp.ALONE]) + len(classes[csharp.APART]))
    loud = [c for c in ctx.shapes if pr[c.key()].startswith("refused:") and py[c.key()].startswith("runs:")]
    put("loud", len(loud))
    fired = {c.key(): {cl.id for cl, _ in js[c.key()].fired} for c in loud}
    for key_, _, cid, use in DESIGN_LOUD:
        put(f"loud.{key_}", sum(cid in fired[c.key()] and use in (None, c.use) for c in loud))
    put("loud.new", sum(not base[c.key()].startswith("refused:") for c in loud))
    put("loud.gone", sum(base[c.key()].startswith("refused:") and py[c.key()].startswith("runs:")
                         and not pr[c.key()].startswith("refused:") for c in ctx.shapes))  # fmt: skip
    return n


def _corpus_counts(card: Card) -> Dict[str, str]:
    from .corpus_scan import corpus, snapshot

    scan = corpus()
    snap = snapshot()
    out: Dict[str, str] = {}
    for name, r in scan.items():
        def err(xs):
            rels = (str(Path(x.split(":")[0]).relative_to(snap.repo)) for x in xs)
            return sum(snap.exists(rel[: -len(".spy")] + ".error") for rel in rels)

        for k, v in r.items():
            out[f"{name}.{k}"] = num(f"dw.corpus.{name}.{k}", len(v) if isinstance(v, list) else v, card)
            if isinstance(v, list):
                out[f"{name}.{k}.error"] = num(f"dw.corpus.{name}.{k}.error", err(v), card)
        out[f"{name}.respell"] = num(
            f"dw.corpus.{name}.respell",
            r["for_all"] - len(r["for_reuse"]) + r["binder_all"] - len(r["binder_reuse"]) + r["comp_all"] - len(r["comp_reuse"]),
            card,
        )
    return out


def declare_or_write(ctx: Context) -> Card:
    card = Card("start-declare-or-write", "Declare or write: three designs", "")
    card.status = ("<b>Decided 2026-12-13: (B)</b> (owner: \"B\"), positions, now the model's <code>ruled</code>; "
                   "(C), the hybrid ruled 2026-12-12, and (A) are its counter-variants <code>binders-write</code> "
                   "and <code>keyword-only</code>. A loop target is fresh per pass (owner, 2026-12-13: \"fresh per "
                   "pass yes\"). (B)'s one exception, a walrus onto a comprehension's target a compile error, "
                   "dropped 2026-12-13 (owner: \"i agree to all\"): (B) needs none.")
    base = {c.key(): predict(judge(c, stage="ruled")) for c in ctx.shapes}
    nums = {key: _design_numbers(ctx, key, apply(VARIANTS[v]) if v else None, base, card) for key, v, *_ in DESIGNS}
    cc = _corpus_counts(card)
    head = "".join(f"<th>({k}) {esc(name)}</th>" for k, _, name, _, _ in DESIGNS)

    def row(label: str, cell) -> str:
        return f"<tr><td>{label}</td>" + "".join(f"<td>{cell(k)}</td>" for k, *_ in DESIGNS) + "</tr>"

    def g(k: str, name: str) -> str:
        return str(nums[k][name])

    by_key = {d[0]: d for d in DESIGNS}
    rules = row("The rule", lambda k: by_key[k][3])
    exc = row("Exceptions the rule needs ((B)'s one dropped 2026-12-13)",
              lambda k: str(len(by_key[k][4])) + "".join(": " + "; ".join(by_key[k][4]) for _ in by_key[k][4][:1]))
    rows = [
        rules,
        row("Shapes that move against today (measured)", lambda k: g(k, "today")),
        row("… against (B), as ruled", lambda k: g(k, "vs_b")),
        row("Add a module variable: silent pairs, a new name turned into a write",
            lambda k: g(k, "mod.declare")),
        row("… a write that moves to it / a read that moves to it",
            lambda k: f"{g(k, 'mod.write')} / {g(k, 'mod.read')}"),
        row("Add an enclosing local: silent pairs, a new name turned into a write", lambda k: g(k, "enc.declare")),
        row("… a write that moves to it / a read that moves to it",
            lambda k: f"{g(k, 'enc.write')} / {g(k, 'enc.read')}"),
        row("Runs and prints other than Python", lambda k: g(k, "resid")),
        row("… a store that reaches an outer binding (Python makes a local)", lambda k: g(k, "resid.store")),
        row("… a read after a binder", lambda k: g(k, "resid.binder")),
        row("… a read after a block declaration (ruling 1)", lambda k: g(k, "resid.block")),
        row("C# twins: all three agree / Sharpy = C# only / Sharpy = Python only / Sharpy alone or all differ",
            lambda k: f"{g(k, 'cs.agree')} / {g(k, 'cs.with_cs')} / {g(k, 'cs.with_py')} / {g(k, 'cs.alone')}"),
        row("Refused where Python runs (the loud divergence)", lambda k: g(k, "loud")),
        row("… a bare walrus on a new name", lambda k: g(k, "loud.walrus-new")),
        row("… a comprehension's walrus on a new name", lambda k: g(k, "loud.comp-walrus-needs-let")),
        row("… a bare binder on a new name", lambda k: g(k, "loud.bare-binder-needs-var")),
        row("… refused here and not in (B) / refused in (B) and not here",
            lambda k: f"{g(k, 'loud.new')} / {g(k, 'loud.gone')}"),
        exc,
    ]
    clo = "".join(
        f"<tr><td>{label}</td><td><code>{esc(body.strip())}</code></td><td>{_printed(s)}</td>"
        f"<td>{_printed(p)}</td><td>{_printed(c)}</td></tr>"
        for label, body, _, s, p, c in CLOSURES
    )
    card.body = f"""
<p>The owner, after ruling that a bare binder behaves like a walrus (2026-12-12), asked whether the
hybrid itself is right: one form that declares on a new name and writes a visible <code>var</code>.
Three designs, judged over the bed at <code>ruled</code>; asked <q>Which design?</q>, the owner answered
<q>B</q> (2026-12-13). Everything else as ruled: no-global, Stage 2, R-KX, <code>global</code>/<code>nonlocal</code>
deprecated with R-MI's refusal kept:</p>
<div class="tablewrap"><table><thead><tr><th></th>{head}</tr></thead>
<tbody>{"".join(rows)}</tbody></table></div>
<p><b>Reading it.</b> Only (C) has silent pairs of the first kind: a walrus whose name is new turns
into a write when a module variable or an enclosing local of that name is added (the hazard accepted on
2026-12-12, now gone), and the bed's binders read only after the construct, so (C)'s binder class is not
counted here (the binders-write card). (B) and (A) refuse the new-name walrus instead (it is spelled
<code>(let x := e)</code> or <code>(var x := e)</code>), so the same edit turns a refusal into a run,
which is loud. The other two kinds of silent pair are any write-through design's: an added nearer
binding takes the write or the read, as Python's reads do. (B) leaves more reads different from Python:
a binder target is block-scoped, so a read after the loop sees the outer variable where Python's loop
wrote it; (C) and (A) write it. (A) refuses every bare binder on a name nothing visible binds: the bed's
binder programs are spelled bare, and spelled <code>for var x</code> they mean what (B) does. Each design
carried the exception the owner kept on 2026-12-12 (a comprehension's target is not reassignable), (B)'s
only one; it was dropped 2026-12-13 (owner: <q>{esc(SCOPE_WORDS)}</q>), so as ruled a walrus writes the
target like any var-like binder and (B) needs no exception. C# runs the twin (a lambda parameter
reassigned, <code>x =&gt; x = x + 1</code>); Python refuses it (a SyntaxError).</p>
<p><b>Real code</b> (a textual scan of the .spy sources at <code>{CORPUS_AT[:8]}</code>, <code>corpus_scan</code>:
the stdlib's {cc["stdlib.files"]} files and the fixtures' {cc["fixtures.files"]}, Integration and Conformance):</p>
<ul>
<li>Bare walruses on a name nothing visible binds, each <code>(let …)</code> under (B) and (A): stdlib
{cc["stdlib.walrus_new"]}; fixtures {cc["fixtures.walrus_new"]} of {cc["fixtures.walrus_all"]} walruses
({cc["fixtures.walrus_new.error"]} in <code>.error</code> fixtures).</li>
<li>Binder targets that reuse a visible name: <code>for</code> loops stdlib {cc["stdlib.for_reuse"]} of
{cc["stdlib.for_all"]}, fixtures {cc["fixtures.for_reuse"]} of {cc["fixtures.for_all"]}
({cc["fixtures.for_reuse.error"]} in <code>.error</code> fixtures); <code>with</code>/<code>except … as</code>
stdlib {cc["stdlib.binder_reuse"]} of {cc["stdlib.binder_all"]}, fixtures {cc["fixtures.binder_reuse"]} of
{cc["fixtures.binder_all"]}; a comprehension's fixtures {cc["fixtures.comp_reuse"]} of
{cc["fixtures.comp_all"]}. Under (C) and (A) each writes the outer variable (today it shadows); under
(B) each keeps today's meaning.</li>
<li>Reads of a binder target after its block: {cc["fixtures.read_after_reused"]} in the fixtures where the
name is visible otherwise (today they read the outer binding; under (C) and (A) the loop's last value),
{cc["fixtures.read_after"]} where it is not (an error today); the stdlib {cc["stdlib.read_after_reused"]}
and {cc["stdlib.read_after"]}.</li>
<li>Under (A), bare binders on a new name to respell <code>for var x</code>: stdlib
{cc["stdlib.respell"]}, fixtures {cc["fixtures.respell"]}.</li>
</ul>
<p><b>One binding per loop, or one per pass?</b> Observable only through closures. Measured (sharpyc on
this branch, CPython 3.15.2, the C# twin with Roslyn):</p>
<div class="tablewrap"><table><thead><tr><th>Program</th><th>Body of <code>main</code></th><th>sharpyc</th>
<th>Python</th><th>C#</th></tr></thead><tbody>{clo}</tbody></table></div>
<p>Sharpy today is C#'s <code>foreach</code> (a fresh binding per pass, C# 5 on); Python has one binding
per loop. C#'s own <code>{esc(CS_FOR_LOOP[0][1])}</code> shares one variable ({_printed(CS_FOR_LOOP[1])}).
C# refuses (5): a <code>foreach</code> variable is read-only (CS1656). The model's <code>late</code>
(a def or a lambda reads an enclosing binding when it runs, by reference) is silent on how many
bindings a loop makes, and no shape covers it: every binder shape iterates over a one-item list and
makes its closure after the construct, so no shape of the bed counts this deviation.</p>
<p><b>Decided 2026-12-13</b> (owner: <q>{esc(PER_PASS_DECIDED)}</q>, on the lean of 2026-12-12:
<q>{esc(PER_PASS_WORDS)}</q>): a <code>for</code> target is a fresh binding per pass, as C#'s <code>foreach</code> and Rust's
<code>for</code>: a closure captures that pass's value. Today's compiler already does it in all five
cases: (1) to (4) print 0 1 2, C#'s answer, and (5) prints 0 10 20, each closure seeing its own pass's
reassignment (C# refuses (5), CS1656; Rust's <code>for mut i</code> allows it, a fresh binding per pass).
Python prints 2 2 2 and 20 20 20: one binding per loop, which every closure sees after the loop. It is a
deviation, a <code>deviations.yaml</code> row on the work list ("a loop target is fresh per pass"), and a
silent one: the program runs in both and prints other values. For a comprehension's target it means the same, fresh per
element ((3): already today's); for a declaration in a <code>while</code> body, a fresh binding per pass
((4): already today's, as C#'s <code>int k</code> in the body and ruling 1's block scope give). Across the
designs: (B), as ruled, is fresh per pass everywhere. Under (C) and under (A)'s bare form, a binder over a visible
<code>var x</code> writes that one variable on each pass, so closures made in the body all see its last
value, Python's answer, while over a new name each pass is fresh; the lean holds there only for a new
name or <code>for var x</code>.</p>"""  # fmt: skip
    return card


def compare_models(ctx: Context, before, after, stage: str = "ruled"):
    """Every shape judged at `stage` under two models (None: the model as written), classified as
    experiment.compare classifies a variant against the baseline."""
    from .experiment import Comparison, classify

    out = Comparison(VARIANTS["baseline"], stage, stage)
    for c in ctx.shapes:
        out.shapes += 1
        key = classify(judge(c, stage=stage, model=before), judge(c, stage=stage, model=after))
        if key is not None:
            out.classes[key].append((judge(c, stage=stage, model=before), judge(c, stage=stage, model=after)))
    return out


def models_agreement(ctx: Context, before, after, stage: str = "ruled") -> Tuple[int, int, int]:
    """(C# twins whose prediction differs between the two models, of which `after` brings into C#'s
    agreement, of which it takes out of it): csharp.variant_agreement between any two models."""
    from . import csharp

    changed = toward = away = 0
    for c in csharp.twins(ctx.shapes):
        b, a = predict(judge(c, stage=stage, model=before)), predict(judge(c, stage=stage, model=after))
        if b == a:
            continue
        changed += 1
        cs = ctx.seen[c.key()]["csharp"]
        toward += csharp.same(a, cs) and not csharp.same(b, cs)
        away += csharp.same(b, cs) and not csharp.same(a, cs)
    return changed, toward, away


def _toward_csharp(ctx: Context, model, base=None) -> Dict[str, int]:
    """The C# twins `model` brings to C#'s answer against `base` (None: the model as ruled), by use."""
    from . import csharp

    out = {u: 0 for u in binding.USES}
    for c in csharp.twins(ctx.shapes):
        before, after = predict(judge(c, stage="ruled", model=base)), predict(judge(c, stage="ruled", model=model))
        cs = ctx.seen[c.key()]["csharp"]
        if before != after and csharp.same(after, cs) and not csharp.same(before, cs):
            out[c.use] += 1
    return out


def _residue_all(ctx: Context, model=None) -> List[Config]:
    """Every shape, any use, that runs at `ruled` under `model` and prints other than Python."""
    return [c for c in ctx.shapes if (r := predict(judge(c, stage="ruled", model=model))).startswith("runs:")
            and r != ctx.seen[c.key()]["python"]]  # fmt: skip


def build_start(ctx: Context) -> List[Card]:
    old = dated(ctx)  # the decision records count the shapes of their day; the current cards, every shape
    return [audit_1974(old), no_global(old), binders_write(old), keyword_walrus(old), declare_or_write(old),
            where_the_rulings_leave(ctx), mental_model(ctx), three_oracles(ctx)]


# ------------------------------------------------------------------------------------------------
# The page.
# ------------------------------------------------------------------------------------------------

GROUPS: Dict[str, Tuple[str, str, Callable[[Context], List[Card]]]] = {
    "start": ("Start here", "How Sharpy answers the three questions about a name, beside Python, C# and Rust. The decision records here (the #1974 audit, no-global, binders write, the keyword walrus, declare or write) count the shapes of their day, before open item 21's 72 (2026-12-13).", build_start),
    "decisions": ("Decisions", "Questions only you can answer. Each has its options, the numbers each moves, and the model author's recommendation. Each card is the record of its day: its numbers count the shapes before open item 21's 72 (2026-12-13).", build_decisions),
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
.tag { font: 0.72rem var(--mono); color: var(--muted); border: 1px solid var(--rule); border-radius: 3px; padding: 0 0.3rem; white-space: nowrap; }
/* review cards: the explainer's worked-example box, one item each */
.ex > header a.anchor { margin-left: auto; font: 0.78rem var(--mono); color: var(--muted); text-decoration: none; }
.props { list-style: none; padding: 0; }
.props li { padding: 0.45rem 0; border-bottom: 1px solid var(--rule); margin: 0; }
.props li:last-child { border-bottom: 0; }
.props .pill { margin-right: 0.3rem; max-width: 100%; white-space: normal; }  /* a long pill wraps at 390px */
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
#start-mental-model { width: min(76rem, calc(100vw - 1.5rem)); position: relative; left: 50%; transform: translateX(-50%); }
table.mental { font-size: 0.8rem; line-height: 1.4; }
table.mental td, table.mental th { padding: 0.35rem 0.6rem 0.35rem 0; }
table.mental th[scope=row] { text-transform: none; letter-spacing: 0; font: 600 0.84rem var(--body); color: var(--ink); min-width: 8rem; }
table.mental td { min-width: 7.5rem; }
.status { margin-top: 0; padding: 0.4rem 0.7rem; background: var(--good-bg); color: var(--ink); border-radius: 4px; font-size: 0.95rem; }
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
    status = f'<p class="status">{card.status}</p>' if card.status else ""
    rows = f' data-rows="{esc(" ".join(card.rows))}"' if card.rows else ""
    return (
        f'<section class="ex card" id="{esc(card.id)}" data-group="{group}"{rows}>\n'
        f'<header><h3>{esc(card.title)}</h3><a class="anchor" href="#{esc(card.id)}">#{esc(card.id)}</a></header>\n'
        f'<div class="body">{status}{card.body}</div>\n</section>'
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
