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
# A decision card is the record of its day (review.dated): its numbers count the shapes before open item
# 21's 72 (2026-12-13); the current cards (the rulings card, the three oracles, the tables) count ALL.
DATED = [c for c in ALL if c.key() not in review.REACH_KEYS]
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

    stake = [c for c in DATED if _past_later_enclosing(c)]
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

    # 32 of them are the module-`let` twins, which run since plan-892fe0
    assert n["rkx.affected"] == len(affected) == 104 + 32
    assert (n["rkx.running"], n["rkx.interim"]) == (len(running), len(interim))
    assert n["rkx.python_raises"] == sum(
        SEEN[c.key()]["python"].startswith("raises:") for c in affected
    )
    assert (n["rkx.a.refused"], n["rkx.a.runs"]) == (len(affected), 0)
    ran = [c for c in affected if runs(ruled[c.key()])]
    assert (n["rkx.c.refused"], n["rkx.c.runs"]) == (len(affected) - len(ran), len(ran))
    assert n["rkx.c.wrong"] == sum(differs(c, ruled[c.key()]) for c in ran)
    # (b) keeps the interim rule: it refuses the 24 interim shapes and runs the 112 that run today.
    # (Under ruling 2, superseded 2026-12-12, it had nothing left to refuse and was (c).)
    assert (n["rkx.b.refused"], n["rkx.b.runs"], n["rkx.b.wrong"]) == (24, 112, 106)
    assert (n["rkx.c.refused"], n["rkx.c.runs"], n["rkx.c.wrong"]) == (0, 136, 128)
    assert (len(interim), len(running)) == (24, 112)
    # What still differs once every ruling lands: test_what_still_differs_from_python_once_the_
    # rulings_land pins the same counts by class
    # (design B, 2026-12-13: a binder's fresh target leaves 120 reads after a binder, 108 of them
    # printing what they print today)
    assert (n["residue.today"], n["residue.kept"], n["residue.joined"]) == (530 + 100, 216, 39)  # 100 under a module `let`
    assert (n["residue.left"], n["residue.block"], n["residue.binder"]) == (255, 135, 120)
    # 2: the binders rulings (2026-12-11, 12 and 13) and their options; test_the_binders_ruling_and_its_
    # options pins the same counts from the variants
    assert n["s2.binders"] == 174 and n["s2.nested"] == 84
    assert (n["s2.1.refused"], n["s2.1.same"], n["s2.1.wrong"]) == (48, 18, 108)
    assert (n["s2.2.refused"], n["s2.2.same"], n["s2.2.wrong"]) == (156, 18, 0)
    assert (n["s2.3.refused"], n["s2.3.same"], n["s2.3.wrong"]) == (174, 0, 0)  # binders-no-reuse
    assert (n["s2.3b.refused"], n["s2.3b.same"], n["s2.3b.wrong"]) == (144, 6, 24)  # as decided 2026-12-11
    assert (n["s2.5.refused"], n["s2.5.same"], n["s2.5.wrong"]) == (132, 26, 16)  # binders-write, superseded
    assert (n["s2.6.refused"], n["s2.6.same"], n["s2.6.wrong"]) == (36, 18, 120)  # as ruled: design B
    assert "s2.4.refused" not in n  # `for var x`: no shape spells it
    assert (n["s2.module_left"], n["s2.module_same"]) == (24, 6)
    # 4: the bound extensions
    mapping = json.loads(MAPPING.read_text())
    reads = [c for c in DATED if c.use == "read"]
    assert n["ext.module-let.shapes"] == sum(1 for c in DATED if c.module == "let") == 1935
    assert n["ext.derived_rows"] == sum(e["category"] == "derived" for e in mapping.values())
    assert n["shapes"] == len(ALL)  # the glossary counts every shape


def test_a_cells_weight_is_its_flip(ctx, pages):
    """Every count on a table card is its flip's, and two are re-derived here from scratch."""
    n = numbers(pages[0])
    assert (
        n["tables-scope-class.closed.today"]
        == ctx.flips["SCOPE_KINDS.class.closed=False"]["today"].changed
    )
    flip = Variant("flip", "", scopes={"class": {"closed": False}})
    assert n["tables-scope-class.closed.today"] == compare(flip, "today", ALL).changed
    flip = Variant("flip", "", bindings={"let": {"rebindable": True}})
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


# The boolean cells whose flip moves no shape at either stage (experiment.sweep: no verdict, status or output
# changes), each with its reason. UNREAD: no judgement of any shape reads the cell (experiment.readers), so the
# shapes the frame grammar builds never reach the fact that would ask it for these rows. MASKED: a judgement
# reads it, and another claim gives the same answer either way. A row is uniform across its table, so these
# stay: each is still the row's answer, read by the bed's counter-variants or by shapes not yet built.
CLAUSE_WALRUSES = (  # the headers of #1974's `header` matrix beside `if`, `elif`, `while` and the plain statement
    "dict-spread-walrus dict-walrus except-walrus for-walrus generator-walrus guard-walrus lambda-walrus list-walrus "
    "match-expression-guard-walrus match-expression-walrus match-walrus set-walrus with-walrus"
)
INERT_UNREAD = {
    ("SCOPE_KINDS", "statements"): ("block class comp def lambda", "the frame grammar's (which nestings are shapes), never a judgement's"),
    ("SCOPE_KINDS", "declares"): ("block class comp", "read for the use's own function (Facts.fn_declares), a def or a lambda"),
    ("SCOPE_KINDS", "late"): ("block class comp", "read for the use's own function (Facts.late), a def or a lambda"),
    ("SCOPE_KINDS", "hides"): ("class def lambda", "read for a region's holder (Facts.region_seen), a block or a comprehension"),
    ("SCOPE_KINDS", "closed"): ("block comp lambda", "read for a frame that binds `x` (Facts.outer, facts()); the frame grammar binds it in a def or a class body only, a block's, a comprehension's or a lambda's binding being a region's"),
    ("SCOPE_KINDS", "ordered"): ("block class comp lambda", "read for an enclosing def's binding (Facts.visible_at); a class body's is a member (closed), and the others bind no `x` in a frame"),
    ("BINDING_KINDS", "bare"): ("field let param static", "read for the module's binding (a var, const, module_let, def or class: a module `let` is the module_let row)"),
    ("BINDING_KINDS", "variable"): ("field static", "read for the use's own, enclosing or module binding; a field or a static is a class member, which no bare name reaches"),
    ("BINDING_KINDS", "declarable"): ("class def field static", "read for an outer binding once it is a variable (a def or a class is not), never for a member"),
    ("BINDING_KINDS", "rebindable"): ("class def field static", "read for a binding once it is a variable (a def or a class is not), never for a member"),
    ("REGIONS", "certain"): ("and-walrus comp-target elif-walrus else except except-as finally for for-target if if-walrus match "
                             "match-capture or-walrus stmt-walrus stmt-walrus-var try while while-walrus with with-as " + CLAUSE_WALRUSES,
                             "read after a construct whose binding is seen there (Facts.region_certain); a block's or a "
                             "comprehension's is hidden there (its holder hides), and a walrus header's is WALRUS_SITES's cell"),
    ("REGIONS", "unbinds"): ("comp-target else except except-as finally for for-target if match match-capture stmt-walrus "
                             "stmt-walrus-var try while with with-as dict-spread-walrus dict-walrus except-walrus "
                             "generator-walrus guard-walrus lambda-walrus list-walrus match-expression-guard-walrus "
                             "set-walrus with-walrus",
                             "read after a construct whose holder does not hide it (Facts.region_seen); a plain statement's "
                             "walrus is seen at the next statement, never after"),
    ("REGIONS", "target"): ("and-walrus comp-walrus elif-walrus or-walrus stmt-walrus stmt-walrus-var " + CLAUSE_WALRUSES,
                            "read by Facts.body_binder at a use in a construct's body, which only a binder's shapes have (the "
                            "other readers, binder_reuses_* and binder_written, are the counter-variants')"),
    ("REGIONS", "rebindable"): ("and-walrus@ruled and-walrus@today comp-walrus@ruled comp-walrus@today elif-walrus@ruled "
                                "elif-walrus@today else except finally for if match or-walrus@ruled or-walrus@today try while with "
                                + " ".join(f"{r}@{s}" for r in CLAUSE_WALRUSES.split() for s in STAGES),
                                "read for a store to the region's binding where it is in scope (binder-body-store, "
                                "walrus-name-store); no shape stores to a block's declaration in its body, to a "
                                "comprehension walrus's name, or to an `and`/`or`/`elif` header's name where it is seen"),
}  # fmt: skip
INERT_MASKED = {
    "BINDING_KINDS.const.rebindable=True": "declaration-over-fixed stops on 256 declarations over a const; the claims left still give SPY0225 and SPY0623",
    "BINDING_KINDS.module_let.rebindable=True": "the same 256 over a module `let`",
    "REGIONS.comp-walrus.unbinds=True": "read-region-unready stops on 3 reads after a comprehension walrus; read-unbound still refuses each SPY0200",
    "SCOPE_KINDS.def.declares=False": "cannot-declare-crossing fires on 1,166 more shapes today (48 ruled), each also refused SPY0621 by crossing",
    "SCOPE_KINDS.lambda.declares=True": "cannot-declare-crossing stops on 90 shapes today (1 ruled), each still refused SPY0621 by crossing",
    **{f"REGIONS.{r}.python_local=False": "read by Facts.comp_binder on 1 to 4 reads today; no claim fires differently"
       for r in ("and-walrus", "comp-walrus", "elif-walrus", "if-walrus", "or-walrus", "stmt-walrus", "stmt-walrus-var",
                 "while-walrus", *(r for r in CLAUSE_WALRUSES.split() if r != "lambda-walrus"))},
    "REGIONS.lambda-walrus.python_local=True": "read by Facts.comp_binder, as the rows above: no claim fires differently",
    **{f"REGIONS.{r}.target=True": "read on 4 reads per stage under `global x` past a block's declaration; "
       "binding-under-declaration refuses each SPY0623 either way, and no claim fires differently"
       for r in ("if", "else", "while", "for", "try", "except", "finally", "match", "with")},
    **{f"REGIONS.{r}.target=True": "read by Facts.body_binder at a store in the header's body; as a binder's, "
       "binder-body-store gives the row's fixed_code, SPY0225 as ruled, as walrus-name-store does, and today both write it"
       for r in ("if-walrus", "while-walrus")},
}  # fmt: skip


