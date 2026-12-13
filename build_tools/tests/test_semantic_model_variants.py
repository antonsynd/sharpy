"""The experiment bed's gate (docs/design/semantic-model.md, "Experiment bed").

A variant's verdicts are derived, never measured, so these tests check the bed itself: a variant
applies without touching the baseline, the control changes nothing, the sweep covers every boolean
of both tables, and one variant's result is pinned against shapes read by hand.
"""

from __future__ import annotations

import copy
from collections import Counter

import pytest

from build_tools.semantic_model import binding
from build_tools.semantic_model.binding import STAGES, configs, judge, reach_configs
from build_tools.semantic_model.experiment import (
    DERIVED_NOTE,
    compare,
    flipped_cell,
    flips,
    readers,
    report,
    sweep,
)
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.render import predict
from build_tools.semantic_model.variants import VARIANTS, Variant, apply

# The shapes under a module `let` (the owner, 2026-12-11) are left out here: today each is refused
# (SPY0340) and as ruled each is its module `const` twin, under the baseline and every variant, which
# test_a_module_let_is_a_module_const_as_ruled (test_semantic_model.py) holds. The counts here are the rest.
# The shapes open item 21 added (binding.reach_configs, 2026-12-13) are left out too, so each count keeps the
# meaning its docstring gives it; test_semantic_model.py's test_open_item_21_* pin that family's own counts.
EVERY = [c for c in configs() if c.module != "let"]
REACH = {c.key() for c in reach_configs()}
ALL = [c for c in EVERY if c.key() not in REACH]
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


def _fresh_base():
    """Every shape judged under BASE at both stages, bypassing the memo: `judge` would hand back the
    judgements kept before a variant ran, so a baseline mutated in place would go unseen."""
    out = {}
    for c in ALL:
        for s in STAGES:
            j = binding._judge(c, None, s, binding.BASE)
            out[(c.key(), s)] = (j.status, j.verdicts)
    return out


def test_applying_a_variant_leaves_the_baseline_unchanged():
    tables = copy.deepcopy(
        (binding.SCOPE_KINDS, binding.BINDING_KINDS, binding.ORDERS, binding.REGIONS)
    )
    # copies, not the same objects: a Claim or Resolution changed in place no longer equals its copy
    claims, resolutions = copy.deepcopy((binding.CLAIMS, binding.RESOLUTIONS))
    before = _fresh_base()
    sample = ALL[::7]
    reach = readers(sample)  # a flip judges again only the shapes that read its cell (experiment.sweep)
    for variant in VARIANTS.values():
        compare(variant, "today", sample)
    for variant in flips():
        compare(variant, "today", sample, only=reach.get(("today", flipped_cell(variant)), set()))
    assert (
        binding.SCOPE_KINDS,
        binding.BINDING_KINDS,
        binding.ORDERS,
        binding.REGIONS,
    ) == tables
    assert (binding.CLAIMS, binding.RESOLUTIONS) == (claims, resolutions)
    assert (list(binding.BASE.claims), list(binding.BASE.resolutions)) == (claims, resolutions)
    assert (
        binding.BASE.scopes is binding.SCOPE_KINDS
        and binding.BASE.bindings is binding.BINDING_KINDS
        and binding.BASE.orders is binding.ORDERS
        and binding.BASE.regions is binding.REGIONS
    )
    after = _fresh_base()
    assert after == before
    # and the memo still holds what BASE judges
    assert all((judge(c, stage=s).status, judge(c, stage=s).verdicts) == after[(c.key(), s)]
               for c in ALL[::97] for s in STAGES)


def test_an_unsettled_verdict_reads_as_unsettled():
    """A claim that defers to a sub-judgement's clash or gap (binding.unsettled) is shown as unsettled
    in a class key (experiment) and in check's text, never through the run branch, which would spell
    the status letter by letter as a target. Flipping the module's `var` row off the module makes
    walrus-follows-store's sub-judgement a clash: the positive control that one is shown."""
    from build_tools.semantic_model import check

    variant = next(v for v in flips() if v.name == "BINDING_KINDS.var.module=False")
    shown = 0
    for stage in STAGES:
        for key, pairs in compare(variant, stage, ALL).classes.items():
            for _, after in pairs:
                for claim, verdict in after.fired:
                    if verdict[0] == "unsettled":
                        shown += 1
                        assert f"{claim.id} -> unsettled: {verdict[1]}" in key, key
                        assert check._verdict_text(verdict) == f"unsettled: {verdict[1]}"
            assert not any(" -> run, " in line and line.endswith(("c l a s h", "g a p")) for line in key), key
    assert shown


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
                elif isinstance(value, dict) and all(isinstance(value[s], bool) for s in STAGES):
                    cells |= {
                        f"{table}.{kind}.{prop}@{s}={not value[s]}" for s in STAGES
                    }  # a per-stage holder (a walrus header's: the function, then its construct) is no boolean
    names = [v.name for v in flips()]
    assert sorted(names) == sorted(cells)
    assert any(name.startswith("SCOPE_KINDS.") for name in names)
    assert any(name.startswith("ORDERS.") for name in names)
    assert any(
        "@ruled" in name for name in names
    )  # a per-stage cell is one flip per stage


