"""The semantic model's own gate (docs/design/semantic-model.md).

The measurements are read from the committed cache (build_tools/semantic_model/measured/binding.json),
which names the sha it was taken at. One test needs a built compiler and skips without one: it
measures a sample again, so a stale cache is a red and not a silent pass.
"""

from __future__ import annotations

import re
from collections import Counter
from dataclasses import replace
from pathlib import Path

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
from build_tools.semantic_model.experiment import compare
from build_tools.semantic_model.measure import EXCLUDED, load
from build_tools.semantic_model.render import predict
from build_tools.semantic_model.variants import VARIANTS, Variant, apply

from .semantic_model_support import need_a_compiler

GRAMMAR = syntax.load()
CACHE = load()
SEEN = CACHE["observations"]
ALL = list(configs())
# The shapes open item 21 added (binding.reach_configs, 2026-12-13): the residue and pending-change counts
# below are over the rest (CORE), so each keeps the meaning its docstring gives it; test_open_item_21_*
# pin the family's own counts.
REACH = {c.key() for c in binding.reach_configs()}
CORE = [c for c in ALL if c.key() not in REACH]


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


def test_every_region_names_a_layer_s_slot():
    """A region is a construct of the syntax: its binding slot exists, a block declaration's form is
    a block form, and a target's slot holds a binder (or names the node whose string field binds)."""
    slots = {
        f"{owner}.{slot.name}"
        for owner in GRAMMAR.bases
        for slot in GRAMMAR.slots(owner)
    }
    assert {row["slot"] for row in binding.REGIONS.values()} <= slots
    blocks = {
        k
        for k, row in binding.REGIONS.items()
        if row["slot"] in binding.BLOCK_FORMS.values()
    }
    assert blocks >= set(binding.BLOCK_FORMS)
    binders = {k for k, v in READ_POSITIONS.items() if v == "binder"}
    assert {
        binding.REGIONS[r]["slot"]
        for r in ("for-target", "with-as", "match-capture", "comp-target")
    } <= binders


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


# ---- Layer S for reads: where a bare name can be read, and which nestings meet ---------------
# A read can stand in any slot that holds an expression; a store only in a target. Each slot is
# one of: "statement" (it runs where its statement stands, in that statement's scope, then: the
# modelled `print("r", x)` argument stands for it), "inherits" (a part of an expression: it runs
# where the expression does), "lambda" / "comp" (it opens the frame of that kind: modelled),
# "binder" (a bare name there is a store or a pattern's binding: piece 1's, or a region's), or
# the reason it is left out.
CLASS_POSITION = (
    "a class body's or an enum's position runs at load: piece 3's phase (N2, N3)"
)
COMP_LIKE = "another comprehension: the `comp` frame's rule (its own scope, run at once) unmeasured here"
READ_POSITIONS = {
    "ExpressionStatement.Expression": "statement", "Assignment.Value": "statement",
    "VariableDeclaration.InitialValue": "statement", "AssertStatement.Test": "statement",
    "AssertStatement.Message": "statement", "ReturnStatement.Value": "statement",
    "YieldStatement.Value": "statement", "RaiseStatement.Exception": "statement",
    "RaiseStatement.Cause": "statement", "IfStatement.Test": "statement",
    "ElifClause.Test": "statement", "WhileStatement.Test": "statement",
    "ForStatement.Iterator": "statement", "ExceptHandler.Filter": "statement",
    "WithItem.ContextExpression": "statement", "MatchStatement.Scrutinee": "statement",
    "MatchCase.Guard": "statement",
    "Decorator.Arguments": "statement",  # run where the def statement stands, before the def
    "Assignment.Target": "binder", "ForStatement.Target": "binder", "WithItem.Target": "binder",
    "ForClause.Target": "binder", "BindingPattern.Name": "binder", "AsPattern.Name": "binder",
    "LambdaExpression.Body": "lambda", "ListComprehension.Element": "comp",
    "IfClause.Condition": "comp",  # the comprehension's own scope, as its element
    "ForClause.Iterator": "the first iterable runs in the enclosing scope, the rest in the "
    "comprehension's (N2's note): two positions in one slot, left out",
    "GeneratorExpression.Element": "runs when the generator is iterated, which may be after the "
    "enclosing function returns: a lazy position, left out",
    "SetComprehension.Element": COMP_LIKE, "DictComprehension.Key": COMP_LIKE,
    "DictComprehension.Value": COMP_LIKE, "DictSpreadComprehension.Spread": COMP_LIKE,
    "Parameter.DefaultValue": "a default is a constant (SPY0401): name-resolution.md leaves "
    "parameter defaults out of scope",
    "PropertyDef.DefaultValue": CLASS_POSITION, "EnumMember.Value": CLASS_POSITION,
}  # fmt: skip


def test_every_read_position_is_modelled_or_left_out():
    """Every expression slot of Layer S is classified, the classes the shapes use are the ones
    render.py writes, and the slots inside an expression run where it does."""
    slots = {
        f"{owner}.{slot.name}": owner
        for owner in GRAMMAR.bases
        if owner not in GRAMMAR.abstract
        for slot in GRAMMAR.slots(owner)
        if GRAMMAR.is_a(slot.holds, "Expression")
    }
    assert set(READ_POSITIONS) <= set(slots)
    # every other slot is a part of an expression (an operand, a pattern, an f-string part, a dict
    # entry, a keyword argument, a subscript, a match arm): it runs where the expression does
    inherits = set(slots) - set(READ_POSITIONS)
    assert [k for k in inherits if GRAMMAR.is_a(slots[k], "Statement")] == []
    classified = dict(READ_POSITIONS, **{k: "inherits" for k in inherits})
    modelled = {"statement", "inherits", "lambda", "comp", "binder"}
    left_out = {k for k, v in classified.items() if v not in modelled}
    assert len(left_out) == 9
    stores_lack = {k for k, v in classified.items() if v != "binder"}
    assert (
        len(stores_lack) == len(slots) - 6
    )  # a read stands in every slot but the binders


FRAME_NODES = {
    "module": "Module", "def": "FunctionDef", "lambda": "LambdaExpression",
    "comp": "ListComprehension", "block": "IfStatement", "class": "ClassDef",
}  # fmt: skip
LOAD = "a statement or expression of the module or a class body runs at load: piece 3's phase"
EXPRESSION_IN_EXPRESSION = (
    "an expression scope inside an expression scope: a lambda or comprehension holds no "
    "statement, so it reads by the rule of its innermost frame; left out to bound the shapes"
)
NESTINGS_LEFT_OUT = {
    ("def", "class"): "refused (SPY0708), measured: EXCLUDED",
    ("block", "class"): "refused (SPY0708), measured: EXCLUDED",
    ("module", "lambda"): LOAD, ("module", "comp"): LOAD, ("module", "block"): LOAD,
    ("class", "lambda"): LOAD, ("class", "comp"): LOAD, ("class", "block"): LOAD,
    ("class", "class"): "a nested type's body: piece 4's",
    ("lambda", "lambda"): EXPRESSION_IN_EXPRESSION, ("lambda", "comp"): EXPRESSION_IN_EXPRESSION,
    ("comp", "lambda"): EXPRESSION_IN_EXPRESSION, ("comp", "comp"): EXPRESSION_IN_EXPRESSION,
}  # fmt: skip


def test_every_nesting_the_syntax_allows_is_a_frame_pair_or_left_out():
    """Which constructs the claims mention can meet: a pair the AST reaches is a nesting of the
    frame grammar, or is left out with its reason; the grammar allows nothing the AST does not."""
    reaches = {
        (a, b)
        for a, na in FRAME_NODES.items()
        for b, nb in FRAME_NODES.items()
        if b != "module" and GRAMMAR.reaches(na, nb)
    }
    modelled = {(a, b) for a, kids in FRAME_GRAMMAR.items() for b in kids}
    assert modelled <= reaches
    assert reaches - modelled == set(NESTINGS_LEFT_OUT)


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
    """Mutation: without any one of them, two sentences give some program two answers. Only a shape
    whose judgement reaches the resolution (its loser fired: experiment.readers) can clash without it."""
    from build_tools.semantic_model.experiment import readers

    reach = readers(ALL)
    for i, dropped in enumerate(RESOLUTIONS):
        rest = RESOLUTIONS[:i] + RESOLUTIONS[i + 1 :]
        where = {s: reach.get((s, ("RESOLUTIONS", dropped.key, "")), set()) for s in ("today", "ruled")}
        assert any(
            judge(c, rest, s).status == "clash" for s in ("today", "ruled") for c in where[s]
        ), dropped


