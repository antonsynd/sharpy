"""The owner's review page (build_tools/semantic_model/review.py): generated, never hand-edited.

The page is built from the model when it is generated, so these tests hold the generator: every
column of every table has review text, every table row is on exactly one card, the anchors are
unique and stable, the output is deterministic but for the line naming the commit, and every
number on a decision card is the model's, computed here independently of the generator.
"""

from __future__ import annotations

import json
import re

import pytest

from build_tools.semantic_model import binding, csharp, review
from build_tools.semantic_model.binding import STAGES, configs, facts, judge
from build_tools.semantic_model.experiment import compare
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.render import predict
from build_tools.semantic_model.ruletable import MAPPING
from build_tools.semantic_model.variants import VARIANTS, Variant, apply

ALL = list(configs())
CACHE = load()
SEEN = CACHE["observations"]


@pytest.fixture(scope="module")
def ctx():
    return review.context()  # the sweep: about a minute


@pytest.fixture(scope="module")
def pages(ctx):
    return [review.page(ctx, list(review.GROUPS))[0] for _ in range(2)]


def numbers(page: str) -> dict:
    return {
        m[1]: int(m[2].replace(",", ""))
        for m in re.finditer(r'data-n="([^"]+)">([\d,]+)<', page)
    }


def test_every_column_has_review_text():
    """A property cannot ship without a sentence the owner reads: every (table, column) has a
    template, every template names a column, and every row a heading and an example."""
    columns = {
        (t, col)
        for t, rows in review.TABLES.items()
        for row in rows.values()
        for col in row
    }
    assert set(review.TEMPLATES) == columns
    for table in ("SCOPE_KINDS", "BINDING_KINDS", "ORDERS"):
        assert set(review.ROWS[table]) == set(review.TABLES[table])
        assert all(r.heading and r.example for r in review.ROWS[table].values())
    for members in review.region_groups():
        assert review.region_row(members).example
    per_stage = {
        (row, col)
        for table in (review.BINDING_KINDS, review.REGIONS)
        for row, data in table.items()
        for col, v in data.items()
        if isinstance(v, dict)
    }
    assert set(review.STAGE_RULINGS) == per_stage


def test_one_card_per_table_row(pages):
    page = pages[0]
    covered = [
        r for m in re.finditer(r'data-rows="([^"]+)"', page) for r in m[1].split()
    ]
    expected = [f"{t}.{row}" for t, rows in review.TABLES.items() for row in rows]
    assert sorted(covered) == sorted(expected)  # each row once
    for (
        members
    ) in review.region_groups():  # a shared card only where every property agrees
        props = [
            {k: v for k, v in review.REGIONS[m].items() if k != review.SLOT}
            for m in members
        ]
        assert all(p == props[0] for p in props)


def test_anchors_are_unique_and_stable(pages):
    ids = [re.findall(r'<section class="ex card" id="([^"]+)"', p) for p in pages]
    assert ids[0] == ids[1]
    assert len(ids[0]) == len(set(ids[0]))
    assert all(re.fullmatch(r"(start|decisions|tables)-[a-z0-9-]+", i) for i in ids[0])
    # the anchors the owner's comments point at stay
    assert {"decisions-rkx-nested", "decisions-s2-case-capture", "decisions-bound-extensions",
            "tables-glossary", "tables-scope-def", "tables-binding-param"} <= set(ids[0])  # fmt: skip
    counts = dict(re.findall(r'data-n="cards\.(\w+)">(\d+)<', pages[0]))
    assert {g: int(n) for g, n in counts.items()} == {
        g: sum(1 for i in ids[0] if i.startswith(g + "-")) for g in review.GROUPS
    }


def test_the_output_is_deterministic_but_for_the_commit(pages):
    a, b = ([line for line in p.splitlines() if "data-sha" not in line] for p in pages)
    assert a == b
    assert f"<title>{review.TITLE}</title>" in pages[0]
    assert "<script" not in pages[0]
    hosts = set(re.findall(r'(?:href|src)="https?://([^/"]+)', pages[0]))
    assert hosts <= {"fonts.googleapis.com", "github.com"}


def _past_later_enclosing(c) -> bool:
    f = facts(c)
    if (
        c.use != "read"
        or any(fr.region for fr in c.frames)
        or any(fr.declared for fr in c.frames)  # a declaration names the binding (R-RK)
        or f.own_visible
        or f.own_below
    ):
        return False
    seen = f.visible_enclosing[0] if f.visible_enclosing else -1
    return any(
        i > seen and f.bound(b) and not f.has(b, "precedes") for i, b in f.enclosing
    )