def _comparisons(rows):
    return [(v.name, {s: (c.shapes, c.changed, c.derivation_only, sorted((k, len(p)) for k, p in c.classes.items()))
                      for s, c in by.items()}) for v, by in rows]  # fmt: skip


def test_the_pruned_sweep_is_the_full_sweep_on_a_sample():
    """experiment.sweep judges again only the shapes that read the flipped cell (readers). Every 41st
    flip, judged on every shape, gives the same comparison; and a cell the readers miss would show: the
    control drops one reader of a flip that moves shapes, and that flip's pruned count falls."""
    every = list(configs())
    reach = readers(every)
    sample = list(flips())[::41]
    for v in sample:
        model = apply(v)
        for s in STAGES:
            full = compare(v, s, every, model)
            pruned = compare(v, s, every, model, only=reach.get((s, flipped_cell(v)), set()))
            assert _comparisons([(v, {s: pruned})]) == _comparisons([(v, {s: full})]), (v.name, s)
    moving = next(v for v in sample if compare(v, "today", every).changed)
    cell = reach[("today", flipped_cell(moving))]
    moved = {after.config for pairs in compare(moving, "today", every).classes.values() for _, after in pairs}
    short = compare(moving, "today", every, only=cell - {next(iter(moved))})
    assert short.changed == len(moved) - 1


@pytest.mark.semantic_live
def test_the_pruned_sweep_is_the_full_sweep():
    """The same, for every flip (the full sweep: about two minutes here)."""
    every = list(configs())
    assert _comparisons(sweep(every)) == _comparisons(sweep(every, pruned=False))