def _transitive(c, stage, order):
    """The reading binding.Resolution rejects: each loser removed only where a winner is still
    fired after the removals before it."""
    f = binding.facts(c, stage)
    fired = [(cl, cl.verdict(c, f)) for cl in CLAIMS
             if cl.stage in binding.STAGES[stage] and c.use in cl.uses and cl.guard(c, f)]  # fmt: skip
    for r in order:
        ids = {cl.id for cl, _ in fired}
        if r.loser in ids and ids & set(r.winners):
            fired = [(cl, v) for cl, v in fired if cl.id != r.loser]
    return binding.Judgement(c, fired, stage)


def test_the_resolution_order_changes_nothing():
    """`judge` reads which claims fired once, before removing any loser (binding.Resolution): the
    reverse order and two shuffles give every shape the same answer at both stages. The control is
    the transitive reading, which does depend on the order: it adds a second refusal code to 111
    shape-stages, all `member-not-bare` as ruled."""
    import random

    rng = random.Random(2859)
    orders = [RESOLUTIONS[::-1], rng.sample(RESOLUTIONS, len(RESOLUTIONS)), rng.sample(RESOLUTIONS, len(RESOLUTIONS))]
    moved = Counter()
    for stage in ("today", "ruled"):
        for c in ALL:
            j = judge(c, stage=stage)
            for order in orders:
                k = judge(c, order, stage)
                assert (k.status, k.verdicts) == (j.status, j.verdicts), (stage, c.key())
            t = [_transitive(c, stage, o) for o in [RESOLUTIONS, *orders]]
            if any((x.status, x.verdicts) != (j.status, j.verdicts) for x in t):
                assert all(x.status == "derived" and x.verdicts[0][0] == "refuse" for x in t), c.key()
                moved[(stage, tuple(cl.id for cl, _ in j.fired))] += 1
    assert moved == {("ruled", ("member-not-bare",)): 111}


def _strings(value):
    """The strings in a module-level value of binding.py: itself, or a container's keys and members."""
    if isinstance(value, str):
        return {value}
    if isinstance(value, dict):
        return set().union(set(), *(_strings(k) | _strings(v) for k, v in value.items()))
    if isinstance(value, (tuple, list, set, frozenset)):
        return set().union(set(), *(_strings(v) for v in value))
    return set()


# The module-level values of binding.py a claim may read although they hold a kind's name: each names
# which rows a table has, or how a key is spelled, never a property of one row. Any other value read
# by name counts as the claim's own literal (a per-row value belongs in a table's column).
STRUCTURE = {
    "NONE": "the absence of a binding: no row, not a kind",
    "ORDERS": "the ORDERS table itself (Facts reads its `precedes` column through it)",
    "ORDER_SUFFIXES": "how a `below` binding is spelled in a shape's key (`var_after`)",
    "MODULE_ROWS": "which BINDING_KINDS row the module's `let` is (`module_let`)",
    "BLOCK_FORMS": "the block forms REGIONS has a declaration row for: which rows, as `target` says the binders",
    "WALRUS_SITES": "a table of its own, keyed by (walrus header, site): definite assignment as measured",
    "WALRUS_HEADERS": "the rows WALRUS_SITES has: a region is a walrus header iff it has sites there",
}


def _literals(fn, seen=None, values=None):
    """The string constants `fn` uses: its own code, the functions it closes over, the helpers of
    binding.py (module functions, Facts members) it names, followed transitively, and the strings
    of the module-level values it names (a container's keys and members), but STRUCTURE's. The
    names of the values reached that hold a string, STRUCTURE's included, are added to `values`."""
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
            if not callable(helper) and not isinstance(helper, types.ModuleType) and _strings(helper):
                if name not in STRUCTURE:
                    out |= _strings(helper)
                if values is not None:
                    values.add(name)
            for target in (
                helper,
                member.fget if isinstance(member, property) else member,
            ):
                if (
                    isinstance(target, types.FunctionType)
                    and target.__module__ == binding.__name__
                ):
                    out |= _literals(target, seen, values)
    for cell in fn.__closure__ or ():
        if isinstance(cell.cell_contents, types.FunctionType):
            out |= _literals(cell.cell_contents, seen, values)
    return out


# A claim whose cited sentence names one construct and nothing else may name that kind; none does
# today. Each entry: claim id -> the reason, quoting the sentence.
NAMES_A_KIND = {}


def test_no_claim_names_a_kind():
    """Claims read properties of the two tables, so flipping a property reaches every sentence it
    bears on. A guard or verdict that compares against a kind's name hides from that."""
    kinds = (
        set(binding.SCOPE_KINDS)
        | set(binding.BINDING_KINDS)
        | set(binding.ORDERS)
        | set(binding.REGIONS)
        | {binding.NONE}
    )
    named = {
        claim.id: sorted((_literals(claim.guard) | _literals(claim.verdict)) & kinds)
        for claim in CLAIMS
    }
    assert {k: v for k, v in named.items() if v and k not in NAMES_A_KIND} == {}
    assert set(NAMES_A_KIND) <= set(named)
    # no entry is idle: every STRUCTURE value is reached from a claim, and holds a kind's name
    values = set()
    for claim in CLAIMS:
        _literals(claim.guard, values=values) | _literals(claim.verdict, values=values)
    assert not any(_strings(getattr(binding, v)) & kinds for v in values - set(STRUCTURE))
    assert set(STRUCTURE) <= values
    assert all(_strings(getattr(binding, v)) & kinds for v in STRUCTURE)


def test_a_claim_reading_a_kind_through_a_value_names_it(monkeypatch):
    """The positive control of test_no_claim_names_a_kind's reach: a verdict that looks its code up in
    a module-level dict keyed by region (as binder-body-store did through BINDER_STORE_CODES) names
    those regions, and the same lookup through a STRUCTURE value does not."""
    monkeypatch.setattr(binding, "_CONTROL_CODES", {"with-as": "SPY0908"}, raising=False)
    looked_up = lambda c, f: _CONTROL_CODES.get(f.frames[f.body_binder].region, "*")  # noqa: E731,F821
    through_structure = lambda c, f: f.frames[f.body_binder].region in WALRUS_HEADERS  # noqa: E731,F821
    kinds = set(binding.REGIONS)
    assert _literals(looked_up) & kinds == {"with-as"}
    assert _literals(through_structure) & kinds == set()
    assert _literals(lambda c, f: f.region(f.body_binder, "fixed_code")) & kinds == set()


def test_binder_targets_declare_and_the_counter_variant_writes():
    """Design B (owner, 2026-12-13, "positions"): every binder target is a declaring position, a fresh
    binding that never writes, so no claim of the model as ruled reads a binder as a store. The
    superseded reading of 2026-12-12 (binders write: the counter-variant `binders-write`) writes a
    visible `var` from a binder Python binds in its function (`python_local`); STATEMENT_BINDERS is
    derived from REGIONS' two columns and is exactly where that variant's `binder-writes` fires. A
    comprehension's target, the one Python does not bind in the function, writes only when asked."""
    assert binding.STATEMENT_BINDERS == tuple(b for b in binding.BINDERS if binding.REGIONS[b]["python_local"])
    assert all(binding.REGIONS[b]["target"] for b in binding.BINDERS)
    assert all("binder-writes" not in {cl.id for cl, _ in judge(c, stage="ruled").fired} for c in ALL)
    counter = apply(VARIANTS["binders-write"])
    fired = {
        r
        for c in ALL
        if "binder-writes" in {cl.id for cl, _ in judge(c, stage="ruled", model=counter).fired}
        for r in (f.region for f in c.frames)
        if r
    }
    assert fired == set(binding.STATEMENT_BINDERS) == {"for-target", "except-as", "with-as", "match-capture"}
    comp = binding.Config("var", (binding.Frame("def", "none", region="comp-target"),), "read")
    assert facts(comp, "ruled").binder_written() is None  # a comprehension's target never writes
    assert facts(comp, "ruled").binder_written(comprehensions=True) == ("module", "var")
    loop = binding.Config("var", (binding.Frame("def", "none", region="for-target"),), "read")
    assert facts(loop, "ruled").binder_written() == ("module", "var")


