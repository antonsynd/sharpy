"""Gates on piece 7 of the semantic model (build_tools/semantic_model/order.py, order_today.py), slice 4: the order a
call evaluates its arguments in.

The cache `measured/order.json` holds what sharpyc, CPython and Roslyn did with each program, so these tests need no
compiler. test_semantic_model_pieces.py holds the gates all pieces share.
"""

from __future__ import annotations

import functools
from collections import Counter
from dataclasses import replace

from build_tools.semantic_model import measure_pieces, order
from build_tools.semantic_model.calls_today import reorders
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.order import (
    ARGS,
    BASE,
    CLAIMS,
    ROUTES,
    Arg,
    facts,
    judge,
    no_csharp,
    predict,
    render,
    run,
    shapes,
)
from build_tools.semantic_model.order_today import DEFECTS, STATEMENTS, today
from build_tools.semantic_model.pieces import did as recorded
from build_tools.semantic_model.pieces import with_cell

from .semantic_model_support import LIVE_EVERY, names_of, readers

ALL = list(shapes())
BY_KEY = {s.key(): s for s in ALL}
SEEN = load(measure_pieces.cache_path("order"))["observations"]
DID = {s: recorded(SEEN[s.key()]) for s in ALL}  # by the compiler


@functools.cache
def said(s):
    return predict(judge(s))


def does(s) -> set:
    return {a.does for a in s.args}


# ---- the shapes ----------------------------------------------------------------------------------
def test_the_shapes():
    assert len(ALL) == len(BY_KEY) == 8307
    assert Counter(s.route for s in ALL) == {
        "function": 5471, "super": 236, "super-init": 193, "pipe": 156, "print": 55, "value": 12,
        **dict.fromkeys(("nested", "self", "static", "constructor", "method", "call", "maybe", "gone"), 273),
    }  # fmt: skip
    assert {s.route for s in ALL} == set(ROUTES) and {a for s in ALL for a in does(s)} == set(ARGS)


def test_a_program_is_its_shape_written_out():
    assert render(BY_KEY["method (a, *, b) <- (read, b=set-step)"]) == (
        "def t(n: str, v: int) -> int:\n    print(n)\n    return v\n"
        "def keep(v: int, l: list[int]) -> int:\n    return v\n"
        "class C:\n    def m(self, a: int, *, b: int) -> int:\n"
        '        print("body", a, b)\n        return 0\n'
        'def o() -> C:\n    print("o")\n    return C()\n'
        'def main() -> None:\n    x: int = 50\n    o().m(x, b=keep((x := t("b", 12)), [*[12]]))\n'
    )
    assert said(BY_KEY["method (a, *, b) <- (read, b=set-step)"]) == ("runs:o\nb\nbody 50 12\n",)


# ---- the model against itself --------------------------------------------------------------------
def test_every_claim_is_needed():
    """Without it some call has two orders, which is a gap; but without `?.` stopping early, a call of nothing prints its
    arguments. With all of them each call has one order: test_no_clash_and_no_gap of the shared gates."""
    for claim in CLAIMS[:-1]:
        model = replace(BASE, claims=tuple(c for c in CLAIMS if c is not claim))
        assert {judge(s, model=model).status for s in ALL} == {"derived", "gap"}, claim.id
    assert CLAIMS[-1].id == "nothing-is-called"
    model = replace(BASE, claims=tuple(CLAIMS[:-1]))
    assert all((predict(judge(s, model=model)) == said(s)) == facts(s).called for s in ALL)


def test_two_claims_that_disagree_are_a_clash():
    """The control: a sentence that says the arguments go from right to left leaves no order."""
    back = replace(CLAIMS[1], id="right-to-left", verdict=lambda s, f: order.before(order.chain(*f.evaluated[::-1])))
    model = replace(BASE, claims=(*CLAIMS, back))
    assert {judge(s, model=model).status for s in ALL if len(s.args) > 1 and facts(s).called} == {"clash"}
    other = replace(CLAIMS[-1], id="the-body-alone", verdict=lambda s, f: ("only", frozenset({order.BODY})))
    model = replace(BASE, claims=(*CLAIMS, other))
    assert {judge(s, model=model).status for s in ALL if not facts(s).called} == {"clash"}