def test_the_pending_rulings_are_exactly_their_table_cells():
    """`pending-rulings-landed` (the baseline judged at ruled) moves the same shapes that
    test_what_the_pending_rulings_change_is_counted counts by prediction (2,493). The 975 stores
    are exactly #1974's cell (let.rebindable); the other 1,027 stores are Stage 2's claims (#1974,
    with rulings A and B of 2026-12-11, no-global of 2026-12-12 and design B of 2026-12-13): the 556
    that ruling A lets write an enclosing binding are exactly what its rejected form undoes, the 253
    that no-global lets write the module's variable exactly what `module-writes-need-global-b`
    undoes, and the rest are ruling B's two (a store in a def nested in one that declares `global
    x`) and the 216 new names Stage 2 refuses (92 stores, and since design B 124 bare walruses: a
    walrus is a store position). No parameter cell is pending since the owner's ruling of
    2026-12-11; the reads are #2425's two sentences and design B's walrus (a comprehension's walrus
    over a name nothing visible binds): design B retired the binders-write claims."""
    landed = compare(VARIANTS["pending-rulings-landed"], "today", ALL)
    let = compare(VARIANTS["let-immutable-now"], "today", ALL)
    keys = lambda cmp: {
        a.config.key() for pairs in cmp.classes.values() for _, a in pairs
    }  # noqa: E731
    by_prediction = {
        c.key() for c in ALL if predict(judge(c)) != predict(judge(c, stage="ruled"))
    }
    assert keys(landed) == by_prediction and len(by_prediction) == 2493
    stores = {k for k in keys(landed) if not k.startswith("read @")}
    stage2 = keys(compare(VARIANTS["stage2-not-landed"], "ruled", ALL))
    assert keys(let) == stores - stage2 and len(keys(let)) == 975
    assert len(stage2) == 1027 and stage2 <= stores
    a = keys(compare(VARIANTS["nonlocal-required"], "ruled", ALL))
    m = keys(compare(VARIANTS["module-writes-need-global-b"], "ruled", ALL)) & stores
    assert (len(a), len(m)) == (556, 253) and not a & m and (a | m) <= stage2
    rest = stage2 - a - m
    new_names = {k for k in rest if k.startswith(("store @ module:none/", "walrus @ module:none/"))}
    assert Counter(k.split(" @")[0] for k in new_names) == {"store": 92, "walrus": 124}
    assert rest - new_names == {
        "store @ module:var/def+global/def",
        "aug @ module:var/def+global/def",
    }
    assert len(rest) == 218
    # A read's pending change is a sentence: #2425's R-KX lands and its interim refusal retires, and
    # design B refuses a comprehension's walrus on a new name. Every read that moves is one of theirs.
    staged = {
        "read-above-own-binding",
        "interim-no-module-below",
        "comp-walrus-needs-let",
        "read-past-later-enclosing-binding",
    }
    for key in keys(landed) - stores:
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
        if m != "let"  # left out of ALL (see above)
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
        if m != "let"  # left out of ALL (see above)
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
    it) and 42 `nonlocal`s that name their own parameter (SPY0623 today; SPY0225 added). At
    `ruled`, rulings A and B of 2026-12-11 make 278 of the 281 bare stores write the parameter, so
    there they run and the option refuses them: 1,358 and 45; the other 3 still cross, past a
    later binding of the function between (R-KX)."""
    param = binding.BINDING_KINDS["param"]
    assert (param["rebindable"], param["declarable"]) == (True, True)
    assert not any(k == "param" and s == "ruled" for k, _, s in binding.UNWRITTEN)
    rejected = VARIANTS["parameters-let-like-now"]
    for stage in STAGES:
        cmp = compare(rejected, stage, ALL)
        moved = 0 if stage == "today" else 278  # the bare stores ruling A lets through
        assert (cmp.changed, cmp.count("run->refuse"), cmp.count("refuse->other")) == (
            1403,
            1080 + moved,
            323 - moved,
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
        assert (len(crossing), len(own)) == (281 - moved, 42)
        through = [a for b, a in (p for ps in cmp.classes.values() for p in ps)
                   if "bare-store-writes-through" in {cl.id for cl, _ in b.fired}]
        assert len(through) == moved and all(a.config.use in ("store", "aug", "walrus") for a in through)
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
    """The owner's binders rulings over the 174 reads after a binder. As ruled (design B, 2026-12-13:
    a binder target is a declaring position, a fresh binding of its construct): 36 refused, 18 print
    python's output, 120 print the outer binding where python's target rebinds the function's
    variable; today's binders shadow the same way (48, 18, 108: the 12 more refused today are the
    interim refusal's). The superseded rulings, each a counter-variant: 2026-12-11, "`for var x`
    only, var-like by default", replaced S2: a bare binder target that reuses a visible local is
    refused (`binders-ignore-module`, 144 refused; 24 reads print the module's value where python
    prints the target's, 6 print python's), and the next morning a module variable too
    (`binders-no-reuse`, all 174 refused). 2026-12-12, "i would go for consistency": a bare
    statement binder writes a visible `var` like a walrus (`binders-write`: 132 refused, most an
    exception or a file written into an `int` variable or a comprehension's target that reuses a
    name; 26 print python's output, 16 print the module's variable's new value where python's
    binder made a local). S2 extended to a `case` capture: 156, 18, 0. `keyword-only` (A) stores
    with every bare binder, a comprehension's target too: 108, 26, 40. No-global's isolating
    counter-variants under B: `module-writes-need-global-b` moves no binder read; `global-kept-b`
    hides the module's variable from the 87 that read it."""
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
    assert tally(base, "ruled") == (36, 18, 120)
    expected = {
        "binders-write": (132, 26, 16),
        "binders-no-reuse": (174, 0, 0),
        "binders-ignore-module": (144, 6, 24),
        "module-writes-need-global": (144, 6, 24),  # its binders are the 2026-12-11 rule's
        "global-kept": (174, 0, 0),  # ruling 2 hides the module's variable: no read sees it
        "global-kept-b": (87, 11, 76),
        "module-writes-need-global-b": (36, 18, 120),
        "s2-extended-to-case": (156, 18, 0),
        "binders-not-landed": (36, 18, 120),  # only `with ... as` rebindable: no read after a binder
        "keyword-only": (108, 26, 40),
    }
    assert {n: tally(apply(VARIANTS[n]), "ruled") for n in expected} == expected
    # A comprehension walrus is no binder: the binders-write claim never fires where it is the only
    # region, as ruled or in the counter-variant.
    walrus = [c for c in ALL if c.frames and c.frames[0].region == "comp-walrus"]
    counter = apply(VARIANTS["binders-write"])
    assert walrus and not any(
        cl.id == "binder-writes" for c in walrus for m in (None, counter)
        for cl, _ in judge(c, stage="ruled", model=m).fired
    )  # fmt: skip
    # Point 1: a binder target is var-like once ruled; today's values were measured by hand.
    cells = {r: binding.REGIONS[r]["rebindable"] for r in binding.BINDERS + ("comp-walrus",)}
    assert cells == {
        "for-target": True,
        "except-as": True,
        "with-as": {"today": False, "ruled": True},
        "match-capture": True,
        "comp-target": {"today": False, "ruled": True},  # B's exception dropped (owner, 2026-12-13)
        "comp-walrus": {"today": True, "ruled": False},
    }