def test_the_tables_are_complete():
    """Every binding kind the grammar can place has a row, and every row has the same properties."""
    placed = {binding.split(f.binding) for c in ALL for f in c.frames} | {
        binding.split(binding.MODULE_ROWS.get(c.module, c.module)) for c in ALL
    }
    assert {k for k, _ in placed} - {binding.NONE} == set(binding.BINDING_KINDS)
    assert {o for _, o in placed} == set(binding.ORDERS)
    tables = (
        binding.BINDING_KINDS,
        binding.SCOPE_KINDS,
        binding.ORDERS,
        binding.REGIONS,
    )
    for table in tables:
        assert len({tuple(sorted(row)) for row in table.values()}) == 1
    assert {f.region for c in ALL for f in c.frames} - {""} == set(binding.REGIONS)
    holders = {
        binding.value_at(row["holder"], stage) for row in binding.REGIONS.values() for stage in ("today", "ruled")
    }
    assert holders - {""} <= set(binding.SCOPE_KINDS)
    assert set(binding.FRAME_BINDINGS) == set(binding.SCOPE_KINDS)
    assert set(binding.READ_FRAME_BINDINGS) <= set(binding.SCOPE_KINDS)


def test_every_claim_decides_something():
    fired = {
        claim.id
        for stage in ("today", "ruled")
        for c in ALL
        for claim, _ in judge(c, [], stage).fired
    }
    assert {claim.id for claim in CLAIMS} == fired


# ---- the model against the compiler and python ---------------------------------------------
def test_the_cache_covers_every_config():
    from build_tools.semantic_model.measure import host_failure

    assert set(SEEN) == {c.key() for c in ALL}
    assert not [k for k, v in SEEN.items() if "unmeasured" in v["sharpy"] + v["python"]]
    # a host failure (no dotnet host, a package not fetched, ...) is the machine's, never an observation
    assert not [k for k, v in SEEN.items() if host_failure(v["sharpy"])]
    assert not [k for k, v in CACHE["excluded"].items() if host_failure(v)]
    assert host_failure("crashes:SPY0902")  # the assembly could not be written
    assert host_failure("crashes:SPY0913") and not host_failure("crashes:SPY0908")


def test_a_host_failure_is_retried_and_never_an_observation(monkeypatch):
    """A crash that is the machine's (SPY0913, no dotnet host) is measured again, and if it persists it
    raises instead of being cached or compared; a crash that is the compiler's (SPY0908) is an observation."""
    from build_tools.ruling_evidence import EvidenceError
    from build_tools.semantic_model import measure

    def answers(*outputs):
        seen = iter(outputs)
        monkeypatch.setattr(measure, "run", lambda argv, cwd: next(seen))

    monkeypatch.setattr(measure.time, "sleep", lambda s: None)
    monkeypatch.setattr(measure, "sharpyc_path", lambda: "sharpyc")
    no_host, ran = (1, "error[SPY0913]: no host", ""), (0, measure.RUN_BANNER + "\n1\n", "")
    answers(no_host, ran)
    assert measure.measure_sharpy_stable("program") == "runs:1\n"
    answers(no_host, no_host, no_host, ran)
    with pytest.raises(EvidenceError):
        measure.measure_sharpy_stable("program")
    answers((1, "error[SPY0908]: internal error", ""), ran)
    assert measure.measure_sharpy_stable("program") == "crashes:SPY0908"
    # what the program itself prints is no failure of the host
    answers((0, measure.RUN_BANNER + "\nerror[SPY0913]\n", ""), ran)
    assert measure.measure_sharpy_stable("program") == "runs:error[SPY0913]\n"
    # the program is not started: sharpyc says so after its banner (RunCommand.cs)
    answers((1, measure.RUN_BANNER + "\n", "error[SPY0913]: no host"), ran)
    assert measure.measure_sharpy_stable("program") == "runs:1\n"
    # an exception of the program that quotes the code is the program's
    for message in ("error[SPY0913]", "boom\nerror[SPY0913]: quoted"):
        answers((134, measure.RUN_BANNER + "\n", f"Unhandled exception. System.Exception: {message}\n"), ran)
        assert measure.measure_sharpy_stable("program") == "raises:Exception"


def with_target_crash(c) -> bool:
    """#2858 (open item 21, 2026-12-13): a store to a `with` target in its body crashes the compiler
    (SPY0908; the lowering's `using` variable is read-only in C#, CS1656; an IDisposable manager only, a
    dunder `__enter__`/`__exit__` manager runs). Python rebinds it, and as ruled it is var-like
    (2026-12-11). The model refuses it today with that code."""
    return c.use in binding.BARE and any(f.region == "with-as" and f.at for f in c.frames)


def test_today_the_model_is_the_compiler():
    differs = [
        c for c in ALL if not _agrees(predict(judge(c)), SEEN[c.key()]["sharpy"])
    ]
    assert [c.key() for c in differs if not with_target_crash(c)] == []
    crashes = [c for c in differs if with_target_crash(c)]
    assert len(crashes) == 2 and all(SEEN[c.key()]["sharpy"] == "crashes:SPY0908" for c in crashes)
    assert all(predict(judge(c)) == "refused:SPY0908" for c in crashes)


def _read_above_own_binding(c) -> bool:
    """R-KX (#2425, pending): a read above its own function's binding of the name, with an outer
    binding visible, runs and reads the outer one; python raises UnboundLocalError. Ruled: refused."""
    return c.use == "read" and facts(c).own_below


def _read_past_a_later_enclosing_binding(c) -> bool:
    """#2425 (comment 7462820377, R-KX's sibling; lane:silent-wrong): a nested function reads a
    name its enclosing function binds below the nested def, and the read binds an outer binding
    (the module's, or a farther function's) in its place; python reads the enclosing binding,
    bound before the nested function runs, or raises NameError where the nested function runs
    first (a block holds it)."""
    f = facts(c)
    if c.use != "read" or f.own_visible or f.own_below:
        return False  # a read above its own function's binding is R-KX's class
    seen = f.visible_enclosing[0] if f.visible_enclosing else -1
    return any(
        i > seen and f.bound(b) and not f.has(b, "precedes") for i, b in f.enclosing
    )


def _region(c) -> str:
    regions = [f.region for f in c.frames if f.region]
    return regions[0] if regions else ""


def _declared(c) -> bool:
    """A `global x` / `nonlocal x` names the binding: the read is the declaration's (slice 6)."""
    return any(f.declared for f in c.frames)


def _read_past_a_block_declaration(c) -> bool:
    """deviations.yaml `block-scoping-if`, `-while`, `-for`, `-try-except`, `-match`, `-with`: a
    declaration in a block body is not seen after the block, so with an outer binding visible the
    read prints the outer value where python prints the inner one."""
    return c.use == "read" and _region(c) in binding.BLOCK_FORMS and not _declared(c)


S2_REGIONS = (
    "for-target",
    "except-as",
    "with-as",
)  # the constructs S2's sentence named


def _read_past_a_reused_target(c) -> bool:
    """deviations.yaml `construct-target-reuses-outer-name` (PENDING S2, #2425): a `for`, `with` or
    `except ... as` target reusing a visible name leaves it unchanged; python rebinds it (and
    deletes an `except` target, so python raises)."""
    return c.use == "read" and _region(c) in S2_REGIONS and not _declared(c)


def _read_past_a_match_capture(c) -> bool:
    """#2425 (comment 6664438945, the match-capture cells): a `case x:` capture reusing a visible
    name leaves it unchanged after the `match`; python rebinds it. No deviations.yaml row, and S2's
    text names `for`, `except` and `with` only."""
    return c.use == "read" and _region(c) == "match-capture" and not _declared(c)


def _store_to_a_reused_target(c) -> bool:
    """deviations.yaml `construct-target-reuses-outer-name` again, from inside (open item 21): a store or
    walrus to a statement binder's target in its body writes the target, a fresh binding of the construct
    (design B), so the function's variable of the name is unchanged after it; python's target is that
    variable (and an `except` target is deleted after its handler, so python raises)."""
    f = c.frames[-1]
    return c.use in binding.BARE and f.at == binding.BINDER_BODY and f.binding != binding.NONE and f.region in binding.STATEMENT_BINDERS


def _walrus_to_a_comprehension_target(c) -> bool:
    """A walrus in a comprehension's element onto its own target: python's is a SyntaxError."""
    return c.use == "walrus" and c.frames[-1].region == "comp-target" and c.frames[-1].at == "body"