def test_every_cell_moves_a_shape_or_says_why(ctx):
    """The cells a flip moves nothing for are exactly INERT_UNREAD's and INERT_MASKED's, each with its reason: every
    other boolean cell's flip moves at least one shape at a stage, so a mutated one turns the gate red. An UNREAD
    cell is read by no judgement (experiment.readers), a MASKED one by some."""
    from build_tools.semantic_model.experiment import flipped_cell, flips, readers

    reach = readers(ctx.shapes)
    by_name = {v.name: v for v in flips()}
    inert = {name for name, by in ctx.flips.items() if all(c.changed == 0 for c in by.values())}
    unread = set()
    for (table, col), (rows, why) in INERT_UNREAD.items():
        assert why
        for row in rows.split():
            stage = f"@{row.split('@')[1]}" if "@" in row else ""
            row = row.split("@")[0]
            value = binding.value_at(getattr(binding, table)[row][col], stage[1:] or "today")
            unread.add(f"{table}.{row}.{col}{stage}={not value}")
    assert unread.isdisjoint(INERT_MASKED) and all(INERT_MASKED.values())
    assert inert == unread | set(INERT_MASKED)
    for name in inert:
        read = any(reach.get((s, flipped_cell(by_name[name]))) for s in STAGES)
        assert read == (name in INERT_MASKED), name
    assert (len(ctx.flips), len(unread), len(INERT_MASKED)) == (269, 157, 37)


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


def _mismatches(checks):
    """Run (what, measure, program, expected) checks four at a time (each a sharpyc or python process);
    the (what, expected, measured) of every one that differs."""
    from concurrent.futures import ThreadPoolExecutor

    with ThreadPoolExecutor(4) as pool:
        seen = list(pool.map(lambda check: check[1](check[2]), checks))
    return [(what, expected, got) for (what, _, _, expected), got in zip(checks, seen) if got != expected]


@pytest.mark.semantic_live
def test_the_glossary_examples_are_measured():
    """The hand measurements on the page are what this compiler and python do. Skips without a
    built compiler, like test_the_cache_is_what_this_compiler_does."""
    from build_tools.ruling_evidence import EvidenceError, measure_python, sharpyc_path
    from build_tools.semantic_model.measure import measure_sharpy_stable as measure_sharpy

    try:
        sharpyc_path()
    except (EvidenceError, OSError, FileNotFoundError) as exc:
        pytest.skip(f"no built compiler: {exc}")
    checks = []  # (what, measure, program, expected), run four at a time
    programs = list(review.GLOSSARY_EXAMPLES.values()) + [review.BLOCKS_EXAMPLE, review.BLOCKS_AFTER]
    for snippet, sharpy, python in programs:
        if not sharpy:
            continue
        checks.append((snippet, measure_sharpy, snippet, sharpy))
        if python != "-":
            checks.append((snippet, measure_python, snippet + "main()\n", python))
    checks.append(("MODULE_LET", measure_sharpy, review.MODULE_LET, review.MODULE_LET_SEEN))
    for what, snippet, seen in review.CONST_PROBES + review.LET_PROBES + review.VAR_PROBES:  # and #1974's `var`
        checks.append((what, measure_sharpy, snippet, seen))
    for _, what, snippet, seen in review.CLASS_PROBES:  # the class-body `let` (2026-12-12)
        checks.append((what, measure_sharpy, snippet, seen))
    for what, snippet, seen, _, _ in review.CLASS_ONCE:  # "exactly once": today's `@final`
        checks.append((what, measure_sharpy, snippet, seen))
    for what, snippet, seen in review.CLASS_FLOW:
        checks.append((what, measure_sharpy, snippet, seen))
    for (program, binder), (snippet, sharpy, python) in review.RQS_PROBES.items():  # R-QS amended
        checks.append(((program, binder), measure_sharpy, snippet, sharpy))
        if python != "-":
            checks.append(((program, binder), measure_python, snippet + "main()\n", python))
    for where, body, bare, python, let, var in review.KW_WALRUS:  # the keyword walrus forms (2026-12-12)
        program = review.kw_walrus_program(body, "bare")
        twin = program.replace(" -> None", "").replace(": () -> int", "") + "main()\n"
        checks += [(where, measure_sharpy, program, bare), (where, measure_python, twin, python),
                   (where, measure_sharpy, review.kw_walrus_program(body, "let"), let),
                   (where, measure_sharpy, review.kw_walrus_program(body, "var"), var)]  # fmt: skip
    assert len(checks) > 100 and _mismatches(checks) == []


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
    # 673 under a module `let` (2026-12-11), and open item 21's 35 (2026-12-13: the reads)
    assert n["cs.twins"] == len(csharp.twins(ALL)) == 3194 + 673 + 35
    for stage in ("today", "ruled"):
        by = csharp.classes(ALL, SEEN, stage)
        for i, name in enumerate(csharp.CLASSES):
            assert n[f"cs.{stage}.{i}"] == len(by[name])
    for claim, (of, hit) in csharp.rule_matches(ALL, SEEN).items():
        assert (n[f"cs.match.{claim}.of"], n[f"cs.match.{claim}.hit"]) == (of, hit)
    ruled = csharp.classes(ALL, SEEN, "ruled")
    method = [c for c in ruled[csharp.WITH_PY] if c.frames[0].kind == "class"]
    # 75 method reads and 25 more under a module `let` (2026-12-11); design B (2026-12-13) leaves no
    # binder that writes, so every Sharpy = Python != C# twin is a method read
    assert (n["cs.with_py"], n["cs.with_py.method"]) == (len(ruled[csharp.WITH_PY]), len(method)) == (100, 75 + 25)
    assert "cs.with_py.binder" not in n and "cs.alone_comp" not in n
    assert n["cs.alone"] == len(ruled[csharp.ALONE]) == 0  # no comprehension target is refused for a reuse
    kept = csharp.variant_agreement(VARIANTS["global-kept-b"], ALL, SEEN, "ruled")
    # read backwards: as ruled against it; open item 21 adds 5 toward (a binder in a nested def under a
    # module variable reads it, where ruling 2 refused the read)
    assert (n["cs.ng_toward"], n["cs.ng_away"]) == (kept[2], kept[1]) == (167 + 5, 16)
    # design B against the superseded binders-write (C), read backwards: 46 toward C#, 62 away, and open
    # item 21's 30 (26 toward, 2 away)
    dc = csharp.variant_agreement(VARIANTS["binders-write"], ALL, SEEN, "ruled")
    assert (n["cs.dc_changed"], n["cs.dc_toward"], n["cs.dc_away"]) == (dc[0], dc[2], dc[1]) == (143 + 30, 46 + 26, 62 + 2)
    # with 28 write-through twins under a module `let` (2026-12-11) and 42 module writes (no-global);
    # 92 of the apart are reads after a binder whose fresh target reuses a local (C#: CS0136); open item 21
    # adds 24 reads after a binder (20 with C#, 4 over a `let`, CS0136)
    assert (n["cs.left"], n["cs.left_cs"], n["cs.left_apart"], n["cs.binders_apart"]) == (
        421 + 24, 248 + 20, 173 + 4, 92 + 4)
    assert n["cs.ra_toward"] == csharp.variant_agreement(VARIANTS["nonlocal-required"], ALL, SEEN, "ruled")[2] == 96 + 28
    reasons = sorted(v for k, v in n.items() if k.startswith("cs.no_twin."))
    assert sum(reasons) == len(ALL) - n["cs.twins"]