def test_the_decision_numbers_are_the_models(pages):
    n = numbers(pages[0])

    # 1: R-KX and a nested read. Option (c) is the model as ruled; (b) keeps today's interim
    # refusals and runs the rest as ruled; (a) refuses every one.
    def runs(o):
        return o.startswith("runs:")

    stake = [c for c in ALL if _past_later_enclosing(c)]
    running = [c for c in stake if runs(SEEN[c.key()]["sharpy"])]
    interim = [c for c in stake if not runs(SEEN[c.key()]["sharpy"])
               and "interim-no-module-below" in {cl.id for cl, _ in judge(c).fired}]  # fmt: skip
    affected = running + interim
    assert all(predict(judge(c, stage="ruled")).startswith("refused:") for c in affected)  # (a), as ruled
    same_scope = apply(VARIANTS["rkx-same-scope-only"])
    ruled = {c.key(): predict(judge(c, stage="ruled", model=same_scope)) for c in affected}  # (c)

    def differs(c, o):
        python = SEEN[c.key()]["python"]
        return o != python and not python.startswith("raises:")

    assert n["rkx.affected"] == len(affected) == 104
    assert (n["rkx.running"], n["rkx.interim"]) == (len(running), len(interim))
    assert n["rkx.python_raises"] == sum(
        SEEN[c.key()]["python"].startswith("raises:") for c in affected
    )
    assert (n["rkx.a.refused"], n["rkx.a.runs"]) == (len(affected), 0)
    ran = [c for c in affected if runs(ruled[c.key()])]
    assert (n["rkx.c.refused"], n["rkx.c.runs"]) == (len(affected) - len(ran), len(ran))
    assert n["rkx.c.wrong"] == sum(differs(c, ruled[c.key()]) for c in ran)
    # (b) keeps the interim rule; with ruling 2 as ruled it has nothing left to refuse (a module
    # variable the function did not declare is not seen), so (b) is (c). Before ruling 2 it refused
    # the 24 interim shapes and ran the 80 that run today.
    assert (n["rkx.b.refused"], n["rkx.b.runs"], n["rkx.b.wrong"]) == (
        n["rkx.c.refused"], n["rkx.c.runs"], n["rkx.c.wrong"]) == (48, 56, 54)  # fmt: skip
    assert (len(interim), len(running)) == (24, 80)
    # What still differs once every ruling lands: test_what_still_differs_from_python_once_the_
    # rulings_land pins the same counts by class
    assert (n["residue.today"], n["residue.kept"], n["residue.joined"]) == (530, 81, 0)
    assert (n["residue.left"], n["residue.block"], n["residue.binder"]) == (81, 81, 0)
    # 2: the binders ruling (decided 2026-12-11) and its options; test_the_binders_ruling_and_its_
    # options pins the same counts from the variants
    assert n["s2.binders"] == 174 and n["s2.nested"] == 84
    assert (n["s2.1.refused"], n["s2.1.same"], n["s2.1.wrong"]) == (48, 18, 108)
    assert (n["s2.2.refused"], n["s2.2.same"], n["s2.2.wrong"]) == (163, 11, 0)  # with ruling 2
    assert (n["s2.3.refused"], n["s2.3.same"], n["s2.3.wrong"]) == (174, 0, 0)  # with ruling 2
    assert (n["s2.3b.refused"], n["s2.3b.same"], n["s2.3b.wrong"]) == (144, 6, 24)  # as decided
    assert (n["s2.3m.refused"], n["s2.3m.same"], n["s2.3m.wrong"]) == (174, 0, 0)
    assert (n["s2.module_left"], n["s2.module_same"]) == (24, 6)
    # 4: the bound extensions
    mapping = json.loads(MAPPING.read_text())
    reads = [c for c in ALL if c.use == "read"]
    assert n["ext.module-let-above.shapes"] == sum(1 for c in ALL if c.module == "let") == 1935  # landed
    for ext in ("module-let-above",):
        gained = [
            e
            for e in mapping.values()
            if e["category"] == "outside" and ext in e.get("gains", {})
        ]
        assert n[f"ext.{ext}.rows"] == len(gained)
        assert n[f"ext.{ext}.cells"] == sum(e["gains"][ext] for e in gained)
    assert n["shapes"] == len(ALL)


def test_a_cells_weight_is_its_flip(ctx, pages):
    """Every count on a table card is its flip's, and two are re-derived here from scratch."""
    n = numbers(pages[0])
    assert (
        n["tables-scope-class.closed.today"]
        == ctx.flips["SCOPE_KINDS.class.closed=False"]["today"].changed
    )
    flip = Variant("flip", "", scopes={"class": {"closed": False}})
    assert n["tables-scope-class.closed.today"] == compare(flip, "today", ALL).changed
    flip = Variant("flip", "", bindings={"let": {"rebindable": {"today": False}}})
    assert (
        n["tables-binding-let.rebindable.today"] == compare(flip, "today", ALL).changed
    )
    kinds = {
        "scope": "SCOPE_KINDS",
        "binding": "BINDING_KINDS",
        "order": "ORDERS",
        "region": "REGIONS",
    }
    checked = 0
    for key, value in n.items():
        if not key.startswith("tables-") or key.count(".") != 2:
            continue
        card, col, last = key.split(".")
        kind, row = card[len("tables-") :].split("-", 1)
        table = kinds[kind]
        if row.replace("-", "_") in review.TABLES[table]:
            row = row.replace("-", "_")  # an anchor spells module_let with a hyphen
        if last in review.REGIONS:  # a shared region card: one count per member
            name = review.flip_name(
                table, last, col, review.TABLES[table][last][col], None
            )
            assert value == max(ctx.flips[name][s].changed for s in STAGES), key
        else:
            v = review.TABLES[table][row][col]
            name = (
                review.flip_name(table, row, col, v[last], last)
                if isinstance(v, dict)
                else review.flip_name(table, row, col, v, None)
            )
            assert value == ctx.flips[name][last].changed, key
        checked += 1
    assert checked > 40
    assert "decides nothing within the current bound" in pages[0]


def test_every_decision_card_has_a_status_line(pages):
    """The status lines come from one table (review.STATUS), keyed by the stable anchors."""
    page = pages[0]
    decisions = re.findall(r'<section class="ex card" id="(decisions-[^"]+)"', page)
    assert set(decisions) == set(review.STATUS)
    for card in decisions:
        body = page.split(f'id="{card}"', 1)[1].split("</section>", 1)[0]
        assert '<p class="status">' in body
    n = numbers(page)
    for stage in STAGES:  # the rejected parameter option, counted here from the variant
        cmp = compare(VARIANTS["parameters-let-like-now"], stage, ALL)
        assert (n[f"params.b.{stage}.changed"], n[f"params.b.{stage}.refuse"], n[f"params.b.{stage}.other"]) == (
            cmp.changed, cmp.count("run->refuse"), cmp.count("refuse->other"))  # fmt: skip
    assert n["params.a.changed"] == 0


def _observable(text):
    if not text:
        return "no single answer"
    return "refused" if text.startswith("refused:") else text


def test_every_example_illustrates_its_property(pages):
    """Owner's comment (a): an example's use is one its template declares, it has the template's
    feature, and its observable result differs between the cell's value and its flip, re-derived
    here from the key. A cell with no such shape says so instead."""
    page = pages[0]
    shown = re.findall(
        r'<details class="flipex" data-cell="([^"]+)" data-key="([^"]+)" data-stage="(\w+)" '
        r'data-use="(\w+)" data-before="([^"]*)" data-after="([^"]*)">',
        page,
    )
    assert shown
    by_key = {c.key(): c for c in ALL}
    for cell, key, stage, use, before, after in shown:
        key = review.html.unescape(key)
        table, row, col = cell.split("@")[0].split(".")
        tpl = review.TEMPLATES[(table, col)]
        c = by_key[key]
        assert use == c.use and use in tpl.uses, (cell, key)
        assert tpl.feature is None or tpl.feature(c), (cell, key)
        value = review.TABLES[table][row][col]
        at = cell.split("@")[1] if "@" in cell else None
        flipped = not (value[at] if at else value)
        over = {at: flipped} if at else flipped
        field = {"SCOPE_KINDS": "scopes", "BINDING_KINDS": "bindings", "ORDERS": "orders", "REGIONS": "regions"}[table]
        model = apply(Variant("flip", "", **{field: {row: {col: over}}}))
        b = _observable(predict(judge(c, stage=stage)))
        a = _observable(predict(judge(c, stage=stage, model=model)))
        assert b != a and (b, a) == tuple(review.html.unescape(x) for x in (before, after)), (cell, key)
    none = re.findall(r'<details class="flipex" data-cell="([^"]+)" data-none>', page)
    assert all(
        "decides nothing observable within the bound" in page.split(f'data-cell="{cell}" data-none>', 1)[1].split("</details>", 1)[0]
        for cell in none
    )
    assert "BINDING_KINDS.def.variable" in none  # a positive control: a flip that moves only codes


