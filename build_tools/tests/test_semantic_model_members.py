"""The gate of piece 4, slice 1 (build_tools/semantic_model/members.py): a class-body member used
through a receiver.

The measurements are read from the committed cache (build_tools/semantic_model/measured/members.json),
so the gate needs no compiler; `test_the_member_cache_is_what_this_compiler_does` measures a sample
again where one is built (marker semantic_live).
"""

from __future__ import annotations

import types
from collections import Counter
from dataclasses import replace
from pathlib import Path

import pytest

from build_tools.semantic_model import members, review
from build_tools.semantic_model.binding import STAGES
from build_tools.semantic_model.measure import host_failure, load
from build_tools.semantic_model.measure_members import DEFAULT_OUT
from build_tools.semantic_model.members import (
    BASE,
    CLAIMS,
    DIVERGENCES,
    PYTHON_DEVIATIONS,
    RESOLUTIONS,
    Shape,
    agrees,
    facts,
    flips,
    judge,
    predict,
    python_twin,
    render,
    shapes,
)

REPO = Path(__file__).resolve().parents[2]
ALL = list(shapes())
CACHE = load(DEFAULT_OUT)
SEEN = CACHE["observations"]


def _kind_of(observation: str) -> str:
    """`runs`, or the refusal or crash with its code: what two programs with other values can share."""
    return (
        observation.split(":")[0]
        if observation.startswith("runs:")
        else observation.split("\n")[0]
    )


# ---- the enumeration and the cache ---------------------------------------------------------------
def test_the_shapes_are_the_tables_product():
    assert len(ALL) == 798 and len({s.key() for s in ALL}) == 798
    assert Counter(s.host for s in ALL) == {"class": 438, "struct": 360}
    # every row of every table is in a shape: a row no shape uses would be judged by nothing
    assert {s.kind for s in ALL} == set(members.MEMBER_KINDS)
    assert {s.receiver for s in ALL} == set(members.RECEIVERS)
    assert {s.site for s in ALL} == set(members.SITES)
    assert {s.path for s in ALL} == set(members.PATHS)
    assert {s.use for s in ALL} == set(members.USES)


def test_the_cache_covers_every_shape():
    assert set(SEEN) == {s.key() for s in ALL}
    assert not [k for k, v in SEEN.items() if "unmeasured" in v["sharpy"] + v["python"]]
    assert not [k for k, v in SEEN.items() if host_failure(v["sharpy"])]
    # the twin column is `no-twin` exactly where python_twin gives a reason
    assert {s.key() for s in ALL if python_twin(s) is not None} == {
        k for k, v in SEEN.items() if v["python"] == "no-twin"
    }
    assert Counter(python_twin(s) is None for s in ALL) == {True: 149, False: 649}


def test_a_program_is_what_its_shape_says():
    s = Shape("class", "let", "none", "store", "self", "init", "if-else")
    assert render(s) == (
        "class C:\n    let x: int\n    def __init__(self, f: bool) -> None:\n        if f:\n            self.x = 1\n"
        "        else:\n            self.x = 2\ndef main() -> None:\n    c = C(True)\n    print(c.x)\n"
    )
    s = Shape("struct", "static", "decl", "aug", "other", "method")
    assert render(s) == (
        "struct C:\n    @static\n    x: int = 10\n    def m(self, o: C) -> None:\n        o.x += 5\n"
        "def main() -> None:\n    c = C()\n    o = C()\n    c.m(o)\n    print(C.x)\n"
    )
    s = Shape("class", "field", "ctor", "read", "self", "sub_init")
    assert render(s, py=True) == (
        "from __future__ import annotations\nclass C:\n    x: int\n    def __init__(self) -> None:\n"
        "        self.x = 10\nclass D(C):\n    def __init__(self) -> None:\n        super().__init__()\n"
        "        print(self.x)\ndef main() -> None:\n    c = D()\nmain()\n"
    )


# ---- the model against itself --------------------------------------------------------------------
@pytest.mark.parametrize("stage", list(STAGES))
def test_no_clash_and_no_gap(stage):
    status = Counter(judge(s, stage).status for s in ALL)
    assert status == {"derived": 798}