def test_the_rulings_of_2026_12_11_are_the_models(pages):
    """Ruling 1 (a block declaration shadows), ruling 2 (`global x` for reads too; superseded
    2026-12-12 by no-global, its card a record), ruling B (the nested write; subsumed) and ruling A
    (`nonlocal` retired with Stage 2): their cards' numbers, re-derived here from the variants and the
    cache where they are not pinned elsewhere (test_semantic_model_variants)."""
    n = numbers(pages[0])
    # ruling 1: today's behaviour; as ruled 135 block reads differ from python, 81 shadowing a local
    # (C# refuses each, CS0136) and 54 a module variable (C# prints Sharpy's value: a static field)
    assert n["blk.changed"] == 0
    assert (n["blk.left"], n["blk.local"], n["blk.module"]) == (135, 81, 54)
    assert (n["blk.twins"], n["blk.cs0136"], n["blk.cs_same"]) == (135, 81, 54)
    # ruling 2, as decided: its model (`global-kept`) against the same model reading the module bare
    # (`module-writes-need-global`)
    kept, bare = apply(VARIANTS["global-kept"]), apply(VARIANTS["module-writes-need-global"])
    after = {c.key(): predict(judge(c, stage="ruled", model=kept)) for c in DATED}
    before = {c.key(): predict(judge(c, stage="ruled", model=bare)) for c in DATED}
    moved = [c for c in DATED if after[c.key()] != before[c.key()]]
    refused = [c for c in moved if before[c.key()].startswith("runs:") and not after[c.key()].startswith("runs:")]
    ran = [c for c in refused if SEEN[c.key()]["sharpy"].startswith("runs:")]
    assert (n["r2.changed"], n["r2.refused"], n["r2.ran"]) == (len(moved), len(refused), len(ran)) == (683, 170, 131)
    assert n["r2.ran_py"] == sum(SEEN[c.key()]["sharpy"] == SEEN[c.key()]["python"] for c in ran) == 92
    assert (n["r2.new"], n["r2.new_py"], n["r2.methods"]) == (75, 75, 60)  # walruses: a bare store needs `let`
    assert (n["r2.binders"], n["r2.binders.other"], n["r2.binders.same"]) == (30, 24, 6)
    # R-KX's module half: 41 over a module `const`, and their 41 twins over a module `let` (2026-12-11)
    assert (n["r2.rkx_before"], n["r2.rkx_now"], n["r2.rkx_module"]) == (82, 261, 82)
    assert n["r2.nested_seen"] == 50
    assert (n["r2.cs.changed"], n["r2.cs.away"], n["r2.cs.toward"]) == (409, 120, 0)
    assert (n["r2.table.shapes"], n["r2.table.rows"]) == (28, 6)
    # the workaround, re-derived: `global x` added to the innermost def of each refused read that
    # runs today is itself a measured shape
    work = [review._workaround(c).key() for c in ran]
    assert all(w in SEEN for w in work)
    ok = [w for w in work if SEEN[w]["sharpy"].startswith("runs:") and SEEN[w]["sharpy"] == SEEN[w]["python"]]
    assert (n["r2.work.ok"], n["r2.work.blocked"], n["r2.work.block"]) == (len(ok), len(work) - len(ok), 18) == (101, 30, 18)
    assert {SEEN[w]["sharpy"] for w in work if w not in ok} == {"refused:SPY0623"}
    # ruling B: (c) chosen and subsumed by no-global; (b) the rejected what-if left
    assert n["nw.b.changed"] == compare(VARIANTS["nonlocal-reaches-declared-global"], "ruled", DATED).changed == 1
    assert "nw.a.changed" not in n
    measured = {u: SEEN[f"{u} @ module:var/def+global/def"] for u in review.NESTED_WRITE}
    assert measured["store"]["sharpy"] == measured["aug"]["sharpy"] == "refused:SPY0621"
    assert measured["global"]["sharpy"] == measured["global"]["python"] == "runs:site 1\nmod 1\n"
    assert (measured["nonlocal"]["sharpy"], measured["nonlocal"]["python"]) == ("refused:SPY0623", "refused:SyntaxError")
    card = pages[0].split('id="decisions-nested-global-write"', 1)[1].split("</section>", 1)[0]
    # one program, one answer: the bare store as ruled prints what `global x` prints today, as ruled and in python
    assert card.count("<code>site 1 · mod 1</code>") == 4
    # ruling A, with no-global's module writes beside it (Stage 2 undoes both)
    through = [c for c in DATED if "bare-store-writes-through" in {cl.id for cl, _ in judge(c, stage="ruled").fired}]
    assert (n["ra.through"], n["ra.walrus"], n["ra.raises"]) == (
        len(through), sum(c.use == "walrus" for c in through),
        sum(SEEN[c.key()]["python"].startswith("raises:") for c in through)) == (
        558 + 100, 248 + 44, 155 + 28)  # with the 100 twins under a module `let` (2026-12-11)  # fmt: skip
    # 92 stores and, since design B (a bare `:=` is a store position), 124 walruses
    assert n["ra.needs_let"] == 92 + 124
    assert (n["ra.old.changed"], n["ra.cs.changed"], n["ra.cs.away"], n["ra.cs.toward"]) == (
        556 + 100, 96 + 28, 96 + 28, 0)  # with the module-`let` twins (2026-12-11)  # fmt: skip
    unstaged = compare(VARIANTS["stage2-not-landed"], "ruled", DATED)
    assert (n["ra.s2.changed"], n["ra.s2.run"], n["ra.s2.new"], n["ra.s2.other"]) == (
        unstaged.changed, unstaged.count("run->refuse"), unstaged.count("refuse->run"), unstaged.count("refuse->other")
    ) == (1027 + 100, 700 + 100, 56 + 76, 195)  # with the module-`let` twins; design B's 76 walruses
    assert (n["ra.nl.running"], n["ra.nl.runs"], n["ra.nl.differs"]) == (154 + 56 + 42, 0, 1527 + 259)
    assert (n["ra.gl.runs"], n["ra.gl.reads"]) == (88, 0)  # no-global: `global x` decides no read
    assert n["ra.crossing"] == 49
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
    assert len(review.RULES) == 13  # design B (2026-12-13): one rule for declaring positions
    # B's one exception (a walrus onto a comprehension's target) dropped 2026-12-13: the target is
    # var-like as ruled, carried by REGIONS like every binder
    assert review.RULE_EXCEPTIONS == ()
    assert "cell:REGIONS.comp-target.rebindable=True" in dict(review.RULES)[review.RULES[10][0]]
    for text, ties in review.RULES:
        assert ties, text
        for tie in ties:
            kind, what = tie.split(":", 1)
            if kind == "claim":
                assert what in ids, tie
                fired = _fires(what)
                assert fired, tie
                off = apply(Variant("off", "", disable=(what,)))
                assert any(judge(c, stage="ruled", model=off).verdicts != judge(c, stage="ruled").verdicts
                           for c in [*fired, *ALL]), tie  # where it fires first: `any` stops at the first  # fmt: skip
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
    # the 1,935 shapes under a module `let` (2026-12-11) give their `const` twins' answers; a store to a
    # function's own `let` is refused; both since plan-892fe0. Open item 21's 95 (2026-12-13) run 77 today
    # and 69 as ruled (5 of them over a module `let`) and move 15
    # (test_open_item_21_against_python_and_csharp)
    assert (n["rl.today.runs"], n["rl.ruled.runs"]) == (5494 + 77, 5009 + 791 + 69)
    landed = compare(VARIANTS["pending-rulings-landed"], "today", ALL)
    assert n["rl.moved"] == landed.changed == 1518 + 200 + 15
    assert (n["rl.moved.run_refuse"], n["rl.moved.refuse_run"], n["rl.moved.refuse_other"]) == (
        landed.count("run->refuse"), landed.count("refuse->run"), landed.count("refuse->other")
    ) == (446 + 100 + 10, 752 + 100 + 2, 320 + 3)  # fmt: skip
    # design B: no shape runs with another output than today's (the binders shadow as today's do)
    assert landed.count("run->other") == 0 and "rl.moved.run_other" not in n
    assert n["rl.left.today"] == 530 + 104 + 27  # a module `let`'s twins and open item 21's 27 (test_a_program_that_runs_prints_what_python_prints)
    # test_what_still_differs_from_python_once_the_rulings_land's classes, with the 100 write-through
    # twins over a module `let`: 658 writes through, 142 to the module (no-global), 135 block reads, 120
    # reads after a binder whose fresh target shadows (design B); and open item 21's 32 (24 such reads, 6
    # stores in a binder's body, 2 walruses onto a comprehension's target python refuses)
    assert (n["rl.left.ruled"], n["rl.left.block"], n["rl.left.through"], n["rl.left.module"], n["rl.left.binder"],
            n["rl.left.other"]) == (1055 + 32, 135, 658, 142, 120 + 24, 8)  # fmt: skip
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
    assert n["rl.c.global-kept-b.refuse_run"] == 333 + 5  # no-global lets 333 run that ruling 2 refused, and 5 of item 21
    # open item 21: each ruling it exercises decides shapes (test_open_item_21_each_ruling_decides_shapes)
    assert {name: n[f"rl.c.{name}.changed"] for name in ("binders-not-landed", "comp-target-exception-kept",
                                                         "walrus-scope-enclosing-block")} == {
        "binders-not-landed": 2, "comp-target-exception-kept": 2, "walrus-scope-enclosing-block": 7}
    assert n["rl.c.binders-write.run_refuse"] == 76  # design B refuses the 76 running new-name walruses
    # dead as ruled: the interim rule's claim and resolution; `new-local` with its resolution (design
    # B: a bare walrus never declares, so no shape makes a new local); and 14 cells, the whole REGIONS
    # `python_local` column, which only the counter-variant `binders-write` reads (which binder
    # writes). `crossing` keeps 49 (no-global's stores past a later enclosing binding among them) and
    # `cannot-declare-crossing` fires again; three claims retire with `nonlocal`
    dead = review.dead_at_ruled(review.Context(ALL, SEEN, {}, {}, ""))
    assert dead["claims"] == ["new-local", "interim-no-module-below"]
    assert dead["resolutions"] == ["new-local < member-not-bare", "read-module < interim-no-module-below",
        "new-local < binder-body-store", "new-local < walrus-name-store"]  # open item 21: no new local as ruled
    dead_cells = pages[0].split("rl.dead.cells", 1)[1].split("</p>", 1)[0]
    # every region's but the comprehension walrus's, which decides nothing today either
    assert sorted(re.findall(r"REGIONS\.([\w-]+)\.python_local=", dead_cells)) == sorted(
        r for r in binding.REGIONS if r != "comp-walrus" and r not in binding.WALRUS_HEADERS)
    # and the `unbinds` of a walrus header whose name is the function's today: flipped, it hides the name after
    # the statement today, which the construct scope does as ruled (a plain statement has no after)
    assert sorted(re.findall(r"REGIONS\.([\w-]+)\.unbinds=", dead_cells)) == sorted(
        r for r in binding.WALRUS_HEADERS
        if not r.startswith("stmt-") and binding.value_at(binding.REGIONS[r]["holder"], "today") == "")
    assert dead["nonlocal"] == ["nonlocal-names-a-local", "nonlocal-not-nested", "nonlocal-bound-below"]
    assert (n["rl.dead.claims"], n["rl.dead.resolutions"], n["rl.dead.cells"]) == (2, 2 + 2, 14 + 8)
    assert n["rl.crossing"] == len(_fires("crossing")) == 49
    assert all(any(f.binding == "var_after" for f in c.frames) for c in _fires("crossing"))  # past a later binding
    assert all(predict(judge(c, stage="ruled")) == "refused:SPY0621" for c in _fires("crossing"))