def test_the_glossary_has_an_example_for_every_term(pages):
    assert set(review.GLOSSARY_EXAMPLES) == set(review.TEMPLATES) == set(review.GLOSSARY_NOTES)
    page = pages[0]
    glossary = page.split('id="tables-glossary"', 1)[1].split("</section>", 1)[0]
    assert glossary.count("<dt>") == len(review.TEMPLATES) + 1  # and "block"
    assert "measured by hand" in glossary and review.GLOSSARY_SHAPE in glossary
    assert "is not a function boundary" in glossary and "visible only inside that block" in glossary
    assert "part of the same function" not in page


def test_the_glossary_examples_are_measured():
    """The hand measurements on the page are what this compiler and python do. Skips without a
    built compiler, like test_the_cache_is_what_this_compiler_does."""
    from build_tools.ruling_evidence import EvidenceError, measure_python, measure_sharpy, sharpyc_path

    try:
        sharpyc_path()
    except (EvidenceError, OSError, FileNotFoundError) as exc:
        pytest.skip(f"no built compiler: {exc}")
    programs = list(review.GLOSSARY_EXAMPLES.values()) + [review.BLOCKS_EXAMPLE, review.BLOCKS_AFTER]
    for snippet, sharpy, python in programs:
        if not sharpy:
            continue
        assert measure_sharpy(snippet) == sharpy, snippet
        if python != "-":
            assert measure_python(snippet + "main()\n") == python, snippet
    assert measure_sharpy(review.MODULE_LET) == review.MODULE_LET_SEEN[0]
    for what, snippet, seen in review.CONST_PROBES + review.LET_PROBES + review.VAR_PROBES:  # and #1974's `var`
        assert measure_sharpy(snippet) == seen, what
    for _, what, snippet, seen in review.CLASS_PROBES:  # the class-body `let` (2026-12-12)
        assert measure_sharpy(snippet) == seen, what
    for what, snippet, seen, _, _ in review.CLASS_ONCE:  # "exactly once": today's `@final`
        assert measure_sharpy(snippet) == seen, what
    for what, snippet, seen in review.CLASS_FLOW:
        assert measure_sharpy(snippet) == seen, what
    for (program, binder), (snippet, sharpy, python) in review.RQS_PROBES.items():  # R-QS amended
        assert measure_sharpy(snippet) == sharpy, (program, binder)
        if python != "-":
            assert measure_python(snippet + "main()\n") == python, (program, binder)


def test_the_mental_model_reads_the_model(ctx, pages):
    """C: Sharpy's cells are the cache's and the model's for a named shape; C#'s are its C# twin's
    (or the hand program's, csharp.MENTAL_HAND); Rust says it is not measured."""
    page = pages[0]
    card = page.split('id="start-mental-model"', 1)[1].split("</section>", 1)[0]
    by_key = {c.key(): c for c in ALL}
    rows = re.findall(r"<tr><th scope=\"row\">(.*?)</tr>", card, flags=re.DOTALL)
    assert len(rows) == len(review.MENTAL_ROWS) == 7
    assert card.count(f"C# {review.NOT_MEASURED}") == 0
    assert card.count(f"Rust {review.NOT_MEASURED}") == 1
    for row, spec in zip(rows, review.MENTAL_ROWS):
        key = spec[1]
        obs = dict(re.findall(r'data-obs="(\w+)">(.*?)</span>', row))
        assert obs["python"] == review.brief(SEEN[key]["python"])
        assert obs["today"] == review.brief(SEEN[key]["sharpy"])
        assert obs["ruled"] == review.brief(predict(judge(by_key[key], stage="ruled")))
        hand = csharp.MENTAL_HAND.get(key)
        cs = CACHE["csharp_hand"][hand]["csharp"] if hand else SEEN[key]["csharp"]
        assert obs["csharp"] == review.brief(cs)
    assert "Yes (owner, 2026-12-11)" in rows[-1]
    assert page.index('id="start-mental-model"') < page.index('id="decisions-rkx-nested"')


def test_the_three_oracles_card_is_the_cache(pages):
    """The C# card's numbers are csharp.py's over the cache; test_semantic_model_csharp pins them."""
    n = numbers(pages[0])
    assert n["cs.twins"] == len(csharp.twins(ALL)) == 3194 + 673  # 673 under a module `let` (2026-12-11)
    for stage in ("today", "ruled"):
        by = csharp.classes(ALL, SEEN, stage)
        for i, name in enumerate(csharp.CLASSES):
            assert n[f"cs.{stage}.{i}"] == len(by[name])
    for claim, (of, hit) in csharp.rule_matches(ALL, SEEN).items():
        assert (n[f"cs.match.{claim}.of"], n[f"cs.match.{claim}.hit"]) == (of, hit)
    assert (n["cs.with_py"], n["cs.alone"]) == (25 + 25, 54)  # 25 more under a module `let` (2026-12-11)
    assert (n["cs.alone_module"], n["cs.alone_comp"]) == (42, 12)
    assert n["cs.r2_away"] == csharp.variant_agreement(VARIANTS["module-reads-bare"], ALL, SEEN, "ruled")[1] == 120
    # with 28 write-through twins under a module `let` (2026-12-11)
    assert (n["cs.left"], n["cs.left_cs"], n["cs.left_apart"]) == (177 + 28, 96 + 28, 81)
    assert n["cs.ra_toward"] == csharp.variant_agreement(VARIANTS["nonlocal-required"], ALL, SEEN, "ruled")[2] == 96 + 28
    reasons = sorted(v for k, v in n.items() if k.startswith("cs.no_twin."))
    assert sum(reasons) == len(ALL) - n["cs.twins"]


