"""The semantic model's own gate (docs/design/semantic-model.md).

The measurements are read from the committed cache (build_tools/semantic_model/measured/binding.json),
which names the sha it was taken at. One test needs a built compiler and skips without one: it
measures a sample again, so a stale cache is a red and not a silent pass.
"""

from __future__ import annotations

import pytest

from build_tools.semantic_model import binding, syntax
from build_tools.semantic_model.binding import (
    CLAIMS,
    FRAME_GRAMMAR,
    RESOLUTIONS,
    configs,
    facts,
    judge,
)
from build_tools.semantic_model.check import _agrees
from build_tools.semantic_model.measure import EXCLUDED, load
from build_tools.semantic_model.render import predict

GRAMMAR = syntax.load()
CACHE = load()
SEEN = CACHE["observations"]
ALL = list(configs())


# ---- Layer S: what the AST lets meet -------------------------------------------------------
def test_no_expression_contains_a_statement():
    """The fact every "a lambda / a comprehension cannot declare" sentence rests on."""
    inside = [
        e
        for e in GRAMMAR.concrete("Expression")
        if any(GRAMMAR.is_a(d, "Statement") for d in GRAMMAR.descendants(e))
    ]
    assert inside == []


def test_reachability_has_a_positive_control():
    assert GRAMMAR.reaches("FunctionDef", "GlobalStatement")
    assert GRAMMAR.reaches("FunctionDef", "LambdaExpression")
    assert not GRAMMAR.reaches("LambdaExpression", "GlobalStatement")
    assert not GRAMMAR.reaches("ListComprehension", "NonlocalStatement")
    assert GRAMMAR.reaches("ListComprehension", "WalrusExpression")


def test_the_ast_is_wider_than_the_language_only_where_measured():
    """A class in a def is a tree the AST can hold; the model leaves it out because it is refused."""
    assert GRAMMAR.reaches("FunctionDef", "ClassDef")
    assert set(CACHE["excluded"]) == set(EXCLUDED)
    assert all(seen.startswith("refused:") for seen in CACHE["excluded"].values())
    assert "class" not in FRAME_GRAMMAR["def"] and "class" not in FRAME_GRAMMAR["block"]


def test_every_nesting_the_frame_grammar_allows_is_seen_running():
    pairs = {
        (parent, child) for parent, kids in FRAME_GRAMMAR.items() for child in kids
    }
    running = set()
    for c in ALL:
        if SEEN[c.key()]["sharpy"].startswith("runs:"):
            kinds = ("module",) + tuple(f.kind for f in c.frames)
            running |= set(zip(kinds, kinds[1:]))
    assert pairs <= running


# Statement types whose statement lists are not blocks of a function body: they form a scope (piece
# 1 models `def` and `class` as scope kinds; the type and member definitions are piece 4's), wrap
# one statement (a decorator), or are the module.
NOT_BLOCKS = {
    "ClassDef", "FunctionDef", "StructDef", "InterfaceDef", "UnionDef", "EventDef",
    "PropertyDef", "PropertyObserver", "DecoratedStatement", "Module",
}  # fmt: skip


def test_the_block_forms_are_layer_s_statement_bodies():
    """Every statement-list slot that is a block of a function body is a block form, or is left out
    with a reason; and every form names a slot that exists."""
    bodies = {
        f"{owner}.{slot.name}"
        for owner in GRAMMAR.bases
        if owner not in GRAMMAR.abstract and owner not in NOT_BLOCKS
        for slot in GRAMMAR.slots(owner)
        if GRAMMAR.is_a(slot.holds, "Statement")
    }
    forms = set(binding.BLOCK_FORMS.values())
    assert not forms & set(binding.BLOCK_SLOTS_LEFT_OUT)
    assert bodies == forms | set(binding.BLOCK_SLOTS_LEFT_OUT)
    tests = {
        f"{owner}.{slot.name}"
        for owner in ("IfStatement", "WhileStatement")
        for slot in GRAMMAR.slots(owner)
        if slot.holds == "Expression"
    }
    assert set(binding.TEST_FORMS.values()) <= tests


