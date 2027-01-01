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

from build_tools.semantic_model import measure_pieces, overloads
from build_tools.semantic_model.binding import STAGES
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.overloads import BASE, CLAIMS, CRITERIA, ROUTES, judge, no_csharp, predict, render, shapes
from build_tools.semantic_model.overloads_today import DEFECTS, RIGHT, picks, today
from build_tools.semantic_model.pieces import did as recorded

from .semantic_model_support import LIVE_EVERY, allows, names_of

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


def outcome(seen: str) -> str:
    return "runs" if seen.startswith("runs:") else "crashes" if "SPY0908" in seen else "refused"


def agrees(s) -> bool:
    return allows(said(s), did(s))


def moved(model) -> list:
    return [s.key() for s in RANKED if predict(judge(s, model=model)) != said(s)]


# ---- the shapes ----------------------------------------------------------------------------------
def test_the_shapes():
    assert len(ALL) == len(BY_KEY) == 8786
    assert Counter(s.route for s in ALL) == {
        "function": 6925, **dict.fromkeys(("nested", "method", "self", "inherited", "static", "interface", "call"), 144),
        **dict.fromkeys(("constructor", "struct", "self-init", "super-init"), 136), "split": 141, "add": 84, "getitem": 84,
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
            "best-candidate": 6203, "ambiguous": 262, "keyword-nobody-binds": 835, "argument-nobody-takes": 879,
            "candidates-disagree": 426, "one-name-in-a-function": 144, "one-signature": 13, "one-clr-signature": 24,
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
        "identity": 4, "better-target": 506, "signed-target": 30, "not-variadic-of-another-size": 46, "no-default": 54,
        "not-generic": 4, "not-variadic": 94, "longer-variadic": 38, "declared-shape": 10,
    }  # fmt: skip


def test_the_order_of_the_criteria():
    """Each two neighbours changed. Three pairs never meet: the first is asked at one argument and the second of the whole
    call; the second has one default and the other two sizes; and of two candidates one or both have a `*rest`."""
    names, free = list(CRITERIA), []
    for i, (a, b) in enumerate(zip(names, names[1:])):
        order = [*names[:i], b, a, *names[i + 2 :]]
        if not moved(replace(BASE, criteria={k: CRITERIA[k] for k in order})):
            free.append((a, b))
    assert free == [("signed-target", "not-variadic-of-another-size"), ("no-default", "not-generic"),
                    ("not-variadic", "longer-variadic")]  # fmt: skip


def test_which_criteria_want_equal_types():
    """The page's "gated on sequence equivalence", and on as many parameters for the call, turned for each row that compares
    whole candidates. Where the sizes differ, `not-variadic-of-another-size` has said what `not-variadic` would."""
    idle = [
        (k, gate) for k, row in CRITERIA.items() for gate in ("even", "counts")
        if not row["at"] and not moved(replace(BASE, criteria={**CRITERIA, k: {**row, gate: not row[gate]}}))
    ]  # fmt: skip
    assert idle == [("not-variadic", "counts")]


# ---- the model against C# ------------------------------------------------------------------------
# a call no candidate takes, an ambiguous one, and two methods with one signature: no other error is an answer
REFUSALS = {"CS1503", "CS1501", "CS7036", "CS1739", "CS1744", "CS0411", "CS0121", "CS0111"}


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
                assert set(re.findall(r"CS\d{4}", twin)) <= REFUSALS, s.key()
                assert first.startswith("refused:"), s.key()
                assert ("CS0111" in twin) == (first == "refused:SPY0355"), s.key()
                assert "CS0111" in twin or ("CS0121" in twin) == (first == "refused:SPY0353"), s.key()
            answers[twin.split(":")[0]] += 1
    assert answers == {"runs": 4639, "refused": 1251}


# ---- the model against the compiler --------------------------------------------------------------
def test_the_compiler_is_the_model_with_its_defects():
    """With all of DEFECTS `today` is what `sharpyc run` did with each of the shapes, to the last error code; with none of
    them it does what the model allows."""
    assert [(s.key(), done(s)) for s in ALL if done(s) != did(s)] == []
    for s in ALL:
        right = today(s, ())
        assert allows(said(s), right), s.key()