def test_the_no_global_counter_variants():
    """No-global (owner, 2026-12-12, "yes", with Stage 2) against its counter-variants at `ruled`.

    Under design B (2026-12-13) the isolating pair: `global-kept-b` (a function sees a mutable module
    variable only under `global x`, everything else as ruled): 683 shapes differ. 333 that run as
    ruled are refused: 191 bare reads of a module variable (93 printing python's output; the 51 more
    than 2026-12-12's 140 read past a binder's fresh target), 84 stores and `x += 1` that write it,
    and 58 walruses that write it (a bare walrus never declares, so none becomes python's new local).
    `module-writes-need-global-b` (N6 as shipped, #2424): 253 differ, 142 module writes refused
    (SPY0621) and 111 codes; none prints python's output as ruled. C#: 167 and 42 twins move away
    from C#'s answer.

    The historic pair (the model as ruled 2026-12-11 to 2026-12-12, kept as the record the global
    reads card reads): `global-kept` and `module-writes-need-global` keep that day's binders and
    walrus, so against B they also carry design B's own moves (873 and 509 shapes)."""
    from build_tools.semantic_model import csharp

    kept = compare(VARIANTS["global-kept-b"], "ruled", ALL)
    assert (kept.changed, kept.count("run->refuse"), kept.count("refuse->run"), kept.count("run->other"),
            kept.count("refuse->other")) == (683, 333, 0, 0, 350)  # fmt: skip
    flip = [(b, a) for k, pairs in kept.classes.items() for b, a in pairs if k[0] == "run->refuse"]
    assert Counter(b.config.use for b, _ in flip) == {"read": 191, "walrus": 58, "store": 42, "aug": 42}
    plain = [b for b, a in flip if b.config.use == "read" and b.verdicts == [("run", ("module",))]]
    assert len(plain) == 191
    assert sum(predict(b) == SEEN[b.config.key()]["python"] for b in plain) == 93
    walrus = [(b, a) for k, pairs in kept.classes.items() for b, a in pairs if b.config.use == "walrus"]
    assert not any(a.verdicts == [("run", ("new",))] for _, a in walrus)  # B: a bare walrus never declares
    assert csharp.variant_agreement(VARIANTS["global-kept-b"], ALL, SEEN, "ruled") == (409, 16, 167)

    writes = compare(VARIANTS["module-writes-need-global-b"], "ruled", ALL)
    assert (writes.changed, writes.count("run->refuse"), writes.count("refuse->run"), writes.count("run->other"),
            writes.count("refuse->other")) == (253, 142, 0, 0, 111)  # fmt: skip
    crossed = [a for k, pairs in writes.classes.items() for b, a in pairs
               if k[0] == "run->refuse" and b.config.use != "read"]  # fmt: skip
    assert len(crossed) == 142 and all(a.verdicts == [("refuse", ("SPY0621",))] for a in crossed)
    assert not any(predict(b) == SEEN[b.config.key()]["python"] for b in crossed)
    assert csharp.variant_agreement(VARIANTS["module-writes-need-global-b"], ALL, SEEN, "ruled") == (75, 0, 42)
    # the historic pair against B
    assert compare(VARIANTS["global-kept"], "ruled", ALL).changed == 873
    assert compare(VARIANTS["module-writes-need-global"], "ruled", ALL).changed == 509


