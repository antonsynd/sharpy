"""The rule table as a second oracle (piece 2, slice 4).

    python3 -m build_tools.semantic_model.ruletable --dump FILE [--write]

The rule table (src/Sharpy.Compiler.Tests/Conformance/name-resolution-rules.txt) states, for each
generated cell of the C# name-resolution pools, the tag and rule its program must answer to. Its
Read section's rows are classified here against the model, one entry per row:

- **derived**: the row's cells that the model writes map to model shapes, and the model's verdict
  for every one is the row's (a run that reads the same binding, or a refusal with a code the row's
  rule admits). The entry lists the shape keys and the expected verdict of each.
- **outside**: no cell of the row maps to a model shape; the entry names why, from `REASONS`.
- **disagree**: a mapped cell where the model's verdict is not the row's: a finding.

A cell is mapped by `map_cell`, from the axes the generator gives it (target, outer, position,
order, relation, spelling, nesting, route), with the generator's meaning of each (the C# sources
named in each comment). The cells come from the table's own dump: run the C# test
`RuleTable_EveryCellHasOneRow_AndEveryRowACell` with NAME_RES_RULE_TABLE_DUMP=FILE. `--write`
regenerates `measured/ruletable.json`; without it, the run checks that the committed mapping is
what the dump gives. The gate (tests/test_semantic_model_ruletable.py) needs no dump: it checks the
committed mapping against the table's rows and the model.
"""

from __future__ import annotations

import argparse
import collections
import json
import re
import sys
from pathlib import Path
from typing import Dict, List, Optional, Tuple

REPO = Path(__file__).resolve().parents[2]
TABLE = REPO / "src/Sharpy.Compiler.Tests/Conformance/name-resolution-rules.txt"
ALLOWLIST = (
    REPO
    / "src/Sharpy.Compiler.Tests/Conformance/name-resolution-differential-allowlist.txt"
)
MAPPING = Path(__file__).resolve().parent / "measured" / "ruletable.json"
POOL = "NameResolutionDifferentialTests"

# Why a cell has no model shape, in the order they are tried (the first that holds is the cell's).
REASONS = {
    "route": "a sub-generator's program (comprehension clauses, result forms, type positions, "
    "order observations, siblings, structs, cycles, str values): not a bare read in a frame chain",
    "spelling": "the name is not read bare: qualified, through an alias, through a call, `self.`, "
    "or a read text of the cell's own that its key gives no spelling for",
    "member relation": "the reader is in a subclass or another class of the declaring one",
    "load-time position": "a class-body initializer, a parameter default, a module initializer, "
    "property, accessor or enum value: it runs at load (piece 3) or takes constants only",
    "host": "a body the model does not write: a generator, a comprehension's first iterable, a "
    "static method, `__init__`, an accessor, a method of a nested class",
    "binding kind": "the target is a kind the model has no binding for (a let, computed constant, "
    "property, def, class, struct, enum or alias at the module; a property, method, computed "
    "constant or nested type in a class)",
    "outer kind": "the other binding of the name is one the model has no binding for (a builtin, "
    "an import, a module def, class or other kind; a comprehension's or a lambda's own variable)",
    "order": "the target is placed where the model places none of its kind (an instance field or a "
    "module constant below its reader; a self or cyclic initializer)",
}

# ---- The generator's meaning of each axis ------------------------------------------------------
# Read.cs ModuleCell / ClassCell / ClassLocalOuterCell / ModuleLocalOuterCell; Generator.cs
# PlaceAtModule / PlaceInClass. `target` is the binding the read is about; `outer` is a second
# binding of the same name (a module-level binding above the class, or a local of the reading
# function: a parameter, or an enclosing function's local bound above the nested def); `order` is
# where the TARGET's declaration sits against the reader (Earlier: above it), never the outer's.

# A module target and the model's module binding: a `var` above or below the functions, a literal
# `const` above (READ_MODULE_BINDINGS).
MODULE_TARGETS = {("ModuleVar", "Earlier"): "var", ("ModuleVar", "Later"): "var_after",
                  ("ModuleLiteralConst", "Earlier"): "const"}  # fmt: skip