# Each running shape that prints something other than python is in exactly one named class, which
# cites the issue or deviations.yaml row that holds it.
PYTHON_DIFFERS = {
    "R-KX pending (#2425)": _read_above_own_binding,
    "a later enclosing binding (#2425 comment 7462820377)": _read_past_a_later_enclosing_binding,
    "block-scoping-* (deviations.yaml)": _read_past_a_block_declaration,
    "construct-target-reuses-outer-name (deviations.yaml; S2, #2425)": _read_past_a_reused_target,
    "a match capture reuses a name (#2425 comment 6664438945)": _read_past_a_match_capture,
    "a store in a binder's body writes its fresh target (construct-target-reuses-outer-name; design B)":
        _store_to_a_reused_target,
    "walrus-writes-comprehension-target (deviations.yaml)": _walrus_to_a_comprehension_target,
}


def test_a_program_that_runs_prints_what_python_prints():
    """name-resolution.md's test for any program: the same output, or a refusal; or a named class."""
    differs = [
        c
        for c in ALL
        if SEEN[c.key()]["sharpy"].startswith("runs:")
        and SEEN[c.key()]["sharpy"] != SEEN[c.key()]["python"]
    ]
    named = {c.key(): [n for n, p in PYTHON_DIFFERS.items() if p(c)] for c in differs}
    assert {k: v for k, v in named.items() if len(v) != 1} == {}
    for name, predicate in PYTHON_DIFFERS.items():
        assert any(predicate(c) for c in differs), name  # each class is seen
    runs = [c for c in ALL if SEEN[c.key()]["sharpy"].startswith("runs:")]
    tight = [c for c in runs if any(p(c) for p in PYTHON_DIFFERS.values())]
    assert set(tight) == set(
        differs
    )  # no class names a shape that prints what python prints
    # 204 reads in functions, 156 reads after a region, 110 reads below a class body (86 R-KX, 24
    # past a later enclosing binding; 32 of the 110 with the member declared below the method),
    # and 60 reads after a binder nested in a binder (slice 7), each in its outer binder's class; and
    # open item 21's 25: 12 reads after a binder in a nested def and 4 after one over its own `let` and 4
    # over a module `const` (the reused-target and match-capture classes), 5 stores in a binder's body, and 2
    # walruses onto a comprehension's target. Under a module `let` 104 more, its `const` twins'
    of_let = [c for c in differs if c.module == "let"]
    assert {replace(c, module="const").key() for c in of_let} <= set(named) and len(of_let) == 104
    assert len(differs) - len(of_let) == 530 + 27


def _store_writes_through(c) -> bool:
    """Rulings A and B of 2026-12-11 (with Stage 2, #1974): a bare store, augmented store or walrus
    in a nested scope to a name an enclosing function binds (or the module binds and an enclosing
    function declares `global x`) writes that binding, with no `nonlocal x`. Python makes a new
    local there (or raises UnboundLocalError for `x += 1`). Today every one crosses (SPY0621)."""
    return c.use in binding.BARE and facts(c).write_through is not None


def _store_writes_module(c) -> bool:
    """No-global (owner, 2026-12-12, with Stage 2): a bare store, augmented store or walrus in a
    function that binds nothing of the name, whose nearest visible binding is the module's variable,
    writes it with no `global x`. Python makes a new local (or raises UnboundLocalError for `x += 1`);
    today each crosses (SPY0621)."""
    return c.use in binding.BARE and facts(c).writes_module


def test_what_still_differs_from_python_once_the_rulings_land():
    """The residue: shapes that run at `ruled` (every ruling to date landed: R-KX with the owner's
    extension of 2026-12-10, rulings 1, A and B of 2026-12-11 with Stage 2, no-global of 2026-12-12
    and design B of 2026-12-13, "declaring positions make new names; stores write existing ones"; the
    interim refusal retired) and print something other than python. 1055 in all.

    Reads (255): 135 block-scoping, the reads after a block declaration that shadows an outer binding,
    which ruling 1 of 2026-12-11 decides is right ("it prints 10 ... like Rust"): 81 shadow a
    function's local and 27 the module's variable, each printing what it prints today, and 27 under a
    module variable bound below the function are refused today (SPY0200, the interim refusal) and read
    the module's as ruled. And 120 reads after a statement binder (30 each of `for`, `except`, `with`
    and `case`) whose target reuses a visible name: design B makes the target a fresh binding of the
    construct, so the read after sees the outer binding, where python's target rebinds the function's
    variable (deviations.yaml `construct-target-reuses-outer-name`; the match capture's #2425 cells).
    108 of them print what they print today; 12 under a module variable bound below the function
    (refused today, SPY0200) read the module's. The 2026-12-12 reading (binders write) left 20 here.

    Writes (800): the 558 bare stores rulings A and B let write an enclosing binding (310 stores and
    augmented stores, 248 walruses) and the 142 that no-global lets write the module's variable (84
    and 58), each refused today (SPY0621): python makes a new local there; and their 100 twins under
    a module `let` in place of a module `const` (2026-12-11, "give const its usual meaning")."""
    left = [
        c
        for c in CORE
        if (r := predict(judge(c, stage="ruled"))).startswith("runs:")
        and r != SEEN[c.key()]["python"]
    ]
    assert len(left) == 1055
    reads = [c for c in left if c.use == "read"]
    named = {c.key(): [n for n, p in PYTHON_DIFFERS.items() if p(c)] for c in reads}
    assert {k: v for k, v in named.items() if len(v) != 1} == {}
    rkx, later, block, target, capture, *_ = PYTHON_DIFFERS
    assert Counter(v[0] for v in named.values()) == {block: 135, target: 90, capture: 30}
    binders = [c for c in reads if _region(c) in binding.BINDERS]
    assert Counter(_region(c) for c in binders) == {b: 30 for b in binding.STATEMENT_BINDERS}
    assert not any("binder-writes" in {cl.id for cl, _ in judge(c, stage="ruled").fired} for c in binders)
    assert sum(SEEN[c.key()]["sharpy"] == predict(judge(c, stage="ruled")) for c in binders) == 108
    moved = [c for c in reads if SEEN[c.key()]["sharpy"] != predict(judge(c, stage="ruled"))]
    assert (len(moved), sum(c in binders for c in moved)) == (39, 12)
    assert all(c.module == "var_after" and SEEN[c.key()]["sharpy"] == "refused:SPY0200" for c in moved)
    kept = [c for c in reads if c not in binders and c not in moved]
    local = [c for c in kept if any(f.kind == "def" and f.binding != "none" for f in c.frames)]
    assert (len(local), len(kept)) == (81, 108)  # 81 shadow a function's local, as before no-global
    assert all(c.module == "var" for c in kept if c not in local)  # 27 shadow the module's, as today
    writes = [c for c in left if c.use != "read"]
    # a module `let` (the owner, 2026-12-11) adds the twin of each over a module `const`: as ruled the
    # two are one binding in every property, so they write through alike
    lets = [c for c in writes if c.module == "let"]
    assert len(lets) == 100 and {replace(c, module="const").key() for c in lets} <= {c.key() for c in writes}
    writes_ = [c for c in writes if c.module != "let"]
    through_ = [c for c in writes_ if _store_writes_through(c)]
    module_ = [c for c in writes_ if _store_writes_module(c)]
    assert (len(through_), len(module_), len(writes_)) == (558, 142, 700)
    assert Counter(c.use for c in through_) == {"walrus": 248, "store": 155, "aug": 155}
    assert Counter(c.use for c in module_) == {"walrus": 58, "store": 42, "aug": 42}
    assert all(SEEN[c.key()]["sharpy"] == "refused:SPY0621" for c in writes)
    through = [c for c in CORE if _store_writes_through(c)]
    assert set(through) <= set(writes)  # every one runs at `ruled`
    assert all(
        "bare-store-writes-through" in {cl.id for cl, _ in judge(c, stage="ruled").fired} for c in through
    )
    assert all(
        "bare-store-writes-module" in {cl.id for cl, _ in judge(c, stage="ruled").fired} for c in module_
    )
    assert not any(
        {"bare-store-writes-through", "bare-store-writes-module"} & {cl.id for cl, _ in judge(c).fired} for c in CORE
    )  # pending: today is unchanged