def test_an_observation_says_what_happened():
    """Every kind of observation reads as words on the page, a compiler crash and an unmeasured program
    included."""
    assert review.observation("crashes:SPY0908") == "crashes the compiler (SPY0908)"
    assert review.observation("unmeasured:no built compiler").startswith("not measured (")
    assert review.observation("refused:SPY0200") == "refuses it (SPY0200)"


def _cited_line_holds(file: str, quote: str) -> str:
    """The `file:line` the page shows for a quote, checked: the quote is in the file, and that line is
    where it starts (its first line is on it)."""
    shown = review.cite(file, quote)
    line = int(shown.rsplit(":", 1)[1])
    lines = review.cited_path(file).read_text(encoding="utf-8").split("\n")
    assert quote.split("\n")[0] in lines[line - 1], (shown, quote)
    return shown


def test_the_work_list_cites_what_is_there(pages):
    """Each work item is in a named group, tagged now or Stage 2; a spec reference's quote is in the
    chapter and the page shows the line it starts on, and a ruling's id is a row of rulings.yaml."""
    from pathlib import Path

    repo = Path(review.REPO)
    rulings = (repo / "docs/process/rulings/rulings.yaml").read_text()
    assert {w[0] for w in review.WORK} == set(review.WORK_GROUPS)
    assert {w[1] for w in review.WORK} == {review.NOW, review.STAGE2}
    spec = 0
    for group, when, what, ref in review.WORK:
        if "|" in ref:  # the page's pointer is the line the quote starts on, wherever it now is
            file, quote = ref.split("|", 1)
            assert ":" not in file, ref  # no stored line number to go stale
            assert f'<span class="src">{_cited_line_holds(file, quote)}</span>' in pages[0], ref
            spec += 1
        elif ref.startswith("R-"):
            assert f"\n- id: {ref}\n" in rulings, ref
        elif ref.startswith("docs/"):
            file, _ = ref.rsplit(":", 1)
            assert "P21c" in (repo / file).read_text()
    # no-global, binders write and the retired keywordless form added six (2026-12-12); design B three
    # (2026-12-13: the walrus's scoping, the comprehension walrus, N5's S2 sentence); the scope rulings
    # three (2026-12-13: the walrus's lifetime, and the iteration-variable rebinding in both chapters)
    assert spec == 28
    assert all(any(w[0] == g for w in review.WORK) for g in review.WORK_GROUPS)
    # open item 21's compiler finding is cited where it was filed (#2858), as the shapes that pin it are
    crash = [w for w in review.WORK if w[3] == "#2858"]
    assert len(crash) == 1 and "SPY0908" in crash[0][2] and "with" in crash[0][2]


def test_ruling_c_is_the_stdlib():
    """Ruling C's card against the stdlib sources: each of the 16 is declared at module level with the
    initializer the card shows, and is written under `global x` exactly where the card says; the
    whole-stdlib counts are a scan of the same files."""
    from build_tools.semantic_model.corpus_scan import snapshot

    snap = snapshot()  # the stdlib as scanned (corpus_scan.CORPUS_AT): a dated record no later edit moves
    for file, name, init, written, probe in review.STDLIB_READ_BARE:
        lines = snap.text(f"{review.STDLIB_DIR}/{file}").split("\n")
        assert any(re.fullmatch(rf"{re.escape(name)}\s*:\s*[^=]+?\s*=\s*{re.escape(init)}\s*", l) for l in lines), name
        globals_ = [i for i, l in enumerate(lines, 1) if re.match(rf"\s+global\b.*\b{re.escape(name)}\b", l)]
        assert globals_ == ([written] if written else []), (file, name)
        assert (probe is None) == bool(written)
    decl = re.compile(r"^(?!const\b|let\b|var\b|def\b|class\b)([A-Za-z_]\w*)\s*:\s*[^=]+?=")
    files = [f for f in snap.files(review.STDLIB_DIR) if "/" not in f[len(review.STDLIB_DIR) + 1 :]]
    name = lambda f: f.rsplit("/", 1)[1]  # noqa: E731
    found = {(name(f), m[1]) for f in files for l in snap.text(f).split("\n") if (m := decl.match(l))}
    written = {(f, n) for f, n in found
               if re.search(rf"^\s+global\b.*\b{re.escape(n)}\b", snap.text(f"{review.STDLIB_DIR}/{f}"), re.M)}  # fmt: skip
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
            fired = _fires(what)
            assert fired, tie
            off = apply(Variant("off", "", disable=(what,)))
            assert any(judge(c, stage="ruled", model=off).verdicts != judge(c, stage="ruled").verdicts
                       for c in [*fired, *ALL]), tie  # fmt: skip
        elif kind == "cell":
            cell, value = what.split("=")
            table, row, col = cell.split(".")
            assert str(binding.value_at(tables[table][row][col], "ruled")) == value, tie
        else:
            assert kind == "outside", tie


def test_the_const_ruling_is_the_models(pages):
    """"give const its usual meaning" (owner, 2026-12-11): the module-const card's numbers, re-derived.
    The module `let`'s shapes are their `const` twins, in the compiler and as ruled; the
    fixture positions are a scan of the sources (the constant / computed split is sharpyc's, by hand)."""
    from dataclasses import replace
    from pathlib import Path

    n = numbers(pages[0])
    lets = [c for c in DATED if c.module == "let"]
    seen = [SEEN[c.key()]["sharpy"] for c in lets]
    assert n["cl.shapes"] == len(lets) == 1935
    assert n["cl.today.same"] == 1935
    assert n["cl.today.runs"] == sum(o.startswith("runs:") for o in seen)
    assert n["cl.ruled.same"] == 1935 and n["cl.ruled.runs"] == 791
    same = [c for c in lets if predict(judge(c, stage="ruled")) == predict(judge(replace(c, module="const"), stage="ruled"))]
    assert len(same) == 1935
    assert sum(review.STDLIB_SPLIT) == review.STDLIB_ALL["never"] == 112
    assert (n["cl.split.const"], n["cl.split.let"]) == review.STDLIB_SPLIT
    card = pages[0].split('id="decisions-module-const"', 1)[1].split("</section>", 1)[0]
    assert "differ in no property of the model (none)" in card
    assert review.RULING_CONST_WORDS in card and sum(chosen for _, chosen in review.CONST_OPTIONS) == 1
    from build_tools.semantic_model.corpus_scan import snapshot

    for file, quote in review.CONST_DEFINITION:  # the page shows the line the quote starts on
        assert f"<code>{_cited_line_holds(file, quote)}</code>" in card, file
    # every `const` declaration of the fixtures and the conformance seeds, by position; none in the stdlib:
    # the corpus as scanned (corpus_scan.CORPUS_AT), so a later fixture moves no count
    snap = snapshot()
    roots = ["src/Sharpy.Compiler.Tests/Integration/TestFixtures", "src/Sharpy.Compiler.Tests/Conformance"]
    found = {"module": 0, "class body": 0, "function body": 0}
    for root in roots:
        for f in snap.files(root):
            stack = []
            for line in snap.text(f).split("\n"):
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
    assert not any(re.search(r"^\s*const\s", snap.text(f), re.M) for f in snap.files(review.STDLIB_DIR))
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
    from build_tools.semantic_model.corpus_scan import snapshot

    snap = snapshot()  # the fixtures as scanned (corpus_scan.CORPUS_AT)
    tests = "src/Sharpy.Compiler.Tests"
    assert len(review.CLASS_COMPUTED) == review.FIXTURE_CONSTS["class body"][1] == 20
    for file, line, decl, host in review.CLASS_COMPUTED:
        lines = snap.text(f"{tests}/{file}").split("\n")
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
        for f in snap.files(f"{tests}/{root}"):
            if lines := review.final_fields(snap.text(f)):
                found[f[len(tests) + 1 :]] = tuple(lines)
    assert found == dict(review.FINAL_FIELDS)
    stdlib = [f for f in snap.files(review.STDLIB_DIR) if "/" not in f[len(review.STDLIB_DIR) + 1 :]]
    assert not any(review.final_fields(snap.text(f)) for f in stdlib)
    assert any("@final" in snap.text(f) for f in stdlib)  # on classes
    assert (n["cb.final.fields"], n["cb.final.files"]) == (9, 6)


