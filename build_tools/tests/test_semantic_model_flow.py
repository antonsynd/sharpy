"""The gate of piece 5, slice 1 (build_tools/semantic_model/flow.py): control flow inside one function.

The measurements are read from the committed cache (build_tools/semantic_model/measured/flow.json), so the
gate needs no compiler; test_semantic_model_pieces.py holds the gates all pieces share.
"""

from __future__ import annotations

import functools
import hashlib
import re
from collections import Counter

from build_tools.semantic_model import flow, measure_pieces
from build_tools.semantic_model.binding import STAGES
from build_tools.semantic_model.flow import (
    BASE,
    CLAIMS,
    COMPILER,
    CONSTRUCTS,
    DIVERGENCES,
    FACTS,
    UNREACHABLE,
    compiler,
    execute,
    facts,
    flips,
    judge,
    no_csharp,
    predict,
    render,
    shapes,
    today,
    warns,
)
from build_tools.semantic_model.measure import load

from .semantic_model_support import LIVE_EVERY, kind, names_of

ALL = list(shapes())
BY_KEY = {s.key(): s for s in ALL}
CACHE = load(measure_pieces.cache_path("flow"))
SEEN = CACHE["observations"]


@functools.cache
def judged(s, stage="today"):
    """`judge` with the model as it is, which most tests here ask of every shape."""
    return judge(s, stage)


# ---- the shapes and their programs ---------------------------------------------------------------
def test_the_shapes_are_the_tables_product():
    assert len(ALL) == len(BY_KEY) == 4432
    assert Counter(s.fact for s in ALL) == {
        "assigned": 899, "guarded": 899, "stored": 899, "filled": 899, "guarded-strict": 459, "returns": 227,
        "tested": 75, "tested-strict": 75,
    }  # fmt: skip
    assert {s.construct for s in ALL} == set(CONSTRUCTS) and {s.fact for s in ALL} == set(FACTS)


def test_a_program_is_what_its_shape_says():
    call = '    for k in range(3):\n        try:\n            {}\n        except ValueError:\n            print("left")\n'
    assert render(BY_KEY["tested @ while-else(s/-)/out"]) == (
        "def f(k: int, x: int | None) -> None:\n    i1: int = 0\n    while x is None:\n        i1 += 1\n"
        '        if i1 > 2:\n            raise ValueError("turns")\n        x = 1\n    else:\n        pass\n'
        '    n: int = x\n    print("at", n)\n'
        "def main() -> None:\n" + call.format("f(k, None)") + call.format("f(k, 5)")
    )
    assert render(BY_KEY["returns @ match(r/x)/out"]) == (
        "def f(k: int) -> int:\n    match k:\n        case 0:\n            return 1\n        case _:\n"
        '            raise ValueError("a")\ndef main() -> None:\n' + call.format('print("ret", f(k))')
    )
    # as ruled a bare local is written `var` (R-RT)
    s = BY_KEY["assigned @ if(s)/out"]
    assert "    x: int\n" in render(s) and "    var x: int\n" in render(s, spelling="var")


# ---- the model against itself --------------------------------------------------------------------
def test_every_claim_decides_a_shape():
    fired = {st: Counter(c.id for s in ALL for c, _ in judged(s, st).fired) for st in STAGES}
    assert len(CLAIMS) == 10
    for c in CLAIMS:
        for stage, live in STAGES.items():
            assert (fired[stage][c.id] > 0) == (c.stage in live), (c.id, stage)


def _unsound(model) -> Counter:
    """By fact: the shapes the graph says hold at the read, where a run reads without a value; and the
    functions whose end the graph says is not reached, where a run reaches it."""
    found: Counter = Counter()
    for s in ALL:
        f, (lines, missed) = facts(s, "today", model), execute(s)
        if "ret None" in lines and not f.ends or missed and f.held:
            found[s.fact] += 1
    return found