def test_what_the_pending_rulings_change_is_counted():
    """The configs whose answer differs between the two stages are #1974's, #2425's and the
    owner's work list (rulings A and B of 2026-12-11, no-global of 2026-12-12 and design B of
    2026-12-13). 1,518 outside a module `let`, whose 1,935 shapes are their module-`const` twins'
    (test_a_module_let_is_a_module_const). #1974's immutable `let` and module `let` are `today`'s
    since plan-892fe0.

    Stores (1,027): 558 bare stores in a nested scope that rulings A and B let write the
    enclosing binding (SPY0621 today); 253 that no-global lets write the module's variable (142 run,
    each SPY0621 today; 111 in a method of a class with a member of the name stay SPY0606, a code
    dropping); and 216 bare stores to a name no visible binding holds, which Stage 2 refuses (a new
    name needs `let`): 92 stores (56 new locals today, 36 refused today, SPY0606) and, since design
    B (a bare `:=` is a store position: "var x := e yes", the new name is `(let x := e)` or
    `(var x := e)`), 124 walruses (76 new locals today, each printing python's output; 48 SPY0606).
    Each moves only with Stage 2. A parameter moves nowhere: "keep params
    reassignable".

    Reads (491). Design B retired the binders-write reading of 2026-12-12, so a read after a binder
    moves only where the interim refusal goes (below)."""
    unstaged = apply(VARIANTS["stage2-not-landed"])  # Stage 2 not landed, so neither are A and B
    changed = [c for c in CORE if c.module != "let" and predict(judge(c)) != predict(judge(c, stage="ruled"))]
    assert len(changed) == 1518
    by_s2 = {
        c.key()
        for c in CORE
        if predict(judge(c, stage="ruled", model=unstaged)) != predict(judge(c, stage="ruled"))
    }

    def fired(c):
        return {cl.id for cl, _ in judge(c, stage="ruled").fired}

    stores = [c for c in changed if c.use != "read"]
    reads = [c for c in changed if c.use == "read"]
    assert not any(facts(c).own == "let" for c in stores)
    through = [c for c in stores if _store_writes_through(c)]
    assert len(through) == 558 and all(c.key() in by_s2 for c in through)
    module = [c for c in stores if _store_writes_module(c)]
    assert len(module) == 253 and all(c.key() in by_s2 for c in module)
    member = [c for c in module if "member-not-bare" in fired(c)]
    assert len(member) == 111 and all(c.frames[0].kind == "class" for c in member)
    assert all(predict(judge(c, stage="ruled")) == "refused:SPY0606" for c in member)
    assert all(SEEN[c.key()]["sharpy"] == "refused:SPY0621" for c in module if c not in member)
    rest = [c for c in stores if c not in through + module]
    assert len(rest) == 216 and all(c.key() in by_s2 and c.module == "none" for c in rest)
    assert Counter(c.use for c in rest) == {"store": 92, "walrus": 124}
    assert all("bare-store-needs-let" in fired(c) for c in rest)
    assert all(predict(judge(c, stage="ruled")).startswith("refused:*") for c in rest)
    today = Counter((c.use, SEEN[c.key()]["sharpy"].startswith("runs:")) for c in rest)
    assert today == {("store", True): 56, ("store", False): 36, ("walrus", True): 76, ("walrus", False): 48}
    assert all(SEEN[c.key()]["sharpy"] == SEEN[c.key()]["python"] for c in rest if c.use == "walrus"
               and SEEN[c.key()]["sharpy"].startswith("runs:"))  # fmt: skip
    # The reads (491). 275 above the function's own binding under an outer one, refused by R-KX: 234
    # run today, and 41 are unbound today (SPY0200, the interim refusal); ruling 2 had kept those 41.
    above = [c for c in reads if facts(c).own_below]
    assert len(above) == 275
    assert all(predict(judge(c, stage="ruled")) == "refused:*" for c in above)
    assert sum(SEEN[c.key()]["sharpy"] == "refused:SPY0200" for c in above) == 41
    declared = [c for c in reads if facts(c).declaring is not None]
    # 128 reads (48 below a class body) in a nested function past a binding its enclosing function
    # makes below it, which R-KX refuses as the owner extended it on 2026-12-10 (option (a)): 80
    # run today, none printing python's output; 24 are refused today by the interim rule.
    past = [
        c
        for c in reads
        if not facts(c).own_below and not _region(c) and c not in declared
        and _read_past_a_later_enclosing_binding(c)
    ]  # fmt: skip
    assert len(past) == 128
    assert all(predict(judge(c, stage="ruled")).startswith("refused:*") for c in past)
    running = [c for c in past if SEEN[c.key()]["sharpy"].startswith("runs:")]
    assert len(running) == 80
    assert not any(SEEN[c.key()]["sharpy"] == SEEN[c.key()]["python"] for c in running)
    interim = [c for c in past if "interim-no-module-below" in {cl.id for cl, _ in judge(c).fired}]
    assert len(interim) == 24 and all(predict(judge(c)) == "refused:SPY0200" for c in interim)
    assert sum(c.frames[0].kind == "class" for c in past) == 48
    # Regions (42). Design B: a binder never writes, so a read after one is today's read. What moves
    # is the interim refusal: 39 reads after a block declaration or a statement binder under a module
    # variable bound below the function, refused today (SPY0200), read the module's (13 regions, 3
    # each); and 3 reads after a comprehension's walrus where nothing visible binds the name, which
    # `comp-walrus-needs-let` refuses beside today's SPY0200 (a bare `:=` never makes a name).
    regions = [c for c in reads if _region(c) and c not in declared]
    assert len(regions) == 42
    assert all(SEEN[c.key()]["sharpy"] == "refused:SPY0200" for c in regions)
    assert not any("binder-writes" in fired(c) for c in regions)
    walrus = [c for c in regions if "comp-walrus-needs-let" in fired(c)]
    assert len(walrus) == 3 and all(_region(c) == "comp-walrus" and c.module == "none" for c in walrus)
    assert all(predict(judge(c, stage="ruled")) == "refused:*|SPY0200" for c in walrus)
    module_reads = [c for c in regions if c not in walrus]
    assert Counter(_region(c) for c in module_reads) == {
        r: 3 for r in (*binding.BLOCK_FORMS, *binding.STATEMENT_BINDERS)
    }
    assert all(c.module == "var_after" and predict(judge(c, stage="ruled")).startswith("runs:") for c in module_reads)
    # Declared reads (slice 6): 46. 33 refused today by the interim rule now refused by the
    # declaration's own SPY0623; 13 `global x` reads run and read the module, as python does (one per
    # region: with design B no binder writes the module's variable under the declaration).
    assert len(declared) == 46
    ran = [c for c in declared if predict(judge(c, stage="ruled")).startswith("runs:")]
    assert sum(predict(judge(c, stage="ruled")) == SEEN[c.key()]["python"] for c in ran) == 13 == len(ran)
    assert sum(predict(judge(c, stage="ruled")) == "refused:SPY0623" for c in declared) == 33
    other = [c for c in reads if c not in above + declared + past + regions]
    assert other == []  # ruling 2's plain reads (86) went with it
    assert len(reads) == 275 + 128 + 42 + 46


# ---- The cache against the compiler under test ----------------------------------------------
LIVE_EVERY = 100  # one config in a hundred, across the sorted keys: every chain and every use is in it


@pytest.mark.semantic_live
def test_the_cache_is_what_this_compiler_does():
    """The other tests read the cache. This one keeps it honest where a compiler is built (CI builds
    one): a sample is measured again, and a difference means the cache is stale, so
    `python3 -m build_tools.semantic_model.measure --fresh` and judge what moved."""
    from concurrent.futures import ThreadPoolExecutor

    from build_tools.semantic_model.measure import measure_sharpy_stable as measure_sharpy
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
    for r in sorted(binding.REGIONS):
        if not any(_region(c) == r for c in sample):
            sample.append(
                next(c for c in ordered if _region(c) == r)
            )  # and of every region
    need_a_compiler()
    assert {c.use for c in sample} == {c.use for c in ALL}
    assert {_region(c) for c in sample} >= set(binding.REGIONS)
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
    # the shapes the frame grammar leaves out rest on a measured refusal: the premise, measured again
    excluded = {key: measure_sharpy(program) for key, program in EXCLUDED.items()}
    assert excluded == CACHE["excluded"]