def test_the_rqs_amendment_is_the_models(pages):
    """R-QS amended (owner, 2026-12-11): each row's ties hold as ruled, and the derived columns of
    the header-name examples are what the rows and the model give. Row 5's exception (owner,
    2026-12-12) kept a comprehension's target not reassignable. Rows 1 and 5 restated 2026-12-13 under
    design B: a bare walrus never declares, a binder target is always fresh; and again that day ("i
    agree to all"): a keyword walrus's name lives in its construct, and row 5's exception is dropped,
    so a walrus writes a comprehension's target (Python's SyntaxError; C# runs the twin)."""
    assert len(review.RQS_ROWS) == 6
    for today, amended, ties, _ in review.RQS_ROWS:
        _ties_hold(ties)
    assert "cell:REGIONS.comp-target.rebindable=True" in review.RQS_ROWS[4][2]
    assert binding.REGIONS["comp-target"]["rebindable"] is True
    assert review.STATUS["decisions-rqs-amendment"].startswith("<b>Decided 2026-12-11</b>")
    assert review.RQS_COMP_WORDS in review.STATUS["decisions-rqs-amendment"]
    assert "<b>Rows 1 and 5 restated 2026-12-13</b>" in review.STATUS["decisions-rqs-amendment"]
    assert "<b>Restated again 2026-12-13</b>" in review.STATUS["decisions-rqs-amendment"]
    assert review.SCOPE_WORDS in review.STATUS["decisions-rqs-amendment"]
    assert "lives in the construct" in review.RQS_ROWS[0][1] and "superseding" in review.RQS_ROWS[4][1]
    assert review.RQS_ROWS[0][2] == ("claim:bare-store-needs-let", "claim:comp-walrus-needs-let")
    card = pages[0].split('id="decisions-rqs-amendment"', 1)[1].split("</section>", 1)[0]
    assert review.esc(review.RQS_COMP_WORDS) in card and review.esc(review.SCOPE_WORDS) in card
    assert card.count("<tr><th scope=\"row\">") == 15
    for binder, region in review.RQS_BINDERS:
        written, amended = review.rqs_derived("reassign", binder, region)
        python = review.RQS_PROBES[("reassign", binder)][2]
        # every binder var-like as ruled: the walrus writes, Python's output where Python runs it, and
        # the comprehension's target (Python's SyntaxError) written as C#'s twin runs
        assert amended == (review.RQS_WRITES if binder == "comp" else python)
        assert python.startswith("runs:") == (binder != "comp")
        # design B (2026-12-13): every binder, a comprehension's included, is fresh: the read after it
        # sees the visible local, as today's compiler prints (`read-own` alone decides it)
        assert review.rqs_derived("reuse", binder, region)[1] == review.RQS_FRESH
        assert review.rqs_derived("var", binder, region) == (
            review.COMPILE_ERROR + " (no <code>var</code> binder)",
            review.COMPILE_ERROR + " (not a form: a binder always declares)")
        # no `var` binder: a keyword where the pattern's or the target's name goes
        assert review.RQS_PROBES[("var", binder)][1] == ("refused:SPY0120" if binder == "case" else "refused:SPY0100")


# ---- #1974's October rulings, audited, and the no-global experiment (2026-12-12; nothing ruled) ----
def test_the_1974_audit_is_the_models(ctx, pages):
    """The audit card: every B-row of #1974 (B1 to B12), the codemod and 2026-09-21 A, each with
    verdicts from the fixed list, the comments it cites, a "decided" status (the owner answered its
    questions on 2026-12-12, so no row is open); its counts are review.keywordless's; the rules card
    and the mental model say `let` or `var`, citing B1 and B11. `var` enters as a spelling of the
    `var` row: the cached programs spell it keywordless, a ruled verdict is about the `var` spelling
    (binding.SPELLING), and no verdict can move between them."""
    ctx = review.dated(ctx)  # a record: the shapes of its day
    page = pages[0]
    card = page.split('id="start-1974-audit"', 1)[1].split("</section>", 1)[0]
    assert '<p class="status"><b>Decided 2026-12-12.</b>' in card
    assert page.index('id="start-1974-audit"') < page.index('id="start-rulings"')
    rows = [r[0] for r in review.AUDIT_1974]
    assert rows == [f"B{i}" for i in range(1, 13)] + ["Codemod", "2026-09-21 A"]
    for row, src, says, later, model, verdicts in review.AUDIT_1974:
        assert src in review.AUDIT_SOURCES and says and later and model, row
        assert verdicts and set(verdicts) <= set(review.AUDIT_VERDICTS), row
    for cid in (6159692382, 6159729921, 6160760816, 5769046675):
        assert f"issuecomment-{cid}" in card
    open_rows = [r[0] for r in review.AUDIT_1974 if "open" in r[5]]
    assert open_rows == []
    assert len(review.AUDIT_OPEN) == 4 and review.AUDIT_OPEN[0].startswith('Decided ("no")')
    n = numbers(page)
    kw = review.keywordless(ctx.shapes)
    spelled = {c.key() for k in ("function", "module", "field") for c in kw[k]}
    runs = [c for c in kw["redeclares"] if predict(judge(c, stage="ruled")).startswith("runs:")]
    assert (n["au.spelled"], n["au.function"], n["au.module"], n["au.field"]) == (
        len(spelled), len(kw["function"]), len(kw["module"]), len(kw["field"])) == (7179, 5013, 2852, 748)  # fmt: skip
    # design B (2026-12-13): 34 more redeclaring shapes run (a binder's fresh target, not a write)
    assert (n["au.redeclares"], n["au.redeclares_run"]) == (len(kw["redeclares"]), len(runs)) == (3090, 1924)
    # the rows design B touches: B2's "binders are fresh" and B4's header name restated, B5 superseded
    audit = {r[0]: r for r in review.AUDIT_1974}
    assert audit["B2"][5] == ("restated", "tightened") and audit["B4"][5] == ("restated", "superseded")
    assert audit["B5"][5] == ("agrees", "superseded")
    assert all("2026-12-13" in audit[b][3] for b in ("B2", "B4", "B5"))
    assert n["au.moved"] == 0 and n["au.shapes"] == len(ctx.shapes)
    assert (n["au.respelled"], n["au.static"]) == (7722, 7722 - 7179)
    assert not any(re.search(r"\bvar x\b", review.render(c)) for c in ctx.shapes)  # no shape spells `var`
    by_key = {c.key(): c for c in ctx.shapes}
    assert "    x: int = " in review.render(by_key["store @ module:none/def:var"])
    rule1, row1 = review.RULES[0][0], review.MENTAL_ROWS[0][7]
    for text in (rule1, row1):
        assert "<code>var</code>" in text and "B1" in text and "B11" in text and "2026-12-12" in text, text
        assert "compile error with a fix-it" in text, text  # the keywordless form retired (2026-12-12)
    assert "an annotated declaration, a parameter" not in rule1 + row1


