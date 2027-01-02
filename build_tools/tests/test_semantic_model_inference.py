"""Gates on piece 7 of the semantic model, slice 3 (build_tools/semantic_model/inference.py, inference_today.py): what a
type parameter stands for.

The cache `measured/inference.json` holds what sharpyc and Roslyn did with each program, so these tests need no compiler.
test_semantic_model_pieces.py holds the gates all pieces share.
"""

from __future__ import annotations

import functools
import re
from collections import Counter
from dataclasses import replace

from build_tools.semantic_model import inference, measure_pieces, typemodel
from build_tools.semantic_model.binding import STAGES
from build_tools.semantic_model.inference import (
    BASE, CLAIMS, CONSTRAINTS, ROUTES, facts, judge, no_csharp, predict, render, shapes,
)  # fmt: skip
from build_tools.semantic_model.inference_today import DEFECTS, inferred, today, typed
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.pieces import did as recorded
from build_tools.semantic_model.pieces import with_cell

from .semantic_model_support import LIVE_EVERY, allows, names_of, readers

ALL = list(shapes())
BY_KEY = {s.key(): s for s in ALL}
SEEN = load(measure_pieces.cache_path("inference"))["observations"]


@functools.cache
def said(s):
    return predict(judge(s))


@functools.cache
def did(s) -> str:
    return recorded(SEEN[s.key()])


@functools.cache
def done(s):
    return today(s), typed(s)


def outcome(seen: str) -> str:
    kind = seen.split(":")[0]
    return kind if kind in ("runs", "raises") else "crashes" if "SPY0908" in seen else "refused"


def types(key: str) -> str:
    return inference.typed(facts(BY_KEY[key]))


# ---- the shapes ----------------------------------------------------------------------------------
def test_the_shapes():
    assert len(ALL) == len(BY_KEY) == 5795
    assert Counter(s.route for s in ALL) == {"function": 5443, **dict.fromkeys((r for r in ROUTES if r != "function"), 44)}


def test_a_program_is_its_shape_written_out():
    assert render(BY_KEY["function [T](a: list(T), b: T) <- (list(int64), 7)"]) == (
        "class R[T]:\n    pass\ndef f[T](a: list[T], b: T) -> R[T]:\n    print(a)\n    print(b)\n    return R[T]()\n"
        "def go(s0: list[int64]) -> None:\n    f(s0, 7)\ndef main() -> None:\n    go([7])\n"
    )
    assert render(BY_KEY["constructor [T](a: T, b: T) <- (7, b=int64)"]) == (
        "class C[T]:\n    def __init__(self, a: T, b: T) -> None:\n        print(a)\n        print(b)\n"
        "def go(s1: int64) -> None:\n    C(7, b=s1)\ndef main() -> None:\n    go(7)\n"
    )


# ---- the model against itself --------------------------------------------------------------------
def test_every_claim_decides_a_shape():
    counts = {stage: Counter(c.id for s in ALL for c, _ in judge(s, stage).fired) for stage in STAGES}
    assert counts["today"] == {
        "the-type-is-inferred": 1814, "nothing-says-the-type": 550, "the-closed-slot-refuses": 1574, "no-one-type": 1486,
        "a-constraint-is-not-met": 118, "all-type-arguments-or-none": 11, "another-overload-is-called": 242,
    }  # fmt: skip
    # once a `T | None` may be passed into a `T` (#2674), more calls run
    assert {k: n - counts["today"][k] for k, n in counts["ruled"].items() if n != counts["today"][k]} == {
        "the-type-is-inferred": 75, "the-closed-slot-refuses": -75,
    }


def test_no_claim_names_a_row():
    """A guard reads a property and never the name of a route, a type, a source or a constraint; so do the facts."""
    codes = [(c.id, fn) for c in CLAIMS for fn in (c.guard, c.verdict)]
    codes += readers(inference.Facts, "settle", "meets", "misfit", "how")
    codes += [(f.__name__, f) for f in (inference.says, inference.said, typemodel.is_value, typemodel.holds, typemodel.common)]
    assert {"bounds", "closed", "unmet", "other", "settle"} <= {n for n, _ in codes}
    rows = set(ROUTES) | set(CONSTRAINTS) | set(typemodel.HEADS) | set(inference.SOURCES)
    # a property of HEADS that is a row too, and `none`, which is "call" for a `None()`
    assert [(who, x) for who, fn in codes for x in names_of(fn) if x in rows] == [
        ("settle", "loose"), ("meets", "loose"), ("misfit", "loose"), ("unsaid_codes", "call"), ("says", "loose"), ("said", "strict"),
        ("is_value", "loose"), ("common", "strict"),
    ]  # fmt: skip
    assert "int" in names_of(lambda s, f: s.args[0].source == "int")  # the control