def test_no_claim_names_a_row():
    codes = [(c.id, fn) for c in CLAIMS for fn in (c.guard, c.verdict)] + readers(order.Facts, "has", "spread")
    assert {"evaluated", "taken", "defaults", "events", "has"} <= {n for n, _ in codes}
    rows = set(ARGS) | set(ROUTES)
    assert [(who, x) for who, fn in codes for x in names_of(fn) if x in rows] == []
    assert "gone" in names_of(lambda s, f: s.route == "gone")  # the control


def test_every_cell_moves_a_shape():
    """Each boolean of ROUTES turned, and each effect of ARGS left out. What the callee prints shows only if it is there."""
    cells = [("routes", row, prop, not v) for row, props in ROUTES.items() for prop, v in props.items()
             if props["there"] or prop != "ours"]  # fmt: skip
    cells += [("args", row, at, tuple(e for e in effects if e != left)) for row, props in ARGS.items()
              for at in ("call", "take") for effects in [props[at]] for left in effects]  # fmt: skip
    assert len(cells) == 3 * 14 - 1 + 15
    for table, row, prop, value in cells:
        model = with_cell(BASE, table, row, prop, value)
        about = (s for s in ALL if row in (does(s) if table == "args" else {s.route}))
        assert any(predict(judge(s, model=model)) != said(s) for s in about), (table, row, prop, value)


def test_an_argument_that_needs_statements_changes_nothing():
    """`step` is `say` and `set-step` is `set`, whatever C# needs for them."""
    plain = {"step": "say", "set-step": "set"}
    asked = [s for s in ALL if does(s) & set(plain)]
    for s in asked:
        assert said(replace(s, args=tuple(Arg(plain.get(a.does, a.does), a.name) for a in s.args))) == said(s), s.key()
    assert len(asked) == 5151


def test_a_callee_only_says_its_name():
    """A call is answered as the same call of a function, with the callee's own line first. (`print` prints no `body`.)"""
    for s in ALL:
        if ROUTES[s.route]["ours"] and facts(s).called:
            same = said(replace(s, route="function"))[0]
            assert said(s)[0] == (same.replace("runs:", "runs:o\n", 1) if ROUTES[s.route]["says"] else same), s.key()
    assert {said(s) for s in ALL if not facts(s).called} == {("runs:o\n",)}


# ---- the model against the other languages -------------------------------------------------------
def test_roslyn_evaluates_in_the_models_order():
    twins = [s for s in ALL if no_csharp(s) is None]
    assert [s.key() for s in twins if SEEN[s.key()]["csharp"] != said(s)[0]] == [] and len(twins) == 1111


def test_python_takes_the_items_of_a_lone_spread_last():
    """CPython agrees but for one thing: where one spread is all there is by position, its items are taken after the
    keyword arguments, and with another value beside it at once. The model has one rule for both (item 32)."""

    def pythons(s) -> str:
        f = facts(s)
        alone = f.taken if f.called and sum(not a.name for a in s.args) == 1 else []
        happens = [e for e in judge(s).orders[0] if e not in alone]
        at = len(happens) - len(f.defaults) - 1  # the defaults and the body are the last
        return run(f, (*happens[:at], *alone, *happens[at:]))

    python = {s: pythons(s) for s in ALL}
    assert [s.key() for s in ALL if SEEN[s.key()]["python"] != python[s]] == []
    other = [s for s in ALL if python[s] != said(s)[0]]
    assert all(does(s) & {"gen", "held"} and s.args[-1].name for s in other)
    # python has no default that is evaluated at each call: its twin evaluates it in the body, by hand
    assert Counter(bool(s.late) for s in other) == {False: 30, True: 18}
    assert Counter(bool(s.late) for s in ALL) == {False: 7151, True: 1156}