# A class-body target and the model's class binding (READ_FRAME_BINDINGS): above the method, or
# below it for a static member or a literal constant (`static_after`, `const_after`; slice 5).
CLASS_BELOW = ("StaticField", "ClassLiteralConst")
CLASS_TARGETS = {
    "StaticField": "static",
    "InstanceField": "field",
    "ClassLiteralConst": "const",
}
CLASS_TARGET_KINDS = {
    "StaticField", "StaticProperty", "StaticMethod", "ClassLiteralConst", "ClassComputedConst",
    "NestedType", "InstanceField", "InstanceProperty", "InstanceMethod",
}  # fmt: skip
# A module-level outer of a class target is declared above the class (ClassCell: ModuleDecl first).
MODULE_OUTERS = {"ModuleVar": "var", "ModuleLiteralConst": "const"}

# The reader's frames below the target's scope. A lambda called where it is made (immediate or
# passed) is the same chain as a stored one: which binding a bare name reads depends on the frames,
# and when the lambda runs is unobservable while nothing rebinds the name (no mapped shape does).
FUNCTION_POSITIONS = {
    "FunctionBody": ("def",), "NestedDefInFunction": ("def", "def"),
    "LambdaStored": ("def", "lambda"), "LambdaImmediate": ("def", "lambda"),
    "LambdaPassed": ("def", "lambda"), "ComprehensionElement": ("def", "comp"),
}  # fmt: skip
METHOD_POSITIONS = {
    "MethodBody": ("def",), "NestedDefInMethod": ("def", "def"), "LambdaStored": ("def", "lambda"),
    "LambdaImmediate": ("def", "lambda"), "LambdaPassed": ("def", "lambda"),
    "ComprehensionElement": ("def", "comp"),
}  # fmt: skip
LOAD_POSITIONS = {
    "StaticInitializer", "InstanceFieldInitializer", "DataclassFieldInitializer",
    "DataclassInitFieldInitializer", "StructFieldInitializer", "StructInitFieldInitializer",
    "ConstInitializer", "StaticPropertyDefault", "InstancePropertyDefault", "ParameterDefault",
    "ModuleInitializer", "ModulePropertyInitializer", "ModuleAccessorBody", "EnumMemberValue",
    "TypeAliasTarget", "BaseList",
}  # fmt: skip
# A local outer: the frame of the reader's chain that binds it, and its model binding. A parameter
# is the reading function's own (ModuleLocalOuterCell / ClassLocalOuterCell: `def r(x: int)`); an
# enclosing local is the outer function's `x: int = 13`, above the nested def or the lambda.
LOCAL_OUTERS = {
    ("Parameter", "FunctionBody"): "param", ("Parameter", "MethodBody"): "param",
    ("EnclosingLocal", "NestedDefInFunction"): "var", ("EnclosingLocal", "LambdaStored"): "var",
    ("EnclosingLocal", "NestedDefInMethod"): "var",
}  # fmt: skip

# Which binding a running cell reads, by its rule (Read.cs: N1 prints the target's value; the
# innermost local and R-Y, a body's read past a class-body name, print the outer's).
READS = {"N1": "target", "N1-innermost": "outer", "R-Y": "outer"}
# The codes a refusing rule admits (NameResolutionDifferentialTests.cs, AdmittedRefusals).
ADMITS = {"N1-methods": ("SPY0200",)}


def read_rows(path: Path = TABLE) -> List[Tuple[int, str]]:
    """The Read section's data rows, with their 1-based line numbers."""
    lines = path.read_text().splitlines()
    start = next(i for i, line in enumerate(lines) if line.startswith("# --- Read"))
    end = next(i for i, line in enumerate(lines) if line.startswith("# --- Store"))
    return [
        (i + 1, lines[i])
        for i in range(start + 1, end)
        if lines[i].strip() and not lines[i].startswith("#")
    ]


def parse(row: str):
    tag, rule, *cons = row.split()
    out = []
    for c in cons:
        m = re.match(r"(\w+)(!?=)(.*)$", c)
        assert m, c
        out.append((m.group(1), m.group(2) == "=", m.group(3).split(",")))
    return tag, rule, out


def matches(row, axes: Dict[str, List[str]], classes, set_valued) -> bool:
    """The C# RuleRow semantics: every constraint holds; `@C` is a class of the axis."""
    for axis, eq, values in row[2]:
        allowed = set()
        for v in values:
            allowed |= set(classes[axis][v[1:]]) if v.startswith("@") else {v}
        have = set(axes[axis])
        hit = bool(have & allowed) if axis in set_valued else (axes[axis][0] in allowed)
        if hit != eq:
            return False
    return True