def test_the_order_of_the_arguments_changes_nothing():
    """C#'s rule has no first argument: two parameters of one type take the two arguments in either order."""
    asked = 0
    for s in ALL:
        if len(s.args) == len(s.params) == 2 and s.params[0].type == s.params[1].type and not any(a.name for a in s.args):
            other = replace(s, args=s.args[::-1])
            assert set(facts(s).closed.items()) == set(facts(other).closed.items()), s.key()
            assert outcome(said(s)[0]) == outcome(said(other)[0]), s.key()
            asked += s != other
    assert asked == 1874


def test_the_callee_changes_nothing():
    """A call is answered as the same call of a function, and its type parameters stand for the same."""
    asked = [s for s in ALL if s.route != "function"]
    for s in asked:
        same = replace(s, route="function")
        assert set(said(same)) <= set(said(s)) and facts(same).closed == facts(s).closed, s.key()
    assert len(asked) == 44 * (len(ROUTES) - 1)


def test_every_cell_of_a_constraint_is_needed():
    asked = [s for s in ALL if s.variables[0].constraint]
    other = {"value": (None, True, False), "base": ("", "IShape"), "made": (True, False)}
    moved = {(name, prop, value): sum(predict(judge(s, model=with_cell(BASE, "constraints", name, prop, value))) != said(s)
                                      for s in asked if s.variables[0].constraint == name)
             for name, row in CONSTRAINTS.items() for prop, values in other.items() for value in values
             if value != row[prop]}  # fmt: skip
    assert [k for k, n in moved.items() if not n] == [("struct", "made", True)]  # each value type has a constructor


# ---- the model against C# ------------------------------------------------------------------------
# nothing says the type, or what is said is no one type; an argument; a constraint; the number of type arguments
REFUSALS = {"CS0411", "CS1503", "CS0452", "CS0453", "CS0310", "CS0311", "CS0313", "CS0315", "CS0305"}


def test_roslyn_infers_what_the_model_infers():
    """Axiom 1: each type parameter is the same type, what C# refuses the model refuses, and where the other overload is
    called there it is called here. Nine calls are accepted here only: the page's example `F<sbyte>(xs, 7)` checks the literal
    against the type `xs` gives, and C# has an `int` for it and no answer (CS0411)."""
    answers: Counter = Counter()
    here = []
    for s in ALL:
        if no_csharp(s) is None:
            twin, (first, *_) = SEEN[s.key()]["csharp"].strip(), said(s)
            kind = outcome(first)
            if twin.startswith("runs:"):
                right = "objects" if first == "runs:objects\n" else ",".join(map(typemodel.clr, facts(s).closed.values()))
                if twin != f"runs:{right}" or kind != "runs":
                    here.append(s.key())
            else:
                assert set(re.findall(r"CS\d{4}", twin)) <= REFUSALS, s.key()
                if kind == "runs":
                    here.append(s.key())
            answers[twin.split(":")[0]] += 1
    assert len(here) == 9 and all("list(uint8)" in k and ("7" in k or "const int" in k) for k in here)
    assert answers == {"runs": 1107, "refused": 1795}


def test_roslyn_refuses_what_needs_a_check():
    """Once a `T | None` goes into a `T` with a check (R-OP), C# and the model differ there too: at a slot that something else
    has closed. That conversion never says what `T` is."""
    def more(s) -> bool:
        return (no_csharp(s) is None and outcome(said(s)[0]) == "refused" and outcome(predict(judge(s, "ruled"))[0]) == "runs")

    moved = [s for s in ALL if more(s)]
    assert all(SEEN[s.key()]["csharp"].startswith("refused") for s in moved) and len(moved) == 11
    assert all(s.written or any(b.exact for b in facts(s).bounds) for s in moved)


def test_csharp_infers_again_as_roslyn_does():
    """What inference_today.py says of a C# call without type arguments, against Roslyn's answer to each."""
    asked = [s for s in ALL if no_csharp(s) is None and not (s.written or s.beside or any(v.constraint for v in s.variables))]
    for s in asked:
        twin, (closed, code) = SEEN[s.key()]["csharp"].strip(), inferred(s)
        if code:  # of a `params` call Roslyn may report the unexpanded form, where the argument is no array
            codes, rest = set(re.findall(r"CS\d{4}", twin)), s.params[-1].kind == "rest"
            assert codes == {code} or rest and codes == {"CS1503"}, s.key()
        else:
            assert twin == f"runs:{','.join(typemodel.clr(closed[v.name]) for v in s.variables)}", s.key()
    assert len(asked) == 2217


