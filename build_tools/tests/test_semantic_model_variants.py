"""The experiment bed's gate (docs/design/semantic-model.md, "Experiment bed").

A variant's verdicts are derived, never measured, so these tests check the bed itself: a variant
applies without touching the baseline, the control changes nothing, the sweep covers every boolean
of both tables, and one variant's result is pinned against shapes read by hand.
"""

from __future__ import annotations

import copy

import pytest

from build_tools.semantic_model import binding
from build_tools.semantic_model.binding import STAGES, configs, judge
from build_tools.semantic_model.experiment import (
    DERIVED_NOTE,
    compare,
    flips,
    report,
)
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.render import predict
from build_tools.semantic_model.variants import VARIANTS, Variant, apply

ALL = list(configs())
SEEN = load()["observations"]


def _keys(cmp, kind):
    return {
        after.config.key()
        for k, pairs in cmp.classes.items()
        if k[0] == kind
        for _, after in pairs
    }


@pytest.mark.parametrize("stage", list(STAGES))
@pytest.mark.parametrize("name", sorted(VARIANTS))
def test_every_variant_applies_and_reports(name, stage):
    cmp = compare(VARIANTS[name], stage, ALL)
    text = report(cmp, SEEN, examples=1)
    assert cmp.shapes == len(ALL)
    assert DERIVED_NOTE in text


@pytest.mark.parametrize("stage", list(STAGES))
def test_the_baseline_changes_nothing(stage):
    cmp = compare(VARIANTS["baseline"], stage, ALL)
    assert (cmp.changed, cmp.derivation_only) == (0, 0)


def test_applying_a_variant_leaves_the_baseline_unchanged():
    tables = copy.deepcopy(
        (binding.SCOPE_KINDS, binding.BINDING_KINDS, binding.ORDERS, binding.REGIONS)
    )
    claims, resolutions = list(binding.CLAIMS), list(binding.RESOLUTIONS)
    before = {
        (c.key(), s): (judge(c, stage=s).status, judge(c, stage=s).verdicts)
        for c in ALL
        for s in STAGES
    }
    for variant in list(VARIANTS.values()) + list(flips()):
        compare(variant, "today", ALL[::7])
    assert (
        binding.SCOPE_KINDS,
        binding.BINDING_KINDS,
        binding.ORDERS,
        binding.REGIONS,
    ) == tables
    assert (binding.CLAIMS, binding.RESOLUTIONS) == (claims, resolutions)
    assert (
        binding.BASE.scopes is binding.SCOPE_KINDS
        and binding.BASE.bindings is binding.BINDING_KINDS
        and binding.BASE.orders is binding.ORDERS
        and binding.BASE.regions is binding.REGIONS
    )
    after = {
        (c.key(), s): (judge(c, stage=s).status, judge(c, stage=s).verdicts)
        for c in ALL
        for s in STAGES
    }
    assert after == before


def test_a_variant_names_only_what_exists():
    for bad in (
        Variant("x", "?", scopes={"lambda": {"statement": True}}),
        Variant("x", "?", bindings={"let": {"rebindable": {"tomorrow": False}}}),
        Variant("x", "?", orders={"below": {"reachable": True}}),
        Variant("x", "?", regions={"for-target": {"hides": False}}),
        Variant("x", "?", disable=("no-such-claim",)),
        Variant("x", "?", drop=("new-local < nothing",)),
    ):
        with pytest.raises(KeyError):
            apply(bad)


def test_the_sweep_flips_every_boolean_of_the_tables():
    cells = set()
    for table, rows in (
        ("SCOPE_KINDS", binding.SCOPE_KINDS),
        ("BINDING_KINDS", binding.BINDING_KINDS),
        ("ORDERS", binding.ORDERS),
        ("REGIONS", binding.REGIONS),
    ):
        for kind, row in rows.items():
            for prop, value in row.items():
                if isinstance(value, bool):
                    cells.add(f"{table}.{kind}.{prop}={not value}")
                elif isinstance(value, dict):
                    cells |= {
                        f"{table}.{kind}.{prop}@{s}={not value[s]}" for s in STAGES
                    }
    names = [v.name for v in flips()]
    assert sorted(names) == sorted(cells)
    assert any(name.startswith("SCOPE_KINDS.") for name in names)
    assert any(name.startswith("ORDERS.") for name in names)
    assert any(
        "@ruled" in name for name in names
    )  # a per-stage cell is one flip per stage