def test_the_rulings_of_2026_12_11_are_the_models(pages):
    """Ruling 1 (a block declaration shadows), ruling 2 (`global x` for reads too), ruling B (the
    nested write) and ruling A (`nonlocal` retired with Stage 2): their cards' numbers, re-derived
    here from the variants and the cache where they are not pinned elsewhere
    (test_semantic_model_variants.test_ruling_2_what_ifs, _ruling_a_... and _ruling_b_...)."""
    n = numbers(pages[0])
    # ruling 1: today's behaviour, 135 block reads differed from python before ruling 2, 81 after
    assert n["blk.changed"] == 0
    assert (n["blk.before"], n["blk.module"], n["blk.left"]) == (135, 54, 81)
    assert (n["blk.twins"], n["blk.cs0136"]) == (81, 81)
    # ruling 2
    assert (n["r2.changed"], n["r2.refused"], n["r2.ran"], n["r2.ran_py"]) == (683, 170, 131, 92)
    assert (n["r2.new"], n["r2.new_py"], n["r2.methods"]) == (75, 75, 60)  # walruses: a bare store needs `let`
    assert (n["r2.binders"], n["r2.binders.other"], n["r2.binders.same"]) == (30, 24, 6)
    # R-KX's module half: 41 over a module `const`, and their 41 twins over a module `let` (2026-12-11)
    assert (n["r2.rkx_before"], n["r2.rkx_now"], n["r2.rkx_module"]) == (82, 261, 82)
    assert (n["r2.per_def.changed"], n["r2.per_def.refused"]) == (24, 16)
    assert n["r2.nested_seen"] == 50
    assert (n["r2.cs.changed"], n["r2.cs.away"], n["r2.cs.toward"]) == (409, 120, 0)
    assert (n["r2.table.shapes"], n["r2.table.rows"]) == (28, 6)
    # the workaround, re-derived: `global x` added to the innermost def of each refused read that
    # runs today is itself a measured shape
    bare = apply(VARIANTS["module-reads-bare"])
    ran = [c for c in ALL if predict(judge(c, stage="ruled", model=bare)).startswith("runs:")
           and predict(judge(c, stage="ruled")).startswith("refused:")
           and SEEN[c.key()]["sharpy"].startswith("runs:")]  # fmt: skip
    work = [review._workaround(c).key() for c in ran]
    assert len(ran) == n["r2.ran"] and all(w in SEEN for w in work)
    ok = [w for w in work if SEEN[w]["sharpy"].startswith("runs:") and SEEN[w]["sharpy"] == SEEN[w]["python"]]
    assert (n["r2.work.ok"], n["r2.work.blocked"], n["r2.work.block"]) == (len(ok), len(work) - len(ok), 18)
    assert {SEEN[w]["sharpy"] for w in work if w not in ok} == {"refused:SPY0623"}
    # ruling B: (c) chosen; (a) and (b) are the rejected what-ifs
    assert (n["nw.a.changed"], n["nw.b.changed"]) == (
        compare(VARIANTS["nested-write-needs-own-global"], "ruled", ALL).changed,
        compare(VARIANTS["nonlocal-reaches-declared-global"], "ruled", ALL).changed) == (2, 1)  # fmt: skip
    measured = {u: SEEN[f"{u} @ module:var/def+global/def"] for u in review.NESTED_WRITE}
    assert measured["store"]["sharpy"] == measured["aug"]["sharpy"] == "refused:SPY0621"
    assert measured["global"]["sharpy"] == measured["global"]["python"] == "runs:site 1\nmod 1\n"
    assert (measured["nonlocal"]["sharpy"], measured["nonlocal"]["python"]) == ("refused:SPY0623", "refused:SyntaxError")
    card = pages[0].split('id="decisions-nested-global-write"', 1)[1].split("</section>", 1)[0]
    # one program, one answer: the bare store as ruled prints what `global x` prints today, as ruled and in python
    assert card.count("<code>site 1 · mod 1</code>") == 4
    # ruling A
    through = [c for c in ALL if "bare-store-writes-through" in {cl.id for cl, _ in judge(c, stage="ruled").fired}]
    assert (n["ra.through"], n["ra.walrus"], n["ra.raises"]) == (
        len(through), sum(c.use == "walrus" for c in through),
        sum(SEEN[c.key()]["python"].startswith("raises:") for c in through)) == (
        558 + 100, 248 + 44, 155 + 28)  # with the 100 twins under a module `let` (2026-12-11)  # fmt: skip
    assert n["ra.needs_let"] == 180
    assert (n["ra.old.changed"], n["ra.cs.changed"], n["ra.cs.away"], n["ra.cs.toward"]) == (
        556 + 100, 96 + 28, 96 + 28, 0)  # with the module-`let` twins (2026-12-11)  # fmt: skip
    # each count with its module-`let` twins (2026-12-11): 100 write-through, 42 nonlocal that run, 259 that differ
    assert (n["ra.s2.changed"], n["ra.s2.run"], n["ra.s2.new"], n["ra.s2.other"]) == (738 + 100, 558 + 100, 111, 69)
    assert (n["ra.nl.running"], n["ra.nl.runs"], n["ra.nl.differs"]) == (154 + 56 + 42, 0, 1527 + 259)
    assert (n["ra.gl.runs"], n["ra.gl.reads"]) == (276, 146)
    assert n["ra.crossing"] == 6
    page = pages[0]
    assert review.MENTAL_CAPTION in page
    assert "mod.x" in page and "no Python twin" in page


# ---- where the rulings leave the language (start-rulings) and ruling C ------------------------
def _fires(cid, stage="ruled"):
    return [c for c in ALL if cid in {cl.id for cl, _ in judge(c, stage=stage).fired}]


def test_each_rule_in_force_is_carried_by_the_model():
    """Each line of the rules in force names what carries it, and each tie holds as ruled: a claim
    fires and decides (disabling it moves a shape), a cell has the value the line says."""
    from build_tools.semantic_model import binding

    tables = {"SCOPE_KINDS": binding.SCOPE_KINDS, "BINDING_KINDS": binding.BINDING_KINDS,
              "ORDERS": binding.ORDERS, "REGIONS": binding.REGIONS}  # fmt: skip
    ids = {cl.id for cl in binding.CLAIMS}
    assert len(review.RULES) == 14
    for text, ties in review.RULES:
        assert ties, text
        for tie in ties:
            kind, what = tie.split(":", 1)
            if kind == "claim":
                assert what in ids, tie
                assert _fires(what), tie
                off = apply(Variant("off", "", disable=(what,)))
                assert any(judge(c, stage="ruled", model=off).verdicts != judge(c, stage="ruled").verdicts
                           for c in ALL), tie  # fmt: skip
            elif kind == "cell":
                cell, value = what.split("=")
                table, row, col = cell.split(".")
                v = tables[table][row][col]
                assert str(v["ruled"] if isinstance(v, dict) else v) == value, tie
            else:
                assert kind == "outside", tie