def test_every_resolution_is_needed():
    """Without a resolution some shape is a clash at a stage: an unnecessary one cannot stay."""
    assert len(RESOLUTIONS) == 4
    for r in RESOLUTIONS:
        rest = [x for x in RESOLUTIONS if x is not r]
        clashes = [
            s
            for stage in STAGES
            for s in ALL
            if judge(s, stage, resolutions=rest).status == "clash"
        ]
        assert clashes, r.key
    raw = Counter(
        judge(s, stage, resolutions=[]).status for stage in STAGES for s in ALL
    )
    assert raw == {"derived": 1562, "clash": 34}


def test_every_claim_decides_a_shape():
    decided = Counter(
        c.id for stage in STAGES for s in ALL for c, _ in judge(s, stage).fired
    )
    assert set(decided) == {c.id for c in CLAIMS} and len(CLAIMS) == 19
    # a `now` claim decides nothing as ruled, a `pending` one nothing today
    for c in CLAIMS:
        for stage, live in STAGES.items():
            fired = sum(c.id in {x.id for x, _ in judge(s, stage).fired} for s in ALL)
            assert (fired > 0) == (c.stage in live) or c.stage == "always", (
                c.id,
                stage,
            )


def _strings(code: types.CodeType) -> set:
    found = {c for c in code.co_consts if isinstance(c, str)}
    for c in code.co_consts:
        if isinstance(c, types.CodeType):
            found |= _strings(c)
    return found


def test_no_claim_names_a_row():
    """A guard reads a property of a row and never a row's name, so a sentence that treats one kind,
    receiver, site, host or path specially has to say which property it means. The helpers the guards
    call and the divergence classes are held to the same."""
    rows = (
        set(members.MEMBER_KINDS)
        | set(members.RECEIVERS)
        | set(members.SITES)
        | set(members.HOSTS)
    )
    rows |= set(members.PATHS) - {""}
    codes = [(c.id, fn.__code__) for c in CLAIMS for fn in (c.guard, c.verdict)]
    codes += [(d.id, d.guard.__code__) for d in DIVERGENCES]
    codes += [
        (n, getattr(members, n).__code__)
        for n in (
            "_suits",
            "_assigning",
            "_init_refused",
            "_captures_self_in_value_type",
        )
    ]
    codes += [
        (n, getattr(members.Facts, n).fget.__code__)
        for n in (
            "constructing",
            "before",
            "assigned",
            "reads_first",
            "has_init",
            "init_assigns",
            "exits",
            "reads_default",
            "writes",
        )
    ]
    named = {(who, s) for who, code in codes for s in _strings(code) if s in rows}
    # `_claim`'s wrapper reads `exists`; a claim's own lambda is the closure it wraps
    wrapped = {(c.id, s) for c in CLAIMS if c.guard.__closure__ for cell in c.guard.__closure__
               if isinstance(cell.cell_contents, types.FunctionType) for s in _strings(cell.cell_contents.__code__) if s in rows}  # fmt: skip
    assert named | wrapped == set()
    # the control: a guard that named a kind would be found
    assert "let" in _strings((lambda s, f: s.kind == "let").__code__) and "let" in rows


# Cells whose flip moves no shape at either stage, each with its reason. Every other boolean cell of the
# five tables moves one: the tables hold nothing the claims do not read.
MASKED = "`constructing` and `has_init` need the row's other cells too, and one of them is already false"
INERT = {
    **{("kinds", k, "strict", ""): "a static member's one assignment is its initializer: no claim counts the "
       "assignments an `__init__` makes to it" for k in ("static", "const", "static_let", "static_final")},
    **{("sites", site, prop, ""): MASKED for site, prop in (
        ("method", "declaring"), ("method", "direct"), ("sub_init", "constructor"), ("sub_init", "direct"),
        ("sub_method", "constructor"), ("sub_method", "declaring"), ("sub_method", "direct"),
        ("outside", "constructor"), ("outside", "declaring"), ("outside", "direct"))},
    **{("paths", path, "exits", ""): "the path already assigns more than once, which is refused with the same code"
       for path in ("twice", "loop")},
}  # fmt: skip


def test_every_cell_moves_a_shape_or_says_why():
    base = {stage: [predict(judge(s, stage)) for s in ALL] for stage in STAGES}
    inert, cells = set(), 0
    for cell, model in flips():
        cells += 1
        moved = any(
            (j := judge(s, stage, model)).status != "derived"
            or predict(j, model) != was
            for stage in STAGES
            for s, was in zip(ALL, base[stage])
        )
        if not moved:
            inert.add(cell)
    assert cells == 85
    assert inert == set(INERT)


