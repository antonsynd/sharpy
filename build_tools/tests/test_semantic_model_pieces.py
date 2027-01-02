"""The gates every piece of measure_pieces.PIECES passes: its cache is of its programs, each shape has one answer,
and the cache is what the compiler under test does. A piece's own counts and laws are in its own file
(test_semantic_model_flow.py, _types.py, _calls.py, _overloads.py, _inference.py,
_order.py, _later.py, _fields.py)."""

from __future__ import annotations

import importlib
import re
from collections import Counter

import pytest

from build_tools.semantic_model import measure_pieces
from build_tools.semantic_model.binding import STAGES
from build_tools.semantic_model.measure import host_failure, load

from .semantic_model_support import LIVE_EVERY, need_a_compiler

each_piece = pytest.mark.parametrize("name", list(measure_pieces.PIECES))


def test_every_piece_is_sampled():
    assert set(LIVE_EVERY) == set(measure_pieces.PIECES)


@each_piece
def test_the_cache_is_of_these_programs(name):
    """Every shape is measured, and on the program it renders to now: an edit of the renderer that is not
    measured again is found here."""
    module, seen = measure_pieces.piece(name), load(measure_pieces.cache_path(name))["observations"]
    by_key = {s.key(): s for s in module.shapes()}
    assert set(seen) == set(by_key)
    assert [k for k, v in seen.items() if v["of"] != measure_pieces.digest(module, by_key[k])] == []
    assert not [k for k, v in seen.items() if host_failure(v["sharpy"])]
    assert {k for k, v in seen.items() if "csharp" in v} == {k for k, s in by_key.items() if module.no_csharp(s) is None}


@each_piece
@pytest.mark.parametrize("stage", list(STAGES))
def test_no_clash_and_no_gap(name, stage):
    module = measure_pieces.piece(name)
    assert set(Counter(module.judge(s, stage).status for s in module.shapes())) == {"derived"}


@pytest.mark.parametrize("name", ["calls", "overloads", "inference", "order", "later", "fields"])
def test_a_defect_has_a_tracker_and_is_a_difference(name):
    """What the compiler does otherwise is cells of the model's tables: each names its open tracker, and no cell restates
    the model's. (That each is needed, a piece's own test shows.)"""
    there = importlib.import_module(f"build_tools.semantic_model.{name}_today")
    assert [d.id for d in there.DEFECTS if not re.fullmatch(r"#\d+", d.issue) or not d.cells or d.guard] == []
    for d in there.DEFECTS:
        assert [c for c in d.cells if getattr(there.RIGHT, c[0])[c[1]][c[2]] == c[3]] == [], d.id


@pytest.mark.semantic_live
@each_piece
def test_the_cache_is_what_this_compiler_does(name):
    """A sample of the cache, measured again with a plain `sharpyc run`. A difference means the cache is
    stale: `python3 -m build_tools.semantic_model.measure_pieces <piece> --fresh`, and judge what moved."""
    module, cache = measure_pieces.piece(name), load(measure_pieces.cache_path(name))
    sample = sorted(module.shapes(), key=lambda s: s.key())[:: LIVE_EVERY[name]]
    need_a_compiler()
    found = measure_pieces.stale(module, sample, cache["observations"])
    assert found == [], f"measured at {cache.get('compiler_sha')}; stale: {found[:5]}"