def test_where_the_rulings_leave_the_language(pages):
    """The consolidated card's numbers, re-derived: the verdicts today and as ruled, what moves, the
    residue by class, the C# classes, and each ruling's share (its counter variant, read backwards)."""
    n = numbers(pages[0])
    for stage in STAGES:
        kinds = [predict(judge(c, stage=stage)).split(":", 1)[0] for c in ALL]
        assert (n[f"rl.{stage}.runs"], n[f"rl.{stage}.refused"], n[f"rl.{stage}.raises"]) == (
            kinds.count("runs"), kinds.count("refused"), kinds.count("raises"))  # fmt: skip
    # the 1,935 shapes under a module `let` (2026-12-11): refused today, as ruled their `const` twins'
    # answers (791 run), so they add 791 runs and 1,935 moves (791 to a run, 1,144 to another code)
    assert (n["rl.today.runs"], n["rl.ruled.runs"]) == (5678, 4740 + 791)
    landed = compare(VARIANTS["pending-rulings-landed"], "today", ALL)
    assert n["rl.moved"] == landed.changed == 2641 + 1935
    assert (n["rl.moved.run_refuse"], n["rl.moved.refuse_run"], n["rl.moved.refuse_other"]) == (
        1584, 646 + 791, 411 + 1144)  # fmt: skip
    assert n["rl.left.today"] == 530
    # the 100 write-through twins over a module `let`
    assert (n["rl.left.ruled"], n["rl.left.block"], n["rl.left.through"], n["rl.left.other"]) == (739, 81, 658, 0)
    for stage in STAGES:
        by = csharp.classes(ALL, SEEN, stage)
        assert [n[f"rl.cs.{stage}.{i}"] for i in range(len(csharp.CLASSES))] == [len(by[k]) for k in csharp.CLASSES]
    shares = {name: compare(VARIANTS[name], "ruled", ALL) for _, name in review.CONTRIBUTIONS}
    for name, cmp in shares.items():
        assert n[f"rl.c.{name}.changed"] == cmp.changed
        assert (n[f"rl.c.{name}.run_refuse"], n[f"rl.c.{name}.refuse_run"]) == (
            cmp.count("refuse->run"), cmp.count("run->refuse"))  # fmt: skip
        changed, toward, away = csharp.variant_agreement(VARIANTS[name], ALL, SEEN, "ruled")
        assert (n[f"rl.c.{name}.cs_toward"], n[f"rl.c.{name}.cs_away"]) == (away, toward)
    assert n["rl.c.nonlocal-required.refuse_run"] == 556 + 100  # ruling A lets 556 run, and 100 module-let twins
    assert n["rl.c.module-let-not-landed.refuse_run"] == 791  # the const ruling lets the module `let`s run
    assert n["rl.c.module-reads-bare.run_refuse"] == 170  # ruling 2 refuses 170 that run without it
    # dead as ruled: the interim rule's claim and resolution, `cannot-declare-crossing`, and the
    # 14 python_local cells; `crossing` keeps 6; three claims retire with `nonlocal`
    dead = review.dead_at_ruled(review.Context(ALL, SEEN, {}, {}, ""))
    # and the module `let`'s refusal with the five resolutions it wins (2026-12-11)
    assert dead["claims"] == ["cannot-declare-crossing", "interim-no-module-below", "module-let-refused"]
    assert dead["resolutions"] == ["read-module < interim-no-module-below"] + [
        f"{loser} < module-let-refused" for loser in binding.MODULE_LET_LOSERS]
    assert dead["nonlocal"] == ["nonlocal-names-a-local", "nonlocal-not-nested", "nonlocal-bound-below"]
    assert (n["rl.dead.claims"], n["rl.dead.resolutions"], n["rl.dead.cells"]) == (3, 6, 14)
    assert n["rl.crossing"] == len(_fires("crossing")) == 6
    assert all(c.frames[1].binding == "var_after" for c in _fires("crossing"))  # past a later binding


def test_the_work_list_cites_what_is_there():
    """Each work item is in a named group, tagged now or Stage 2; a spec reference's line still says
    what the item quotes, and a ruling's id is a row of rulings.yaml."""
    from pathlib import Path

    repo = Path(review.REPO)
    rulings = (repo / "docs/process/rulings/rulings.yaml").read_text()
    assert {w[0] for w in review.WORK} == set(review.WORK_GROUPS)
    assert {w[1] for w in review.WORK} == {review.NOW, review.STAGE2}
    spec = 0
    for group, when, what, ref in review.WORK:
        if "|" in ref:
            where, quote = ref.split("|", 1)
            file, line = where.rsplit(":", 1)
            text = (repo / "docs/language_specification" / file).read_text().split("\n")[int(line) - 1]
            assert quote in text, ref
            spec += 1
        elif ref.startswith("R-"):
            assert f"\n- id: {ref}\n" in rulings, ref
        elif ref.startswith("docs/"):
            file, line = ref.rsplit(":", 1)
            assert "P21c" in (repo / file).read_text().split("\n")[int(line) - 1]
    assert spec == 26
    assert all(any(w[0] == g for w in review.WORK) for g in review.WORK_GROUPS)


def test_ruling_c_is_the_stdlib():
    """Ruling C's card against the stdlib sources: each of the 16 is declared at module level with the
    initializer the card shows, and is written under `global x` exactly where the card says; the
    whole-stdlib counts are a scan of the same files."""
    from pathlib import Path

    spy = Path(review.REPO) / review.STDLIB_DIR
    for file, name, init, written, probe in review.STDLIB_READ_BARE:
        lines = (spy / file).read_text().split("\n")
        assert any(re.fullmatch(rf"{re.escape(name)}\s*:\s*[^=]+?\s*=\s*{re.escape(init)}\s*", l) for l in lines), name
        globals_ = [i for i, l in enumerate(lines, 1) if re.match(rf"\s+global\b.*\b{re.escape(name)}\b", l)]
        assert globals_ == ([written] if written else []), (file, name)
        assert (probe is None) == bool(written)
    decl = re.compile(r"^(?!const\b|let\b|var\b|def\b|class\b)([A-Za-z_]\w*)\s*:\s*[^=]+?=")
    files = sorted(spy.glob("*.spy"))
    found = {(f.name, m[1]) for f in files for l in f.read_text().split("\n") if (m := decl.match(l))}
    written = {(f, n) for f, n in found
               if re.search(rf"^\s+global\b.*\b{re.escape(n)}\b", (spy / f).read_text(), re.M)}  # fmt: skip
    assert review.STDLIB_ALL == {"files": len(files), "with": len({f for f, _ in found}), "vars": len(found),
                                 "never": len(found - written), "written": len(written)}  # fmt: skip
    assert sum(n for _, n in review.FIXTURE_CONST) == 172
    assert review.BINDING_KINDS["const"]["bare"] is True  # the model needs no change


