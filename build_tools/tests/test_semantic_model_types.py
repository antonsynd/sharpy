"""The gate of piece 6, slice 1 (build_tools/semantic_model/typemodel.py): may a value of type S stand where
a T is expected, and what type do two values have in common.

The measurements are read from the committed cache (build_tools/semantic_model/measured/types.json), so the
gate needs no compiler; test_semantic_model_pieces.py holds the gates all pieces share.
"""

from __future__ import annotations

import re
from collections import Counter
from dataclasses import replace

import pytest

from build_tools.semantic_model import measure, measure_pieces, typemodel
from build_tools.semantic_model.binding import STAGES
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.typemodel import (
    CLAIMS,
    COMPILER,
    DIVERGENCES,
    HEADS,
    JOINS,
    LITERALS,
    NUMERIC,
    SLOTS,
    TYPES,
    Source,
    accepts,
    clr,
    compiler,
    flips,
    judge,
    named,
    no_csharp,
    predict,
    render,
    shapes,
    today,
    with_cell,
)

from .semantic_model_support import LIVE_EVERY, kind, names_of

ALL = list(shapes())
BY_KEY = {s.key(): s for s in ALL}
CACHE = load(measure_pieces.cache_path("types"))
SEEN = CACHE["observations"]
TY = {name: row["type"] for name, row in TYPES.items()}


# ---- the shapes and their programs ---------------------------------------------------------------
def test_the_shapes_are_the_tables_product():
    assert len(ALL) == len(BY_KEY) == 6611
    assert Counter(s.slot for s in ALL) == {"decl": 1739, **{p: 651 for p in SLOTS if p != "decl"},
                                            "conditional": 483, "display": 483}  # fmt: skip
    assert {s.source for s in ALL} == set(TYPES) | set(LITERALS)
    assert {t.head for t in TY.values()} == set(HEADS)


def test_a_program_is_what_its_shape_says():
    assert render(BY_KEY["int -> int64 @ field"]) == (
        "class Box:\n    v: int64\n    def __init__(self, v: int64) -> None:\n        self.v = v\n"
        "def f(s: int, b: Box) -> None:\n    b.v = s\n    print(b.v)\ndef main() -> None:\n    f(7, Box(7))\n"
    )
    assert render(BY_KEY["loose(int) & strict(int) @ conditional"]) == (
        "def f(s: int | None, u: int?, c: bool) -> None:\n    t = s if c else u\n    print(t)\n"
        "def main() -> None:\n    f(7, Some(7), True)\n    f(7, Some(7), False)\n"
    )


# ---- the model against itself --------------------------------------------------------------------
def test_every_claim_decides_a_shape():
    fired = {st: Counter(c.id for s in ALL for c, _ in judge(s, st).fired) for st in STAGES}
    assert len(CLAIMS) == 27
    for c in CLAIMS:
        for stage, live in STAGES.items():
            assert (fired[stage][c.id] > 0) == (c.stage in live), (c.id, stage)
    # what the compiler was measured to do and no sentence says
    assert {c.id for c in CLAIMS if c.unwritten} == {"loose-to-loose", "tuple-converts-by-element", "empty-elsewhere"}


@pytest.mark.parametrize("stage", list(STAGES))
def test_the_relation_is_an_order(stage):
    """Nothing in the claims says so, and it follows: a type converts to itself, and two conversions that
    follow each other are one. Two types that convert to each other are a type and its `T | None`."""
    takes = {(a, b) for a in TY for b in TY if accepts(Source(TY[a]), TY[b], stage)}
    assert all((a, a) in takes for a in TY)
    assert [(a, b, c) for a, b in takes for c in TY if (b, c) in takes and (a, c) not in takes] == []
    mutual = {(a, b) for a, b in takes if a < b and (b, a) in takes}
    references = {("Base", "loose(Base)"), ("Derived", "loose(Derived)")}
    values = {("int", "loose(int)"), ("int64", "loose(int64)")}
    assert mutual == (references if stage == "today" else references | values)
    assert len(takes) == {"today": 127, "ruled": 136}[stage]


def test_the_compiler_has_one_relation_at_every_position():
    """Of the pairs asked at all seven positions, each is accepted at all or at none, a literal too; only the
    code of a refusal is a `return`'s own."""
    by_pair: dict = {}
    for s in ALL:
        if not s.joins:
            did = kind(SEEN[s.key()]["sharpy"]).replace(str(SLOTS["return"]["code"]), str(SLOTS["decl"]["code"]))
            by_pair.setdefault((s.source, s.target), {})[s.slot] = did
    everywhere = {pair: kinds for pair, kinds in by_pair.items() if set(kinds) == set(SLOTS)}
    assert (len(by_pair), len(everywhere)) == (1739, 651)
    assert {pair: kinds for pair, kinds in everywhere.items() if len(set(kinds.values())) > 1} == {}