def test_the_graph_is_sound():
    """`execute` is the meaning of the constructs, written without the graph. Where the graph says a fact
    holds, no run reads without it. The control is the compiler's graph, which is not sound."""
    assert _unsound(BASE) == {}
    assert _unsound(COMPILER) == {"stored": 391, "guarded": 15, "assigned": 10, "guarded-strict": 4}


def test_what_the_graph_refuses_and_no_run_misses():
    """The price of judging by paths: shapes refused though no value of `k` reads without the fact (all of
    `filled` are, as `x` is called with a value: what is refused there is the type)."""
    spare: Counter = Counter()
    for s in ALL:
        f, (lines, missed) = facts(s), execute(s)
        spare[s.fact] += f.ends and "ret None" not in lines if s.fact == "returns" else not f.held and not missed
    assert +spare == {"filled": 425, "assigned": 96, "guarded": 64, "stored": 64, "tested-strict": 24,
                      "guarded-strict": 22, "returns": 16}  # fmt: skip


def test_no_claim_names_a_row():
    """A guard reads a property and never the name of a construct or a fact; so do the two divergences that
    are guards, and the graph."""
    rows = set(CONSTRUCTS) | set(FACTS)
    codes = [(c.id, fn) for c in CLAIMS for fn in (c.guard, c.verdict)]
    codes += [(d.id, d.guard) for d in DIVERGENCES if d.guard]
    codes += [(n, getattr(flow, n)) for n in ("_narrowing", "_assigning", "_dead", "holds", "reached", "graph", "_place", "_body")]
    assert [(who, s) for who, fn in codes for s in names_of(fn) if s in rows] == []
    assert "while-true" in names_of(lambda s, f: s.construct in ("for", "while-true"))  # the control


# Cells whose change moves no shape at either stage, each with its reason. Every other cell of the two
# tables moves one: the tables hold nothing the shapes do not ask about.
RAISE_TWICE = "the arm's `~` edge leaves from the `raise` too, and goes to the same place"
AS_A_RAISE = "a `return` in the arm runs the `finally` with what a `raise` there has, and a `raise` may stand there too"
UNNESTED = "no shape stands a `try` with a handler and a `finally` in a loop (NEST_INNER)"
AT_ENTRY = "the fact does not hold where the protected arm starts, so no exception edge can keep it"
NO_TRY = "only a header with a test asks about it, and none of those has an exception edge"
INERT = {
    ("constructs", "while-true", "exits", "c"): "the loop is left by `break` alone, and no body has both a `continue` and a `break`",
    ("constructs", "try-except-else", "exits", "x"): RAISE_TWICE,
    ("constructs", "try-except-finally", "exits", "x"): RAISE_TWICE,
    ("constructs", "with-swallow", "exits", "x"): RAISE_TWICE,
    ("constructs", "try-finally", "through", "r"): AS_A_RAISE,
    ("constructs", "try-except-finally", "through", "r"): AS_A_RAISE,
    ("constructs", "try-except-finally", "through", "b"): UNNESTED,
    ("constructs", "try-except-finally", "through", "c"): UNNESTED,
    ("facts", "assigned", "raise_", "none"): AT_ENTRY,
    ("facts", "filled", "raise_", "none"): AT_ENTRY,
    **{("facts", f, prop, which): NO_TRY if prop != "entry" else "the two edges of the test set it"
       for f in ("tested", "tested-strict") for prop, which in (("entry", ""), ("swallow", ""), ("raise_", "none"))},
}  # fmt: skip


def test_every_cell_moves_a_shape_or_says_why():
    base = {(s, st): predict(judged(s, st)) for st in STAGES for s in ALL}
    inert, cells, about = set(), 0, {}
    for s in ALL:
        for row in {("facts", s.fact), *(("constructs", c) for c in flow._all_constructs(s))}:
            about.setdefault(row, []).append(s)
    for cell, model in flips():
        cells += 1
        assert cell[:2] in about, cell
        if not any((j := judge(s, st, model)).status != "derived" or predict(j) != base[s, st]
                   for st in STAGES for s in about[cell[:2]]):  # fmt: skip
            inert.add(cell)
    assert cells == 153
    assert inert == set(INERT)


