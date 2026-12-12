"""The C# third oracle (build_tools/semantic_model/csharp.py; docs/design/semantic-model.md, "The C#
third oracle").

A shape's C# twin is the same program as a C# programmer writes it, with the same names; a shape
whose program would mean something else in C# has no twin and no vote. The cache holds each twin's
observation beside the compiler's and python's; the last test measures a sample again with Roslyn.
"""

from __future__ import annotations

import re
import shutil
from collections import Counter

import pytest

from build_tools.semantic_model import csharp
from build_tools.semantic_model.binding import configs, judge
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.render import predict
from build_tools.semantic_model.variants import VARIANTS

# The shapes under a module `let` (the owner, 2026-12-11) are left out here: today each is refused
# (SPY0340) and as ruled each is its module `const` twin, under the baseline and every variant, which
# test_a_module_let_is_a_module_const_as_ruled (test_semantic_model.py) holds. The counts here are the rest.
ALL = [c for c in configs() if c.module != "let"]
CACHE = load()
SEEN = CACHE["observations"]
TWINS = csharp.twins(ALL)


def test_a_twin_where_the_meaning_is_the_same_and_only_there():
    """Every shape with a twin has a `csharp` observation, and no other shape has one; every reason
    for having none is used."""
    assert len(TWINS) == 3194
    assert {c.key() for c in ALL if "csharp" in SEEN[c.key()]} == {
        c.key() for c in TWINS
    }
    reasons = Counter(csharp.no_twin(c) for c in ALL if csharp.no_twin(c))
    assert set(reasons) == set(csharp.NO_TWIN.values())
    assert {c.use for c in TWINS} == {"read", "aug"}


def test_the_twin_is_written_as_a_csharp_programmer_writes_it():
    """Same names as the Sharpy program, none of the lowering's: no renamed `x_1`, no Sharpy runtime,
    and each binder is C#'s own, so C#'s rules about it apply."""
    binders = {
        "for-target": "foreach (var x in",
        "except-as": "catch (ArgumentException x)",
        "with-as": "using (var x =",
        "match-capture": "case var x:",
        "comp-target": ".Select(x => x)",
    }
    for c in TWINS:
        source = csharp.render_cs(c)
        assert not re.search(r"\bx_\d", source) and "Sharpy" not in source, c.key()
        assert ('print("r", ' if c.use == "read" else "x += 1;") in source
        for i, f in enumerate(c.frames):
            if f.kind == "def":
                assert f"void f{i}(" in source
            for region in (f.region, f.inner):
                if region in binders:
                    assert binders[region] in source, c.key()


def test_the_agreement_classes():
    """Which of Sharpy, python and C# agree (a refusal agrees with a refusal), Sharpy measured today
    and derived as ruled."""
    today = {k: len(v) for k, v in csharp.classes(ALL, SEEN, "today").items()}
    ruled = {k: len(v) for k, v in csharp.classes(ALL, SEEN, "ruled").items()}
    assert today == {
        csharp.AGREE: 1942,
        csharp.WITH_CS: 422,
        csharp.WITH_PY: 75,
        csharp.ALONE: 0,
        csharp.APART: 755,
    }
    assert ruled == {
        csharp.AGREE: 1924,
        csharp.WITH_CS: 947,  # 138 of them the bare stores rulings A and B and no-global let through
        csharp.WITH_PY: 101,
        csharp.ALONE: 18,
        csharp.APART: 204,
    }


def test_where_a_ruling_is_a_csharp_rule():
    """The binders ruling is CS0136 for a statement binder (as ruled only a nested binder inside a
    comprehension is left to it: binders write, 2026-12-12); R-KX and its nested extension are
    CS0841 (CS0844 over a field); a `with` and a `foreach` target are read-only in C# (CS1656)."""
    assert csharp.rule_matches(ALL, SEEN) == {
        "binder-reuses-local": (29, 8),
        "read-above-own-binding": (275, 275),  # no-global: the 41 ruling 2 made unbound are R-KX's again
        "read-past-later-enclosing-binding": (128, 128),
    }
    fired = [
        c
        for c in TWINS
        if "binder-reuses-local" in {cl.id for cl, _ in judge(c, stage="ruled").fired}
    ]
    other = [c for c in fired if "CS0136" not in SEEN[c.key()]["csharp"]]
    assert len(other) == 21
    assert all(
        "comp-target" in (f.region, f.inner)
        for c in other
        for f in c.frames
        if f.region
    )
    hand = {k: v["csharp"] for k, v in CACHE["csharp_hand"].items()}
    assert hand["rebind:with-as"] == hand["rebind:for-target"] == "refused:CS1656"
    assert hand["rebind:except-as"].startswith("runs:")
    assert hand["rebind:match-capture"].startswith("runs:")


