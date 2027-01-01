"""Gates on piece 7 of the semantic model, slice 2 (build_tools/semantic_model/overloads.py, overloads_today.py): which of
several overloads a call picks.

The cache `measured/overloads.json` holds what sharpyc and Roslyn did with each program, so these tests need no compiler.
test_semantic_model_pieces.py holds the gates all pieces share.
"""

from __future__ import annotations

import functools
import re
from collections import Counter
from dataclasses import replace

from build_tools.semantic_model import measure_pieces, overloads, overloads_today
from build_tools.semantic_model.binding import STAGES
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.overloads import BASE, CLAIMS, CRITERIA, ROUTES, judge, no_csharp, predict, render, shapes
from build_tools.semantic_model.overloads_today import DEFECTS, RIGHT, today
from build_tools.semantic_model.overloads_today import did as recorded
from build_tools.semantic_model.typemodel import ty

from .semantic_model_support import LIVE_EVERY, names_of

ALL = list(shapes())
BY_KEY = {s.key(): s for s in ALL}
SEEN = load(measure_pieces.cache_path("overloads"))["observations"]
# the shapes a changed criterion could move: a candidate runs, or several could
RANKED = [s for s in ALL if s.route == "function" and len(overloads.facts(s).applicable) > 1]


@functools.cache
def said(s):
    return predict(judge(s))


@functools.cache
def did(s) -> str:
    return recorded(SEEN[s.key()])


@functools.cache
def done(s) -> str:
    return today(s)


def kind(seen: str) -> str:
    return "runs" if seen.startswith("runs:") else "crashes" if "SPY0908" in seen else "refused"


def agrees(s) -> bool:
    """It runs the candidate the model picks, or each code it reports is one the model allows."""
    return did(s) in said(s) if kind(did(s)) == "runs" else {f"refused:{c}" for c in did(s).split(",")} <= set(said(s))


def moved(model) -> list:
    return [s.key() for s in RANKED if predict(judge(s, model=model)) != said(s)]


# ---- the shapes ----------------------------------------------------------------------------------
def test_the_shapes():
    assert len(ALL) == len(BY_KEY) == 7414
    assert Counter(s.route for s in ALL) == {
        "function": 5999, **dict.fromkeys(("nested", "method", "self", "inherited", "static", "interface", "call"), 110),
        **dict.fromkeys(("constructor", "struct", "self-init", "super-init"), 102), "split": 109, "add": 64, "getitem": 64,
    }  # fmt: skip


def test_the_order_of_declaration_changes_nothing():
    """"Resolution is independent of declaration order": each pair is a shape in both orders, with one answer."""
    for s in ALL:
        if s.route not in ("split", "nested"):  # a split pair's order is its classes
            other = replace(s, candidates=s.candidates[::-1])
            if s.key() in BY_KEY and other.key() in BY_KEY:
                assert said(s) == said(other), s.key()
    lone = [s.key() for s in ALL if replace(s, candidates=s.candidates[::-1]).key() not in BY_KEY]
    assert all("(a: int) | (b: str)" in k or "loose" in k for k in lone) and len(lone) == 38


def test_a_program_is_its_shape_written_out():
    assert render(BY_KEY["function (a: T) | (a: int) <- (uint8)"]) == (
        "def f[T](a: T) -> None:\n    print('a: T')\ndef f(a: int) -> None:\n    print('a: int')\n"
        "def go(s0: uint8) -> None:\n    f(s0)\ndef main() -> None:\n    go(7)\n"
    )
    assert render(BY_KEY["super-init (a: int) | (b: str) <- (b=7)"]) == (
        "class B:\n    def __init__(self, a: int) -> None:\n        print('a: int')\n"
        "    def __init__(self, b: str) -> None:\n        print('b: str')\n"
        "class C(B):\n    def __init__(self) -> None:\n        super().__init__(b=7)\n"
        "def go() -> None:\n    C()\ndef main() -> None:\n    go()\n"
    )


