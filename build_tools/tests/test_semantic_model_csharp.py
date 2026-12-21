"""The C# third oracle (build_tools/semantic_model/csharp.py; docs/design/semantic-model.md, "The C#
third oracle").

A shape's C# twin is the same program as a C# programmer writes it, with the same names; a shape
whose program would mean something else in C# has no twin and no vote. The cache holds each twin's
observation beside the compiler's and python's; the last test measures a sample again with Roslyn.
"""

from __future__ import annotations

import re
import shutil
import subprocess
from collections import Counter

import pytest

from build_tools.semantic_model import csharp
from build_tools.semantic_model.binding import configs, judge, reach_configs
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.render import predict
from build_tools.semantic_model.variants import VARIANTS

# The shapes under a module `let` (the owner, 2026-12-11) are left out here: today each is refused
# (SPY0340) and as ruled each is its module `const` twin, under the baseline and every variant, which
# test_a_module_let_is_a_module_const_as_ruled (test_semantic_model.py) holds. The counts here are the rest.
# The shapes open item 21 added (binding.reach_configs, 2026-12-13) are left out too, so each count keeps the
# meaning its docstring gives it; test_semantic_model.py's test_open_item_21_* pin that family's own counts.
EVERY = [c for c in configs() if c.module != "let"]
REACH = {c.key() for c in reach_configs()}
ALL = [c for c in EVERY if c.key() not in REACH]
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
        csharp.AGREE: 1942,
        csharp.WITH_CS: 913,  # 138 of them the bare stores rulings A and B and no-global let through
        csharp.WITH_PY: 75,
        csharp.ALONE: 0,  # design B (2026-12-13): no comprehension target is refused for reusing a name
        csharp.APART: 264,
    }


def test_where_a_ruling_is_a_csharp_rule():
    """R-KX and its nested extension are CS0841 (CS0844 over a field); a `with` and a `foreach`
    target are read-only in C# (CS1656). The binders ruling was CS0136 until design B (2026-12-13):
    a binder target is now a fresh binding that shadows, which C# refuses over a visible local
    (CS0136), so no claim of the model as ruled is that rule (`test_where_sharpy_is_not_csharp`)."""
    assert csharp.rule_matches(ALL, SEEN) == {
        "read-above-own-binding": (275, 275),  # no-global: the 41 ruling 2 made unbound are R-KX's again
        "read-past-later-enclosing-binding": (128, 128),
    }
    hand = {k: v["csharp"] for k, v in CACHE["csharp_hand"].items()}
    assert hand["rebind:with-as"] == hand["rebind:for-target"] == "refused:CS1656"
    assert hand["rebind:except-as"].startswith("runs:")
    assert hand["rebind:match-capture"].startswith("runs:")


def test_where_sharpy_is_not_csharp():
    """As ruled (design B, 2026-12-13): 75 reads python and Sharpy run alike where C# differs, every
    one a method read of a module variable's or constant's name where the class has a member `x` (C#
    reads the member). No read is Sharpy's alone: the 18 comprehension targets refused for reusing a
    name run under B. The 255 twin reads that still print other than python: 81 block declarations
    shadowing an enclosing local (ruling 1), which C# refuses (CS0136); 54 block declarations under a
    module variable, which C# reads as Sharpy does (a static field); 120 after a binder that reuses a
    visible name (30 per statement binder), where design B's fresh target shadows as C#'s does under
    a module variable (28, a static field) and C# refuses the reuse of a local (92, CS0136). The 138
    twin writes that print other than python (an augmented store in a nested def or a function writes
    the enclosing local or the module's variable: rulings A and B, no-global) print what C# prints."""
    ruled = csharp.classes(ALL, SEEN, "ruled")

    def fired(c):
        return {cl.id for cl, _ in judge(c, stage="ruled").fired}

    member = ruled[csharp.WITH_PY]
    assert len(member) == 75
    for c in member:
        assert c.frames[0].kind == "class" and c.frames[0].binding != "none"
        value = str(30)  # render.member_value(0): the member C# reads
        assert re.match(rf"runs:r \[?{value}\b", SEEN[c.key()]["csharp"]), c.key()
    assert ruled[csharp.ALONE] == []
    left = [
        c
        for c in TWINS
        if (r := predict(judge(c, stage="ruled"))).startswith("runs:")
        and r != SEEN[c.key()]["python"]
    ]
    reads = [c for c in left if c.use == "read"]
    assert len(reads) == 255
    blocks = [c for c in reads if any(f.region in csharp.BLOCK_FORMS for f in c.frames)]
    shadow = [c for c in blocks if any(f.kind == "def" and f.binding != "none" for f in c.frames)]
    assert (len(blocks), len(shadow)) == (135, 81)
    assert all(c in ruled[csharp.APART] and SEEN[c.key()]["csharp"] == "refused:CS0136" for c in shadow)
    assert all(c in ruled[csharp.WITH_CS] for c in blocks if c not in shadow)
    binders = [c for c in reads if c not in blocks]
    assert Counter(next(f.region for f in c.frames if f.region) for c in binders) == {
        "for-target": 30, "except-as": 30, "with-as": 30, "match-capture": 30
    }  # fmt: skip
    assert not any("binder-writes" in fired(c) for c in binders)
    refused = [c for c in binders if SEEN[c.key()]["csharp"] == "refused:CS0136"]
    assert len(refused) == 92 and all(c in ruled[csharp.APART] for c in refused)
    assert all(c in ruled[csharp.WITH_CS] for c in binders if c not in refused)
    writes = [c for c in left if c.use != "read"]
    assert len(writes) == 138 and all(c.use == "aug" and c in ruled[csharp.WITH_CS] for c in writes)
    assert all(SEEN[c.key()]["csharp"] == predict(judge(c, stage="ruled")) for c in writes)
    assert Counter(
        tuple(sorted(fired(c) & {"bare-store-writes-through", "bare-store-writes-module"})) for c in writes
    ) == {("bare-store-writes-through",): 96, ("bare-store-writes-module",): 42}