def test_only_a_reference_varies():
    """C# §18.2.3.3: an `IEnumerable` of a value type is one of nothing else, not even of `object`, and an
    `int | None` is one (`Nullable<int>`; SPY0220 measured, no shape holds it)."""
    top = typemodel.ty("Seq(object)")
    assert not accepts(Source(typemodel.ty("Seq(loose(int))")), top, "today")
    assert accepts(Source(typemodel.ty("Seq(loose(Derived))")), top, "today")
    takes = {(a, b) for a in TY for b in TY if TY[b].head == "Seq" and a != b and accepts(Source(TY[a]), TY[b], "today")}
    assert takes == {(f"{of}({a})", f"Seq({b})") for of in ("list", "Seq") for a, b in (
        ("Derived", "Base"), ("Derived", "object"), ("Base", "object"), ("Derived", "IShape"), ("IShape", "object"))
        if f"{of}({a})" in TY} | {(f"list({a})", f"Seq({a})") for a in ("Derived", "Base", "object")}  # fmt: skip


def test_a_common_type_does_not_depend_on_the_order():
    for s in ALL:
        if s.joins and s.source != s.target:
            other = replace(s, source=s.target, target=s.source)
            for stage in STAGES:
                assert judge(s, stage).facts.common == judge(other, stage).facts.common, (s.key(), stage)
            assert kind(SEEN[s.key()]["sharpy"]) == kind(SEEN[other.key()]["sharpy"]), s.key()


def test_no_claim_names_a_type():
    """A guard reads a property of a type, never its name. `loose` and `strict` are the names of two
    properties as well as of the two heads that have them, so they are read as properties only
    (`f.of("loose")`); no claim compares a head with a name."""
    rows = (set(HEADS) | set(LITERALS) | set(SLOTS) | set(JOINS) | set(NUMERIC)) - {"loose", "strict"}
    codes = [(c.id, fn) for c in CLAIMS for fn in (c.guard, c.verdict)]
    members = vars(typemodel.Facts)
    codes += [(n, members[n].fget if isinstance(members[n], property) else members[n])
              for n in ("same", "wraps", "widens", "fits", "reshapes", "stands", "is_value", "derives", "varies", "rebuilt", "payload",
                        "common", "numbers", "head", "of", "to")]  # fmt: skip
    codes += [(n, getattr(typemodel, n)) for n in ("_refused", "_typed", "_code", "accepts", "conversion")]
    assert [(who, s) for who, fn in codes for s in names_of(fn) if s in rows] == []
    assert "object" in names_of(lambda s, f: s.target in ("object", "str"))  # the control


# Cells whose change moves no shape at either stage, each with its reason.
AN_INT = "a constant of type `int` converts by its value whether it is written at the place or named (C# §10.2.11)"
INERT = {("literals", name, "literal", ""): AN_INT for name in ("7", "300", "-1", "const int")}
INERT["heads", "object", "value", ""] = "read where an argument varies, and an `IEnumerable[object]` is one of nothing else"


def test_every_cell_moves_a_shape_or_says_why():
    asked = [s for s in ALL if s.joins or s.slot == "decl"]
    base = {(s, st): predict(judge(s, st)) for st in STAGES for s in asked}
    inert, cells = set(), 0
    for cell, model in flips():
        cells += 1
        if not any((j := judge(s, st, model)).status != "derived" or predict(j) != base[s, st]
                   for st in STAGES for s in asked):  # fmt: skip
            inert.add(cell)
    assert cells == 104
    assert inert == set(INERT)


# ---- the model against the compiler --------------------------------------------------------------
def test_the_compiler_is_the_model_with_cells_changed_and_one_lowering_defect():
    """What `sharpyc run` did with every shape is what the model says with the cells of DIVERGENCES changed,
    or the crash of the one guard: the same refusal and code, or the same printed value. Each class is needed, is counted, and names its open
    tracker."""
    assert [d.id for d in DIVERGENCES if not re.fullmatch(r"#\d+", d.issue)] == []
    assert [(s.key(), SEEN[s.key()]["sharpy"], today(s)) for s in ALL if SEEN[s.key()]["sharpy"] != today(s)] == []
    left = {}
    for d in DIVERGENCES:
        model = compiler(d.id)
        left[d.id] = sum(SEEN[s.key()]["sharpy"] != today(s, model, d.id) for s in ALL)
    assert left == {"an-optional-varies": 8, "none-is-an-object": 7, "a-common-type-wraps": 156,
                    "two-that-accept-each-other": 16, "csharp-makes-no-such-optional": 132}  # fmt: skip