# ---- the model against the compiler --------------------------------------------------------------
def test_the_compiler_is_the_model_with_its_defects():
    """With all of DEFECTS `today` is what `sharpyc run` did with each of the shapes, to the last error code; with none of
    them it does what the model allows."""
    assert [(s.key(), done(s)[0]) for s in ALL if done(s)[0] != did(s)] == []
    for s in ALL:
        assert allows(said(s), today(s, ())), s.key()


def test_the_checker_infers_what_it_is_said_to():
    """What a call prints does not show what its type parameters stand for. The cache has the checker's answer for each call
    that runs: the type of the result, None where it took the other overload, or CS0029 where it has none."""
    asked = [s for s in ALL if "type" in SEEN[s.key()]]
    assert [s.key() for s in asked if done(s)[1] != SEEN[s.key()]["type"]] == []
    right = [s for s in asked if allows(said(s), did(s))]
    wanted = {s: "None" if said(s) == ("runs:objects\n",) else inference.typed(facts(s)) for s in right}
    assert [s.key() for s in right if typed(s, ()) != wanted[s]] == []
    # these print what they should, and the checker has another type for them
    other = Counter(s.route if s.route == "call" else "beside" if s.beside else SEEN[s.key()]["type"]
                    for s in right if typed(s, ()) != SEEN[s.key()]["type"])  # fmt: skip
    assert len(asked) == 1473
    assert other == {"uint8": 9, "float32": 1, "Base": 1, "Derived": 1, "CS0029": 8, "int32": 4, "call": 20, "beside": 7}


def test_each_defect_is_needed():
    """The shapes each explains, which the others do not. A fix of the compiler takes its count to nought in a new
    measurement, and the row is deleted."""
    def moves(s, defects) -> bool:
        return (today(s, defects), typed(s, defects)) != done(s)

    def of(d):
        """The shapes its cells can move: those of their routes."""
        routes = {row for table, row, _, _ in d.cells if table == "steps"}
        return [s for s in ALL if s.route in (routes or ROUTES)]

    counts = {}
    for d in DEFECTS:  # each cell moves a shape
        rest = tuple(x for x in DEFECTS if x is not d)
        counts[d.id] = sum(moves(s, rest) for s in of(d))
        for c in d.cells if len(d.cells) > 1 else ():
            less = (*rest, replace(d, cells=tuple(x for x in d.cells if x != c)))
            assert any(moves(s, less) for s in of(d) if c[0] != "steps" or s.route == c[1]), (d.id, c)
    assert counts == {
        "the-first-argument-decides": 2601, "a-rest-says-one-thing": 81, "an-untyped-argument-does-not-wait": 476,
        "an-item-has-no-slot": 2, "an-iterable-is-no-slot": 3, "a-constraint-is-half-asked": 32, "a-member-goes-on": 52,
        "a-constructor-without-arguments": 2, "a-member-call-is-written-bare": 32, "a-generic-call-dunder-is-open": 44,
        "a-keyword-is-not-asked": 24, "type-arguments-are-an-index": 94, "an-interface-method-is-two": 6,
        "a-list-of-nullables-is-a-list": 3, "none-is-an-object": 18, "an-optional-varies": 18, "a-lone-none-is-the-array": 2,
        "csharp-wraps-a-bare-value": 26, "a-closed-slot-ties": 10,
    }  # fmt: skip


def test_what_the_defects_do():
    """The differences from the model, by what the model says and what the compiler does."""
    assert Counter((outcome(said(s)[0]), outcome(did(s))) for s in ALL if not allows(said(s), did(s))) == {
        ("refused", "crashes"): 70, ("refused", "runs"): 27, ("runs", "refused"): 580, ("refused", "refused"): 243,
        ("runs", "crashes"): 29, ("runs", "raises"): 1, ("refused", "raises"): 1, ("runs", "runs"): 18,
    }  # fmt: skip


def test_what_the_order_decides():
    """The chief one, by example: the same two arguments in the two orders."""
    def both(a: str, b: str):
        return [did(BY_KEY[f"function [T](a: T, b: T) <- ({x}, {y})"]).split("\n")[0] for x, y in ((a, b), (b, a))]

    assert both("Base", "Derived") == ["runs:base", "SPY0220"] and types("function [T](a: T, b: T) <- (Derived, Base)") == "Base"
    assert both("int64", "int") == ["runs:7", "SPY0220"] and types("function [T](a: T, b: T) <- (int, int64)") == "int64"
    assert both("int", "loose(int)") == ["SPY0237", "SPY0237"]
    assert types("function [T](a: T, b: T) <- (int, loose(int))") == "int32 | None"


def test_the_live_sample_has_every_row():
    sample = sorted(ALL, key=lambda s: s.key())[:: LIVE_EVERY["inference"]]
    assert {s.route for s in sample} == set(ROUTES)