def _ties_hold(ties):
    """A tie of the rules card or the R-QS card: a claim fires as ruled and decides (disabling it moves
    a shape), or a cell has the value it names as ruled."""
    tables = {"SCOPE_KINDS": binding.SCOPE_KINDS, "BINDING_KINDS": binding.BINDING_KINDS,
              "ORDERS": binding.ORDERS, "REGIONS": binding.REGIONS}  # fmt: skip
    for tie in ties:
        kind, what = tie.split(":", 1)
        if kind == "claim":
            assert _fires(what), tie
            off = apply(Variant("off", "", disable=(what,)))
            assert any(judge(c, stage="ruled", model=off).verdicts != judge(c, stage="ruled").verdicts
                       for c in ALL), tie  # fmt: skip
        elif kind == "cell":
            cell, value = what.split("=")
            table, row, col = cell.split(".")
            assert str(binding.value_at(tables[table][row][col], "ruled")) == value, tie
        else:
            assert kind == "outside", tie


def test_the_const_ruling_is_the_models(pages):
    """"give const its usual meaning" (owner, 2026-12-11): the module-const card's numbers, re-derived.
    The module `let`'s shapes are refused today (measured) and are their `const` twins as ruled; the
    fixture positions are a scan of the sources (the constant / computed split is sharpyc's, by hand)."""
    from dataclasses import replace
    from pathlib import Path

    n = numbers(pages[0])
    lets = [c for c in ALL if c.module == "let"]
    seen = [SEEN[c.key()]["sharpy"] for c in lets]
    assert n["cl.shapes"] == len(lets) == 1935
    assert n["cl.today.refused"] == sum(o.startswith("refused:") for o in seen) == 1935
    assert (n["cl.today.first"], n["cl.today.checker"]) == (1085, 850)
    assert {o for o in seen if o != "refused:SPY0340"} == {"refused:SPY0621", "refused:SPY0623", "refused:SPY0225"}
    assert n["cl.ruled.same"] == 1935 and n["cl.ruled.runs"] == 791
    same = [c for c in lets if predict(judge(c, stage="ruled")) == predict(judge(replace(c, module="const"), stage="ruled"))]
    assert len(same) == 1935
    assert sum(review.STDLIB_SPLIT) == review.STDLIB_ALL["never"] == 112
    assert (n["cl.split.const"], n["cl.split.let"]) == review.STDLIB_SPLIT
    card = pages[0].split('id="decisions-module-const"', 1)[1].split("</section>", 1)[0]
    assert "differ in no property of the model (none)" in card
    assert review.RULING_CONST_WORDS in card and sum(chosen for _, chosen in review.CONST_OPTIONS) == 1
    repo = Path(review.REPO)
    for where, quote in review.CONST_DEFINITION:
        file, line = where.rsplit(":", 1)
        path = repo / file if file.startswith("src/") else repo / "docs/language_specification" / file
        assert quote in path.read_text().split("\n")[int(line) - 1], where
    # every `const` declaration of the fixtures and the conformance seeds, by position; none in the stdlib
    roots = ["src/Sharpy.Compiler.Tests/Integration/TestFixtures", "src/Sharpy.Compiler.Tests/Conformance"]
    found = {"module": 0, "class body": 0, "function body": 0}
    for root in roots:
        for f in sorted((repo / root).rglob("*.spy")):
            stack = []
            for line in f.read_text(encoding="utf-8").split("\n"):
                text = line.strip()
                if not text or text.startswith("#"):
                    continue
                indent = len(line) - len(line.lstrip())
                while stack and stack[-1][0] >= indent:
                    stack.pop()
                if re.match(r"const\s+\w+\s*(?::\s*[^=]+?)?\s*=\s*\S", text):  # not a parser-recovery stub
                    kinds = [k for _, k in stack]
                    found["module" if not kinds else "function body" if "def" in kinds else "class body"] += 1
                head = re.match(r"(async\s+)?(def|class|struct|interface|enum|union)\b", text)
                if text.endswith(":"):
                    stack.append((indent, "def" if head and head.group(2) == "def" else "class" if head else "block"))
    assert found == {pos: sum(v) for pos, v in review.FIXTURE_CONSTS.items()} == {
        "module": 109, "class body": 105, "function body": 11}
    assert not any(re.search(r"^\s*const\s", f.read_text(), re.M) for f in (repo / review.STDLIB_DIR).glob("*.spy"))
    assert sum(sum(v) for v in review.FIXTURE_CONSTS.values()) == n["cl.fix.total"] == 225