def test_the_cache_is_extended_only_by_the_same_compiler(tmp_path, monkeypatch):
    """The cache has one `compiler_sha`; `measure` adds an observation only where the compiler's inputs
    in the working tree (sharpyc's build, uncommitted edits included) are unchanged since it, at
    another HEAD or the same one, and otherwise refuses and measures nothing. The control: the newest
    commit that touched the compiler differs from its parent."""
    import json
    import subprocess

    from build_tools.semantic_model import measure

    assert measure.compiler_changed("HEAD", "HEAD") == []
    last = subprocess.run(["git", "log", "-1", "--format=%H", "--", "src/Sharpy.Compiler"], capture_output=True,
                          text=True, check=True, cwd=binding.__file__.rsplit('/build_tools/', 1)[0]).stdout.strip()  # fmt: skip
    assert any(p.startswith("src/Sharpy.Compiler/") for p in measure.compiler_changed(last + "^", last))
    assert measure.compiler_changed("0" * 40) == list(measure.COMPILER_INPUTS)  # an unknown sha
    # with no head, against the working tree sharpyc is built from: an uncommitted edit and a new file
    # count, a file outside the compiler's inputs does not (a repository of its own, so the shared tree
    # is never touched)
    repo = tmp_path / "repo"
    (repo / "src/Sharpy.Compiler").mkdir(parents=True)
    (repo / "src/Sharpy.Compiler/A.cs").write_text("class A {}\n")
    (repo / "notes.md").write_text("n\n")
    git = lambda *a: subprocess.run(["git", "-c", "commit.gpgsign=false", "-c", "user.name=t", "-c",  # noqa: E731
                                     "user.email=t@t", *a], cwd=repo, check=True, capture_output=True, text=True)
    git("init", "-q")
    git("add", ".")
    git("commit", "-q", "-m", "c")
    sha = git("rev-parse", "HEAD").stdout.strip()
    assert measure.compiler_changed(sha, repo=repo) == []
    (repo / "notes.md").write_text("m\n")
    assert measure.compiler_changed(sha, repo=repo) == []
    (repo / "src/Sharpy.Compiler/A.cs").write_text("class A { }\n")
    (repo / "src/Sharpy.Compiler/B.cs").write_text("class B {}\n")
    assert measure.compiler_changed(sha, repo=repo) == ["src/Sharpy.Compiler/A.cs", "src/Sharpy.Compiler/B.cs"]
    assert measure.compiler_changed(sha, "HEAD", repo=repo) == []  # between commits, the edits do not count
    assert measure.compiler_changed("0" * 40, repo=repo) == list(measure.COMPILER_INPUTS)
    # main compares the cache's sha with the working tree, at another HEAD and at the same one
    out = tmp_path / "cache.json"
    head = subprocess.run(["git", "rev-parse", "HEAD"], capture_output=True, text=True, check=True).stdout.strip()
    asked = []
    monkeypatch.setattr(measure, "compiler_changed", lambda *a, **k: asked.append(a) or ["src/Sharpy.Compiler/X.cs"])
    monkeypatch.setattr(measure, "measure_sharpy_stable", lambda p: pytest.fail("measured"))
    for recorded in ("old", head):
        out.write_text(json.dumps({"observations": {"k": {}}, "compiler_sha": recorded}))
        assert measure.main(["--out", str(out)]) == 2
        assert json.loads(out.read_text())["compiler_sha"] == recorded
    assert asked == [("old",), (head,)]


@pytest.mark.parametrize("tool", ["binding", "members", "flow", "types", "calls"])
def test_no_tool_measures_with_another_compiler_or_python(tool, tmp_path, monkeypatch, capsys):
    """A cache names one commit and one python. Each tool refuses, `--fresh` or not, a sharpyc that names
    another commit's sources or none and a python of another minor than the oracle's, and it does not relabel
    the entries of another patch release. A tree of other sources than the cache's is refused before that. It
    refuses before it measures or writes; with the right tools it goes on to measure (the control)."""
    import json

    from build_tools.semantic_model import measure, measure_members, measure_pieces

    repo = Path(measure.__file__).resolve().parents[2]
    oracle = (repo / ".python-version").read_text(encoding="utf-8").split()[0]
    out, sharpyc, python = tmp_path / "cache.json", tmp_path / "sharpyc", tmp_path / "python"
    # the tree is clean and is the cache's compiler
    monkeypatch.setattr(measure, "compiler_changed", lambda sha: ["src/X.cs"] if sha == "0000000" else [])
    monkeypatch.setattr(measure, "sharpyc_path", lambda: sharpyc)
    monkeypatch.setattr(measure, "measure_sharpy_stable", lambda p: pytest.fail("measured"))
    monkeypatch.setattr(measure_members, "one", lambda *a: pytest.fail("measured"))
    monkeypatch.setattr(measure_pieces, "Servers", lambda n: pytest.fail("measured"))
    monkeypatch.setattr(measure_pieces, "cache_path", lambda name: out)
    main, argv = {
        "binding": (measure.main, ["--out", str(out)]),
        "members": (measure_members.main, ["--out", str(out)]),
    }.get(tool, (measure_pieces.main, [tool]))
    kept = {"k": {"sharpy": "runs:"}}
    if tool in measure_pieces.PIECES:  # an entry of a program that is still generated
        module = measure_pieces.piece(tool)
        shape = next(iter(module.shapes()))
        kept = {shape.key(): {"sharpy": "runs:", "of": measure_pieces.digest(module, shape)}}
    before = json.dumps({"observations": kept, "compiler_sha": "c24da1c8", "python": f"{oracle}.1"})
    out.write_text(before, encoding="utf-8")

    def run(stamp: str, version: str, *flags: str) -> int:
        for path, text in ((sharpyc, f"sharpyc 0.1.0{stamp}"), (python, f"Python {version}")):
            path.write_text(f"#!/bin/sh\necho {text}\n", encoding="utf-8")
            path.chmod(0o755)
        return main([*argv, "--python", str(python), *flags])

    def refuses(stamp: str, version: str, why: str, *flags: str) -> None:
        assert run(stamp, version, *flags) == 2
        assert why in capsys.readouterr().out
        assert out.read_text(encoding="utf-8") == before

    for flags in ([], ["--fresh"]):
        refuses("+0000000", f"{oracle}.1", "built from 0000000", *flags)
        refuses("", f"{oracle}.1", "it names no commit", *flags)
        if tool != "types":
            refuses("+c24da1c8", "3.12.0", "python is 3.12.0, and the oracle is", *flags)
        with pytest.raises(pytest.fail.Exception, match="measured"):  # the types piece asks python nothing
            run("+c24da1c8", "3.12.0" if tool == "types" else f"{oracle}.1", *flags)
    if tool != "types":
        refuses("+c24da1c8", f"{oracle}.99", f"this is {oracle}.99")
    # a tree with an edit that is not committed
    monkeypatch.setattr(measure, "compiler_changed", lambda sha: ["src/X.cs"])
    refuses("+c24da1c8", f"{oracle}.1", "measure everything with --fresh")
    refuses("+c24da1c8", f"{oracle}.1", "commit them first", "--fresh")


def test_a_host_failure_says_what_the_compiler_said(tmp_path, monkeypatch):
    """SPY0902 is a catch-all, so the error that stops a measurement shows the compiler's own line."""
    from build_tools.ruling_evidence import EvidenceError
    from build_tools.semantic_model import measure, measure_pieces

    fake = tmp_path / "sharpyc"
    fake.write_text("#!/bin/sh\necho 'error[SPY0902]: No space left on device'\nexit 1\n", encoding="utf-8")
    fake.chmod(0o755)
    monkeypatch.setattr(measure, "sharpyc_path", lambda: fake)
    monkeypatch.setattr(measure.time, "sleep", lambda s: None)
    with pytest.raises(EvidenceError, match="No space left on device"):
        measure_pieces.observe("program")


def test_what_the_host_failed_to_measure_is_measured_by_the_next_run(tmp_path, monkeypatch, capsys):
    """An `unmeasured:` entry is no observation: the tool says so and fails, and the next run asks again."""
    import json

    from build_tools.ruling_evidence import EvidenceError
    from build_tools.semantic_model import measure, measure_members

    for tool, every in ((measure, "configs"), (measure_members, "shapes")):
        shape, out, asked = next(iter(getattr(tool, every)())), tmp_path / f"{every}.json", []

        def sharpyc(program: str, **_) -> tuple:
            asked.append(program)
            if len(asked) == 1:
                raise EvidenceError("the host failed 3 times")
            return 0, measure.RUN_BANNER + "\n", ""

        monkeypatch.setattr(tool, every, lambda: iter([shape]))
        monkeypatch.setattr(tool, "opening", lambda *a: {"compiler_sha": "x", "python": "y"})
        monkeypatch.setattr(tool, "EXCLUDED", {}, raising=False)
        monkeypatch.setattr(tool, "run_sharpyc", sharpyc)
        monkeypatch.setattr(tool, "measure_python", lambda *a: "runs:")
        argv = ["--out", str(out)]
        assert tool.main(argv) == 1 and "1 could not be measured" in capsys.readouterr().out
        cache = json.loads(out.read_text())
        cache["observations"][shape.key()].update(csharp="runs:", codes="SPY0913")
        out.write_text(json.dumps(cache))
        assert tool.main(argv) == 0 and len(asked) == 2
        seen = json.loads(out.read_text())["observations"][shape.key()]  # what another run measured is kept
        assert seen == {"sharpy": "runs:", "python": seen["python"], **({"csharp": "runs:"} if tool is measure else {})}
        assert tool.main(argv) == 0 and len(asked) == 2  # the control: what is measured is not asked again


