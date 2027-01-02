"""Gates on piece 3 of the semantic model (build_tools/semantic_model/later.py, later_today.py), slice 1: a body that runs
later, and the variable it reads.

The cache `measured/later.json` holds what sharpyc, CPython and Roslyn did with each program, so these tests need no
compiler. test_semantic_model_pieces.py holds the gates all pieces share.
"""

from __future__ import annotations

import functools
from collections import Counter
from dataclasses import replace

from build_tools.ruling_evidence import kind_of
from build_tools.semantic_model import later, measure_pieces
from build_tools.semantic_model.later import (
    BASE,
    BODIES,
    CLAIMS,
    HOMES,
    QUESTIONS,
    WAYS,
    Facts,
    execute,
    judge,
    no_csharp,
    predict,
    render,
    settled,
    shapes,
)
from build_tools.semantic_model.later_today import DEFECTS, today
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.pieces import did as recorded
from build_tools.semantic_model.pieces import with_cell

from .semantic_model_support import LIVE_EVERY, names_of, readers

ALL = list(shapes())
BY_KEY = {s.key(): s for s in ALL}
SEEN = load(measure_pieces.cache_path("later"))["observations"]
DID = {s: recorded(SEEN[s.key()]) for s in ALL}  # by the compiler


@functools.cache
def said(s, stage: str = "today") -> str:
    return predict(judge(s, stage)).replace("refused:", "")


def answer(s, question: str, stage: str = "today") -> str:
    return settled(judge(s, stage))[question]


def read(s, stage: str = "today") -> str:
    """What becomes of the shape's read: it is "proved" to find a value, "refused", "raises", or gives the "default"."""
    if not judge(s, stage).facts.misses:
        return "proved"
    return "refused" if answer(s, "allowed", stage) == "no" else answer(s, "unset", stage)


# ---- the shapes ----------------------------------------------------------------------------------
def test_the_shapes():
    assert len(ALL) == len(BY_KEY) == 5728
    assert {s.body for s in ALL} == set(BODIES) and {s.home for s in ALL} == set(HOMES)
    assert {e for s in ALL for e in s.events} == {*WAYS, "m", "c", "s", "d", "}"}
    assert Counter((s.loop, s.falls) for s in ALL) == {
        (False, False): 2934, (False, True): 1192, (True, False): 1335, (True, True): 267}  # fmt: skip


def test_a_program_is_its_shape_written_out():
    s = BY_KEY["defer bare falls: m ?r s"]
    head = "def f(k: int) -> None:\n    x: int\n"
    rest = ("def main() -> None:\n    for k in range(2):\n        try:\n            f(k)\n            print(\"f\")\n"
            "        except ValueError:\n            print(\"caught\")\n")  # fmt: skip
    assert render(s) == head + '    defer:\n        print("d", x)\n    if k == 1:\n        return\n    x = 10\n' + rest
    assert render(s, py=True) == head + (
        '    try:\n        if k == 1:\n            return\n        x = 10\n    finally:\n        print("d", x)\n'
    ) + rest + "main()\n"