def test_where_sharpy_is_not_csharp():
    """As ruled: 101 reads python and Sharpy run alike where C# differs: 75 method reads of a module
    variable's or constant's name where the class has a member `x` (C# reads the member), and 26 reads
    after a bare statement binder that writes its own function's local (binders write, 2026-12-12; the
    C# twin's `foreach` variable may not reuse the local, CS0136). 18 reads python and C# run alike
    that Sharpy refuses, every one a comprehension's target that reuses a name (open). The 151 twin
    reads that still print other than python: 81 block declarations shadowing an enclosing local
    (ruling 1), which C# refuses (CS0136); 54 block declarations under a module variable, which C#
    reads as Sharpy does (a static field); 16 after a binder that writes the module's variable or an
    enclosing local, where C# shadows (12) or refuses (4). The 138 twin writes that print other than
    python (an augmented store in a nested def or a function writes the enclosing local or the
    module's variable: rulings A and B, no-global) print what C# prints."""
    ruled = csharp.classes(ALL, SEEN, "ruled")

    def fired(c):
        return {cl.id for cl, _ in judge(c, stage="ruled").fired}

    member = [c for c in ruled[csharp.WITH_PY] if "binder-writes" not in fired(c)]
    assert len(member) == 75
    for c in member:
        assert c.frames[0].kind == "class" and c.frames[0].binding != "none"
        value = str(30)  # render.member_value(0): the member C# reads
        assert re.match(rf"runs:r \[?{value}\b", SEEN[c.key()]["csharp"]), c.key()
    binders = [c for c in ruled[csharp.WITH_PY] if c not in member]
    assert len(binders) == 26 and all(SEEN[c.key()]["csharp"] == "refused:CS0136" for c in binders)
    alone = Counter(
        "comp" if any("comp-target" in (f.region, f.inner) for f in c.frames)
        and predict(judge(c, stage="ruled")).startswith("refused:*") else c.module
        for c in ruled[csharp.ALONE]
    )
    assert alone == {"comp": 18}
    left = [
        c
        for c in TWINS
        if (r := predict(judge(c, stage="ruled"))).startswith("runs:")
        and r != SEEN[c.key()]["python"]
    ]
    reads = [c for c in left if c.use == "read"]
    assert len(reads) == 151
    blocks = [c for c in reads if any(f.region in csharp.BLOCK_FORMS for f in c.frames)]
    shadow = [c for c in blocks if any(f.kind == "def" and f.binding != "none" for f in c.frames)]
    assert (len(blocks), len(shadow)) == (135, 81)
    assert all(c in ruled[csharp.APART] and SEEN[c.key()]["csharp"] == "refused:CS0136" for c in shadow)
    assert all(c in ruled[csharp.WITH_CS] for c in blocks if c not in shadow)
    written = [c for c in reads if c not in blocks]
    assert len(written) == 16 and all("binder-writes" in fired(c) and c in ruled[csharp.APART] for c in written)
    assert Counter(SEEN[c.key()]["csharp"] == "refused:CS0136" for c in written) == {False: 12, True: 4}
    writes = [c for c in left if c.use != "read"]
    assert len(writes) == 138 and all(c.use == "aug" and c in ruled[csharp.WITH_CS] for c in writes)
    assert all(SEEN[c.key()]["csharp"] == predict(judge(c, stage="ruled")) for c in writes)
    assert Counter(
        tuple(sorted(fired(c) & {"bare-store-writes-through", "bare-store-writes-module"})) for c in writes
    ) == {("bare-store-writes-through",): 96, ("bare-store-writes-module",): 42}


