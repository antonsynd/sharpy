"""The rule table as a second oracle (docs/design/semantic-model.md, piece 2, slice 4).

`measured/ruletable.json` classifies every data row of the rule table's Read section
(src/Sharpy.Compiler.Tests/Conformance/name-resolution-rules.txt) as derived, outside the model's
bound, or a disagreement. It is generated from the table's own cell dump by
`python3 -m build_tools.semantic_model.ruletable --dump FILE --write`; these tests need no dump and
no compiler: they hold the mapping to the table's rows, to the model and to the cached
measurements, so the table and the model cannot drift apart unseen.
"""

from __future__ import annotations

import collections
import json

import pytest

from build_tools.semantic_model.binding import configs
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.ruletable import (
    MAPPING,
    REASONS,
    admits,
    model_verdict,
    parse,
    read_rows,
    verdict_of,
)

ROWS = read_rows()
MAP = json.loads(MAPPING.read_text())
SEEN = load()["observations"]
KEYS = {c.key() for c in configs()}
DERIVED = [
    (text, key, s)
    for text, e in MAP.items()
    if e["category"] == "derived"
    for key, s in e["shapes"].items()
]


def test_every_read_row_is_mapped_and_every_mapping_is_a_row():
    """A row added to the table, or one edited, has no entry; an entry whose row was removed or
    edited names no row. Either is red until the mapping is regenerated from a fresh dump."""
    texts = [text for _, text in ROWS]
    assert len(texts) == len(set(texts))
    assert sorted(MAP) == sorted(texts)
    assert all(
        parse(text)[0]
        in {"MustRun", "MustRefuse", "MustRefuseOrThrow", "MayRefuse", "Unruled"}
        for text in texts
    )


def test_each_row_is_one_category_with_its_evidence():
    for text, e in MAP.items():
        assert e["category"] in ("derived", "outside", "disagree"), text
        if e["category"] == "outside":
            assert e["reason"] in REASONS and "shapes" not in e, text
            assert sum(e["outside_cells"].values()) == e["cells"], text
        else:
            assert e["shapes"] or e.get("disagree"), text
            mapped = sum(len(s["cells"]) for s in e["shapes"].values())
            mapped += sum(len(s["cells"]) for s in e.get("disagree", {}).values())
            assert mapped + sum(e.get("outside_cells", {}).values()) == e["cells"], text


def test_the_classification_is_counted():
    """10 rows derived, 123 outside the bound, none disagrees. The outside reasons, by the most
    cells of each row: 55 load-time positions (piece 3), 35 spellings, 13 routes, 10 binding kinds,
    9 member relations, 1 host. 104 of the Read section's 6,271 cells map to 78 model shapes; 32 of
    them, in rows 52, 58 and 126, are a class member declared below its method (slice 5)."""
    tally = collections.Counter(e["category"] for e in MAP.values())
    assert dict(tally) == {"derived": 10, "outside": 123}
    reasons = collections.Counter(
        e["reason"] for e in MAP.values() if e["category"] == "outside"
    )
    assert dict(reasons) == {
        "load-time position": 55, "spelling": 35, "route": 13, "binding kind": 10,
        "member relation": 9, "host": 1,
    }  # fmt: skip
    assert sum(e["cells"] for e in MAP.values()) == 6271
    assert len(DERIVED) == 78
    assert sum(len(s["cells"]) for _, _, s in DERIVED) == 104
    below = [s for _, k, s in DERIVED if "class:static_after/" in k or "class:const_after/" in k]
    assert sum(len(s["cells"]) for s in below) == 32


@pytest.mark.parametrize("text,key,shape", DERIVED, ids=[k for _, k, _ in DERIVED])
def test_a_derived_row_is_the_models_verdict_and_the_compilers(text, key, shape):
    """The row's verdict (a run that reads the same binding, or a refusal with a code its rule
    admits) is the model's at the stage the row speaks for (`today`, or `ruled` for a cell the
    differential allowlist holds as a known red), and today's compiler's, as measured."""
    assert key in KEYS, text
    assert admits(shape["expect"], model_verdict(key, shape["stage"])), (text, key)
    if shape["stage"] == "today":
        assert admits(shape["expect"], verdict_of(SEEN[key]["sharpy"])), (text, key)


def test_every_row_speaks_for_today():
    """No mapped cell is a known red of the differential allowlist, so every derived row states
    what today's compiler does. Ruling 2 of 2026-12-11 (a module variable is seen from a function
    only under `global x`) is the one pending ruling that touches mapped shapes: 28 shapes in 6
    MustRun rows (lines 31, 32, 35, 122, 126 and 131 of the table; 42 cells), each a bare read of a module variable from a function with no
    `global x`, the table says runs and reads the module, the ruling refuses SPY0200. They are the
    rows the ruling contradicts; every other mapped shape keeps its verdict."""
    assert {s["stage"] for _, _, s in DERIVED} == {"today"}
    rows = {text: n for n, text in ROWS}
    moved = [
        (text, k, s)
        for text, k, s in DERIVED
        if model_verdict(k, "ruled") != model_verdict(k, "today")
    ]
    assert len(moved) == 28 and sum(len(s["cells"]) for _, _, s in moved) == 42
    assert sorted({rows[text] for text, _, _ in moved}) == [31, 32, 35, 122, 126, 131]
    for text, k, s in moved:
        assert parse(text)[0] == "MustRun" and s["expect"] == "reads:module", text
        assert model_verdict(k, "today") == "reads:module", k
        assert model_verdict(k, "ruled") == "refused:SPY0200", k
        assert k.split(" @ ")[1].startswith(("module:var/", "module:var_after/")), k
        assert "global" not in k, k