def test_the_no_global_card_is_the_models(ctx, pages):
    """No-global's card (decided 2026-12-12): ruling 2's model (`global-kept`) against no-global as decided
    that morning (`binders-no-reuse`; binders write later the same day, their own card), each judged at
    `ruled` and compared here shape by shape: what moves, the Python residue, C#, the pairs that add a
    module variable (one silent class: the walrus on a new name, the accepted hazard "iii", gone with
    design B on 2026-12-13), the enclosing-function twin, and the `global` lines it deprecates
    (rescanned)."""
    ctx = review.dated(ctx)  # a record: the shapes of its day
    from build_tools.semantic_model.experiment import classify

    page = pages[0]
    card = page.split('id="start-no-global"', 1)[1].split("</section>", 1)[0]
    assert '<p class="status"><b>Decided 2026-12-12</b>' in card
    n = numbers(page)
    kept = apply(VARIANTS["global-kept"])
    models = {"main": apply(VARIANTS["binders-no-reuse"]), "sub": apply(VARIANTS["binders-ignore-module"])}
    for label, model in models.items():
        kinds = [classify(judge(c, stage="ruled", model=kept), judge(c, stage="ruled", model=model)) for c in ctx.shapes]
        for kind in ("run->refuse", "refuse->run", "run->other", "refuse->other"):
            assert n[f"ng.{label}.{kind.replace('->', '_')}"] == sum(k is not None and k[0] == kind for k in kinds)
    assert (n["ng.changed"], n["ng.main.run_refuse"], n["ng.main.refuse_run"], n["ng.main.run_other"],
            n["ng.main.refuse_other"]) == (656, 27, 224, 58, 347)  # fmt: skip
    assert (n["ng.sub.changed"], n["ng.sub.run_refuse"], n["ng.sub.refuse_run"]) == (638, 17, 254)

    def residue(model):
        return {c.key() for c in ctx.shapes if (r := predict(judge(c, stage="ruled", model=model))).startswith("runs:")
                and r != SEEN[c.key()]["python"]}  # fmt: skip

    base, main = residue(kept), residue(models["main"])
    assert (n["ng.resid.ruled"], n["ng.resid"], n["ng.resid.sub"]) == (len(base), len(main), len(residue(models["sub"]))) == (739, 935, 959)
    assert base <= main  # nothing leaves the residue
    assert (n["ng.resid.walrus"], n["ng.resid.store"], n["ng.resid.aug"], n["ng.resid.read"]) == (58, 42, 42, 54)
    assert n["ng.resid"] - n["ng.resid.ruled"] == 58 + 42 + 42 + 54
    agree = review.models_agreement(ctx, kept, models["main"])
    assert (n["ng.cs.changed"], n["ng.cs.toward"], n["ng.cs.away"]) == agree == (409, 132, 0)
    assert (n["ng.cs.sub.toward"], n["ng.cs.sub.away"], n["ng.cs.r2"]) == (162, 0, 120)
    assert (n["ng.cs.reads"], n["ng.cs.aug"]) == (90, 42) and 90 + 42 == n["ng.cs.toward"]
    ruled = review.added_module_variable(ctx.shapes, kept)
    pairs = review.added_module_variable(ctx.shapes, models["main"])
    assert sum(len(v) for v in pairs.values()) == sum(len(v) for v in ruled.values()) == n["ng.pairs"] == 2698
    assert not any(k[0] in ("silent", "run->refuse") for k in ruled)  # under ruling 2, adding one breaks nothing
    assert (n["ng.pairs.ruled.silent"], n["ng.pairs.ruled.global"], n["ng.pairs.ruled.declared_reads"]) == (0, 130, 52)
    assert all(any(f.declared == "global" for f in c.frames) for c in ruled[("refuse->run", "read")])
    silent = {k: v for k, v in pairs.items() if k[0] == "silent"}
    assert list(silent) == [("silent", "walrus", "new", "module")] and n["ng.pairs.silent"] == 58
    for c in silent[("silent", "walrus", "new", "module")]:
        alone = review.replace(c, module="none")
        # a new local, as python, under no-global as decided; refused alone under design B (2026-12-13)
        assert predict(judge(alone, stage="ruled", model=models["main"])) == SEEN[alone.key()]["python"]
        assert predict(judge(alone, stage="ruled")).startswith("refused:")
        assert predict(judge(c, stage="ruled", model=kept)) == SEEN[c.key()]["python"]  # under ruling 2, unchanged
        assert SEEN[c.key()]["sharpy"] == "refused:SPY0621"  # today: N6
    # as ruled now (design B, 2026-12-13): no silent pair; the 58 walruses are refused alone (a bare
    # walrus never declares) and write the added module variable, which is loud
    as_ruled = review.added_module_variable(ctx.shapes)
    assert not any(k[0] == "silent" for k in as_ruled) and n["ng.pairs.silent.b"] == 0
    walrus_b = [c for k, v in as_ruled.items() if k[0] == "refuse->run" and k[1] == "walrus" for c in v]
    assert len(walrus_b) == n["ng.pairs.walrus.b"] == 58
    assert {c.key() for c in walrus_b} == {c.key() for c in silent[("silent", "walrus", "new", "module")]}
    assert (n["ng.pairs.walrus_refused"], n["ng.pairs.stores"], n["ng.pairs.reads"]) == (17, 84, 192)
    enclosing = review.added_enclosing_variable(ctx.shapes, kept)
    assert n["ng.enclosing.walrus"] == len(enclosing[("silent", "walrus", "new", "frame")]) == 46
    from build_tools.semantic_model.corpus_scan import snapshot

    snap = snapshot()  # the sources as scanned (corpus_scan.CORPUS_AT), so a later `global` moves no count

    def scan(root: str):
        files = [f for f in snap.files(root) if re.search(r"(?m)^\s*global\s", snap.text(f))]
        lines = sum(len(re.findall(r"(?m)^\s*global\s", snap.text(f))) for f in files)
        return files, lines

    std, std_lines = scan(review.STDLIB_DIR)
    fix, fix_lines = scan("src/Sharpy.Compiler.Tests/Integration/TestFixtures")
    assert (n["ng.global.stdlib"], len(std)) == (std_lines, 2) == review.GLOBAL_LINES["stdlib"][:2]
    assert (n["ng.global.fixtures"], n["ng.global.fixture_files"]) == (fix_lines, len(fix)) == review.GLOBAL_LINES["fixtures"][:2]
    assert sum(snap.exists(f[: -len(".spy")] + ".expected") for f in fix) == 28
    assert sum(snap.exists(f[: -len(".spy")] + ".error") for f in fix) == 9


# ---- binders write, the keyword walrus, declare or write (2026-12-12) --------------------------
def test_the_var_spelling_respells_every_keywordless_line():
    """Decided 2026-12-12: the keywordless `x: int = 1` is retired, and every ruled verdict is about
    the `var` spelling #1974's codemod writes (binding.SPELLING). Respelling changes 7,722 programs
    and leaves no keywordless line; today's spelling is the one the cache measured."""
    from build_tools.semantic_model.render import render

    assert binding.SPELLING == {"today": "keywordless", "ruled": "var"}
    changed = 0
    for c in DATED:
        today, ruled = render(c), render(c, spelling="var")
        assert not re.search(r"(?m)^\s*x: int = ", ruled), c.key()
        assert ruled.replace("var x: int = ", "x: int = ") == today, c.key()
        changed += today != ruled
    assert changed == 7722
    with pytest.raises(ValueError):
        render(DATED[0], spelling="let")


def test_the_binders_write_card_is_the_models(ctx, pages):
    """Binders write (owner, 2026-12-12; superseded 2026-12-13 by design B): the card is the record of
    that ruling, the counter-variant `binders-write` (design C), against the binders as ruled that
    morning (`binders-no-reuse`), re-derived here; test_the_binders_ruling_and_its_options pins the
    174. Its open question (a comprehension's target) went with it: under B every binder is fresh."""
    page = pages[0]
    card = page.split('id="start-binders-write"', 1)[1].split("</section>", 1)[0]
    assert '<p class="status"><b>Decided 2026-12-12</b>' in card and "<b>superseded 2026-12-13</b>" in card
    assert review.esc(review.BINDERS_WRITE_WORDS) in card
    n = numbers(page)
    morning = apply(VARIANTS["binders-no-reuse"])
    cm = apply(VARIANTS["binders-write"])
    before = {c.key(): predict(judge(c, stage="ruled", model=morning)) for c in DATED}
    after = {c.key(): predict(judge(c, stage="ruled", model=cm)) for c in DATED}
    moved = [c for c in DATED if before[c.key()] != after[c.key()]]
    runs = [c for c in moved if after[c.key()].startswith("runs:")]
    assert all(before[c.key()].startswith("refused:") for c in moved)  # none that ran is refused
    module = [c for c in runs if judge(c, stage="ruled", model=cm).verdicts[0][1][1] == "module"]
    py = [c for c in runs if after[c.key()] == SEEN[c.key()]["python"]]
    typed = [c for c in moved if after[c.key()] == "refused:SPY0220"]
    assert (n["bw.changed"], n["bw.refuse_run"], n["bw.refuse_other"]) == (len(moved), len(runs), len(moved) - len(runs)) == (140, 46, 94)
    assert (n["bw.own"], n["bw.module"], n["bw.py"], n["bw.typed"]) == (len(runs) - len(module), len(module), len(py), len(typed)) == (26, 20, 26, 70)
    assert not set(map(id, py)) & set(map(id, module))  # python's binder never writes the module's variable
    fired = [c for c in DATED if "binder-writes" in {cl.id for cl, _ in judge(c, stage="ruled", model=cm).fired}]
    silent = [c for c in fired if SEEN[c.key()]["sharpy"].startswith("runs:") and after[c.key()].startswith("runs:")
              and SEEN[c.key()]["sharpy"] != after[c.key()]]  # fmt: skip
    loud = [c for c in fired if SEEN[c.key()]["sharpy"].startswith("runs:") and after[c.key()].startswith("refused:")]
    assert (n["bw.fired"], n["bw.today.silent"], n["bw.today.loud"]) == (len(fired), len(silent), len(loud)) == (116, 38, 62)
    assert n["bw.today.silent_py"] == sum(after[c.key()] == SEEN[c.key()]["python"] for c in silent) == 26
    assert (n["bw.cs.changed"], n["bw.cs.toward"], n["bw.cs.away"]) == (124, 0, 30)
    assert (n["bw.resid"], n["bw.resid.morning"]) == (955, 935)
    assert (n["bw.pairs.silent"], n["bw.pairs.binders"], n["bw.enclosing.silent"]) == (58, 16, 8)
    assert not any(k.startswith("cw.") for k in n)  # `comp-target-writes` went with design B
    assert "comp-target-writes" not in VARIANTS