# ---- the model against itself --------------------------------------------------------------------
def test_every_claim_decides_a_shape():
    for stage in STAGES:  # no ruling changes a call yet: the stages are one
        assert Counter(c.id for s in ALL for c, _ in judge(s, stage).fired) == {
            "best-candidate": 5807, "ambiguous": 254, "keyword-nobody-binds": 569, "argument-nobody-takes": 475,
            "candidates-disagree": 184, "one-name-in-a-function": 110, "one-signature": 13, "one-clr-signature": 2,
        }  # fmt: skip


def test_no_claim_and_no_criterion_names_a_row():
    """A guard reads a property and never the name of a route, a type or a criterion; so do the facts."""
    codes = [(c.id, fn) for c in CLAIMS for fn in (c.guard, c.verdict)] + [(k, v["better"]) for k, v in CRITERIA.items()]
    codes += [(n, getattr(f, "fget", None) or getattr(f, "func", None) or f) for n, f in vars(overloads.Facts).items()
              if isinstance(f, (property, functools.cached_property)) or n in ("used", "variadic", "better", "better_at")]  # fmt: skip
    assert {"fills", "applicable", "best", "twins", "misnamed", "blamed", "better"} <= {n for n, _ in codes}
    rows = set(ROUTES) | set(CRITERIA) | {p.type for s in ALL for c in s.candidates for p in c}
    named = [(who, x) for who, fn in codes for x in names_of(fn) if x in rows]
    assert named == []
    assert "int" in names_of(lambda s, f: s.candidates[0][0].type == "int")  # the control


def test_every_criterion_is_needed():
    without = {k: len(moved(replace(BASE, criteria={a: b for a, b in CRITERIA.items() if a != k}))) for k in CRITERIA}
    assert without == {
        "identity": 4, "better-target": 506, "signed-target": 30, "not-variadic-of-another-size": 40, "no-default": 36,
        "not-generic": 4, "not-variadic": 60, "longer-variadic": 24, "declared-shape": 10,
    }  # fmt: skip


def test_the_order_of_the_criteria():
    """Each two neighbours changed. Three pairs never meet: no two candidates differ by both."""
    names, free = list(CRITERIA), []
    for i, (a, b) in enumerate(zip(names, names[1:])):
        order = [*names[:i], b, a, *names[i + 2 :]]
        if not moved(replace(BASE, criteria={k: CRITERIA[k] for k in order})):
            free.append((a, b))
    assert free == [("signed-target", "not-variadic-of-another-size"), ("not-variadic", "longer-variadic"),
                    ("longer-variadic", "declared-shape")]  # fmt: skip


def test_which_criteria_want_equal_types():
    """The page's "gated on sequence equivalence", turned for each row that compares whole candidates."""
    for k, row in CRITERIA.items():
        if not row["at"]:
            assert moved(replace(BASE, criteria={**CRITERIA, k: {**row, "even": not row["even"]}})), k


def test_where_the_page_is_not_csharp():
    """overload_resolution.md's eight criteria as they are written, against C#, which the page says to match: a declared
    shape is compared at each argument before a default is asked for, a `*rest` counts as one parameter, and nothing
    ranks two of them."""

    def shaped(f, x, y):
        return x.type == y.type and overloads._narrower(ty(x.param.type), ty(y.param.type))

    at = {"identity": CRITERIA["identity"], "better-target": CRITERIA["better-target"],
          "declared-shape": {"at": True, "even": False, "better": shaped}, "signed-target": CRITERIA["signed-target"]}  # fmt: skip
    whole = {"no-default": {"at": False, "even": False, "better": overloads_today._declared},
             "not-generic": CRITERIA["not-generic"], "not-variadic": CRITERIA["not-variadic"]}  # fmt: skip
    differ = moved(replace(BASE, criteria={**at, **whole}))
    assert len(differ) == 30
    generic = [k for k in differ if "T" in k]
    assert len(generic) == 4 and all("b: int=" in k for k in generic) and all("*rest" in k for k in set(differ) - set(generic))
    # with C#'s place for the shape, and C#'s count, only the missing rule for two `*rest` is left
    left = moved(replace(BASE, criteria={k: v for k, v in CRITERIA.items() if k != "longer-variadic"}))
    assert all(k.count("*rest") == 2 for k in left) and len(left) == 24