def test_the_pending_rulings_are_exactly_their_table_cells():
    """`pending-rulings-landed` (the baseline judged at ruled) moves the same shapes that
    test_what_the_pending_rulings_change_is_counted counts by prediction. The 975 stores are
    exactly #1974's cell (let.rebindable); no parameter cell is pending since the owner's ruling of
    2026-12-11; the reads are #2425's two sentences."""
    landed = compare(VARIANTS["pending-rulings-landed"], "today", ALL)
    let = compare(VARIANTS["let-immutable-now"], "today", ALL)
    keys = lambda cmp: {
        a.config.key() for pairs in cmp.classes.values() for _, a in pairs
    }  # noqa: E731
    by_prediction = {
        c.key() for c in ALL if predict(judge(c)) != predict(judge(c, stage="ruled"))
    }
    assert keys(landed) == by_prediction
    stores = {k for k in keys(landed) if not k.startswith("read @")}
    # Ruling 2's cell (BINDING_KINDS.var.bare at ruled): what it moves is what module-reads-bare
    # (the cell kept true) tells apart from the model as ruled.
    bare = keys(compare(VARIANTS["module-reads-bare"], "ruled", ALL))
    assert keys(let) == stores - bare and len(keys(let)) == 975 and not keys(let) & bare
    assert len(stores & bare) == 296
    # A read's pending change is a sentence or ruling 2's cell: #2425's R-KX lands and its interim
    # refusal retires, the binders ruling lands. Every read that moves is one of theirs.
    staged = {
        "read-above-own-binding",
        "interim-no-module-below",
        "binder-reuses-local",
        "read-past-later-enclosing-binding",
    }
    for key in keys(landed) - stores - bare:
        c = next(c for c in ALL if c.key() == key)
        fired = {cl.id for s in STAGES for cl, _ in judge(c, stage=s).fired}
        assert fired & staged, key


def test_class_is_not_closed_meets_nonlocal_not_nested():
    """Read by hand: once methods see class-body names, `nonlocal x` directly in a method (or in a
    block of it) over a mutable class-body name finds it as the nearest enclosing binding, so
    declaration-writes runs it, while nonlocal-not-nested refuses a `nonlocal` in a method that is
    not nested in a function. 5 module bindings x {field, static} x {the method, a block of each
    of the 9 forms in it} = 100 clashing shapes (20 with the `if` body alone). A `const` member is not one: declaration-writes needs a declarable name.
    Below a nested def the declaration is nested, so the same store runs (10 shapes: python refuses
    every one, since python's `nonlocal` never reaches a class body). The member claim fires in no
    shape: with the class open, its names are enclosing bindings, not members."""
    cmp = compare(VARIANTS["class-is-not-closed"], "today", ALL)
    expected = {
        f"nonlocal @ module:{m}/class:{b}/{tail}"
        for m in binding.MODULE_BINDINGS
        for b in ("field", "static")
        for tail in ["def", "def/block"]
        + [f"def/block[{f}]" for f in list(binding.BLOCK_FORMS)[1:]]
    }
    assert len(expected) == 100
    assert _keys(cmp, "new clash") == expected
    assert {k[1:] for k in cmp.classes if k[0] == "new clash"} == {
        (
            "declaration-writes -> run, writes frame 0",
            "nonlocal-not-nested -> refuse SPY0623",
        )
    }
    runs = [
        after
        for k, pairs in cmp.classes.items()
        if k[0] == "refuse->run"
        for _, after in pairs
        if after.config.use != "read"
    ]
    assert {a.config.key() for a in runs} == {
        f"nonlocal @ module:{m}/class:{b}/def/def"
        for m in binding.MODULE_BINDINGS
        for b in ("field", "static")
    }
    assert all(SEEN[a.config.key()]["python"] == "refused:SyntaxError" for a in runs)
    model = apply(VARIANTS["class-is-not-closed"])
    assert not any(
        cl.id == "member-not-bare" for c in ALL for cl, _ in judge(c, model=model).fired
    )