@pytest.mark.parametrize(
    "name,against,expected",
    [
        ("pending-rulings-landed", "today", (613, 491, 0)),
        ("class-is-not-closed", "today", (333, 100, 65)),
        ("use-before-definition-raises", "today", (385, 39, 112)),
        ("rkx-same-scope-only", "ruled", (128, 0, 104)),
        # design B's fresh binder shadows; C# refuses a reuse of a local (CS0136): refusing the
        # `case` capture's reuse brings 92 toward C# and takes the 28 module-variable ones away
        ("s2-extended-to-case", "ruled", (120, 92, 28)),
        # no-global against C#, as recorded (the 2026-12-12 model): ruling 2 kept takes 178 twins
        # away from C#'s answer; writes that need `global x` take 58 away
        ("global-kept", "ruled", (517, 92, 178)),
        ("module-writes-need-global", "ruled", (204, 92, 58)),
        # ... and with design B's binders: C# reads and writes a static field bare
        ("global-kept-b", "ruled", (409, 16, 167)),
        ("module-writes-need-global-b", "ruled", (75, 0, 42)),
        # the binders rulings superseded: the no-reuse rule refuses what C# refuses (CS0136), 92
        # toward, and the 46 that shadow a module variable as C# does away
        ("binders-no-reuse", "ruled", (159, 92, 46)),
        ("binders-ignore-module", "ruled", (129, 92, 16)),
        # each ruling undone at `ruled` (RULING_UNDO): rulings A and B move 96 twins toward C# (the
        # old rule takes them away), Stage 2 with no-global 138; #1974's `let` has no twin; R-KX is
        # C#'s CS0841 (undoing it moves 379 away); `with ... as` rebindable has no twin
        ("nonlocal-required", "ruled", (96, 0, 96)),
        ("stage2-not-landed", "ruled", (171, 0, 138)),
        ("let-stays-mutable", "ruled", (0, 0, 0)),
        ("rkx-not-landed", "ruled", (403, 0, 379)),
        ("binders-not-landed", "ruled", (0, 0, 0)),
        # the two designs not ruled (design B is `ruled`, 2026-12-13): binders write (C) and A
        ("binders-write", "ruled", (143, 62, 46)),
        ("keyword-only", "ruled", (174, 58, 46)),
    ],
)
def test_a_variant_against_csharp(name, against, expected):
    """(twin shapes the variant changes, brought into C#'s agreement, taken out of it)."""
    assert csharp.variant_agreement(VARIANTS[name], ALL, SEEN, against) == expected


def test_the_hand_programs_are_the_cached_ones():
    assert {k: v["source"] for k, v in CACHE["csharp_hand"].items()} == csharp.HAND
    assert set(csharp.MENTAL_HAND.values()) <= set(csharp.HAND)


LIVE_EVERY = 200


@pytest.mark.semantic_live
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


@pytest.mark.semantic_live
def test_the_oracle_is_built_outside_the_tree(tmp_path, monkeypatch):
    """CsOracle is built once per version of its sources, in a cache outside the repository: building it
    writes nothing under build_tools/semantic_model/csharp (no `obj/`, so the repository's
    Directory.Build.props does not apply), and a second call reuses the build."""
    if shutil.which("dotnet") is None or not csharp.WRAPPER.is_file():
        pytest.skip("no dotnet")
    tree = csharp.PROJECT.parent
    before = {p: p.stat().st_mtime_ns for p in tree.rglob("*")}
    monkeypatch.setenv("SHARPY_CSORACLE_CACHE", str(tmp_path))
    monkeypatch.setattr(csharp, "_ORACLE", None)
    dll = csharp.oracle()
    assert dll.is_file() and tmp_path in dll.parents and csharp.REPO not in dll.parents
    assert {p: p.stat().st_mtime_ns for p in tree.rglob("*")} == before
    built = dll.stat().st_mtime_ns  # taken before the second call: a rebuild would move it
    monkeypatch.setattr(csharp, "_ORACLE", None)
    assert csharp.oracle() == dll and dll.stat().st_mtime_ns == built


def test_the_oracle_digests_every_source_in_its_directory(tmp_path):
    """CsOracle's build is keyed by every file git tracks in its directory, not a fixed list: the
    project and its program are among them, and a file added changes the digest (so the cache cannot
    serve a build made without it)."""
    sources = csharp.oracle_sources()
    tracked = subprocess.run(
        ["git", "ls-files", "--", "."], cwd=csharp.PROJECT.parent, capture_output=True, text=True, check=True
    ).stdout.split()
    assert set(tracked) <= set(sources) and {"CsOracle.csproj", "Program.cs"} <= set(sources)
    (tmp_path / "A.cs").write_text("class A {}")
    (tmp_path / "B.cs").write_text("class B {}")
    one, two = csharp.oracle_digest(tmp_path, ["A.cs"]), csharp.oracle_digest(tmp_path, ["A.cs", "B.cs"])
    assert one != two
    (tmp_path / "B.cs").write_text("class B { }")
    assert csharp.oracle_digest(tmp_path, ["A.cs", "B.cs"]) != two


@pytest.mark.semantic_live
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