# ---- the model against the compiler --------------------------------------------------------------
def test_today_the_model_is_the_compiler_but_for_its_defects():
    """Every divergence is a crash of the compiler (SPY0908) in exactly one class of DIVERGENCES, and
    every shape a class holds diverges: a class cannot grow past its defect, and no divergence is
    unexplained."""
    held = Counter()
    for s in ALL:
        predicted, seen = predict(judge(s, "today")), SEEN[s.key()]["sharpy"]
        classes = [d.id for d in DIVERGENCES if d.guard(s, facts(s, "today"))]
        assert len(classes) <= 1, (s.key(), classes)
        assert bool(classes) == (not agrees(predicted, seen)), (
            s.key(),
            classes,
            predicted,
            seen,
        )
        if classes:
            assert seen == "crashes:SPY0908", (s.key(), seen)
            held[classes[0]] += 1
    assert held == {
        "struct-self-in-nested-def": 8,
        "constant-read-through-instance": 12,
        "constant-store": 36,
        "once-store-not-checked": 62,
        "static-store-through-self-in-init": 3,
    }
    assert {d.issue for d in DIVERGENCES} == {"#2434", "#2147", "#2435"}
    # nothing the model says runs is refused by the compiler, and nothing it refuses runs
    assert Counter(_kind_of(o["sharpy"]).split(":")[0] for o in SEEN.values()) == {
        "runs": 273,
        "refused": 404,
        "crashes": 121,
    }


def test_a_refusal_code_is_never_the_wildcard_today():
    """`*` agrees with any code, so a `today` verdict that rested on it would be checked by nothing. Today
    every refusal names its codes; as ruled the codes no sentence names are counted."""
    assert not [s.key() for s in ALL if "*" in predict(judge(s, "today"))]
    assert sum("*" in predict(judge(s, "ruled")) for s in ALL) == 294


def test_python_differs_only_where_a_deviation_is_recorded():
    deviations = (REPO / "docs" / "deviations.yaml").read_text(encoding="utf-8")
    held = Counter()
    for s in ALL:
        seen = SEEN[s.key()]
        if seen["python"] == "no-twin" or not seen["sharpy"].startswith("runs:"):
            continue
        classes = [d for d in PYTHON_DEVIATIONS if d[3](s, facts(s, "today"))]
        assert bool(classes) == (seen["python"] != seen["sharpy"]), (s.key(), seen)
        for d in classes:
            held[d[0]] += 1
            assert seen["python"] == "raises:AttributeError" or seen[
                "python"
            ].startswith("raises:AttributeError\n")
    assert held == {"field-rests-on-its-default": 21}
    for _, row, _, _ in PYTHON_DEVIATIONS:
        assert f"  - id: {row}\n" in deviations


# ---- the rulings ---------------------------------------------------------------------------------
def test_what_the_rulings_change():
    """today -> ruled, by member kind: (runs or the refusal's codes today, as ruled) -> shapes."""
    short = lambda o: "runs" if o.startswith("runs:") else o  # noqa: E731
    moved = Counter()
    for s in ALL:
        a, b = predict(judge(s, "today")), predict(judge(s, "ruled"))
        if a != b:
            moved[
                (s.kind, short(a).startswith("runs"), short(b).startswith("runs"))
            ] += 1
    assert moved == {
        ("let", False, False): 164, ("let", False, True): 30,  # the class-body `let` (2026-12-12)
        ("static_let", False, False): 36, ("static_let", False, True): 18,  # `@static let`
        ("final", False, False): 120, ("final", True, False): 74,  # `@final` on a field removed (R-TQ)
        ("static_final", False, False): 36, ("static_final", True, False): 18,
        ("static", True, False): 16,  # R-KU: a store through `self` to an `@static` field
    }  # fmt: skip
    # a plain field and a `const` are decided by no pending ruling
    assert not {k for k in moved if k[0] in ("field", "const")}