def test_the_compiler_gives_a_join_the_type_of_the_model():
    """A printed value does not show its static type, so each common-type program that runs is asked for it: the
    compiler's own name of the type of `t` is the common type of the model with the cells of DIVERGENCES changed.
    The model itself names the same type for 226; to the other 20 it gives none (`a-common-type-wraps`)."""
    joins = [s for s in ALL if s.joins and SEEN[s.key()]["sharpy"].startswith("runs:")]
    assert {s.key() for s in joins} == {key for key, seen in SEEN.items() if "type" in seen} and len(joins) == 246
    assert [(s.key(), SEEN[s.key()]["type"]) for s in joins
            if SEEN[s.key()]["type"] != named(s, judge(s, "today", COMPILER).facts.common)] == []  # fmt: skip
    own = [(s, judge(s, "today").facts.common) for s in joins]
    assert sum(t is not None and SEEN[s.key()]["type"] == named(s, t) for s, t in own) == 226
    assert sum(t is None for _, t in own) == 20


def test_the_codes_and_the_warnings_are_predicted():
    """A refused program reports the one code of its observation, and a crash the C# error behind it. One that
    compiles warns only where it imports `IEnumerable`, a name the builtins have too (SPY0484)."""
    compiled = {s.key() for s in ALL if SEEN[s.key()]["sharpy"].startswith(("runs:", "raises:"))}
    assert compiled == {key for key, v in SEEN.items() if "warnings" in v}
    assert compiled == {key for key, v in SEEN.items() if "codes" not in v}
    warned = {s.key(): "SPY0484" if "import IEnumerable" in render(s) else "" for s in ALL if s.key() in compiled}
    assert {key: SEEN[key]["warnings"] for key in compiled} == warned
    assert Counter(warned.values()) == {"": 1232, "SPY0484": 22}
    codes = Counter((v["sharpy"], v["codes"]) for v in SEEN.values() if "codes" in v)
    assert {k: n for k, n in codes.items() if k[0] != f"refused:{k[1]}"} == {
        ("crashes:SPY0908", "CS1950,SPY0908"): 63, ("crashes:SPY0908", "CS0173,SPY0908"): 62,
        ("crashes:SPY0908", "CS0029,SPY0908"): 6, ("crashes:SPY0908", "CS1503,SPY0908"): 1,
    }  # fmt: skip


def test_the_type_is_asked_when_measuring_and_when_checking(tmp_path, monkeypatch):
    """The type of a common-type program is part of what a measurement writes and of what the live check
    compares, here with a sharpyc that always says `Base`."""
    fake = tmp_path / "sharpyc"
    fake.write_text("#!/bin/sh\nif grep -q 'Hole = t' \"$2\"; then echo \"error[SPY0220]: Cannot assign type 'Base' to variable"
                    " of type 'Hole'\"; exit 1; fi\necho '=== Running Program ==='\necho\necho x\n", encoding="utf-8")  # fmt: skip
    fake.chmod(0o755)
    monkeypatch.setattr(measure, "sharpyc_path", lambda: fake)
    shape = next(s for s in ALL if s.key() == "Base & Derived @ conditional")
    servers = measure_pieces.Servers(1)
    servers.free.put("none")
    seen = servers.observe(typemodel, shape)
    assert seen == {"sharpy": "runs:x\n", "warnings": "", "type": "Base"}
    assert measure_pieces.stale(typemodel, [shape], {shape.key(): seen}) == []
    assert measure_pieces.stale(typemodel, [shape], {shape.key(): dict(seen, type="Derived")}) == [(shape.key(), seen)]


def test_a_host_failure_of_the_second_question_is_asked_again(tmp_path, monkeypatch):
    """A join that runs is asked its type by a second compile; where the machine fails that one, it is no answer."""
    fake, count = tmp_path / "sharpyc", tmp_path / "count"
    fake.write_text("#!/bin/sh\nif grep -q 'Hole = t' \"$2\"; then echo x >> " + str(count) + "\n"
                    "if [ $(wc -l < " + str(count) + ") = 1 ]; then echo 'error[SPY0913]: no host'; exit 1; fi\n"
                    "echo \"error[SPY0220]: Cannot assign type 'Base' to variable of type 'Hole'\"; exit 1; fi\n"
                    "echo '=== Running Program ==='\necho\necho x\n", encoding="utf-8")  # fmt: skip
    fake.chmod(0o755)
    monkeypatch.setattr(measure, "sharpyc_path", lambda: fake)
    monkeypatch.setattr(measure.time, "sleep", lambda s: None)
    shape = next(s for s in ALL if s.key() == "Base & Derived @ conditional")
    assert measure_pieces.observe_shape(typemodel, shape) == {"sharpy": "runs:x\n", "warnings": "", "type": "Base"}
    assert count.read_text() == "x\nx\n"