# ---- the model against C# ------------------------------------------------------------------------
def test_roslyn_picks_what_the_model_picks():
    """Axiom 1: the same candidate runs, and what C# refuses as ambiguous (CS0121) or as one signature (CS0111) the model
    refuses as that."""
    answers: Counter = Counter()
    for s in ALL:
        if no_csharp(s) is None:
            twin, (first, *_) = SEEN[s.key()]["csharp"], said(s)
            if twin.startswith("runs:"):
                assert twin == first, s.key()
            else:
                assert first.startswith("refused:"), s.key()
                assert ("CS0111" in twin) == (first == "refused:SPY0355"), s.key()
                assert "CS0111" in twin or ("CS0121" in twin) == (first == "refused:SPY0353"), s.key()
            answers[twin.split(":")[0]] += 1
    assert answers == {"runs": 4427, "refused": 899}


# ---- the model against the compiler --------------------------------------------------------------
def test_the_compiler_is_the_model_with_its_defects():
    """With all of DEFECTS `today` is what `sharpyc run` did with each of the shapes, to the last error code; with none of
    them it does what the model allows."""
    assert [(s.key(), done(s)) for s in ALL if done(s) != did(s)] == []
    for s in ALL:
        right = today(s, ())
        assert right == said(s)[0] or {f"refused:{c}" for c in right.split(",")} <= set(said(s)), s.key()


def test_each_defect_is_needed():
    """The shapes each explains, which the others do not. A fix of the compiler takes its count to nought in a new
    measurement, and the row is deleted. Each names its open tracker and the cells the compiler has."""
    assert [d.id for d in DEFECTS if not re.fullmatch(r"#\d+", d.issue) or not d.cells or d.guard] == []
    for d in DEFECTS:  # no cell restates the model's
        assert [c for c in d.cells if getattr(RIGHT, c[0])[c[1]][c[2]] == c[3]] == [], d.id

    def of(d):
        """The shapes its cells can move: those of their routes."""
        routes = {row for table, row, _, _ in d.cells if table == "steps"}
        return [s for s in ALL if s.route in (routes or ROUTES)]

    assert {d.id: sum(today(s, [x for x in DEFECTS if x is not d]) != done(s) for s in of(d)) for d in DEFECTS} == {
        "a-rest-is-no-part-of-a-signature": 384, "a-repeat-has-three-codes": 332, "a-refused-declaration-cascades": 248,
        "an-interface-has-one-size": 22, "an-interface-reads-no-types": 65, "the-base-class-is-not-asked": 22,
        "a-position-fills-a-keyword-only": 12, "a-literal-takes-an-overloads-type": 4,
        "only-first-complaints-are-compared": 48, "a-call-names-the-first-overload": 16, "csharp-knows-no-keyword-only": 18,
        "csharp-wraps-a-bare-value": 68, "one-indexer-for-two": 2, "unsigned-ties-with-nullable": 20, "two-rests-tie": 10,
    }  # fmt: skip


def test_what_the_defects_do():
    """The 737 differences from the model, by what the model says and what the compiler does."""
    assert Counter((kind(said(s)[0]), kind(did(s))) for s in ALL if not agrees(s)) == {
        ("runs", "refused"): 364, ("runs", "crashes"): 69,  # right calls that do not compile
        ("runs", "runs"): 20,  # right calls that run another overload
        ("refused", "runs"): 13, ("refused", "crashes"): 6, ("refused", "refused"): 265,
    }  # fmt: skip
    other = [s for s in ALL if kind(said(s)[0]) == kind(did(s)) == "runs" and not agrees(s)]
    nullable = [s for s in other if {"strict(int)", "object"} == {c[0].type for c in s.candidates}]
    assert len(nullable) == 12 and all(did(s) == "runs:a: strict(int)\n" for s in nullable)
    assert {s.route for s in set(other) - set(nullable)} == {"function", "getitem"}


def test_the_live_sample_has_every_row():
    sample = sorted(ALL, key=lambda s: s.key())[:: LIVE_EVERY["overloads"]]
    assert {s.route for s in sample} == set(ROUTES)
