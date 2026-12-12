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
        csharp.AGREE: 1888,
        csharp.WITH_CS: 881,  # 96 of them the bare stores rulings A and B let through
        csharp.WITH_PY: 25,
        csharp.ALONE: 54,
        csharp.APART: 346,
    }


def test_where_a_ruling_is_a_csharp_rule():
    """The binders ruling is CS0136 for every statement binder; R-KX and its nested extension are
    CS0841 (CS0844 over a field); a `with` and a `foreach` target are read-only in C# (CS1656)."""
    assert csharp.rule_matches(ALL, SEEN) == {
        "binder-reuses-local": (129, 108),
        "read-above-own-binding": (193, 193),  # ruling 2 makes the other 41 unbound reads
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
    """As ruled: 25 method reads of a module constant's name where the class has a member `x` (C#
    reads the member); 54 reads python and C# run alike that Sharpy refuses: 42 module-variable
    reads ruling 2 leaves unbound (C# reads a static field bare) and 12 comprehension targets the
    binders ruling refuses; and the 81 twin reads that still print other than python differ from
    C# too, each a block declaration shadowing an enclosing local (ruling 1), which C# refuses. The
    96 twin writes that print other than python (rulings A and B: an augmented store in a nested
    def writes the enclosing local) print what C# prints: a C# local function writes its capture."""
    ruled = csharp.classes(ALL, SEEN, "ruled")
    for c in ruled[csharp.WITH_PY]:
        assert c.frames[0].kind == "class" and c.frames[0].binding != "none" and c.module == "const"
        member = str(30)  # render.member_value(0): the member C# reads
        assert re.match(rf"runs:r \[?{member}\b", SEEN[c.key()]["csharp"]), c.key()
    alone = Counter(
        "comp" if any("comp-target" in (f.region, f.inner) for f in c.frames)
        and predict(judge(c, stage="ruled")).startswith("refused:*") else c.module
        for c in ruled[csharp.ALONE]
    )
    assert alone == {"comp": 12, "var": 21, "var_after": 21}
    left = [
        c
        for c in TWINS
        if (r := predict(judge(c, stage="ruled"))).startswith("runs:")
        and r != SEEN[c.key()]["python"]
    ]
    reads = [c for c in left if c.use == "read"]
    assert len(reads) == 81 and all(c in ruled[csharp.APART] for c in reads)
    assert all(SEEN[c.key()]["csharp"] == "refused:CS0136" for c in reads)
    assert all(any(f.region in csharp.BLOCK_FORMS for f in c.frames) for c in reads)
    writes = [c for c in left if c.use != "read"]
    assert len(writes) == 96 and all(c.use == "aug" and c in ruled[csharp.WITH_CS] for c in writes)
    assert all(SEEN[c.key()]["csharp"] == predict(judge(c, stage="ruled")) for c in writes)
    assert all("bare-store-writes-through" in {cl.id for cl, _ in judge(c, stage="ruled").fired} for c in writes)


@pytest.mark.parametrize(
    "name,against,expected",
    [
        ("pending-rulings-landed", "today", (806, 502, 97)),
        ("class-is-not-closed", "today", (333, 100, 65)),
        ("use-before-definition-raises", "today", (385, 39, 112)),
        ("rkx-same-scope-only", "ruled", (128, 0, 56)),
        ("binders-reuse-module-too", "ruled", (30, 0, 0)),
        ("s2-extended-to-case", "ruled", (53, 11, 0)),
        # ruling 2 against C#: keeping the module variable bare brings 120 twins back to C#'s
        # answer (C# reads a static field bare) and takes none away
        ("module-reads-bare", "ruled", (409, 120, 0)),
        # each ruling undone at `ruled` (RULING_UNDO): rulings A and B and Stage 2 move 96 twins
        # toward C# (the old rule takes them away); #1974's `let` has no twin; R-KX is C#'s
        # CS0841 (undoing it moves 249 away), the binders ruling CS0136 (76 away, 11 toward: the
        # comprehension targets C# has no rule for)
        ("nonlocal-required", "ruled", (96, 0, 96)),
        ("nested-write-needs-own-global", "ruled", (0, 0, 0)),
        ("stage2-not-landed", "ruled", (96, 0, 96)),
        ("let-stays-mutable", "ruled", (0, 0, 0)),
        ("rkx-not-landed", "ruled", (321, 0, 249)),
        ("binders-not-landed", "ruled", (129, 11, 76)),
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
