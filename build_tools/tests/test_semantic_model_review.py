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

from build_tools.semantic_model import review
from build_tools.semantic_model.binding import STAGES, configs, facts, judge
from build_tools.semantic_model.experiment import compare
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.render import predict
from build_tools.semantic_model.ruletable import MAPPING
from build_tools.semantic_model.variants import VARIANTS, Variant

ALL = list(configs())
SEEN = load()["observations"]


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
        for row, data in review.BINDING_KINDS.items()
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
    assert all(re.fullmatch(r"(decisions|tables)-[a-z0-9-]+", i) for i in ids[0])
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
    ruled = {c.key(): predict(judge(c, stage="ruled")) for c in affected}

    def differs(c, o):
        python = SEEN[c.key()]["python"]
        return o != python and not python.startswith("raises:")

    assert n["rkx.affected"] == len(affected) == 92
    assert (n["rkx.running"], n["rkx.interim"]) == (len(running), len(interim))
    assert n["rkx.python_raises"] == sum(
        SEEN[c.key()]["python"].startswith("raises:") for c in affected
    )
    assert (n["rkx.a.refused"], n["rkx.a.runs"]) == (len(affected), 0)
    assert (n["rkx.b.refused"], n["rkx.b.runs"]) == (len(interim), len(running))
    assert n["rkx.b.wrong"] == sum(differs(c, SEEN[c.key()]["sharpy"]) for c in running)
    ran = [c for c in affected if runs(ruled[c.key()])]
    assert (n["rkx.c.refused"], n["rkx.c.runs"]) == (len(affected) - len(ran), len(ran))
    assert n["rkx.c.wrong"] == sum(differs(c, ruled[c.key()]) for c in ran)
    # 2: S2 and a case capture
    captures = [
        c
        for c in ALL
        if c.use == "read" and any(f.region == "match-capture" for f in c.frames)
    ]
    wrong = [
        c
        for c in captures
        if runs(SEEN[c.key()]["sharpy"])
        and SEEN[c.key()]["sharpy"] != SEEN[c.key()]["python"]
    ]
    capture = Variant("capture", "", regions={"match-capture": {"target": True}})
    assert (n["s2.captures"], n["s2.wrong"], n["s2.b.wrong"]) == (
        len(captures),
        len(wrong),
        len(wrong),
    )
    assert n["s2.a.moved"] == compare(capture, "ruled", ALL).changed
    # 3: the R-TI record
    undo = VARIANTS["parameters-stay-declarable"]
    assert n["rti.ruled"] == compare(undo, "ruled", ALL).changed == 281
    assert n["rti.today"] == compare(undo, "today", ALL).changed == 0
    # 4: the bound extensions
    mapping = json.loads(MAPPING.read_text())
    reads = [c for c in ALL if c.use == "read"]
    assert n["ext.class-member-below.shapes"] == sum(
        1
        for c in reads
        if c.frames[0].kind == "class" and c.frames[0].binding in ("static", "const")
    )
    assert n["ext.module-let-above.shapes"] == sum(
        1 for c in reads if c.module == "var"
    )
    for ext in ("class-member-below", "module-let-above"):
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