# ---- the model against the compiler --------------------------------------------------------------
def test_the_compiler_is_the_model_with_its_defects():
    """With all of DEFECTS `today` is what `sharpyc run` did with each of the shapes, to the last line and error code;
    with none of them it does what the model says."""
    assert [(s.key(), today(s)) for s in ALL if today(s) != DID[s]] == []
    assert [s.key() for s in ALL if (today(s, ()),) != said(s)] == []


def test_each_defect_is_needed():
    """The shapes each explains, which the others do not. A fix of the compiler takes its count to nought in a new
    measurement, and the row is deleted."""
    assert {d.id: sum(today(s, [x for x in DEFECTS if x is not d]) != DID[s] for s in ALL)
            for d in DEFECTS} == {
        "an-argument-fills-another-parameter": 718, "the-order-of-the-parameters": 1280, "nothing-is-kept-by-name": 1761,
        "a-keyword-is-generated-apart": 376, "the-callee-is-not-kept": 719, "items-are-taken-late": 4,
        "an-argument-runs-twice": 7, "a-base-call-has-no-place": 116, "print-takes-a-list-whole": 21,
        "a-pipe-loses-its-value": 42, "the-statements-before-the-test": 178,
        "a-default-at-the-call-is-not-declared": 85, "a-keyword-finds-no-such-default": 30,
    }  # fmt: skip


def outcome(s) -> str:
    """How what the compiler does differs from what the model says."""
    seen, right = DID[s], said(s)[0]
    if seen == right:
        return "right"
    if not seen.startswith("runs:"):
        return "crash" if "SPY0908" in seen or "SPY0518" in seen else "refused"
    lines, wanted = seen[5:].splitlines(), right[5:].splitlines()
    if sorted(lines) == sorted(wanted):
        return "order"
    both = facts(s).called and "caught" not in (lines[-1], wanted[-1])  # the callee gets to print what it has
    return "value" if both and lines[-1] != wanted[-1] else "effects"


def test_what_the_defects_do():
    assert Counter(map(outcome, ALL)) == {
        "right": 3759, "order": 1990, "value": 1274, "effects": 618, "crash": 659, "refused": 7}  # fmt: skip
    # without slice 1's defects
    alone = [s for s in ALL if today(s, DEFECTS[:1]) == said(s)[0]]
    assert DEFECTS[0].id == "an-argument-fills-another-parameter"
    assert Counter(map(outcome, alone)) == {
        "right": 3759, "order": 1990, "value": 1038, "effects": 618, "crash": 221, "refused": 7}  # fmt: skip
    # and without an argument that needs statements
    plain = [s for s in alone if not does(s) & set(STATEMENTS)]
    assert sum(outcome(s) != "right" for s in plain) == 683
    # and with the most usual arguments alone, in another order
    usual = [s for s in plain if does(s) == {"say"} and not s.late and outcome(s) == "order"]
    assert Counter(sum(bool(a.name) for a in s.args) for s in usual) == {1: 23, 2: 100, 3: 145}


def test_a_call_of_plain_values_runs_out_of_order_only_by_name():
    """With nothing that needs statements, and no value slice 1 loses, a wrong order needs a signature with a `*rest` or a
    keyword-only parameter, and a name."""
    wrong = [s for s in ALL if outcome(s) == "order" and not does(s) & set(STATEMENTS)]
    assert wrong and all(reorders(s.params) for s in wrong)
    assert all(any(a.name for a in s.args) for s in wrong if does(s) <= {"say"})


def test_the_live_sample_has_every_row():
    sample = sorted(ALL, key=lambda s: s.key())[:: LIVE_EVERY["order"]]
    assert {s.route for s in sample} == set(ROUTES) and {a for s in sample for a in does(s)} == set(ARGS)
    assert {d.id for d in DEFECTS for s in sample if today(s, [x for x in DEFECTS if x is not d]) != today(s)} >= {
        d.id for d in DEFECTS} - {"items-are-taken-late", "an-argument-runs-twice"}  # fmt: skip
