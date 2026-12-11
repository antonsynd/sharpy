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

ALL = list(configs())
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
        csharp.AGREE: 1930,
        csharp.WITH_CS: 863,
        csharp.WITH_PY: 75,
        csharp.ALONE: 12,
        csharp.APART: 314,
    }


def test_where_a_ruling_is_a_csharp_rule():
    """The binders ruling is CS0136 for every statement binder; R-KX and its nested extension are
    CS0841 (CS0844 over a field); a `with` and a `foreach` target are read-only in C# (CS1656)."""
    assert csharp.rule_matches(ALL, SEEN) == {
        "binder-reuses-local": (129, 108),
        "read-above-own-binding": (275, 275),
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
    """75 method reads of a class member's name (C# reads the member); 12 comprehension targets the
    binders ruling refuses where python and C# run alike; and of the 159 twin reads that still
    print other than python as ruled, 81 differ from C# too, each a block declaration C# refuses."""
    ruled = csharp.classes(ALL, SEEN, "ruled")
    for c in ruled[csharp.WITH_PY]:
        assert c.frames[0].kind == "class" and c.frames[0].binding != "none"
        member = str(30)  # render.member_value(0): the member C# reads
        assert re.match(rf"runs:r \[?{member}\b", SEEN[c.key()]["csharp"]), c.key()
    assert all(
        any(f.region == "comp-target" or f.inner == "comp-target" for f in c.frames)
        for c in ruled[csharp.ALONE]
    )
    left = [
        c
        for c in TWINS
        if (r := predict(judge(c, stage="ruled"))).startswith("runs:")
        and r != SEEN[c.key()]["python"]
    ]
    apart = [c for c in left if c in ruled[csharp.APART]]
    assert (len(left), len(apart)) == (159, 81)
    assert all(SEEN[c.key()]["csharp"] == "refused:CS0136" for c in apart)
    assert all(any(f.region in csharp.BLOCK_FORMS for f in c.frames) for c in apart)


@pytest.mark.parametrize(
    "name,against,expected",
    [
        ("pending-rulings-landed", "today", (571, 445, 16)),
        ("class-is-not-closed", "today", (333, 100, 65)),
        ("use-before-definition-raises", "today", (385, 39, 112)),
        ("rkx-same-scope-only", "ruled", (128, 0, 104)),
        ("binders-reuse-module-too", "ruled", (30, 0, 30)),
        ("s2-extended-to-case", "ruled", (57, 12, 24)),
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