def test_the_keyword_walrus_card(ctx, pages):
    """The keyword walrus (decided 2026-12-13: a bare walrus never declares, and both `(let x := e)` and
    `(var x := e)` exist; and, "i agree to all", the name lives in its construct, an `elif`'s from its
    own test down, a `while`'s fresh per pass): every position today, the scope table and the fixture
    counts. The silent class a lint would have closed is gone with design B (the
    no-global card's `ng.pairs.silent.b`)."""
    page = pages[0]
    card = page.split('id="start-keyword-walrus"', 1)[1].split("</section>", 1)[0]
    assert '<p class="status"><b>Decided 2026-12-13</b>' in card and "<b>Needs the owner" not in card
    assert "<b>Scope decided 2026-12-13</b>" in card and review.esc(review.SCOPE_WORDS) in card
    # a plain statement's keyword walrus: the enclosing block (owner, 2026-12-13, confirming the option)
    assert f"<b>Confirmed 2026-12-13</b> (owner: <q>{review.esc(review.STMT_SCOPE_WORDS)}</q>)" in card
    assert not any("not filed" in w[2] for w in review.WORK)
    for fixture in ("walrus_sibling_rebind_1560", "walrus_while_else_declaring_read_1724"):
        assert fixture in card and any(fixture in w[2] for w in review.WORK)
    assert review.esc(review.KW_WALRUS_DECIDED) in card and review.esc(review.KW_SCOPE_LEAN) in card
    assert len(review.KW_WALRUS) == 7
    for where, _, bare, python, let, var in review.KW_WALRUS:  # the keyword's name ends with its construct
        assert bare == python and let == var == ("refused:SPY0200" if where.startswith("after") else bare)
    # the scope table: one row per case, a cell per measured site, and every measured site a slot
    assert card.count("<td>—</td>") == len(review.WALRUS_SCOPE_CASES) * len(review.WALRUS_SCOPE_SITES) - len(
        review.WALRUS_SCOPE_SEEN)
    for case, site in review.WALRUS_SCOPE_SEEN:
        assert "{" + site + "}" in review.WALRUS_SCOPE_CASES[case][1], (case, site)
    seen = review.WALRUS_SCOPE_SEEN
    # one statement covers the short-circuit cells: SPY0600 wherever Python can reach the read unbound
    # or C# refuses it as not definitely assigned (CS0165), and never where both run
    for (case, site), (sharpy, python, cs) in seen.items():
        if cs == "refused:CS0165":
            assert sharpy == "refused:SPY0600", (case, site)
        if sharpy == "refused:SPY0600":
            assert cs in ("refused:CS0165", "refused:CS0103"), (case, site)
    # where they differ is scope alone: C#'s `while` and `else if` end the name (CS0103), today's runs
    assert {k for k, v in seen.items() if v[2] == "refused:CS0103" and v[0].startswith("runs:")} == {
        ("while", "after"), ("while-or", "after")}
    n = numbers(page)
    assert n["ng.pairs.silent.b"] == 0 and n["ng.pairs.walrus.b"] == 58  # 58 refused walruses that now write
    expected = {"all": 56, "stdlib": 0, "header": 30, "header.after": 3, "header.after.error": 1, "header.inside": 26,
                "header.none": 1, "later_arm": 2, "earlier_arm": 0, "elif": 1, "and": 3, "or": 0, "not": 1,
                "ternary": 2, "comp": 3, "comp.after": 2, "lambda": 2, "stmt": 21, "stmt.after": 9}  # fmt: skip
    assert {k: n[f"kw.fx.{k}"] for k in expected} == expected


def test_the_walrus_positions_scan():
    """corpus_scan.walrus_positions, the keyword walrus card's real-code counts: a textual estimate,
    pinned with a positive control per class it counts (a header read after it, a later arm, an
    `elif`, `and`, `not`, a conditional expression, an `.error` fixture)."""
    from collections import Counter

    from build_tools.semantic_model.corpus_scan import _operand, walrus_positions

    # the operand classes, on lines no fixture has: a conditional's `else` branch and `or`, beside the
    # value before its `if` (the fixtures' form) and `and`/`not`
    for line, operand in (("    y = 1 if t else (m := f())", "ternary"), ("    y = (m := f()) if t else 1", "ternary"),
                          ("    if a or (m := f()) > 0:", "or"), ("    if a and (m := f()) > 0:", "and"),
                          ("    if not (m := f()) > 0:", "not"), ("    if (m := f()) > 0:", "")):  # fmt: skip
        assert _operand(line, line.index(":="), 0) == operand, line
    rows = walrus_positions()  # at corpus_scan.CORPUS_AT
    assert rows["stdlib"] == [] and len(rows["fixtures"]) == 56
    by = {"/".join(r[0].split("/")[-2:]): r[1:] for r in rows["fixtures"]}
    assert by["control_flow/walrus_while_else_declaring_read_1724.spy:11:n"] == ("while", "", ("after", "later-arm"), False)
    assert by["expressions/walrus_operator_0003.spy:4:a"] == ("if", "", ("later-arm",), False)
    assert by["expressions/walrus_operator_0003.spy:6:b"] == ("elif", "", ("own",), False)
    assert by["expressions/walrus_operator_0005.spy:4:b"] == ("if", "and", ("own",), False)
    assert by["control_flow/walrus_while_host_not.spy:3:done"] == ("while", "not", ("own",), False)
    assert by["control_flow/walrus_while_host_conditional.spy:4:s"] == ("while", "ternary", ("own",), False)
    assert by["expressions/walrus_shortcircuit_unbound_b5_22.spy:4:w"] == ("if", "and", ("after",), True)
    assert Counter(r[1] for r in rows["fixtures"]) == {
        "while": 19, "statement": 21, "if": 9, "comprehension": 3, "lambda": 2, "elif": 1, "case": 1}


@pytest.mark.semantic_live
def test_the_walrus_scope_probes_are_measured():
    """The keyword walrus card's scope table (review.WALRUS_SCOPE_SEEN): python here, this compiler
    where one is built; the C# column is test_the_walrus_scope_twins_are_what_roslyn_does's."""
    from build_tools.ruling_evidence import EvidenceError, measure_python, sharpyc_path
    from build_tools.semantic_model.measure import measure_sharpy_stable as measure_sharpy

    program, sharpy, python = review.WALRUS_WHILE_CLOSURE
    checks = [((case, site), measure_python, review.walrus_scope_python(review.walrus_scope_program(case, site)), py)
              for (case, site), (_, py, _) in review.WALRUS_SCOPE_SEEN.items()]  # fmt: skip
    checks.append(("while-closure", measure_python, review.walrus_scope_python(program), python))
    assert _mismatches(checks) == []
    try:
        sharpyc_path()
    except (EvidenceError, OSError, FileNotFoundError) as exc:
        pytest.skip(f"no built compiler: {exc}")
    checks = [((case, site), measure_sharpy, review.walrus_scope_program(case, site), seen)
              for (case, site), (seen, _, _) in review.WALRUS_SCOPE_SEEN.items()]  # fmt: skip
    checks.append(("while-closure", measure_sharpy, program, sharpy))
    assert _mismatches(checks) == []


@pytest.mark.semantic_live
def test_the_walrus_scope_twins_are_what_roslyn_does():
    """The scope table's C# column and the `while` closure twin, measured again with Roslyn."""
    import shutil

    if shutil.which("dotnet") is None or not csharp.WRAPPER.is_file():
        pytest.skip("no dotnet")
    programs = {f"{case}:{site}": review.walrus_scope_csharp(case, site) for case, site in review.WALRUS_SCOPE_SEEN}
    members, lines, _ = review.WALRUS_WHILE_CLOSURE_CS
    programs["while-closure"] = csharp._program(list(members), list(lines))
    seen = csharp.measure_csharp(programs)
    expected = {f"{case}:{site}": v[2] for (case, site), v in review.WALRUS_SCOPE_SEEN.items()}
    expected["while-closure"] = review.WALRUS_WHILE_CLOSURE_CS[2]
    assert seen == expected