# ---- the model against the compiler --------------------------------------------------------------
def test_the_compiler_is_the_model_with_cells_changed_and_two_lowering_defects():
    """What `sharpyc run` did with every shape is what the model says with the cells of DIVERGENCES
    changed, or the observation of one of the two guards. Nothing else differs, and a program that
    compiles draws the unreachable-code warning exactly where that graph has a statement no path reaches."""
    assert [(s.key(), SEEN[s.key()]["sharpy"]) for s in ALL if SEEN[s.key()]["sharpy"] not in today(s)] == []
    compiled = [s for s in ALL if SEEN[s.key()]["sharpy"].startswith(("runs:", "raises:"))]
    assert {s.key() for s in compiled} == {key for key, seen in SEEN.items() if "warnings" in seen}
    assert [s.key() for s in compiled if (UNREACHABLE in SEEN[s.key()]["warnings"]) != warns(judge(s, "today", COMPILER))] == []  # fmt: skip
    # two observations are allowed for a guarded read the compiler's graph does not reach, and nowhere else;
    # a run does reach it, with a `None`, in 12 of them, and there the compiler's answer is pinned by name
    two = [s for s in ALL if len(today(s)) > 1]
    assert Counter(kind(SEEN[s.key()]["sharpy"]).split(":")[0] for s in two) == {"refused": 190, "runs": 100, "raises": 4}
    reached = {s.key(): kind(SEEN[s.key()]["sharpy"]) for s in two if execute(s)[1]}
    assert len(reached) == 12
    # which of them are refused is the compiler's own, and is pinned whole
    refused = sorted(s.key() for s in two if SEEN[s.key()]["sharpy"] == "refused:SPY0220")
    assert hashlib.sha256("\n".join(refused).encode()).hexdigest()[:12] == "ed1204b05aaa"
    assert {key for key, did in reached.items() if did != "refused:SPY0220"} == {
        "guarded @ try-except(with-swallow(x)+s/r)/out", "guarded @ try-finally(with-swallow(x)+s/-)/out",
        "guarded @ try-finally(with-swallow(x)/s)/out", "guarded @ try-finally(with-swallow(x)+s/s)/out",
    }  # fmt: skip


def test_the_codes_are_the_refusal_and_nothing_else():
    """A refused program reports the one code of its observation, and a crash the C# error behind it."""
    codes = Counter((kind(v["sharpy"]), v["codes"]) for v in SEEN.values() if "codes" in v)
    assert {key for key, v in SEEN.items() if "codes" in v} == {k for k, v in SEEN.items() if "warnings" not in v}
    assert {k: n for k, n in codes.items() if k[0] != f"refused:{k[1]}"} == {("crashes:SPY0908", "CS0161,SPY0908"): 18}


def test_each_divergence_is_needed():
    """Without a class the shapes counted here are not explained. A fix of the compiler takes its count to
    nought in a new measurement, and the class is deleted. Each names its open tracker."""
    assert [d.id for d in DIVERGENCES if not re.fullmatch(r"#\d+", d.issue)] == []
    left = {}
    for d in DIVERGENCES:
        model = compiler(d.id)
        left[d.id] = sum(SEEN[s.key()]["sharpy"] not in today(s, model, d.id) for s in ALL)
    assert left == {
        "endless-loop-ends": 117, "only-the-end-runs-finally": 34, "a-store-is-not-on-the-path": 753,
        "an-exception-drops-every-test": 114, "a-swallowed-exception-is-no-path": 28, "an-unreachable-read": 382,
        "else-return-throws": 5, "else-that-leaves-is-cs0161": 18,
    }  # fmt: skip


