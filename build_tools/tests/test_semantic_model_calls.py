"""Gates on piece 7 of the semantic model (build_tools/semantic_model/calls.py, calls_today.py), slice 1: which
argument of a call fills which parameter.

The cache `measured/calls.json` holds what sharpyc, CPython and Roslyn did with each program, so these tests need
no compiler. test_semantic_model_pieces.py holds the gates all pieces share.
"""

from __future__ import annotations

import functools
import re
from collections import Counter
from dataclasses import replace

from build_tools.semantic_model import calls, measure_pieces
from build_tools.semantic_model.binding import STAGES
from build_tools.semantic_model.calls import (
    BASE,
    CLAIMS,
    GIVES,
    KINDS,
    RESOLUTIONS,
    ROUTES,
    facts,
    judge,
    no_csharp,
    predict,
    render,
    shapes,
)
from build_tools.semantic_model.calls_today import DEFECTS, RIGHT, bind, by_position, csharp_order, lower, many, refused, today
from build_tools.semantic_model.calls_today import did as recorded
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.pieces import with_cell

from .semantic_model_support import LIVE_EVERY, kind, names_of

ALL = list(shapes())
BY_KEY = {s.key(): s for s in ALL}
CACHE = load(measure_pieces.cache_path("calls"))
SEEN = CACHE["observations"]


@functools.cache
def said(s):
    return predict(judge(s))


def did(s) -> str:
    return SEEN[s.key()]["sharpy"]


def agrees(s) -> bool:
    """It runs and prints what the model says, or each code it reports is one the model allows."""
    seen = recorded(SEEN[s.key()])
    return seen in said(s) if seen.startswith("runs:") else {f"refused:{c}" for c in seen.split(",")} <= set(said(s))


# ---- the shapes ----------------------------------------------------------------------------------
def test_the_shapes():
    assert len(ALL) == len(BY_KEY) == 8996
    by = Counter(s.route for s in ALL)
    assert by.pop("function") == 3826 and set(by) == set(ROUTES) - {"function"} and set(by.values()) == {470}
    assert max(s.gives.count(g) for s in ALL for g in ("*t", "*l")) == 1  # a program declares one `t` and one `l`
    assert {p.kind for s in ALL for p in s.params} == set(KINDS) and {g for s in ALL for g in s.gives} == set(GIVES)


def test_a_program_is_its_shape_written_out():
    assert render(BY_KEY["function (a, /, *rest, b=) <- (v, *l, b=)"]) == (
        "def f(a: int, /, *rest: int, b: int = -2) -> None:\n    print(a, [x for x in rest], b)\n"
        "def main() -> None:\n    l: list[int] = [2, 3]\n    f(1, *l, b=12)\n"
    )
    assert render(BY_KEY["super (a, *, b) <- (v, b=)"]) == (
        "class B:\n    @virtual\n    def m(self, a: int, *, b: int) -> None:\n        print(a, b)\n"
        "class C(B):\n    @override\n    def m(self, a: int, *, b: int) -> None:\n        super().m(1, b=12)\n"
        "def main() -> None:\n    C().m(0, b=0)\n"
    )


# ---- the model against itself --------------------------------------------------------------------
def test_every_claim_decides_a_shape():
    for stage in STAGES:  # no ruling changes a call yet: the stages are one
        fired = Counter(c.id for s in ALL for c, _ in judge(s, stage).fired)
        assert set(fired) == {c.id for c in CLAIMS} and len(CLAIMS) == 10


def test_every_resolution_removes_a_code():
    """Each is needed: without it some shape would allow a keyword code the specification puts after the count."""
    for r in RESOLUTIONS:
        model = replace(BASE, resolutions=tuple(x for x in RESOLUTIONS if x is not r))
        assert any(set(predict(judge(s, model=model))) > set(said(s)) for s in ALL), r