def test_class_is_not_closed_reads_the_member_python_never_reads():
    """The reads the variant changes (the bed's "class-body names in methods, for reads"): a bare
    read in a method, or below it, of a name the class body binds as a field, static or const
    (above the method, or a static or const below it: slice 5, where `class.ordered` is false, so
    the member is seen throughout). Each of the 225 now reads the class body by read-enclosing: 90
    that read-unbound or the interim refused (no binding the method can see), 135 that read the
    module. Python never reads a
    class body from a method, so no changed read prints what python prints: it reads the module
    (or the outer function), or raises NameError."""
    cmp = compare(VARIANTS["class-is-not-closed"], "today", ALL)
    reads = {
        k: pairs for k, pairs in cmp.classes.items() if pairs[0][1].config.use == "read"
    }
    assert all(all(p[1].config.use == "read" for p in v) for v in reads.values())
    by = {k: len(v) for k, v in reads.items()}
    assert by == {
        (
            "refuse->run",
            "baseline: refuse SPY0200 by read-unbound",
            "variant: run, reads frame 0 call by read-enclosing",
        ): 60,
        (
            "refuse->run",
            "baseline: refuse SPY0200 by interim-no-module-below",
            "variant: run, reads frame 0 call by read-enclosing",
        ): 30,
        (
            "run->other",
            "baseline: run, reads module by read-module",
            "variant: run, reads frame 0 call by read-enclosing",
        ): 135,
    }
    changed = [after for v in reads.values() for _, after in v]
    assert all(a.config.frames[0].kind == "class" for a in changed)
    assert not any(
        predict(a) == SEEN[a.config.key()]["python"]
        for a in changed
        if a.config.key() in SEEN
    )


def test_parameters_stay_reassignable():
    """The owner's ruling of 2026-12-11, "keep params reassignable": a parameter's cells are one
    value at every stage, so no stage moves a parameter shape. Its rejected option, R-GV's B3 as the
    2026-12-09 ruling read it (`parameters-let-like-now`), would refuse 1,403 shapes at either
    stage: 1,080 that run today (a store, augmented store or walrus over the function's own
    parameter, `nonlocal` over an enclosing one, and 28 reads under that `nonlocal`, slice 6) and 323 refused today with another code: 281
    bare stores from a nested function to an enclosing parameter (SPY0621 today, SPY0225 under
    it) and 42 `nonlocal`s that name their own parameter (SPY0623 today; SPY0225 added)."""
    param = binding.BINDING_KINDS["param"]
    assert (param["rebindable"], param["declarable"]) == (True, True)
    assert not any(k == "param" and s == "ruled" for k, _, s in binding.UNWRITTEN)
    rejected = VARIANTS["parameters-let-like-now"]
    for stage in STAGES:
        cmp = compare(rejected, stage, ALL)
        assert (cmp.changed, cmp.count("run->refuse"), cmp.count("refuse->other")) == (
            1403,
            1080,
            323,
        )
        for _, after in (p for pairs in cmp.classes.values() for p in pairs):
            assert after.verdicts[0][0] == "refuse"
            assert after.config.use in ("store", "aug", "walrus", "nonlocal", "read")
        reads = [a for _, a in (p for ps in cmp.classes.values() for p in ps) if a.config.use == "read"]
        assert len(reads) == 28 and all(a.config.frames[-1].declared == "nonlocal" or
                                        any(fr.declared == "nonlocal" for fr in a.config.frames) for a in reads)
        other = [p for k, ps in cmp.classes.items() if k[0] == "refuse->other" for p in ps]
        crossing = [a for b, a in other if "SPY0621" in b.verdicts[0][1]]
        own = [a for b, a in other if b.verdicts[0][1] == ("SPY0623",)]
        assert (len(crossing), len(own)) == (281, 42)
        assert all(a.config.use != "nonlocal" for a in crossing)
        assert all(a.config.use == "nonlocal" for a in own)
        assert all("SPY0225" in a.verdicts[0][1] for _, a in other)