def test_the_checker_picks_what_it_is_said_to():
    """C# picks again, so what runs does not show what the checker picked and typed the call as. The cache has its answer for
    each call that runs and whose count fits two candidates, but for an `__init__`, which has no type of its own. Through an
    interface the checker picks none: the refusal is C#'s (CS0029)."""
    asked = [s for s in ALL if "picked" in SEEN[s.key()]]
    assert [s.key() for s in asked if picks(s) != SEEN[s.key()]["picked"]] == []
    assert {s.route for s in asked if picks(s) == "CS0029"} == {"interface"}
    asked = [s for s in asked if s.route != "interface"]
    right = [s for s in asked if said(s)[0].startswith("runs:")]
    assert [s.key() for s in right if picks(s, ()) != str(overloads.facts(s).best)] == []
    # C# mends these: the program runs the right overload, though the checker picked and typed the other
    other = [s for s in right if agrees(s) and SEEN[s.key()]["picked"] != str(overloads.facts(s).best)]
    assert (len(asked), len(other)) == (5064, 34)


def test_each_defect_is_needed():
    """The shapes each explains, which the others do not. A fix of the compiler takes its count to nought in a new
    measurement, and the row is deleted. Each names its open tracker and the cells the compiler has."""
    assert [d.id for d in DEFECTS if not re.fullmatch(r"#\d+", d.issue) or not d.cells or d.guard] == []
    for d in DEFECTS:  # no cell restates the model's
        assert [c for c in d.cells if getattr(RIGHT, c[0])[c[1]][c[2]] == c[3]] == [], d.id

    def of(cells):
        """The shapes the cells can move: those of their routes."""
        routes = {row for table, row, _, _ in cells if table == "steps"}
        return [s for s in ALL if s.route in (routes or ROUTES)]

    def moves(s, defects) -> bool:
        return today(s, defects) != done(s) or "picked" in SEEN[s.key()] and picks(s, defects) != picks(s)

    def needed(cell, less) -> bool:
        """Without it some shape moves; or a criterion that compares two arguments is asked of two candidates, and fails."""
        try:
            return any(moves(s, less) for s in of([cell]))
        except (AttributeError, TypeError):
            assert cell[0] == "criteria"
            return True

    for d in DEFECTS:  # each cell of a route moves a shape of it, and each of a criterion any
        rest = [x for x in DEFECTS if x is not d]
        for c in d.cells if len(d.cells) > 1 else ():
            assert needed(c, [*rest, replace(d, cells=tuple(x for x in d.cells if x != c))]), (d.id, c)
    assert {d.id: sum(moves(s, [x for x in DEFECTS if x is not d]) for s in of(d.cells)) for d in DEFECTS} == {
        "a-rest-is-no-part-of-a-signature": 456, "a-repeat-has-three-codes": 404, "a-refused-declaration-cascades": 330,
        "an-interface-has-one-size": 38, "an-interface-reads-no-types": 92, "the-base-class-is-not-asked": 43,
        "a-position-fills-a-keyword-only": 62, "a-literal-takes-an-overloads-type": 30, "missing-is-only-counted": 77,
        "signatures-are-compared-as-written": 22, "only-first-complaints-are-compared": 156,
        "a-call-names-the-first-overload": 25, "csharp-knows-no-keyword-only": 38, "csharp-wraps-a-bare-value": 117,
        "none-is-an-object": 62, "one-indexer-for-two": 6, "unsigned-ties-with-nullable": 20, "a-shape-is-compared-first": 10,
        "a-rest-counts-as-one": 42,
    }  # fmt: skip


def test_what_the_defects_do():
    """The 1,267 differences from the model, by what the model says and what the compiler does."""
    assert Counter((outcome(said(s)[0]), outcome(did(s))) for s in ALL if not agrees(s)) == {
        ("runs", "refused"): 420, ("runs", "crashes"): 101,  # right calls that do not compile
        ("runs", "runs"): 56,  # right calls that run another overload
        ("refused", "runs"): 98, ("refused", "crashes"): 104, ("refused", "refused"): 488,
    }  # fmt: skip

    def why(s) -> str:
        kinds = {p.kind for c in s.candidates for p in c}
        return ("None" if s.args[0].source == "None" else "strict" if "strict(int)" in {c[0].type for c in s.candidates if c}
                else "keyword-only" if "named" in kinds else "other")  # fmt: skip

    silent = [s for s in ALL if did(s).startswith("runs:") and not agrees(s)]
    assert Counter((outcome(said(s)[0]), why(s)) for s in silent) == {
        ("refused", "None"): 61, ("refused", "keyword-only"): 21, ("refused", "other"): 16,
        ("runs", "strict"): 35, ("runs", "keyword-only"): 17, ("runs", "other"): 4,
    }  # fmt: skip


def test_the_live_sample_has_every_row():
    sample = sorted(ALL, key=lambda s: s.key())[:: LIVE_EVERY["overloads"]]
    assert {s.route for s in sample} == set(ROUTES)