def test_the_class_body_ruling_is_the_models(pages):
    """A class-body `let` is an instance member (owner, 2026-12-12). The model has no shape it changes:
    no two shapes that differ only in the class body's member (a field, a `@static` field, a `const`)
    differ in verdict or output at either stage. The 20 computed class constants are the fixtures'
    lines, in the hosts the card counts."""
    from pathlib import Path

    n = numbers(pages[0])
    assert review.STATUS["decisions-module-const"].count("<b>Decided 2026-12-12: (b)</b>") == 1
    card = pages[0].split('id="decisions-module-const"', 1)[1].split("</section>", 1)[0]
    assert review.esc(review.CLASS_LET_WORDS) in card
    assert [i for i, (_, chosen) in enumerate(review.CLASS_OPTIONS) if chosen] == [1]
    assert "<b>instance</b>" in review.CLASS_OPTIONS[1][0]
    groups, differ = review.class_member_groups(ALL)
    assert (n["cb.groups"], n["cb.differ"]) == (groups, differ) == (933, 0)
    tests = Path(review.REPO) / "src/Sharpy.Compiler.Tests"
    assert len(review.CLASS_COMPUTED) == review.FIXTURE_CONSTS["class body"][1] == 20
    for file, line, decl, host in review.CLASS_COMPUTED:
        lines = (tests / file).read_text(encoding="utf-8").split("\n")
        text = lines[line - 1]
        assert text.strip() == decl, (file, line)
        indent = len(text) - len(text.lstrip())
        header = next(l for l in reversed(lines[: line - 1]) if l.strip() and len(l) - len(l.lstrip()) < indent)
        assert header.split()[0] == host, (file, line)
    for host in ("class", "struct", "interface"):
        assert n[f"cb.host.{host}"] == sum(row[3] == host for row in review.CLASS_COMPUTED)
    assert (n["cb.host.class"], n["cb.host.struct"], n["cb.host.interface"]) == (11, 1, 8)
    # the owner's four answers (2026-12-12), and the "exactly once" cases: ruled (owner: "accept"), each
    # with a reason, the rule and its basis beside them; the diagnostics (owner: "sure")
    for words, _ in review.CLASS_ANSWERS:
        assert f"<q>{review.esc(words)}</q>" in card, words
    assert len(review.CLASS_ANSWERS) == 4
    assert "<th>Ruled (2026-12-12)</th>" in card and "Proposed (not ruled)" not in card and "proposals" not in card
    assert f"<q>{review.esc(review.ONCE_WORDS)}</q>" in card and f"<q>{review.esc(review.CODES_WORDS)}</q>" in card
    assert review.inline_md(review.ONCE_RULE) in card and review.inline_md(review.ONCE_BASIS) in card
    assert len(review.CLASS_ONCE) == 18
    assert {p for _, _, _, p, _ in review.CLASS_ONCE} == {"accept", "refuse", "refuse (conservative)"}
    assert all(why for *_, why in review.CLASS_ONCE)
    codes = (Path(review.REPO) / "src/Sharpy.Compiler/Diagnostics/DiagnosticCodes.cs").read_text()
    assert len(review.CLASS_CODES) == 4 and f"<q>{review.esc(review.CODES_FOLD_WORDS)}</q>" in card
    assert "are left to the implementation plan: not an owner question." in card
    names = ("FinalFieldAssignmentOutsideConstructor", "UninitializedStructField", "UninitializedStructField", None)
    for (what, code), name in zip(review.CLASS_CODES, names, strict=True):
        assert f"<li>{what}: {code}</li>" in card
        if name:  # an existing code, still the one the name says
            assert re.search(rf"\b{name} = \"{code.split()[0]}\"", codes), code
        else:  # a new code: no number is invented here
            assert not re.search(r"SPY\d{4}", code)
    assert card.count("stays a <code>const</code> until #2383") == n["cb.host.interface"]
    # `@final` on a field: every use in the fixtures and the conformance seeds, none in the stdlib
    found = {}
    for root in ("Integration/TestFixtures", "Conformance"):
        for f in sorted((tests / root).rglob("*.spy")):
            if lines := review.final_fields(f.read_text(encoding="utf-8")):
                found[str(f.relative_to(tests))] = tuple(lines)
    assert found == dict(review.FINAL_FIELDS)
    stdlib = Path(review.REPO) / review.STDLIB_DIR
    assert not any(review.final_fields(f.read_text(encoding="utf-8")) for f in stdlib.glob("*.spy"))
    assert any("@final" in f.read_text(encoding="utf-8") for f in stdlib.glob("*.spy"))  # on classes
    assert (n["cb.final.fields"], n["cb.final.files"]) == (9, 6)


def test_the_rqs_amendment_is_the_models(pages):
    """R-QS amended (owner, 2026-12-11): each row's ties hold as ruled, and the derived columns of
    the header-name examples are what the rows and the model give. Row 5's exception (owner,
    2026-12-12): a comprehension's target is not reassignable at any stage."""
    assert len(review.RQS_ROWS) == 6
    for today, amended, ties, _ in review.RQS_ROWS:
        _ties_hold(ties)
    assert "cell:REGIONS.comp-target.rebindable=False" in review.RQS_ROWS[4][2]
    assert binding.REGIONS["comp-target"]["rebindable"] is False  # every stage, not only as ruled
    assert review.STATUS["decisions-rqs-amendment"].startswith("<b>Decided 2026-12-11</b>")
    assert review.RQS_COMP_WORDS in review.STATUS["decisions-rqs-amendment"]
    card = pages[0].split('id="decisions-rqs-amendment"', 1)[1].split("</section>", 1)[0]
    assert review.esc(review.RQS_COMP_WORDS) in card
    assert card.count("<tr><th scope=\"row\">") == 15
    for binder, region in review.RQS_BINDERS:
        _, reuse_today, _ = review.RQS_PROBES[("reuse", binder)]
        written, amended = review.rqs_derived("reassign", binder, region)
        python = review.RQS_PROBES[("reassign", binder)][2]
        assert amended == (review.COMPILE_ERROR if binder == "comp" else python)
        assert review.rqs_derived("reuse", binder, region)[1] == review.COMPILE_ERROR  # binder-reuses-local
        assert review.rqs_derived("var", binder, region) == (
            review.COMPILE_ERROR + " (no <code>var</code> binder)", reuse_today)
        assert review.RQS_PROBES[("var", binder)][1] == "refused:SPY0104"  # no `var` binder today