def test_some_answers_by_hand():
    """What the sentences say of the programs a reader would try first."""
    assert {k: said(BY_KEY[k]) for k in (
        "def set: m s c", "def bare: m c s", "gen bare: m s c", "comp bare: m s c", "gen-first set: m s c", "gen set: m c s c",
        "defer bare falls: m s", "defer bare falls: m ?r s", "defer set falls: m d", "defer set falls: d m",
        "lambda own-set loop: m", "lambda set loop: m s", "lambda bare: m", "def-set bare: m c", "defer-set set: m s",
        "defer bare falls: m ?! s",
    )} == {
        "def set: m s c": "runs:b 10\nf 0\nb 10\nf 0\n",  # what `x` holds at the call
        "def bare: m c s": "raises:UnboundLocalError",  # the call stands before the store
        "lambda bare: m": "SPY0600",  # nothing calls it here, but it could be called after the function has returned
        "gen bare: m s c": "runs:b [10]\nf 0\nb [10]\nf 0\n",
        "comp bare: m s c": "SPY0600",
        "gen-first set: m s c": "runs:b [1]\nf 0\nb [1]\nf 0\n",
        "gen set: m c s c": "runs:b [1]\nb []\nf 0\nb [1]\nb []\nf 0\n",  # the second iteration finds nothing
        "defer bare falls: m s": "runs:d 10\nf\nd 10\nf\n",
        "defer bare falls: m ?r s": "SPY0600",  # a `return` stands before the store
        "defer set falls: m d": "runs:d 90\nf\nd 90\nf\n",  # the second `defer`, a store, runs first
        "defer set falls: d m": "runs:d 1\nf\nd 1\nf\n",
        "lambda own-set loop: m": "runs:b 1\nb 1\nf 0\nb 1\nb 1\nf 0\n",
        "lambda set loop: m s": "runs:b 11\nb 11\nf 0\nb 11\nb 11\nf 0\n",  # one variable, both lambdas
        "def-set bare: m c": "runs:f 90\nf 90\n",
        "defer-set set: m s": "runs:f 10\nf 10\n",  # the value of the `return` is taken before
        "defer bare falls: m ?! s": "raises:UnboundLocalError\nd 10\nf\n",
    }  # fmt: skip


# ---- the model against itself --------------------------------------------------------------------
def test_every_claim_is_needed():
    """Without it some shape has a question with no answer. With all of them there is none: test_no_clash_and_no_gap."""
    for claim in CLAIMS:
        model = replace(BASE, claims=tuple(c for c in CLAIMS if c is not claim))
        stage = "ruled" if claim.stage == "pending" else "today"
        assert any(judge(s, stage, model).status == "gap" for s in ALL), claim.id


def test_two_claims_that_disagree_are_a_clash():
    """The control: a sentence that takes the other answer clashes on each shape where both speak."""
    others = {"when": "made", "sees": "copy", "pass": "one", "again": "runs", "first": "first", "unset": "default"}
    for question, other in (*others.items(), ("allowed", "no"), ("allowed", "yes")):
        use = "read" if question in ("allowed", "unset") else "when"
        rival = replace(CLAIMS[0], id="rival", uses=(use,), guard=lambda s, f: True, verdict=later.says(question, other))
        model = replace(BASE, claims=(*CLAIMS, rival))
        apart = [s for s in ALL if question in judge(s).asked and answer(s, question) != other]
        assert apart and {judge(s, model=model).status for s in apart} == {"clash"}, question


def test_every_question_has_each_answer():
    assert {q: {answer(s, q) for s in ALL if q in judge(s).asked} for q in QUESTIONS} == {
        "when": {"made", "asked", "left"}, "sees": {"variable"}, "pass": {"fresh", "one"},
        "again": {"runs", "nothing"}, "first": {"last"},
        "allowed": {"yes", "no"}, "unset": {"raises"}}  # fmt: skip
    assert {read(s) for s in ALL} == {"proved", "refused", "raises"}
    assert {read(s, "ruled") for s in ALL} == {"proved", "default"}


def test_what_no_sentence_says():
    """The page has the rule for a lambda and a nested `def`, and for a local assigned later or nowhere."""
    fired = Counter(c.id for s in ALL for c, _ in judge(s).fired if c.unwritten)
    assert fired == {"a-generator-and-a-later-store": 160, "stored-above-on-some-path": 98, "a-generator-with-no-store": 67}


def test_no_claim_names_a_row():
    codes = [(c.id, fn) for c in CLAIMS for fn in (c.guard, c.verdict)] + readers(Facts, "body", "home")
    assert {"missed", "misses_by_text", "stored", "body", "home"} <= {n for n, _ in codes}
    rows = set(BODIES) | set(HOMES)
    assert [(who, x) for who, fn in codes for x in names_of(fn) if x in rows] == []
    assert "gen-first" in names_of(lambda s, f: s.body == "gen-first")  # the control