def test_what_the_divergences_do():
    """The differences from the model, by what the model says and what the compiler does."""
    differs: Counter = Counter()
    for s in ALL:
        said, did = predict(judged(s)), SEEN[s.key()]["sharpy"]
        if said != did:
            differs[kind(said).split(":")[0], kind(did)] += 1
    assert differs == {
        # right programs refused, or crashed
        ("runs", "refused:SPY0220"): 866,
        ("runs", "refused:SPY0600"): 93,
        ("runs", "refused:SPY0266"): 26,
        ("runs", "crashes:SPY0908"): 18,
        ("runs", "raises:InvalidOperationException"): 5,
        # wrong programs accepted
        ("refused", "raises:InvalidOperationException"): 402,
        ("refused", "runs"): 92,
    }
    # the ten that run and print a value nobody wrote: an unassigned `int` read as 0 in a `finally`
    unwritten = [s for s in ALL if s.fact == "assigned" and SEEN[s.key()]["sharpy"].startswith("runs:") and "at 0" in SEEN[s.key()]["sharpy"]]  # fmt: skip
    assert {(s.construct, s.at) for s in unwritten} == {("try-finally", "final"), ("try-except-finally", "final")}
    assert len(unwritten) == 10


# ---- the model against python and C# -------------------------------------------------------------
def test_python_prints_what_the_model_says_runs():
    """Every shape the model lets run prints the same in python, and where python raises at the read the
    model refuses it or checks it at run time."""
    runs = [s for s in ALL if predict(judged(s)).startswith("runs:")]
    assert len(runs) == 2265
    assert [s.key() for s in runs if SEEN[s.key()]["python"] != predict(judged(s))] == []


def test_python_does_what_the_executor_says():
    """Every shape, the refused ones too: python prints the lines of the runs, a `None` as it is, up to the first
    read of a local nothing assigned, which is an `UnboundLocalError`."""
    answers: Counter = Counter()
    for s in ALL:
        lines, missed = execute(s, none=True)
        said = ("raises:UnboundLocalError\n" if missed else "runs:") + "".join(line + "\n" for line in lines)
        assert SEEN[s.key()]["python"].rstrip("\n") == said.rstrip("\n"), s.key()
        answers["raises" if missed else "runs"] += 1
    assert answers == {"runs": 4103, "raises": 329}


def test_roslyn_gives_every_twin_the_answer_of_the_model():
    """Axiom 1: definite assignment and the end of a function are C#'s rules as well. Each shape that has a
    C# twin is refused by both, with C#'s own code, or runs in both with the same output."""
    code = {"SPY0600": "CS0165", "SPY0266": "CS0161"}
    answers: Counter = Counter()
    for s in ALL:
        if no_csharp(s) is None:
            said = predict(judged(s))
            said = f"refused:{code[said.split(':')[1]]}" if said.startswith("refused:") else said
            assert SEEN[s.key()]["csharp"] == said, s.key()
            answers[kind(said)] += 1
    assert answers == {"runs": 362, "refused:CS0165": 294, "refused:CS0161": 100}


# ---- what the rulings change ---------------------------------------------------------------------
def test_what_the_rulings_change():
    """R-RT: a bare `var x: int` reads 0, so no read of it is refused. R-OP: a `T | None` is stored into a
    `T` with a check at run time, so a narrowing that ended is no refusal. A `T?` and the end of a function
    are as today."""
    moved: Counter = Counter()
    for s in ALL:
        now, ruled = predict(judged(s)), predict(judged(s, "ruled"))
        if now != ruled:
            moved[s.fact, kind(now), kind(ruled)] += 1
    refused, none = "refused:SPY0220", "raises:TypeError"
    assert moved == {
        ("assigned", "refused:SPY0600", "runs"): 414, ("assigned", "raises:UnboundLocalError", "runs"): 4,
        ("guarded", refused, none): 391, ("guarded", refused, "runs"): 64, ("stored", refused, none): 391,
        ("stored", refused, "runs"): 64, ("filled", refused, "runs"): 425, ("tested", refused, none): 15,
    }  # fmt: skip


def test_the_live_sample_has_every_row():
    sample = sorted(ALL, key=lambda s: s.key())[:: LIVE_EVERY["flow"]]
    assert {s.construct for s in sample} == set(CONSTRUCTS) and {s.fact for s in sample} == set(FACTS)