def test_every_block_form_is_seen_running():
    """Each form renders a program the compiler runs, for some use."""
    running = {
        c.frames[-1].form
        for c in ALL
        if c.frames
        and c.frames[-1].kind == "block"
        and SEEN[c.key()]["sharpy"].startswith("runs:")
    }
    assert running == set(binding.BLOCK_FORMS) | set(binding.TEST_FORMS)


# ---- the claims against each other ---------------------------------------------------------
@pytest.mark.parametrize("stage", ["today", "ruled"])
def test_every_config_has_exactly_one_answer(stage):
    bad = [
        (c.key(), judge(c, stage=stage).status)
        for c in ALL
        if judge(c, stage=stage).status != "derived"
    ]
    assert bad == []


def test_every_resolution_is_needed():
    """Mutation: without any one of them, two sentences give some program two answers."""
    for i, dropped in enumerate(RESOLUTIONS):
        rest = RESOLUTIONS[:i] + RESOLUTIONS[i + 1 :]
        assert any(judge(c, rest).status == "clash" for c in ALL), dropped


def _literals(fn, seen=None):
    """The string constants `fn` uses: its own code, the functions it closes over, and the helpers
    of binding.py (module functions, Facts members) it names, followed transitively."""
    import types

    seen = set() if seen is None else seen
    if fn in seen:
        return set()
    seen.add(fn)
    out, codes = set(), [fn.__code__]
    while codes:
        code = codes.pop()
        for const in code.co_consts:
            if isinstance(const, str):
                out.add(const)
            elif isinstance(const, types.CodeType):
                codes.append(const)
        for name in code.co_names:
            helper = getattr(binding, name, None)
            member = getattr(binding.Facts, name, None)
            for target in (
                helper,
                member.fget if isinstance(member, property) else member,
            ):
                if (
                    isinstance(target, types.FunctionType)
                    and target.__module__ == binding.__name__
                ):
                    out |= _literals(target, seen)
    for cell in fn.__closure__ or ():
        if isinstance(cell.cell_contents, types.FunctionType):
            out |= _literals(cell.cell_contents, seen)
    return out


# A claim whose cited sentence names one construct and nothing else may name that kind; none does
# today. Each entry: claim id -> the reason, quoting the sentence.
NAMES_A_KIND = {}


def test_no_claim_names_a_kind():
    """Claims read properties of the two tables, so flipping a property reaches every sentence it
    bears on. A guard or verdict that compares against a kind's name hides from that."""
    kinds = set(binding.SCOPE_KINDS) | set(binding.BINDING_KINDS) | {binding.NONE}
    named = {
        claim.id: sorted((_literals(claim.guard) | _literals(claim.verdict)) & kinds)
        for claim in CLAIMS
    }
    assert {k: v for k, v in named.items() if v and k not in NAMES_A_KIND} == {}
    assert set(NAMES_A_KIND) <= set(named)


def test_the_tables_are_complete():
    """Every binding kind the grammar can place has a row, and every row has the same properties."""
    placed = set(binding.MODULE_BINDINGS) | {
        b for bs in binding.FRAME_BINDINGS.values() for b in bs
    }
    assert placed - {binding.NONE} == set(binding.BINDING_KINDS)
    assert len({tuple(sorted(row)) for row in binding.BINDING_KINDS.values()}) == 1
    assert len({tuple(sorted(row)) for row in binding.SCOPE_KINDS.values()}) == 1
    assert set(binding.FRAME_BINDINGS) == set(binding.SCOPE_KINDS)


def test_every_claim_decides_something():
    fired = {
        claim.id
        for stage in ("today", "ruled")
        for c in ALL
        for claim, _ in judge(c, [], stage).fired
    }
    assert {claim.id for claim in CLAIMS} == fired


# ---- the model against the compiler and python ---------------------------------------------
# The block bodies in which the compiler refuses the walrus below (#2844). Measured: an `except`
# body, a `finally` body, a `with` body, and the test of an `if` or a `while` add no refusal of
# their own; they are refused only where one of these bodies encloses them.
WALRUS_REFUSED_IN = ("if", "else", "while", "for", "try", "match")