def test_every_cell_moves_a_shape():
    """Each cell of the two tables turned to some other value. What making a body gives is asked only of one that is kept
    and reads: a `defer` gives nothing, and a body that stores is not asked."""
    values = {p: dict.fromkeys(row[p] for row in BODIES.values()) for p in ("runs", "gives", "writes")}
    cells = [("bodies", row, p, x) for row, props in BODIES.items() for p, v in props.items() for x in values[p] if x != v]
    cells += [("homes", row, prop, not v) for row, props in HOMES.items() for prop, v in props.items()]
    still = {(row, prop) for _, row, prop, _ in cells}
    for table, row, prop, value in cells:
        model = with_cell(BASE, table, row, prop, value)
        about = (s for s in ALL if row == (s.body if table == "bodies" else s.home))
        if any(judge(s, model=model).status != "derived" or predict(judge(s, model=model)) != predict(judge(s)) for s in about):
            still.discard((row, prop))
    assert still == {(b, "gives") for b, row in BODIES.items() if row["gives"] == "nothing" or row["writes"]}


def test_a_proved_read_finds_a_value():
    """Where every path assigns, no run reads without a value; and where a read "raises" some run does raise, though not
    each: the two runs need not take the path."""
    for s in ALL:
        if read(s) == "proved":
            assert execute(s, BASE, {**settled(judge(s)), "unset": "raises"}).startswith("runs:"), s.key()
    some = Counter(kind_of(said(s)) for s in ALL if read(s) == "raises")
    assert set(some) == {"raises", "runs"}


def test_the_bodies_are_four():
    """A lambda is a nested function, and the element, the condition and the second iterable of a generator expression are
    the body of a generator function, until it is iterated again; the first iterable is a display that is read once."""
    same = {"lambda": "def", "gen": "gen-def", "gen-if": "gen-def", "gen-inner": "gen-def"}
    asked = [s for s in ALL if s.body in same]
    once = [s for s in asked if not Facts(s, BASE).iterated_again]
    for s in once:
        assert said(s) == said(replace(s, body=same[s.body])), s.key()
    assert (len(asked), len(once)) == (1488, 1017)
    for s in (s for s in ALL if s.body == "gen-first" and not Facts(s, BASE).iterated_again):
        assert said(s) == said(replace(s, body="comp")), s.key()


# ---- the model against the other languages -------------------------------------------------------
def pythons(s) -> str:
    """Python has one variable for the whole loop, a bare `x: int` in it does nothing, and it refuses nothing: a read that
    finds no value raises, a NameError in a body of its own and an UnboundLocalError in the function."""
    ran = execute(s, BASE, {**settled(judge(s)), "pass": "one", "again": "nothing", "unset": "raises"})
    own = answer(s, "when") == "asked" and not BODIES[s.body]["writes"]
    return ran.replace("UnboundLocalError", "NameError") if own else ran


def test_python_has_one_variable_for_the_loop_and_refuses_nothing():
    assert [s.key() for s in ALL if SEEN[s.key()]["python"] != pythons(s)] == []
    # where the model lets a program run, they differ only by two deviations: one variable for each pass (R-LG), and a
    # generator function whose object may be iterated again
    other = [s for s in ALL if read(s) == "proved" and pythons(s) != said(s)]
    assert all(answer(s, "pass") == "fresh" or answer(s, "again") == "runs" for s in other)
    assert Counter(s.loop and HOMES[s.home]["inside"] for s in other) == {True: 301, False: 208}