def test_ruling_b_what_ifs():
    """Ruling B of 2026-12-11 (option (c)), subsumed by no-global (2026-12-12): a bare store in a
    def nested in one that declares `global x` writes the module's variable, as any bare store over
    a visible module variable does. Its rejected form (a), the nested def needs its own `global x`,
    went with `global x` (no-global); (b) `nonlocal x` reaches the module's variable (1 shape;
    python: SyntaxError, and at `ruled` it stays SPY0623) moves no C# twin. A redundant `global x`
    in the nested def is allowed with the same meaning."""
    cmp = compare(VARIANTS["nonlocal-reaches-declared-global"], "ruled", ALL)
    assert (cmp.changed, cmp.count("refuse->run")) == (1, 1)
    for pairs in cmp.classes.values():
        for _, a in pairs:  # not python's answer
            assert predict(a) != SEEN[a.config.key()]["python"]
    shape = {c.key(): c for c in ALL}
    redundant, bare = shape["global @ module:var/def+global/def"], shape["store @ module:var/def+global/def"]
    assert judge(redundant, stage="ruled").verdicts == judge(redundant).verdicts == [("run", ("module",))]
    assert judge(bare, stage="ruled").verdicts == [("run", ("module",))]
    assert predict(judge(bare, stage="ruled")) == predict(judge(redundant, stage="ruled"))
    over = shape["nonlocal @ module:var/def+global/def"]  # `nonlocal x` over it: python's SyntaxError
    assert judge(over, stage="ruled").verdicts == judge(over).verdicts == [("refuse", ("SPY0623",))]


def test_ruling_a_retires_nonlocal():
    """Ruling A of 2026-12-11 ("retire"), with Stage 2 (#1974): a bare `x = e` never declares; in a
    nested def, lambda (walrus) or comprehension it writes the nearest visible binding of an
    enclosing function, with no `nonlocal x`; a bare store to a name no visible binding holds is
    refused (a new name needs `let`). Its rejected form, `nonlocal-required` (the old rule), at
    `ruled`: 556 shapes refused (SPY0621), every one crossing today too and none printing python's
    output where it runs (python makes a new local, or raises for `x += 1`); C#: 96 twins move,
    all away from C#'s answer (a C# local function or lambda writes the captured local).
    `stage2-not-landed` (neither Stage 2 nor A and B nor no-global's write half nor design B's walrus):
    1,027 shapes, 700 refused that run (558 enclosing writes, 142 module writes), 132 new locals that
    are refused as ruled (each python's answer: 56 stores and, since design B, 76 bare walruses), 195
    codes.

    What `nonlocal x` still decides at `ruled`: nothing. It is accepted during its deprecation
    with today's meaning (where today refuses it, so does `ruled`), so in each of the 154 writes and
    56 reads where it runs the program without it does the same; where it differs (1,527 pairs) the
    `nonlocal` is itself refused (misplaced). `global x` decides 88 writes, each reaching the module's
    variable past an enclosing function's or a class's binding of the name; no read (no-global, 2026-12-12:
    a bare read sees the module's variable), and where it runs the program without it does the same
    in 189 (183 before design B: 6 more reads under `global x` in a def nested after an `except ... as`,
    `with ... as` or comprehension binder, which without the declaration read the module's variable
    too now that the binder's target is fresh; when binders wrote, the undeclared one was refused)."""
    from dataclasses import replace

    from build_tools.semantic_model import csharp

    old = VARIANTS["nonlocal-required"]
    cmp = compare(old, "ruled", ALL)
    assert (cmp.changed, cmp.count("run->refuse")) == (556, 556)
    for pairs in cmp.classes.values():
        for b, _ in pairs:
            assert SEEN[b.config.key()]["sharpy"] == "refused:SPY0621"
            assert predict(b) != SEEN[b.config.key()]["python"]
    assert csharp.variant_agreement(old, ALL, SEEN, "ruled") == (96, 0, 96)

    unstaged = compare(VARIANTS["stage2-not-landed"], "ruled", ALL)
    assert unstaged.changed == 1027
    assert (unstaged.count("run->refuse"), unstaged.count("refuse->run"), unstaged.count("refuse->other")) == (700, 132, 195)
    for k, pairs in unstaged.classes.items():
        for b, a in pairs:
            if k[0] == "refuse->run":
                assert predict(a) == SEEN[a.config.key()]["python"]
            if k[0] == "run->refuse":
                assert predict(b) != SEEN[b.config.key()]["python"]

    # `nonlocal` keeps today's meaning at `ruled`: no claim about it is pending
    assert all(judge(c, stage="ruled").verdicts == judge(c).verdicts for c in ALL if c.use == "nonlocal")

    def verdict(c):
        j = judge(c, stage="ruled")
        return j.verdicts[0] if j.status == "derived" else None

    def decides(decl):
        runs = differs = same = 0
        for c in ALL:
            if c.use == decl:
                without = replace(c, use="store")
            elif c.use == "read" and any(f.declared == decl for f in c.frames):
                without = replace(c, frames=tuple(replace(f, declared="") for f in c.frames))
            else:
                continue
            v, w = verdict(c), verdict(without)
            runs += v[0] == "run" and v != w
            same += v[0] == "run" and v == w
            differs += v != w
        return runs, differs, same

    assert decides("nonlocal") == (0, 1527, 154 + 56)
    assert decides("global") == (88, 1663, 189)