# ---- the owner's footgun variants (2026-12-10): reads need a declaration, no shadowing ---------
MISMATCH = {
    c.key()
    for c in ALL
    if SEEN[c.key()]["sharpy"].startswith("runs:")
    and SEEN[c.key()]["sharpy"] != SEEN[c.key()]["python"]
}


def _refused(cmp):
    """The shapes that run in the baseline and are refused under the variant."""
    return [
        after
        for k, pairs in cmp.classes.items()
        if k[0] == "run->refuse"
        for _, after in pairs
    ]


def _lambda_reads_its_def(c) -> bool:
    """A lambda reads a variable of the def it sits in (through blocks at most): no `nonlocal` can
    name it (the def cannot declare its own binding) and the lambda cannot declare."""
    f = binding.facts(c)
    kind, frame = f.outer
    return (
        f.fn_kind == "lambda"
        and frame is not None
        and not any(c.frames[k].kind == "def" for k in range(frame + 1, f.fn))
    )


@pytest.mark.parametrize(
    "name, changed, refused, removed, impossible",
    [
        ("outer-reads-need-a-declaration", 918, 814, 339, 167),
        ("outer-reads-need-a-declaration-per-def", 960, 838, 339, 167),
        ("module-reads-need-a-declaration", 321, 217, 124, 0),
        ("module-reads-need-a-declaration-per-def", 355, 233, 124, 0),
    ],
)
def test_outer_reads_need_a_declaration(name, changed, refused, removed, impossible):
    """Derived, not measured. Every change is a read; none is a new clash or a new run. `removed`
    is how many of the running reads that print something other than python become refusals;
    the rest of `refused` printed python's output. `impossible`: of those, the lambda reads of a
    variable of their directly enclosing def, which no declaration can reach."""
    cmp = compare(VARIANTS[name], "today", ALL)
    out = _refused(cmp)
    kinds = {k[0] for k in cmp.classes}
    assert kinds == {"run->refuse", "refuse->other"}
    assert all(a.config.use == "read" for _, a in (p for ps in cmp.classes.values() for p in ps))
    assert (cmp.changed, len(out)) == (changed, refused)
    assert sum(a.config.key() in MISMATCH for a in out) == removed
    good = [a.config for a in out if a.config.key() not in MISMATCH]
    assert sum(_lambda_reads_its_def(c) for c in good) == impossible
    # a declaration on the right def keeps every other good read: shown for the impossible ones'
    # complement on one shape of each site (the full search is in the doc's run)
    model = apply(VARIANTS[name])
    covered = binding.Config("var", (binding.Frame("def", declared="global"), binding.Frame("lambda")), "read")
    assert predict(judge(covered, model=model)) == SEEN[covered.key()]["python"]


@pytest.mark.parametrize(
    "name, changed, refused, removed",
    [("no-shadowing", 2065, 1629, 359), ("no-shadowing-with-module", 5008, 3367, 530)],
)
def test_no_shadowing(name, changed, refused, removed):
    """Derived: a declaration may not reuse a visible variable's name (C#'s CS0136). A class member
    is never shadowed (a class body is closed), so a method's local hiding a field is allowed. With
    the module included, every one of the 530 running mismatches is refused."""
    cmp = compare(VARIANTS[name], "today", ALL)
    out = _refused(cmp)
    assert {k[0] for k in cmp.classes} == {"run->refuse", "refuse->other"}
    assert (cmp.changed, len(out)) == (changed, refused)
    assert sum(a.config.key() in MISMATCH for a in out) == removed
    assert not any(
        a.config.frames[0].kind == "class" and a.config.module == binding.NONE
        and all(fr.binding == binding.NONE for fr in a.config.frames[1:])
        for a in out
    )  # a member alone shadows nothing