# ---- #1974's October rulings, audited, and the no-global experiment (2026-12-12; nothing ruled) ----
def test_the_1974_audit_is_the_models(ctx, pages):
    """The audit card: every B-row of #1974 (B1 to B12), the codemod and 2026-09-21 A, each with
    verdicts from the fixed list, the comments it cites, a "needs the owner" status; its counts are
    review.keywordless's; the rules card and the mental model say `let` or `var`, citing B1 and B11.
    `var` enters as a spelling of the `var` row: the row is rendered keywordless, so no shape spells
    `var` and no verdict can move."""
    page = pages[0]
    card = page.split('id="start-1974-audit"', 1)[1].split("</section>", 1)[0]
    assert '<p class="status"><b>Needs the owner.</b>' in card
    assert page.index('id="start-1974-audit"') < page.index('id="start-rulings"')
    rows = [r[0] for r in review.AUDIT_1974]
    assert rows == [f"B{i}" for i in range(1, 13)] + ["Codemod", "2026-09-21 A"]
    for row, src, says, later, model, verdicts in review.AUDIT_1974:
        assert src in review.AUDIT_SOURCES and says and later and model, row
        assert verdicts and set(verdicts) <= set(review.AUDIT_VERDICTS), row
    for cid in (6159692382, 6159729921, 6160760816, 5769046675):
        assert f"issuecomment-{cid}" in card
    open_rows = [r[0] for r in review.AUDIT_1974 if "open" in r[5]]
    assert open_rows == ["B11", "2026-09-21 A"]
    assert len(review.AUDIT_OPEN) == 4 and review.AUDIT_OPEN[0].startswith("Whether a keywordless")
    n = numbers(page)
    kw = review.keywordless(ctx.shapes)
    spelled = {c.key() for k in ("function", "module", "field") for c in kw[k]}
    runs = [c for c in kw["redeclares"] if predict(judge(c, stage="ruled")).startswith("runs:")]
    assert (n["au.spelled"], n["au.function"], n["au.module"], n["au.field"]) == (
        len(spelled), len(kw["function"]), len(kw["module"]), len(kw["field"])) == (7179, 5013, 2852, 748)  # fmt: skip
    assert (n["au.redeclares"], n["au.redeclares_run"]) == (len(kw["redeclares"]), len(runs)) == (3090, 1837)
    assert n["au.moved"] == 0 and n["au.shapes"] == len(ctx.shapes)
    assert not any(re.search(r"\bvar x\b", review.render(c)) for c in ctx.shapes)  # no shape spells `var`
    by_key = {c.key(): c for c in ctx.shapes}
    assert "    x: int = " in review.render(by_key["store @ module:none/def:var"])
    rule1, row1 = review.RULES[0][0], review.MENTAL_ROWS[0][7]
    for text in (rule1, row1):
        assert "<code>var</code>" in text and "B1" in text and "B11" in text and "open" in text, text
    assert "an annotated declaration, a parameter" not in rule1 + row1


def test_the_no_global_card_is_the_models(ctx, pages):
    """The no-global experiment's card (variants.NO_GLOBAL, judged at `ruled`): what moves, the
    Python residue, C#, the pairs that add a module variable (one silent class: the walrus on a new
    name), the enclosing-function twin as ruled, and the `global` lines it deprecates (rescanned)."""
    from pathlib import Path

    page = pages[0]
    card = page.split('id="start-no-global"', 1)[1].split("</section>", 1)[0]
    assert '<p class="status"><b>Not ruled; needs the owner.</b>' in card
    n = numbers(page)
    for name, label in (("no-global", "main"), ("no-global-binders-ignore-module", "sub")):
        cmp = compare(VARIANTS[name], "ruled", ctx.shapes)
        for kind in ("run->refuse", "refuse->run", "run->other", "refuse->other"):
            assert n[f"ng.{label}.{kind.replace('->', '_')}"] == cmp.count(kind)
    assert (n["ng.changed"], n["ng.main.run_refuse"], n["ng.main.refuse_run"], n["ng.main.run_other"],
            n["ng.main.refuse_other"]) == (656, 27, 224, 58, 347)  # fmt: skip
    assert (n["ng.sub.changed"], n["ng.sub.run_refuse"], n["ng.sub.refuse_run"]) == (638, 17, 254)
    assert (n["ng.resid.ruled"], n["ng.resid"], n["ng.resid.sub"]) == (739, 935, 959)
    assert (n["ng.resid.walrus"], n["ng.resid.store"], n["ng.resid.aug"], n["ng.resid.read"]) == (58, 42, 42, 54)
    assert n["ng.resid"] - n["ng.resid.ruled"] == 58 + 42 + 42 + 54  # nothing leaves the residue
    agree = csharp.variant_agreement(VARIANTS["no-global"], ctx.shapes, SEEN, "ruled")
    assert (n["ng.cs.changed"], n["ng.cs.toward"], n["ng.cs.away"]) == agree == (409, 132, 0)
    assert (n["ng.cs.sub.toward"], n["ng.cs.sub.away"], n["ng.cs.r2"]) == (162, 0, 120)
    assert (n["ng.cs.reads"], n["ng.cs.aug"]) == (90, 42) and 90 + 42 == n["ng.cs.toward"]
    model = apply(VARIANTS["no-global"])
    ruled = review.added_module_variable(ctx.shapes)
    pairs = review.added_module_variable(ctx.shapes, model)
    assert sum(len(v) for v in pairs.values()) == sum(len(v) for v in ruled.values()) == n["ng.pairs"] == 2698
    assert not any(k[0] in ("silent", "run->refuse") for k in ruled)  # as ruled, adding one breaks nothing
    assert (n["ng.pairs.ruled.silent"], n["ng.pairs.ruled.global"], n["ng.pairs.ruled.declared_reads"]) == (0, 130, 52)
    assert all(any(f.declared == "global" for f in c.frames) for c in ruled[("refuse->run", "read")])
    silent = {k: v for k, v in pairs.items() if k[0] == "silent"}
    assert list(silent) == [("silent", "walrus", "new", "module")] and n["ng.pairs.silent"] == 58
    for c in silent[("silent", "walrus", "new", "module")]:
        alone = review.replace(c, module="none")
        assert predict(judge(alone, stage="ruled")) == SEEN[alone.key()]["python"]  # a new local, as python
        assert predict(judge(c, stage="ruled")) == SEEN[c.key()]["python"]  # as ruled, unchanged by the module
        assert SEEN[c.key()]["sharpy"] == "refused:SPY0621"  # today: N6
    assert (n["ng.pairs.walrus_refused"], n["ng.pairs.stores"], n["ng.pairs.reads"]) == (17, 84, 192)
    enclosing = review.added_enclosing_variable(ctx.shapes)
    assert n["ng.enclosing.walrus"] == len(enclosing[("silent", "walrus", "new", "frame")]) == 46
    repo = Path(review.REPO)

    def scan(root: Path):
        files = [f for f in root.rglob("*.spy") if re.search(r"(?m)^\s*global\s", f.read_text(encoding="utf-8"))]
        lines = sum(len(re.findall(r"(?m)^\s*global\s", f.read_text(encoding="utf-8"))) for f in files)
        return files, lines

    std, std_lines = scan(repo / review.STDLIB_DIR)
    fix, fix_lines = scan(repo / "src/Sharpy.Compiler.Tests/Integration/TestFixtures")
    assert (n["ng.global.stdlib"], len(std)) == (std_lines, 2) == review.GLOBAL_LINES["stdlib"][:2]
    assert (n["ng.global.fixtures"], n["ng.global.fixture_files"]) == (fix_lines, len(fix)) == review.GLOBAL_LINES["fixtures"][:2]
    assert sum(f.with_suffix(".expected").exists() for f in fix) == 28
    assert sum(f.with_suffix(".error").exists() for f in fix) == 9