def test_what_the_divergences_do():
    differs: Counter = Counter()
    for s in ALL:
        said, did = kind(predict(judge(s))), kind(SEEN[s.key()]["sharpy"])
        if said != did:
            differs[said, did] += 1
    assert differs == {
        ("refused:SPY0227", "crashes:SPY0908"): 124, ("refused:SPY0604", "crashes:SPY0908"): 8,
        ("refused:SPY0227", "runs"): 20, ("refused:SPY0229", "runs"): 7, ("runs", "refused:SPY0227"): 12,
    }  # fmt: skip


# ---- the model against C# ------------------------------------------------------------------------
def test_roslyn_differs_where_sharpy_says_it_does():
    """Axiom 1: asked the same pairs, C# gives the same answer but for four rules Sharpy writes of its own:
    a reference type holds no `None`, `None` has no common type with anything, an unsuffixed float literal
    takes the slot's type, and an unsuffixed `int64` literal goes into a `uint32` it fits (the twin is
    written `3000000000L`: unsuffixed, C# calls it a `uint`, which is another source type)."""
    differs: dict = {}
    agree = typed = 0
    for s in ALL:
        if no_csharp(s) is None:
            said, did = kind(predict(judge(s))).split(":")[0], kind(SEEN[s.key()]["csharp"]).split(":")[0]
            if said == did == "runs" and s.joins:  # the twin prints the type C# gave the conditional
                assert SEEN[s.key()]["csharp"] == f"runs:{clr(judge(s).facts.common)}\n", s.key()
                typed += 1
            if said == did:
                agree += 1
            else:
                rule = "none" if "None" in (s.source, s.target) else s.source
                differs[said, rule, s.joins] = differs.get((said, rule, s.joins), 0) + 1
    assert (agree, typed) == (1532, 104)
    assert differs == {("refused", "none", False): 16, ("refused", "none", True): 18, ("runs", "1.5", False): 2,
                       ("runs", "3000000000", False): 1}  # fmt: skip


# ---- what the rulings change ---------------------------------------------------------------------
def test_what_the_rulings_change():
    """R-OP: a `T | None` of a value type is stored into a plain `T` too, with a check at run time. R-QY: an
    `Optional` is printed as its constructor. No conversion that is accepted today is refused as ruled."""
    moved: Counter = Counter()
    for s in ALL:
        now, ruled = predict(judge(s)), predict(judge(s, "ruled"))
        if now != ruled:
            moved["join" if s.joins else "slot", kind(now), kind(ruled)] += 1
    assert moved == {
        ("slot", "refused:SPY0220", "runs"): 54, ("slot", "refused:SPY0260", "runs"): 9, ("slot", "runs", "runs"): 69,
        ("join", "refused:SPY0227", "runs"): 28, ("join", "runs", "runs"): 12,
    }  # fmt: skip


def test_r_op_needs_a_rule_for_two_types_that_accept_each_other():
    """As ruled an `int` and an `int | None` accept each other, and R-W names the type that accepts the
    other: both. Under the compiler's rule (neither) the shapes here run today and would stop compiling."""
    model = typemodel.BASE
    for join in JOINS:
        model = with_cell("joins", join, "mutual", False, model)
    lost = {s.key() for s in ALL if s.joins and predict(judge(s, "today", model)).startswith("runs:")
            and predict(judge(s, "ruled", model)).startswith("refused:")}  # fmt: skip
    pairs = [("int", "loose(int)"), ("int64", "loose(int64)")]
    assert lost == {f"{a} & {b} @ {j}" for x, y in pairs for a, b in ((x, y), (y, x)) for j in JOINS}
    assert {kind(SEEN[k]["sharpy"]) for k in lost} == {"runs"}
    assert COMPILER.joins["display"]["mutual"] is False


def test_the_live_sample_has_every_row():
    assert {s.slot for s in sorted(ALL, key=lambda s: s.key())[:: LIVE_EVERY["types"]]} == set(SLOTS) | set(JOINS)