def test_no_claim_names_a_row():
    """A guard reads a property and never the name of a kind, an argument or a route; so do the facts."""
    rows = set(KINDS) | set(GIVES) | set(ROUTES)
    codes = [(c.id, fn) for c in CLAIMS for fn in (c.guard, c.verdict)]
    of = vars(calls.Facts)
    codes += [(n, getattr(f, "fget", None) or getattr(f, "func", None) or f) for n, f in of.items()
              if isinstance(f, (property, functools.cached_property)) or n in ("has", "named", "required")]  # fmt: skip
    assert {"walk", "surplus", "missing", "bound", "empty", "has"} <= {n for n, _ in codes}
    assert [(who, s) for who, fn in codes for s in names_of(fn) if s in rows] == []
    assert "rest" in names_of(lambda s, f: s.params[0].kind in ("only", "rest"))  # the control


def test_every_cell_moves_a_shape():
    """Each boolean of the tables turned, and each known count made unknown or one more."""
    cells = [("kinds", row, prop, not v) for row, props in KINDS.items() for prop, v in props.items()]
    cells += [("gives", row, "count", n) for row in GIVES for n in {None, 1, 2, 3} - {GIVES[row]["count"]}]
    cells += [("routes", row, "empty", not props["empty"]) for row, props in ROUTES.items()]
    assert len(cells) == 12 + 9 + 12
    for table, row, prop, value in cells:
        model = with_cell(BASE, table, row, prop, value)
        about = (s for s in ALL if row in {"kinds": {p.kind for p in s.params}, "gives": s.gives, "routes": {s.route}}[table])
        assert any((j := judge(s, model=model)).status != "derived" or predict(j) != said(s) for s in about), (table, row, prop)


def test_an_order_of_keywords_changes_nothing():
    """"Named arguments, in any order": the same keywords in another order give the same verdict."""
    for s in ALL:
        if len(s.names) > 1:
            assert set(predict(judge(replace(s, names=s.names[::-1])))) == set(said(s)), s.key()


# ---- the model against the compiler --------------------------------------------------------------
def test_the_compiler_is_the_model_with_its_defects():
    """With all of DEFECTS `today` is what `sharpyc run` did with each of the shapes, to the last error code; with
    none of them it does what the model allows."""
    assert [(s.key(), today(s)) for s in ALL if today(s) != recorded(SEEN[s.key()])] == []
    for s in ALL:
        right = today(s, ())
        assert right == said(s)[0] or {f"refused:{c}" for c in right.split(",")} <= set(said(s)), s.key()
    # an entry's first code is one of its codes
    assert [k for k, v in SEEN.items() if "codes" in v and kind(v["sharpy"]).split(":")[1] not in v["codes"]] == []


def test_each_defect_is_needed():
    """The shapes each explains, which the others do not. A fix of the compiler takes its count to nought
    in a new measurement, and the row is deleted. Each names its open tracker and the cells the compiler has."""
    assert [d.id for d in DEFECTS if not re.fullmatch(r"#\d+", d.issue) or not d.cells or d.guard] == []
    for d in DEFECTS:  # no cell restates the model's
        assert [c for c in d.cells if getattr(RIGHT, c[0])[c[1]][c[2]] == c[3]] == [], d.id
    assert {d.id: sum(today(s, [x for x in DEFECTS if x is not d]) != recorded(SEEN[s.key()]) for s in ALL)
            for d in DEFECTS} == {
        "missing-is-only-counted": 792, "a-position-fills-a-keyword-only": 224, "keywords-are-not-looked-at": 90,
        "a-keyword-before-the-count": 378, "a-base-call-forgets-its-spread": 60, "a-list-counts-as-one": 1261,
        "the-rest-fills-a-default": 127, "a-spread-is-not-its-items": 466, "super-names-no-argument": 158,
        "a-base-call-loses-its-tuple": 17,
        "a-struct-wants-its-arguments": 11, "a-struct-skips-its-defaults": 6,
    }  # fmt: skip


def test_the_rest_fills_a_default_only_where_there_is_one():
    """A defect's row is about what it says: with that one alone, every shape that differs has a `*rest`."""
    alone = [d for d in DEFECTS if d.id == "the-rest-fills-a-default"]
    differ = [s for s in ALL if today(s, alone) != today(s, ())]
    assert differ and all(any(p.kind == "rest" for p in s.params) for s in differ)