@pytest.mark.parametrize(
    "name,against,expected",
    [
        ("pending-rulings-landed", "today", (744, 541, 34)),
        ("class-is-not-closed", "today", (333, 100, 65)),
        ("use-before-definition-raises", "today", (385, 39, 112)),
        ("rkx-same-scope-only", "ruled", (128, 0, 104)),
        ("s2-extended-to-case", "ruled", (131, 48, 0)),
        # no-global against C#: ruling 2 kept takes 132 twins away from C#'s answer (C# reads and
        # writes a static field bare); writes that need `global x` take 42 away
        ("global-kept", "ruled", (493, 30, 132)),
        ("module-writes-need-global", "ruled", (205, 60, 42)),
        # the binders: the no-reuse rule brings 30 toward C# (CS0136) and takes none away
        ("binders-no-reuse", "ruled", (124, 30, 0)),
        ("binders-ignore-module", "ruled", (130, 60, 0)),
        ("comp-target-writes", "ruled", (35, 0, 4)),
        # each ruling undone at `ruled` (RULING_UNDO): rulings A and B move 96 twins toward C# (the
        # old rule takes them away), Stage 2 with no-global 138; #1974's `let` has no twin; R-KX is
        # C#'s CS0841 (undoing it moves 379 away), the binders rulings shadow like C# in 46
        ("nonlocal-required", "ruled", (96, 0, 96)),
        ("stage2-not-landed", "ruled", (171, 0, 138)),
        ("let-stays-mutable", "ruled", (0, 0, 0)),
        ("rkx-not-landed", "ruled", (403, 0, 379)),
        ("binders-not-landed", "ruled", (143, 46, 62)),
        # the three designs (2026-12-12, not ruled)
        ("positions", "ruled", (143, 46, 62)),
        ("keyword-only", "ruled", (61, 0, 4)),
    ],
)
def test_a_variant_against_csharp(name, against, expected):
    """(twin shapes the variant changes, brought into C#'s agreement, taken out of it)."""
    assert csharp.variant_agreement(VARIANTS[name], ALL, SEEN, against) == expected


def test_the_hand_programs_are_the_cached_ones():
    assert {k: v["source"] for k, v in CACHE["csharp_hand"].items()} == csharp.HAND
    assert set(csharp.MENTAL_HAND.values()) <= set(csharp.HAND)


LIVE_EVERY = 200


def test_the_csharp_cache_is_what_roslyn_does():
    """A sample of twins and every hand program, measured again; a difference means the cache is
    stale: `python3 -m build_tools.semantic_model.measure --csharp --fresh`."""
    if shutil.which("dotnet") is None or not csharp.WRAPPER.is_file():
        pytest.skip("no dotnet")
    sample = sorted(TWINS, key=lambda c: c.key())[::LIVE_EVERY]
    programs = {c.key(): csharp.render_cs(c) for c in sample}
    programs.update({"hand:" + k: v for k, v in csharp.HAND.items()})
    seen = csharp.measure_csharp(programs)
    cached = {c.key(): SEEN[c.key()]["csharp"] for c in sample}
    cached.update({"hand:" + k: v["csharp"] for k, v in CACHE["csharp_hand"].items()})
    assert seen == cached


def test_the_closure_twins_are_what_roslyn_does():
    """The per-pass table's C# column (review.CLOSURES; start-declare-or-write) and C#'s own `for`
    loop, measured again: `foreach` makes a fresh variable per pass (C# 5 on), `for (;;)` shares one,
    and a `foreach` variable is read-only (CS1656)."""
    from build_tools.semantic_model import review

    if shutil.which("dotnet") is None or not csharp.WRAPPER.is_file():
        pytest.skip("no dotnet")
    programs = {label: csharp._program([], list(main)) for label, _, main, _, _, _ in review.CLOSURES}
    programs["for"] = csharp._program([], list(review.CS_FOR_LOOP[0]))
    seen = csharp.measure_csharp(programs)
    assert seen == {**{label: cs for label, _, _, _, _, cs in review.CLOSURES}, "for": review.CS_FOR_LOOP[1]}