def test_the_binders_ruling_and_its_options():
    """The owner's ruling of 2026-12-11, "`for var x` only, var-like by default", replaces S2: a
    bare binder target that reuses a visible local (of its function or an enclosing one, or a
    binder's target in scope) is refused; the module's names and class members do not count.
    Over the 174 reads after a binder: (1) today, (2) S2 extended to a `case` capture, (3) the
    ruling, and its what-if with the module's names. (3) left 24 reads that print the module's
    value where python prints the target's (a binder reusing a module name, which S2 refused) until
    ruling 2 of the same day made them unbound reads."""
    base = apply(VARIANTS["baseline"])
    binders = [c for c in ALL if any(fr.region and base.regions[fr.region]["target"] for fr in c.frames)
               and not any(fr.declared for fr in c.frames)]  # fmt: skip
    assert len(binders) == 174

    def tally(model, stage):
        out = [predict(judge(c, stage=stage, model=model)) for c in binders]
        runs = [(o, SEEN[c.key()]["python"]) for c, o in zip(binders, out) if o.startswith("runs:")]
        refused = sum(o.startswith("refused:") for o in out)
        return refused, sum(o == p for o, p in runs), sum(o != p for o, p in runs)

    assert tally(base, "today") == (48, 18, 108)
    # As the ruling was decided (before ruling 2): (3) left 24 module-name reuses running.
    assert tally(apply(VARIANTS["module-reads-bare"]), "ruled") == (144, 6, 24)
    # With ruling 2 (a module variable unseen without `global x`) those 24 and the 6 that printed
    # python's value are unbound reads: (3) and its what-if agree, and S2-to-case leaves 11.
    assert tally(apply(VARIANTS["s2-extended-to-case"]), "ruled") == (163, 11, 0)
    assert tally(base, "ruled") == (174, 0, 0)
    assert tally(apply(VARIANTS["binders-reuse-module-too"]), "ruled") == (174, 0, 0)
    # A comprehension walrus is no binder: the ruling never fires where it is the only region.
    walrus = [c for c in ALL if c.frames and c.frames[0].region == "comp-walrus"]
    assert walrus and not any(
        cl.id == "binder-reuses-local" for c in walrus for cl, _ in judge(c, stage="ruled").fired
    )
    # Point 1: a binder target is var-like once ruled; today's values were measured by hand.
    cells = {r: binding.REGIONS[r]["rebindable"] for r in binding.BINDERS + ("comp-walrus",)}
    assert cells == {
        "for-target": True,
        "except-as": True,
        "with-as": {"today": False, "ruled": True},
        "match-capture": True,
        "comp-target": False,
        "comp-walrus": {"today": True, "ruled": False},
    }


