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

from build_tools.semantic_model import csharp, review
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
    assert n["ext.module-let-above.shapes"] == sum(
        1 for c in reads if c.module == "var"
    )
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
    for what, snippet, seen in review.CONST_PROBES:  # ruling C: what `const` takes today
        assert measure_sharpy(snippet) == seen, what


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
    assert n["cs.twins"] == len(csharp.twins(ALL)) == 3194
    for stage in ("today", "ruled"):
        by = csharp.classes(ALL, SEEN, stage)
        for i, name in enumerate(csharp.CLASSES):
            assert n[f"cs.{stage}.{i}"] == len(by[name])
    for claim, (of, hit) in csharp.rule_matches(ALL, SEEN).items():
        assert (n[f"cs.match.{claim}.of"], n[f"cs.match.{claim}.hit"]) == (of, hit)
    assert (n["cs.with_py"], n["cs.alone"]) == (25, 54)
    assert (n["cs.alone_module"], n["cs.alone_comp"]) == (42, 12)
    assert n["cs.r2_away"] == csharp.variant_agreement(VARIANTS["module-reads-bare"], ALL, SEEN, "ruled")[1] == 120
    assert (n["cs.left"], n["cs.left_cs"], n["cs.left_apart"]) == (177, 96, 81)
    assert n["cs.ra_toward"] == csharp.variant_agreement(VARIANTS["nonlocal-required"], ALL, SEEN, "ruled")[2] == 96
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
    assert (n["r2.rkx_before"], n["r2.rkx_now"], n["r2.rkx_module"]) == (82, 193, 41)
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
        sum(SEEN[c.key()]["python"].startswith("raises:") for c in through)) == (558, 248, 155)  # fmt: skip
    assert n["ra.needs_let"] == 180
    assert (n["ra.old.changed"], n["ra.cs.changed"], n["ra.cs.away"], n["ra.cs.toward"]) == (556, 96, 96, 0)
    assert (n["ra.s2.changed"], n["ra.s2.run"], n["ra.s2.new"], n["ra.s2.other"]) == (738, 558, 111, 69)
    assert (n["ra.nl.running"], n["ra.nl.runs"], n["ra.nl.differs"]) == (154 + 56, 0, 1527)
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
    assert len(review.RULES) == 12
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
    assert (n["rl.today.runs"], n["rl.ruled.runs"]) == (5678, 4740)
    landed = compare(VARIANTS["pending-rulings-landed"], "today", ALL)
    assert n["rl.moved"] == landed.changed == 2641
    assert (n["rl.moved.run_refuse"], n["rl.moved.refuse_run"], n["rl.moved.refuse_other"]) == (1584, 646, 411)
    assert n["rl.left.today"] == 530
    assert (n["rl.left.ruled"], n["rl.left.block"], n["rl.left.through"], n["rl.left.other"]) == (639, 81, 558, 0)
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
    assert n["rl.c.nonlocal-required.refuse_run"] == 556  # ruling A lets 556 run
    assert n["rl.c.module-reads-bare.run_refuse"] == 170  # ruling 2 refuses 170 that run without it
    # dead as ruled: the interim rule's claim and resolution, `cannot-declare-crossing`, and the
    # 14 python_local cells; `crossing` keeps 6; three claims retire with `nonlocal`
    dead = review.dead_at_ruled(review.Context(ALL, SEEN, {}, {}, ""))
    assert dead["claims"] == ["cannot-declare-crossing", "interim-no-module-below"]
    assert dead["resolutions"] == ["read-module < interim-no-module-below"]
    assert dead["nonlocal"] == ["nonlocal-names-a-local", "nonlocal-not-nested", "nonlocal-bound-below"]
    assert (n["rl.dead.claims"], n["rl.dead.resolutions"], n["rl.dead.cells"]) == (2, 1, 14)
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
    assert spec == 12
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