def known_divergence(c) -> bool:
    """#2844 (blocks) and #2425 (comprehensions), one class: a walrus onto the function's own
    parameter runs at the top of the function body and is refused as a use before assignment
    (SPY0600) wherever the body of an `if`, `else`, `while`, `for`, `try` or `match` arm, or a
    comprehension, lies between the function and the walrus. walrus_operator.md names the
    comprehension position under #2425; the block positions are named nowhere."""
    inside = c.frames[facts(c).fn + 1 :] if facts(c).fn is not None else ()
    return (
        c.use == "walrus"
        and facts(c).own == "param"
        and any(
            f.kind == "comp" or (f.kind == "block" and f.form in WALRUS_REFUSED_IN)
            for f in inside
        )
    )


def test_the_cache_covers_every_config():
    assert set(SEEN) == {c.key() for c in ALL}
    assert not [k for k, v in SEEN.items() if "unmeasured" in v["sharpy"] + v["python"]]


def test_today_the_model_is_the_compiler():
    differs = [
        c for c in ALL if not _agrees(predict(judge(c)), SEEN[c.key()]["sharpy"])
    ]
    assert [c.key() for c in differs if not known_divergence(c)] == []
    assert [c.key() for c in ALL if known_divergence(c) and c not in differs] == []
    assert all(SEEN[c.key()]["sharpy"] == "refused:SPY0600" for c in differs)


def test_a_program_that_runs_prints_what_python_prints():
    """name-resolution.md's test for any program: the same output, or a refusal."""
    assert [
        k
        for k, v in SEEN.items()
        if v["sharpy"].startswith("runs:") and v["sharpy"] != v["python"]
    ] == []


def test_what_the_pending_rulings_change_is_counted():
    """The configs whose answer differs between the two stages are #1974's and #2425's work list.

    2,350 = the 2,069 stores, walruses and `nonlocal`s over the own `let` or parameter or an
    enclosing parameter (601 for the `if` body enumeration, 170 more for each of the 8 other block
    bodies, 54 for each of the 2 tests), and 281 bare stores to an enclosing parameter, which the
    owner's ruling of 2026-12-09 moves from SPY0621 to SPY0225 ("SPY0225 like a let")."""
    changed = [c for c in ALL if predict(judge(c)) != predict(judge(c, stage="ruled"))]

    def over_a_parameter(f) -> bool:
        near = f.nearest_enclosing[1] if f.nearest_enclosing else None
        return near == "param" or f.outer[0] == "param"

    assert all(
        facts(c).own in ("let", "param") or over_a_parameter(facts(c)) for c in changed
    )
    assert len(changed) == 2350


# ---- The cache against the compiler under test ----------------------------------------------
LIVE_EVERY = 100  # one config in a hundred, across the sorted keys: every chain and every use is in it


def test_the_cache_is_what_this_compiler_does():
    """The other tests read the cache. This one keeps it honest where a compiler is built (CI builds
    one): a sample is measured again, and a difference means the cache is stale, so
    `python3 -m build_tools.semantic_model.measure --fresh` and judge what moved."""
    from concurrent.futures import ThreadPoolExecutor

    from build_tools.ruling_evidence import EvidenceError, measure_sharpy
    from build_tools.semantic_model.render import render

    ordered = sorted(ALL, key=lambda c: c.key())
    sample = ordered[::LIVE_EVERY]
    form = lambda c: (
        c.frames[-1].form if c.frames and c.frames[-1].kind == "block" else None
    )  # noqa: E731
    for f in sorted(set(binding.BLOCK_FORMS) | set(binding.TEST_FORMS)):
        if not any(form(c) == f for c in sample):
            sample.append(
                next(c for c in ordered if form(c) == f)
            )  # one shape of every form at least
    try:
        measure_sharpy(render(sample[0]))
    except EvidenceError as exc:
        if "no built compiler" in str(exc):
            pytest.skip(str(exc))
        raise
    assert {c.use for c in sample} == {c.use for c in ALL}
    assert {form(c) for c in sample} >= set(binding.BLOCK_FORMS) | set(
        binding.TEST_FORMS
    )
    with ThreadPoolExecutor(4) as pool:
        live = list(pool.map(lambda c: measure_sharpy(render(c)), sample))
    stale = [
        (c.key(), SEEN[c.key()]["sharpy"], now)
        for c, now in zip(sample, live)
        if SEEN[c.key()]["sharpy"] != now
    ]
    assert stale == [], f"measured at {CACHE.get('compiler_sha')}; stale: {stale[:5]}"