def test_what_was_measured_before_a_failure_is_kept(tmp_path):
    import json
    import threading

    from build_tools.ruling_evidence import EvidenceError
    from build_tools.semantic_model import measure

    def one(n: int):
        if n == 2:
            raise EvidenceError("the host failed 3 times")
        return str(n), {"sharpy": "runs:"}

    out = tmp_path / "cache.json"
    with pytest.raises(EvidenceError):
        measure.fill(out, {"observations": {}}, [0, 1, 2, 3], one, 1)
    assert set(json.loads(out.read_text())["observations"]) >= {"0", "1"}
    # the one that ends after a worker failed is kept too: 0 fails once 1 has started, and 1 ends after that
    started, failed = threading.Event(), threading.Event()

    def other(n: int):
        if n == 0:
            started.wait(10)
            failed.set()
            raise EvidenceError("the host failed 3 times")
        started.set()
        failed.wait(10)
        return str(n), {"sharpy": "runs:"}

    out.unlink()
    with pytest.raises(EvidenceError):
        measure.fill(out, {"observations": {}}, [0, 1], other, 2)
    assert set(json.loads(out.read_text())["observations"]) == {"1"}

    # the run is stopped while the work is still handed out: what ended is kept
    def stopped():
        yield 0
        kept.wait(10)
        raise KeyboardInterrupt

    kept = threading.Event()

    def quick(n: int):
        threading.Timer(0.2, kept.set).start()
        return str(n), {"sharpy": "runs:"}

    out.unlink()
    with pytest.raises(KeyboardInterrupt):
        measure.fill(out, {"observations": {}}, stopped(), quick, 1)
    assert set(json.loads(out.read_text())["observations"]) == {"0"}


def test_servers_that_are_not_entered_are_stopped(monkeypatch):
    """One does not start, or the wait for them is interrupted: `with` calls no `__exit__` then."""
    from build_tools.semantic_model import measure_pieces

    started: list = []
    most = 0

    class Server:
        def __init__(self, *args, **kwargs):
            if len(started) == most:
                raise OSError("no more processes")
            started.append(self)
            self.did: list = []

        def terminate(self):
            self.did.append("terminate")

        def wait(self):
            self.did.append("wait")

    monkeypatch.setattr(measure_pieces.evidence, "sharpyc_path", lambda: "sharpyc")
    monkeypatch.setattr(measure_pieces.subprocess, "Popen", Server)

    def interrupt(seconds):
        raise KeyboardInterrupt

    monkeypatch.setattr(measure_pieces.time, "sleep", interrupt)
    for most, error in ((1, OSError), (2, KeyboardInterrupt)):
        started.clear()
        with pytest.raises(error):
            with measure_pieces.Servers(2):
                pytest.fail("entered")
        assert [s.did for s in started] == [["terminate", "wait"]] * most


def test_what_global_and_nonlocal_are_for_today():
    """docs/design/semantic-model.md, "What `global` and `nonlocal` are for today": reads reach out
    bare; a bare store to an outer name is refused (python makes a new local, so neither writes
    through); the declaration is how a function writes the outer binding."""
    C, F, NONE = binding.Config, binding.Frame, binding.NONE
    cases = [
        (C("var", (F("def"),), "read"), "read-module", "runs:r 10\nmod 10\n"),
        (
            C(NONE, (F("def", "var"), F("def")), "read"),
            "read-enclosing",
            "runs:r 20\nf0 20\n",
        ),
        (C("var", (F("def"),), "store"), "crossing", "refused:SPY0621"),
        (C("var", (F("def"),), "global"), "declaration-writes", "runs:site 1\nmod 1\n"),
        (
            C(NONE, (F("def", "var"), F("def")), "nonlocal"),
            "declaration-writes",
            "runs:site 1\nf0 1\n",
        ),
        (
            C(NONE, (F("def", "var"), F("def", declared="nonlocal")), "read"),
            "declaration-reads",
            "runs:r 20\nf0 20\n",
        ),
    ]
    for c, claim, seen in cases:
        j = judge(c)
        assert [cl.id for cl, _ in j.fired] == [claim]
        assert SEEN[c.key()]["sharpy"] == seen == predict(j)
    store = cases[2][0]
    assert (
        SEEN[store.key()]["python"] == "runs:site 1\nmod 10\n"
    )  # a new local: no write-through


def test_a_module_let_is_a_module_const():
    """The owner, 2026-12-11 ("give const its usual meaning"): a module `let` is assign-once and read
    bare like a `const`. Each shape under one gives what its module-`const` twin gives, in the compiler
    (the cache), and in the model at both stages under every variant: the two rows differ in no
    property (the initializer, constant or not, is not in the model)."""
    lets = [c for c in ALL if c.module == "let"]
    # 1,935 and open item 21's five binders over a module `let` (each beside its `const` twin)
    assert len(lets) == 1940 and len(lets) == sum(c.module == "const" for c in ALL)
    twin = lambda c: replace(c, module="const")  # noqa: E731
    assert all(SEEN[c.key()]["sharpy"] == SEEN[twin(c).key()]["sharpy"] for c in lets)
    assert binding.BINDING_KINDS["module_let"] == binding.BINDING_KINDS["const"]
    for name, variant in VARIANTS.items():
        model = apply(variant)
        for c in lets:
            for stage in ("today", "ruled"):
                a, b = (judge(x, stage=stage, model=model) for x in (c, twin(c)))
                assert (a.verdicts, predict(a)) == (b.verdicts, predict(b)), (name, stage, c.key())


# ---- Open item 21 (2026-12-13): the rulings no shape decided before -------------------------------
def _family(c) -> str:
    f = c.frames[-1]
    if len(c.frames) == 2:
        return "binder in a nested def"
    if f.at == binding.BINDER_BODY and f.region in binding.BINDERS:
        return "store in a binder's body"
    if f.at:
        return f"walrus header, {c.use}"
    return "binder over its own let" if f.binding == "let" else f"binder over a module {c.module}"


def test_open_item_21_the_family_is_appended_and_derived():
    """95 shapes, appended to the enumeration (no earlier key moves), each with one derived answer at
    both stages: no clash and no gap."""
    reach = list(binding.reach_configs())
    assert [c.key() for c in ALL[-len(reach):]] == [c.key() for c in reach] and len(REACH) == 95
    assert Counter(_family(c) for c in reach) == {
        "binder in a nested def": 20, "binder over its own let": 5, "binder over a module const": 5,
        "binder over a module let": 5, "store in a binder's body": 14, "walrus header, read": 40,
        "walrus header, store": 6,
    }  # fmt: skip
    assert len(binding.WALRUS_SITES) == 40
    for c in reach:
        for stage in ("today", "ruled"):
            assert judge(c, stage=stage).status == "derived", (c.key(), stage)
    # every variant derives each of them too, but a variant that already has two answers for an earlier
    # shape (the exploratory leaks: a read past a construct that may not have run)
    for name, variant in VARIANTS.items():
        model = apply(variant)

        def clash(shapes):
            return any(judge(c, stage=s, model=model).status != "derived" for c in shapes for s in ("today", "ruled"))

        if clash(reach):
            assert name in ("blocks-leak", "comprehensions-leak") and clash(CORE), name
    # without Stage 2 a walrus header is today's bare walrus (no `(let x := e)` without its codemod)
    s2 = apply(VARIANTS["stage2-not-landed"])
    headers = [c for c in reach if c.frames[-1].region in binding.WALRUS_HEADERS]
    assert len(headers) == 46 and all(predict(judge(c, stage="ruled", model=s2)) == predict(judge(c)) for c in headers)