# review.CLASS_ONCE's rows (the 18 "exactly once" verdicts the owner accepted, 2026-12-12), each as the
# shape that is its program: (first, use, receiver, site, path) on a class, or a struct for the last.
ONCE_SHAPES = (
    ("none", "store", "self", "init", "if-else"),
    ("none", "store", "self", "init", "if-only"),
    ("none", "store", "self", "init", "loop"),
    ("none", "store", "self", "init", "return-before"),
    ("none", "store", "self", "init", "return-after"),
    ("none", "store", "self", "method", ""),  # a helper method assigns
    (
        "decl",
        "store",
        "self",
        "init",
        "",
    ),  # the initializer and an `__init__` assignment
    ("none", "store", "self", "init", "twice"),
    ("ctor", "aug", "self", "init", ""),  # an augmented assignment after the first
    ("decl", "aug", "self", "method", ""),
    ("decl", "store", "self", "sub_init", ""),
    ("ctor", "read", "self", "sub_init", ""),  # a subclass leaves it to the base
    ("none", "store", "self", "nested", ""),
    ("none", "read", "other", "outside", ""),  # no initializer, never assigned
    ("none", "store", "self", "init", "read-before"),
    ("none", "store", "self", "init", "try-except"),
    (
        "ctor",
        "store",
        "other",
        "method",
        "",
    ),  # another instance's member (the row's is in `__init__`)
    ("none", "store", "self", "init", "twice"),  # a struct's `__init__` assigns twice
)


def test_the_exactly_once_table_is_derived():
    """Each row the owner accepted is what the claims give for a class-body `let` as ruled, and what the
    row measured for today's `@final` is what the cache holds for the same shape of a `@final` field."""
    assert len(review.CLASS_ONCE) == len(ONCE_SHAPES) == 18
    accepted = 0
    for i, ((case, _, today, verdict, _), axes) in enumerate(
        zip(review.CLASS_ONCE, ONCE_SHAPES)
    ):
        host = "struct" if i == 17 else "class"
        ruled = predict(judge(Shape(host, "let", *axes), "ruled"))
        assert ruled.startswith("runs:") == (verdict == "accept"), (case, ruled)
        accepted += verdict == "accept"
        assert _kind_of(SEEN[Shape(host, "final", *axes).key()]["sharpy"]) == _kind_of(
            today
        ), case
    assert accepted == 3


def test_a_class_body_let_is_a_strict_final():
    """As ruled a class-body `let` is today's `@final` field made strict: where today's `@final` is
    refused, the `let` is refused; where it runs, the `let` runs unless `__init__` does not assign it
    exactly once on every path, or it rests on the default."""
    stricter = Counter()
    for s in ALL:
        if s.kind != "let":
            continue
        final = judge(replace(s, kind="final"), "today")
        let = judge(s, "ruled")
        if predict(final).startswith("refused:"):
            assert predict(let).startswith("refused:"), s.key()
        elif predict(let).startswith("refused:"):
            stricter[tuple(sorted({c.id for c, _ in let.fired}))] += 1
        else:
            assert predict(let) == predict(final), s.key()
    assert stricter == {
        ("strict-assigned-twice",): 28,
        ("strict-not-on-every-path",): 11,
        ("strict-not-on-every-path", "strict-read-before-assignment"): 1,
        ("strict-assigned-twice", "strict-not-on-every-path"): 1,
        ("strict-read-before-assignment",): 3,
    }
    # and `@static let` is today's `@static @final` with the checker's gap closed: every store refused
    for s in ALL:
        if s.kind == "static_let":
            assert predict(judge(s, "ruled")) == predict(
                judge(replace(s, kind="static_final"), "today")
            ), s.key()


# ---- the cache against the compiler under test ---------------------------------------------------
LIVE_EVERY = 8


@pytest.mark.semantic_live
def test_the_member_cache_is_what_this_compiler_does():
    """A sample of the cache, measured again where a compiler is built: a difference means the cache is
    stale, so `python3 -m build_tools.semantic_model.measure_members --fresh` and judge what moved."""
    from concurrent.futures import ThreadPoolExecutor

    from build_tools.ruling_evidence import EvidenceError
    from build_tools.semantic_model.measure import measure_sharpy_stable

    sample = sorted(ALL, key=lambda s: s.key())[::LIVE_EVERY]
    assert {s.kind for s in sample} == set(members.MEMBER_KINDS) and {
        s.site for s in sample
    } == set(members.SITES)
    try:
        measure_sharpy_stable(render(sample[0]))
    except EvidenceError as exc:
        if "no built compiler" in str(exc):
            pytest.skip(str(exc))
        raise
    with ThreadPoolExecutor(4) as pool:
        live = list(pool.map(lambda s: measure_sharpy_stable(render(s)), sample))
    stale = [
        (s.key(), SEEN[s.key()]["sharpy"], now)
        for s, now in zip(sample, live)
        if SEEN[s.key()]["sharpy"] != now
    ]
    assert stale == [], f"measured at {CACHE.get('compiler_sha')}; stale: {stale[:5]}"