def key(module: str, frames: List[Tuple[str, str]]) -> str:
    chain = "/".join(kind + (f":{b}" if b != "none" else "") for kind, b in frames)
    return f"read @ module:{module}/{chain}"


# Extensions of the bound that would bring cells in: the shapes they would add are not enumerated,
# so a cell mapped under one names a key the model does not have yet (EXTENSIONS' keys are read by
# review.py, which counts the cost in shapes and the rows gained). "class-member-below" was the
# first; slice 5 made it part of the bound (READ_FRAME_BINDINGS' `static_after`, `const_after`).
EXTENSIONS = {
    "module-let-above": "a module `let` declared above the functions",
}


def map_cell(a: Dict[str, List[str]], extend: frozenset = frozenset()):
    """("shape", key, which binding the read sees: "module" or ("frame", i)) or ("out", reason).
    `extend` names EXTENSIONS to apply."""
    one = {k: v[0] if v else "-" for k, v in a.items()}
    target, outer, pos, order = (
        one["target"],
        one["outer"],
        one["position"],
        one["order"],
    )
    if one["route"] != "-":
        return ("out", "route")
    if (
        one["spelling"] != "Bare"
    ):  # `-`: the key carries no spelling, a read text of its own
        return ("out", "spelling")
    if one["relation"] not in ("-", "Self"):
        return ("out", "member relation")
    if pos in LOAD_POSITIONS:
        return ("out", "load-time position")
    in_class = target in CLASS_TARGET_KINDS
    chains = METHOD_POSITIONS if in_class else FUNCTION_POSITIONS
    if pos not in chains:
        return ("out", "host")
    if in_class and target not in CLASS_TARGETS:
        return ("out", "binding kind")
    module_targets = dict(MODULE_TARGETS)
    if "module-let-above" in extend:
        module_targets[("ModuleLet", "Earlier")] = "let"
    class_below = target in CLASS_BELOW
    if not in_class and target not in {t for t, _ in module_targets}:
        return ("out", "binding kind")
    local = LOCAL_OUTERS.get((outer, pos))
    if outer != "None" and local is None and not (in_class and outer in MODULE_OUTERS):
        return ("out", "outer kind")
    if in_class and order != "Earlier" and not (class_below and order == "Later"):
        return ("out", "order")
    if not in_class and (target, order) not in module_targets:
        return ("out", "order")
    frames = [[k, "none"] for k in chains[pos]]
    if local:  # the reading function's parameter, or its enclosing function's local
        frames[0][1] = local
    if in_class:
        member = CLASS_TARGETS[target] + ("_after" if order == "Later" else "")
        frames.insert(0, ["class", member])
        module = MODULE_OUTERS.get(outer, "none")
        target_seen, outer_seen = ("frame", 0), "module"
    else:
        module = module_targets[(target, order)]
        target_seen, outer_seen = "module", None
    if local:
        outer_seen = ("frame", 1 if in_class else 0)
    return ("shape", key(module, [tuple(f) for f in frames]), target_seen, outer_seen)


def expected(cell, mapped) -> Optional[str]:
    """The row's verdict for a mapped cell, in the model's terms: `reads:module`,
    `reads:frame:<i>` or `refused:<codes>`; None where the rule is not one this file reads."""
    rule = cell["rule"]
    if cell["tag"] == "MustRun" and rule in READS:
        seen = mapped[2] if READS[rule] == "target" else mapped[3]
        return "reads:module" if seen == "module" else f"reads:frame:{seen[1]}"
    if cell["tag"] == "MustRefuse" and rule in ADMITS:
        return "refused:" + "|".join(ADMITS[rule])
    return None


def verdict_of(text: str) -> str:
    """A prediction or an observation (`runs:<stdout>`, `refused:<code>`) in the terms of
    `expected`: the read site prints `r <value>`, and the value says which binding it read."""
    from .render import MODULE_VALUE

    if not text.startswith("runs:"):
        return text
    first = text.split(":", 1)[1].splitlines()[
        0
    ]  # "r 10", or "r [10]" from a comprehension
    value = int(re.search(r"-?\d+", first.split(" ", 1)[1]).group())
    if value == MODULE_VALUE:
        return "reads:module"
    assert 20 <= value < 40, (
        text
    )  # 20 + i: frame i's own binding (no mapped shape rebinds)
    return f"reads:frame:{value - 20}"