def _unsettled(j) -> list:
    return [cl.id for cl, v in j.fired if v[0] == "unsettled"]


def test_no_answer_rests_on_an_unsettled_one():
    """A claim that defers to another judgement (a declared read: the declaration's own; a walrus: its
    store's) passes that judgement's clash or gap on (binding.unsettled), never a wildcard refusal that
    agrees with any code. Under the baseline and every variant, at both stages, no claim defers to an
    unsettled judgement, so every derived verdict rests on a derived one. The control drops the
    resolution that lets the binder-reuse refusal decide a nested `global x` write: the sub-judgement
    clashes, and the read under it is a clash too, not a derived refusal."""
    for name in [None, *sorted(VARIANTS)]:
        model = apply(VARIANTS[name]) if name else None
        for stage in STAGES:
            at = (VARIANTS[name].stage if name else None) or stage
            for c in EVERY:
                j = judge(c, stage=at, model=model)
                assert not _unsettled(j), (name, at, c.key(), _unsettled(j))
    control = apply(
        Variant("control", "?", drop=("declaration-writes < binder-reuses-module",)),
        base=apply(VARIANTS["binders-no-reuse"]),
    )
    judged = [judge(c, stage="ruled", model=control) for c in EVERY]
    hit = [j for j in judged if _unsettled(j)]
    assert any(j.config.use == "read" for j in hit) and all(j.status == "clash" for j in hit)


def test_the_three_designs_derive_every_shape():
    """Declare or write, decided 2026-12-13 (owner: "B"): `positions` (B) is the model as ruled, and
    the hybrid ruled 2026-12-12 (C, `binders-write`) and `keyword-only` (A) are its counter-variants.
    Each gives every shape one answer; what each moves against B, and where the design claims fire,
    is pinned (the designs card has the rest). As ruled a bare walrus is a store position:
    `bare-store-needs-let` refuses it on a name nothing visible binds (124 walruses beside the 92
    stores) and `comp-walrus-needs-let` the comprehension's 3. (C) makes those 76 running walruses
    python's new locals again and its binders write (102 refused, 46 another output); (A) keeps B's
    walrus, refuses 36 binder reads on a name nothing visible binds (a code changes) and its bare
    binders store (72 run with another output)."""
    expected = {
        None: ((0, 0, 0, 0, 0), {"bare-store-needs-let": 216, "comp-walrus-needs-let": 3}),
        "binders-write": ((280, 102, 76, 46, 56), {"bare-store-needs-let": 92, "binder-writes": 116}),
        "keyword-only": ((184, 76, 0, 72, 36), {"bare-store-needs-let": 216, "comp-walrus-needs-let": 3,
                                                "bare-binder-needs-var": 36, "binder-stores": 148}),
    }  # fmt: skip
    design = ("bare-store-needs-let", "comp-walrus-needs-let", "bare-binder-needs-var", "binder-stores", "binder-writes")
    for name, (counts, claims) in expected.items():
        model = apply(VARIANTS[name]) if name else None
        judged = [judge(c, stage="ruled", model=model) for c in ALL]
        assert all(j.status == "derived" for j in judged), name
        if name:
            cmp = compare(VARIANTS[name], "ruled", ALL)
            kinds = ("run->refuse", "refuse->run", "run->other", "refuse->other")
            assert (cmp.changed, *(cmp.count(k) for k in kinds)) == counts, name
        assert Counter(cl.id for j in judged for cl, _ in j.fired if cl.id in design) == claims, name
        needs = [j for j in judged if "bare-store-needs-let" in {cl.id for cl, _ in j.fired}]
        assert all(predict(j).startswith("refused:") for j in needs), name
        assert (name == "binders-write") == all(j.config.use != "walrus" for j in needs), name