def roslyns(s) -> str:
    """C# prints the same wherever it compiles. It proves less: what a lambda or a `finally` reads has to be assigned where
    the lambda is made and where the `try` starts; only the call of a local function is asked at the call."""
    local = s.body in ("def", "def-set") and not s.loop
    asked = [s] if local or BODIES[s.body]["writes"] else []
    if not local and s.body != "defer-set" or "d" in s.events:  # a read, as one in a display that stands there
        reads = "d" if s.body == "defer-set" else "m"
        there = tuple("m" if e == reads else e for e in s.events if e == reads or e not in "md")
        asked.append(replace(s, body="comp", events=there))
    if any(Facts(x, BASE, {**settled(judge(x)), "pass": "fresh"}).misses for x in asked):
        return "refused:CS0165"
    return execute(s, BASE, settled(judge(s)))


def test_roslyn_prints_the_same_where_it_compiles():
    twins = [s for s in ALL if no_csharp(s) is None]
    assert [(s.key(), SEEN[s.key()]["csharp"]) for s in twins if SEEN[s.key()]["csharp"] != roslyns(s)] == []
    assert Counter((kind_of(roslyns(s)), read(s)) for s in twins) == {
        ("runs", "proved"): 3339, ("refused", "refused"): 781, ("refused", "raises"): 464,
        ("refused", "proved"): 452}  # fmt: skip


# ---- the model against the compiler --------------------------------------------------------------
def test_the_compiler_is_the_model_with_its_defects():
    """With all of DEFECTS `today` is what `sharpyc run` did with each of the shapes, to the last line. With none of them it
    is the model: later_today.py has no other difference (this is no check of the model itself)."""
    assert [(s.key(), today(s)) for s in ALL if today(s) != DID[s]] == []
    assert [s.key() for s in ALL if today(s, ()) != said(s)] == []


def test_each_defect_is_needed():
    """The shapes each explains, which the others do not. A fix of the compiler takes its count to nought in a new
    measurement, and the row is deleted."""
    assert {d.id: sum(today(s, [x for x in DEFECTS if x is not d]) != DID[s] for s in ALL) for d in DEFECTS} == {
        "a-read-too-early-is-the-default": 590,
        "a-generator-is-asked-where-it-stands": 198,
        "a-defer-is-asked-at-the-end-of-the-function": 156,
        "a-clause-is-not-asked": 79,
        "the-store-of-a-body-is-not-seen": 40,
    }


def outcome(s) -> str:
    """How what the compiler does differs from what the model says."""
    seen, right = DID[s], said(s)
    if seen == right:
        return "right"
    if seen == "SPY0600":
        return "refused"
    return {"SPY0600": "not refused", "raises": "the default"}[kind_of(right)]


def test_what_the_defects_do():
    assert Counter(map(outcome, ALL)) == {"right": 4828, "the default": 427, "refused": 294, "not refused": 179}
    # each program that goes wrong by running does what the ruling R-RT makes of it, and all but 16 print what no store wrote
    wrong = [s for s in ALL if outcome(s) in ("not refused", "the default")]
    assert all(DID[s] == said(s, "ruled") for s in wrong)
    misses = [s for s in wrong if execute(s, BASE, {**settled(judge(s)), "unset": "raises"}).startswith("raises:")]
    assert (len(wrong), len(misses)) == (606, 590)
    # and the programs refused for nothing run under it
    assert all(said(s, "ruled").startswith("runs:") for s in ALL if outcome(s) == "refused")
    # and the most usual of them, a nested function or a lambda called before the store
    assert outcome(BY_KEY["def bare: m c s"]) == outcome(BY_KEY["lambda bare: m c s"]) == "the default"


def test_the_live_sample_has_every_row():
    sample = sorted(ALL, key=lambda s: s.key())[:: LIVE_EVERY["later"]]
    assert {s.body for s in sample} == set(BODIES) and {s.home for s in sample} == set(HOMES)
    assert {d.id for d in DEFECTS for s in sample if today(s, [x for x in DEFECTS if x is not d]) != today(s)} == {
        d.id for d in DEFECTS}  # fmt: skip