def test_the_compiler_side_names_no_row_but_the_spreads():
    """Kinds and routes are read by their properties there too; a tuple and a list are C# values of their own."""
    rows = set(KINDS) | set(ROUTES)
    assert [(fn.__name__, s) for fn in (many, by_position, refused, csharp_order, lower, bind, today)
            for s in names_of(fn) if s in rows] == []  # fmt: skip


def test_what_the_defects_do():
    """The 2,110 differences from the model, by what the model says and what the compiler does."""
    differs = Counter((kind(said(s)[0]).split(":")[0], kind(did(s))) for s in ALL if not agrees(s))
    codes = Counter({k: n for k, n in differs.items() if k[1].startswith("refused:") and k[0] == "refused"})
    assert sum(codes.values()) == 733  # refused, with a code the specification does not give
    assert differs - codes == {
        ("refused", "runs"): 179,  # wrong calls that run
        ("runs", "runs"): 82,  # right calls that print another value
        ("refused", "crashes:SPY0908"): 686, ("refused", "crashes:SPY0518"): 84,
        ("runs", "crashes:SPY0908"): 249, ("runs", "crashes:SPY0518"): 86, ("runs", "refused:SPY0224"): 11,
    }  # fmt: skip
    # the wrong calls that run: most lack a required keyword-only parameter, on every route
    wrong = [s for s in ALL if said(s)[0].startswith("refused:") and did(s).startswith("runs:")]
    lacking = [s for s in wrong if any(p.kind == "named" and not p.optional and p.name not in s.names for p in s.params)]
    assert len(lacking) == 135 and {s.route for s in lacking} == set(ROUTES)
    # the values nobody asked for: a struct that skips its `__init__`, or a `*rest` and a parameter left to its default
    other = [s for s in ALL if said(s)[0].startswith("runs:") and did(s).startswith("runs:") and did(s) not in said(s)]
    assert sum(did(s) == "runs:" for s in other) == 6
    # a struct made of nothing runs no `__init__`, so nothing is printed: no measurement says so yet (#2023)
    nothing = [s for s in ALL if facts(s).empty]
    assert len(nothing) == 11 and {(said(s), did(s)) for s in nothing} == {(("runs:",), "refused:SPY0224")}
    assert all(did(s) == "runs:" or any(p.kind == "rest" for p in s.params) and any(p.optional and p.name not in s.names for p in s.params)
               for s in other)  # fmt: skip


# ---- the model against python and C# -------------------------------------------------------------
def test_python_binds_each_call_as_the_model_does():
    """The same answer, and the same output where it runs, but for three rules Sharpy writes of its own, each
    a property of the call."""
    differs: Counter = Counter()
    for s in ALL:
        twin, f = SEEN[s.key()]["python"], facts(s)
        assert twin.startswith("runs:") or twin in ("raises:TypeError", "refused:SyntaxError"), s.key()
        if twin != said(s)[0] and (twin.startswith("runs:") or said(s)[0].startswith("runs:")):
            differs["a struct made of nothing" if f.empty else "a list has no length" if f.uncounted
                    else "`rest=` by name" if "rest" in s.names else s.key()] += 1  # fmt: skip
    assert differs == {"a struct made of nothing": 11, "a list has no length": 219, "`rest=` by name": 79}


def test_roslyn_binds_each_call_as_the_model_does():
    """Axiom 1: of the calls C# can write, it runs the same ones with the same output."""
    answers: Counter = Counter()
    for s in ALL:
        if no_csharp(s) is None:
            twin = SEEN[s.key()]["csharp"]
            assert twin == said(s)[0] or twin.startswith("refused:CS") and said(s)[0].startswith("refused:"), s.key()
            answers[twin.split(":")[0]] += 1
    assert answers == {"runs": 102, "refused": 262}


def test_the_live_sample_has_every_row():
    sample = sorted(ALL, key=lambda s: s.key())[:: LIVE_EVERY["calls"]]
    assert {s.route for s in sample} == set(ROUTES) and {g for s in sample for g in s.gives} == set(GIVES)
    assert {p.kind for s in sample for p in s.params} == set(KINDS)