def test_ruling_2_what_ifs():
    """Ruling 2 of 2026-12-11, judged against its rejected and open forms at `ruled`.

    module-reads-bare (today's language): 683 shapes differ, 170 that run as ruled-without-it are
    refused by the ruling (131 of them run today, 92 printing python's output), 130 refused become
    new locals as in python. Each def declares its own (the owner leaned against it): 24 shapes, 16
    that run refused, every one printing python's output. The open write question from a def
    nested in one that declares `global x`: (a) is the baseline, (b) `nonlocal x` reaches the
    module's variable (1 shape; python: SyntaxError), (c) a bare store writes it (2 shapes;
    python: a new local, or UnboundLocalError for `x += 1`)."""
    bare = compare(VARIANTS["module-reads-bare"], "ruled", ALL)
    flip = [(b, a) for pairs in bare.classes.values() for b, a in pairs]
    assert bare.changed == 683
    refused = [b for b, a in flip if predict(a).startswith("runs:") and predict(b).startswith("refused:")]
    assert len(refused) == 170
    ran = [j for j in refused if SEEN[j.config.key()]["sharpy"].startswith("runs:")]
    assert len(ran) == 131
    assert sum(SEEN[j.config.key()]["sharpy"] == SEEN[j.config.key()]["python"] for j in ran) == 92
    new = [a for b, a in flip if predict(b).startswith("runs:") and predict(a).startswith("refused:")]
    assert len(new) == 130 and all(predict(b) == SEEN[a.config.key()]["python"]
                                   for b, a in flip if predict(b).startswith("runs:") and predict(a).startswith("refused:"))  # fmt: skip

    per_def = compare(VARIANTS["global-each-def-declares-its-own"], "ruled", ALL)
    assert (per_def.changed, per_def.count("run->refuse")) == (24, 16)
    assert all(SEEN[b.config.key()]["sharpy"] == SEEN[b.config.key()]["python"]
               for k, pairs in per_def.classes.items() if k[0] == "run->refuse" for b, _ in pairs)  # fmt: skip

    for name, changed in (("nonlocal-reaches-declared-global", 1), ("bare-store-writes-declared-global", 2)):
        cmp = compare(VARIANTS[name], "ruled", ALL)
        assert (cmp.changed, cmp.count("refuse->run")) == (changed, changed), name
        for pairs in cmp.classes.values():
            for b, a in pairs:  # (a) is today's compiler; (b) and (c) are not python's answer
                assert predict(b) == SEEN[b.config.key()]["sharpy"]
                assert predict(a) != SEEN[a.config.key()]["python"]


def test_stage2_experiment_leaves_nonlocal_nothing_to_decide():
    """The Stage 2 experiment (#1974): a bare `x = e` never declares and writes the nearest
    enclosing function's binding it sees, with no `nonlocal x`; a bare store to a name nothing binds
    visibly is refused. Against `ruled`: 736 shapes move, 556 refused that run (all store, aug and
    walrus over an enclosing local, none printing python's output: python makes a new local, or
    raises for `x += 1`), 111 new locals refused (each python's answer as ruled), 69 codes. C#: 96
    twins move, all 96 toward C#'s answer.

    What `nonlocal x` still decides: nothing. In each of the 154 writes and 56 reads where it runs,
    the program without it does the same; where it differs (1,527 pairs) the `nonlocal` is itself
    refused (misplaced). `global x` decides 277: 131 writes (103 refused without it, 28 writing an
    enclosing local instead) and 146 reads, refused without it (ruling 2): module state is marked,
    enclosing-function state is not."""
    from dataclasses import replace

    from build_tools.semantic_model import csharp

    s2 = VARIANTS["stage2-bare-store-writes-through"]
    cmp = compare(s2, "ruled", ALL)
    assert cmp.changed == 736
    assert (cmp.count("refuse->run"), cmp.count("run->refuse"), cmp.count("refuse->other")) == (556, 111, 69)
    for k, pairs in cmp.classes.items():
        for b, a in pairs:
            if k[0] == "refuse->run":
                assert predict(a) != SEEN[a.config.key()]["python"]
            if k[0] == "run->refuse":
                assert predict(b) == SEEN[b.config.key()]["python"]
    assert csharp.variant_agreement(s2, ALL, SEEN, "ruled") == (96, 96, 0)

    model = apply(s2)

    def verdict(c):
        j = judge(c, stage="ruled", model=model)
        return j.verdicts[0] if j.status == "derived" else None

    def decides(decl):
        runs = differs = 0
        for c in ALL:
            if c.use == decl:
                without = replace(c, use="store")
            elif c.use == "read" and any(f.declared == decl for f in c.frames):
                without = replace(c, frames=tuple(replace(f, declared="") for f in c.frames))
            else:
                continue
            v, w = verdict(c), verdict(without)
            runs += v[0] == "run" and v != w
            differs += v != w
        return runs, differs

    assert decides("nonlocal") == (0, 1527)
    assert decides("global")[0] == 277