def model_verdict(shape_key: str, stage: str) -> str:
    """The model's verdict for a shape at a stage, in the terms of `expected`."""
    from .binding import judge
    from .render import predict

    return verdict_of(predict(judge(_configs()[shape_key], stage=stage)))


_CONFIGS: Dict[str, object] = {}


def _configs():
    from .binding import configs

    if not _CONFIGS:
        _CONFIGS.update({c.key(): c for c in configs()})
    return _CONFIGS


def admits(expect: str, verdict: str) -> bool:
    if expect.startswith("refused:"):
        return verdict.startswith("refused:") and verdict[8:] in expect[8:].split("|")
    return expect == verdict


def build(dump: Path) -> Dict[str, dict]:
    lines = dump.read_text().splitlines()
    header = json.loads(lines[0])
    classes = {a["name"]: a["classes"] for a in header["axes"]}
    set_valued = {a["name"] for a in header["axes"] if a["setValued"]}
    cells = [json.loads(line) for line in lines[1:]]
    cells = [c for c in cells if c["pool"] == POOL and c["axes"]["family"] == ["Read"]]
    rows = read_rows()
    parsed = [parse(text) for _, text in rows]
    allow = {
        line.split()[0]
        for line in ALLOWLIST.read_text().splitlines()
        if line.strip() and not line.startswith("#")
    }
    per_row: Dict[int, list] = collections.defaultdict(list)
    for c in cells:
        hits = [
            i
            for i, row in enumerate(parsed)
            if matches(row, c["axes"], classes, set_valued)
        ]
        assert len(hits) == 1, (c["id"], hits)  # the table's own totality, re-read here
        row = parsed[hits[0]]
        assert (c["tag"], c["rule"]) == (row[0], row[1]), c["id"]
        per_row[hits[0]].append(c)
    out: Dict[str, dict] = {}
    for i, (line, text) in enumerate(rows):
        mine = per_row[i]
        assert mine, f"line {line}: no cell"
        reasons: collections.Counter = collections.Counter()
        gains: collections.Counter = collections.Counter()
        shapes: Dict[str, dict] = {}
        disagree: Dict[str, dict] = {}
        for c in mine:
            m = map_cell(c["axes"])
            if m[0] == "out":
                reasons[m[1]] += 1
                for ext in EXTENSIONS:
                    if map_cell(c["axes"], frozenset([ext]))[0] == "shape":
                        gains[ext] += 1
                continue
            want = expected(c, m)
            assert want is not None, (
                c["id"],
                c["rule"],
            )  # a mapped rule this file cannot read
            stage = "ruled" if c["id"] in allow else "today"
            got = model_verdict(m[1], stage)
            into = shapes if admits(want, got) else disagree
            seen = into.setdefault(
                m[1], {"cells": [], "expect": want, "stage": stage, "model": got}
            )
            assert (seen["expect"], seen["stage"]) == (want, stage), (m[1], c["id"])
            seen["cells"].append(c["id"])
        entry = {"line": line, "cells": len(mine)}
        if disagree:
            entry.update(category="disagree", shapes=shapes, disagree=disagree)
        elif shapes:
            entry.update(category="derived", shapes=shapes)
        else:
            order = list(REASONS)
            reason = max(reasons, key=lambda r: (reasons[r], -order.index(r)))
            entry.update(category="outside", reason=reason)
        if reasons:
            entry["outside_cells"] = dict(sorted(reasons.items()))
        if gains:
            entry["gains"] = dict(sorted(gains.items()))
        out[text] = entry
    return out


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--dump", type=Path, required=True)
    parser.add_argument("--write", action="store_true")
    args = parser.parse_args(argv)
    mapping = build(args.dump)
    tally = collections.Counter(e["category"] for e in mapping.values())
    reasons = collections.Counter(
        e["reason"] for e in mapping.values() if e["category"] == "outside"
    )
    print(dict(tally), dict(reasons))
    if args.write:
        MAPPING.write_text(json.dumps(mapping, indent=1, sort_keys=True) + "\n")
        return 0
    committed = json.loads(MAPPING.read_text()) if MAPPING.exists() else {}
    if committed != mapping:
        print("measured/ruletable.json is not what the dump gives: run with --write")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