@pytest.mark.semantic_live
def test_the_closure_programs_are_measured():
    """The per-pass table (start-declare-or-write): python here, and this compiler where one is built.
    The C# column is test_the_closure_twins_are_what_roslyn_does's (test_semantic_model_csharp)."""
    from build_tools.ruling_evidence import EvidenceError, measure_python, sharpyc_path
    from build_tools.semantic_model.measure import measure_sharpy_stable as measure_sharpy

    assert len(review.CLOSURES) == 5
    for label, body, _, _, python, _ in review.CLOSURES:
        assert measure_python(review.closure_python(body)) == python, label

    try:
        sharpyc_path()
    except (EvidenceError, OSError, FileNotFoundError) as exc:
        pytest.skip(f"no built compiler: {exc}")
    for label, body, _, sharpy, _, _ in review.CLOSURES:
        assert measure_sharpy("def main() -> None:\n" + body) == sharpy, label


def test_the_corpus_scan_counts():
    """corpus_scan: a textual estimate, pinned on the corpus as scanned (CORPUS_AT, a commit of `dev`, read
    from git: no later fixture moves a count); three fixtures are its positive controls (one hit per class
    the card counts), and a float literal's exponent is not a name."""
    from build_tools.semantic_model.corpus_scan import corpus, scan, snapshot

    snap = snapshot()
    counts = {name: {k: len(v) if isinstance(v, list) else v for k, v in r.items()} for name, r in corpus().items()}
    assert counts["stdlib"] == {"files": 61, "walrus_new": 0, "walrus_all": 0, "for_reuse": 0, "for_all": 74,
                                "binder_reuse": 0, "binder_all": 39, "comp_reuse": 0, "comp_all": 0,
                                "read_after": 0, "read_after_reused": 0}  # fmt: skip
    assert counts["fixtures"] == {"files": 4290, "walrus_new": 56, "walrus_all": 88, "for_reuse": 19, "for_all": 608,
                                  "binder_reuse": 11, "binder_all": 200, "comp_reuse": 7, "comp_all": 245,
                                  "read_after": 1, "read_after_reused": 13}  # fmt: skip
    fixtures = "src/Sharpy.Compiler.Tests/Integration/TestFixtures"

    def fixture(rel: str) -> dict:
        return scan(snap.repo / f"{fixtures}/{rel}", snap.text(f"{fixtures}/{rel}"))

    walrus = fixture("basics/walrus_operator_0001.spy")
    assert [w.split(":", 1)[1] for w in walrus["walrus_new"]] == ["3:n"]
    loop = fixture("basics/let_after_for_loop.spy")
    assert [w.split(":", 1)[1] for w in loop["for_reuse"]] == ["5:x:def"]
    assert [w.split(":", 1)[1] for w in loop["read_after_reused"]] == ["7:x"]
    leak = fixture("errors/for_loop_scope_leak_error.spy")
    assert [w.split(":", 1)[1] for w in leak["read_after"]] == ["4:i"]


def test_the_corpus_is_read_at_its_commit(tmp_path):
    """The page's scans of the fixtures and the stdlib read the corpus at corpus_scan.CORPUS_AT from git, so a
    later file moves no count and no CI path filter has to watch the fixtures. CORPUS_AT is a commit HEAD
    contains (CI fetches the history). The control is a repository of two commits: a snapshot at the first
    neither lists the second's file nor reads the working tree's edit."""
    import subprocess

    from build_tools.semantic_model.corpus_scan import CORPUS_AT, Snapshot, snapshot

    repo = review.REPO
    assert snapshot().at == CORPUS_AT
    assert subprocess.run(["git", "merge-base", "--is-ancestor", CORPUS_AT, "HEAD"], cwd=repo).returncode == 0

    def git(*args):
        return subprocess.run(["git", "-c", "commit.gpgsign=false", "-c", "user.name=t", "-c", "user.email=t@t", *args],
                              cwd=tmp_path, capture_output=True, text=True, check=True).stdout.strip()  # fmt: skip

    git("init", "-q")
    (tmp_path / "d").mkdir()
    (tmp_path / "d/a.spy").write_text("x = 1\n")
    git("add", "d/a.spy")
    git("commit", "-q", "-m", "one")
    first = git("rev-parse", "HEAD")
    (tmp_path / "d/b.spy").write_text("y = 2\n")
    git("add", "d/b.spy")
    git("commit", "-q", "-m", "two")
    (tmp_path / "d/a.spy").write_text("x = 3\n")  # an edit in the working tree
    then, now = Snapshot(tmp_path, first), Snapshot(tmp_path, None)
    assert then.files("d") == ["d/a.spy"] and then.text("d/a.spy") == "x = 1\n" and not then.exists("d/b.spy")
    assert now.files("d") == ["d/a.spy", "d/b.spy"] and now.text("d/a.spy") == "x = 3\n"


def test_the_designs_card_is_the_models(ctx, pages):
    """Declare or write, decided 2026-12-13 (owner: "B"): the three designs' numbers, (B) as ruled and
    (C), (A) its counter-variants. Independently: under (B) and (A) no pair that adds a module
    variable or an enclosing local turns a new name into a write (the walrus on a new name is refused
    instead), as (C) has 58 and 24; and as ruled `bare-store-needs-let` refuses exactly the walruses
    that (C) declares a new local with, and the method walruses over a member (SPY0606 in C)."""
    ctx = review.dated(ctx)  # a record: the shapes of its day
    page = pages[0]
    card = page.split('id="start-declare-or-write"', 1)[1].split("</section>", 1)[0]
    assert '<p class="status"><b>Decided 2026-12-13: (B)</b>' in card
    assert review.esc(review.PER_PASS_DECIDED) in card
    n = numbers(page)
    models = {"B": None, "C": apply(VARIANTS["binders-write"]), "A": apply(VARIANTS["keyword-only"])}
    for key, model in models.items():
        mod = review.added_module_variable(ctx.shapes, model)
        enc = review.added_enclosing_variable(ctx.shapes, model)
        new = (sum(len(v) for k, v in mod.items() if k[0] == "silent" and k[2] == "new"),
               sum(len(v) for k, v in enc.items() if k[0] == "silent" and k[2] == "new"))  # fmt: skip
        assert new == {"C": (58, 24), "B": (0, 0), "A": (0, 0)}[key], key
        assert (n[f"dw.{key}.mod.declare"], n[f"dw.{key}.enc.declare"]) == new
        assert n[f"dw.{key}.mod.write"] == n[f"dw.{key}.mod.read"] == 0  # a module variable takes no write or read
    walrus = [c for c in ctx.shapes if c.use == "walrus"]
    fires = 0
    for c in walrus:
        new_local = judge(c, stage="ruled", model=models["C"]).verdicts == [("run", ("new",))]
        refused = "bare-store-needs-let" in {cl.id for cl, _ in judge(c, stage="ruled").fired}
        # every walrus that declares under (C) is refused as ruled; the rest it reaches are refused
        # under (C) too (a method's walrus over a member, SPY0606)
        assert refused if new_local else (
            not refused or predict(judge(c, stage="ruled", model=models["C"])) == "refused:SPY0606"), c.key()
        fires += refused
    assert fires == 76 + 48
    expected = {
        "B": {"today": 4300, "vs_b": 0, "resid": 1055, "resid.store": 800, "resid.binder": 120, "resid.block": 135,
              "loud": 3712, "loud.walrus-new": 124, "loud.comp-walrus-needs-let": 3, "loud.bare-binder-needs-var": 0},
        "C": {"today": 4310, "vs_b": 280, "resid": 955, "resid.store": 800, "resid.binder": 20, "resid.block": 135,
              "loud": 3699, "loud.walrus-new": 0, "loud.comp-walrus-needs-let": 0, "loud.bare-binder-needs-var": 0},
        "A": {"today": 4468, "vs_b": 184, "resid": 981, "resid.store": 800, "resid.binder": 46, "resid.block": 135,
              "loud": 3749, "loud.walrus-new": 124, "loud.comp-walrus-needs-let": 3, "loud.bare-binder-needs-var": 21},
    }  # fmt: skip
    for key, values in expected.items():
        assert {k: n[f"dw.{key}.{k}"] for k in values} == values, key
        assert n[f"dw.{key}.vs_b"] == sum(
            predict(judge(c, stage="ruled", model=models[key])) != predict(judge(c, stage="ruled")) for c in ctx.shapes)
    # exceptions each rule needs: (B) none (its one, the comprehension target's walrus, dropped
    # 2026-12-13), (C) four, (A) three, as put
    assert [len(d[4]) for d in review.DESIGNS] == [0, 4, 3]
    assert all(d[4][0] == review.COMP_TARGET_EXCEPTION for d in review.DESIGNS[1:])
    assert review.RULE_EXCEPTIONS == () and "a walrus onto it was a compile error" in review.DROPPED_EXCEPTION
    # C# runs the dropped exception's twin (a lambda parameter reassigned); Python refuses it
    assert CACHE["csharp_hand"]["rebind:comp-target"]["csharp"] == "runs:r [2, 3]\n"
    assert review.RQS_PROBES[("reassign", "comp")][2] == "refused:SyntaxError"