# The constructs of `KeywordBindingCells.HeaderHosts` (the compiler's matrix, held to the tree's nodes there)
# and the region of each. `and`, `or` and a plain statement are shapes of this model only.
HEADER_REGIONS = {
    "if": "if-walrus", "elif": "elif-walrus", "while": "while-walrus", "for": "for-walrus", "with": "with-walrus",
    "match": "match-walrus", "case-guard": "guard-walrus", "match-expression": "match-expression-walrus",
    "match-expression-guard": "match-expression-guard-walrus", "except-filter": "except-walrus",
    "comprehension": "list-walrus", "set-comprehension": "set-walrus", "dict-comprehension": "dict-walrus",
    "dict-spread-comprehension": "dict-spread-walrus", "generator": "generator-walrus", "lambda": "lambda-walrus",
}  # fmt: skip


def test_the_walrus_headers_are_the_compilers_matrix():
    cells = (Path(binding.__file__).parents[2] / "src/Sharpy.Compiler.Tests/Integration/KeywordBindingCells.cs").read_text()
    hosts = cells.split("> HeaderHosts = ", 1)[1].split("};", 1)[0]
    assert set(re.findall(r'\] = "([\w-]+)"', hosts)) == set(HEADER_REGIONS)
    assert set(HEADER_REGIONS.values()) | {"and-walrus", "or-walrus", "stmt-walrus", "stmt-walrus-var"} == set(
        binding.WALRUS_HEADERS)


@pytest.mark.semantic_live
@pytest.mark.parametrize("keyword", ["let", "var"])
def test_the_keyword_walrus_shapes_are_what_the_compiler_does(keyword):
    """The cache spells each walrus header bare, which is its program today. Spelled with the keyword it is what the
    model says as ruled (#1974 step 5, landed); a store in the construct is the one place the two keywords differ."""
    from concurrent.futures import ThreadPoolExecutor

    from build_tools.semantic_model.measure import measure_sharpy_stable
    from build_tools.semantic_model.render import render

    shapes = [c for c in binding.reach_configs() if c.frames[-1].region in binding.WALRUS_HEADERS]
    # a region's row is `let`'s (rebindable false as ruled), but for `stmt-walrus-var`
    shapes = [c for c in shapes if c.use == "read" or (c.frames[-1].region == "stmt-walrus-var") == (keyword == "var")]
    with ThreadPoolExecutor(4) as pool:
        seen = list(pool.map(
            lambda c: measure_sharpy_stable(render(c).replace("(x := ", f"({keyword} x := ")), shapes))
    # A bare store after the construct, where the name has ended, declares a new one until Stage 2 refuses it
    stage2 = {"refused:*": "runs:site 1\n"}
    want = [stage2.get(w, w) if c.frames[-1].at == "after" and c.use == "store" else w
            for c in shapes for w in [predict(judge(c, stage="ruled"))]]
    wrong = [(c.key(), o, w) for c, o, w in zip(shapes, seen, want) if o != w]
    assert len(shapes) == (45 if keyword == "let" else 41) and wrong == []


def test_open_item_21_today_is_the_compiler():
    """Measured with sharpyc (cache): the model's `today` is the compiler on 93 of 95. The other two are
    a store to a `with` target in its body, which crashes the compiler (#2858: SPY0908, C#'s CS1656 on the
    lowered `using` variable); the model says the refusal it would be (with-as.rebindable today)."""
    reach = list(binding.reach_configs())
    off = [c for c in reach if predict(judge(c)) != SEEN[c.key()]["sharpy"]]
    assert {c.key() for c in off} == {
        "store @ module:none/def<with-as~body>",
        "store @ module:none/def<with-as~body>:var",
    }
    assert all(SEEN[c.key()]["sharpy"] == "crashes:SPY0908" and predict(judge(c)) == "refused:SPY0908" for c in off)


def test_open_item_21_each_ruling_decides_shapes():
    """Each ruling the bed stated and no shape decided now moves shapes: its counter-variant, judged as
    ruled over every shape, moves only this family's. B's exception dropped (a walrus onto a
    comprehension's target writes it): 2; binder targets var-like (a store to a `with` target): 2; a
    keyword walrus's name in its construct (`if`, `elif`, `and`, `or`, `while`): 7, two reads after an
    `if` and a `while` that would run (r 50), three after an `elif`, `and` and `or` that would be
    SPY0600, and two stores after them that would be SPY0225 (the name a `let` still in scope). The
    three claims added decide shapes of the family only."""
    moved = {}
    for name in ("comp-target-exception-kept", "binders-not-landed", "walrus-scope-enclosing-block"):
        cmp = compare(VARIANTS[name], "ruled", ALL)
        moved[name] = {a.config.key() for pairs in cmp.classes.values() for _, a in pairs}
        assert moved[name] <= REACH, name
    assert {k: len(v) for k, v in moved.items()} == {
        "comp-target-exception-kept": 2, "binders-not-landed": 2, "walrus-scope-enclosing-block": 7,
    }  # fmt: skip
    walrus = compare(VARIANTS["walrus-scope-enclosing-block"], "ruled", ALL)
    assert Counter(k[0] for k, v in walrus.classes.items() for _ in v) == {"refuse->run": 2, "refuse->other": 5}
    decides = {}
    for cid in ("binder-body-store", "walrus-name-unassigned", "walrus-name-store"):
        off = apply(Variant("off", "", disable=(cid,)))
        for stage in ("today", "ruled"):
            keys = {c.key() for c in ALL if predict(judge(c, stage=stage, model=off)) != predict(judge(c, stage=stage))}
            assert keys <= REACH, (cid, stage)
            decides[(cid, stage)] = len(keys)
    assert decides == {
        ("binder-body-store", "today"): 7, ("binder-body-store", "ruled"): 13,
        ("walrus-name-unassigned", "today"): 5, ("walrus-name-unassigned", "ruled"): 2,
        ("walrus-name-store", "today"): 0, ("walrus-name-store", "ruled"): 4,
    }  # fmt: skip


def test_open_item_21_against_python_and_csharp():
    """What python (CPython 3.15) and the C# twins say of the family. Today 25 running shapes print
    something other than python, each in its named class (test_a_program_that_runs_prints_what_python_prints).
    As ruled 32 do: those 24 reads (a binder is fresh, in a nested def as anywhere; the 4 over a module
    `let` run as their `const` twins once ruled), the 6 body stores, and the 2 walruses onto a
    comprehension's target, which run where python refuses (SyntaxError). Moving from today to ruled:
    15 (the 2 stores to a `with` target, which run; 10 that run refused, 3 to another refusal). C#: 35 twins (the reads; a
    walrus header and a bare store have none). Of the 30 outside a module `let`, 5 agree, 21 are Sharpy's
    and C#'s where python differs, and 4 differ all three ways: a statement binder over its own `let`,
    which C# refuses (CS0136) where Sharpy shadows and python rebinds."""
    reach = list(binding.reach_configs())
    moved = [c for c in reach if predict(judge(c)) != predict(judge(c, stage="ruled"))]
    kinds = Counter((predict(judge(c)).split(":")[0], predict(judge(c, stage="ruled")).split(":")[0]) for c in moved)
    assert kinds == {("refused", "runs"): 2, ("runs", "refused"): 10, ("refused", "refused"): 3}
    left = [c for c in reach if (r := predict(judge(c, stage="ruled"))).startswith("runs:") and r != SEEN[c.key()]["python"]]
    assert Counter(c.use for c in left) == {"read": 24, "store": 4, "walrus": 4}
    assert all(SEEN[c.key()]["python"] == "refused:SyntaxError" for c in left if c.frames[-1].region == "comp-target")
    reads = [c for c in left if c.use == "read"]
    assert all(any(p(c) for p in PYTHON_DIFFERS.values()) for c in reads if c.module != "let")
    from build_tools.semantic_model import csharp

    twins = csharp.twins(reach)
    assert len(twins) == 35 and {c.key() for c in reach if "csharp" in SEEN[c.key()]} == {c.key() for c in twins}
    lets = [c for c in twins if c.frames[-1].binding == "let" and c.frames[-1].region != "comp-target"]
    assert len(lets) == 4 and all(SEEN[c.key()]["csharp"] == "refused:CS0136" for c in lets)
    for stage in ("today", "ruled"):
        got = {k: len(v) for k, v in csharp.classes([c for c in reach if c.module != "let"], SEEN, stage).items()}
        assert got == {csharp.AGREE: 5, csharp.WITH_CS: 21, csharp.WITH_PY: 0, csharp.ALONE: 0, csharp.APART: 4}
