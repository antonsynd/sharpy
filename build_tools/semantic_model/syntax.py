"""Layer S: the syntactic model, read off the parser's AST records.

Nothing here is written by hand. `load()` reads the record declarations under
src/Sharpy.Compiler/Parser/Ast/ and returns, for every node type, the slots it has and what each
slot can hold. Two questions are then answered by graph search and never by a claim:

    reaches(a, b)   can a node of type b occur anywhere beneath a node of type a?
    paths(a, b)     through which slots?

A semantic claim about two units that cannot reach one another describes nothing: that is the
"they do not interact" half of the model. Where they can, the slots on the path are what the
semantic layers (scope, phase) annotate, so every way two units can meet is enumerated from the
grammar and not from a hand-listed axis.

The AST is wider than the language: a slot typed `Statement` admits statements the parser or the
checker refuses there (a `global` in a class body). `acceptance.py` measures that narrowing.
"""

from __future__ import annotations

import re
from dataclasses import dataclass, field
from pathlib import Path
from typing import Dict, FrozenSet, Iterator, List, Optional, Set, Tuple

AST_DIR = (
    Path(__file__).resolve().parents[2] / "src" / "Sharpy.Compiler" / "Parser" / "Ast"
)
AST_FILES = (
    "Node.cs",
    "Statement.cs",
    "Statement.Future.cs",
    "Expression.cs",
    "Expression.Future.cs",
    "Pattern.cs",
    "Types.cs",
)

_RECORD = re.compile(
    r"^public\s+(?P<mods>(?:abstract\s+|sealed\s+)*)record\s+(?P<name>\w+)"
    r"(?:<[^>]*>)?\s*(?P<params>\((?:[^()]|\([^()]*\))*\))?\s*(?::\s*(?P<base>\w+))?",
    re.M,
)
_PROPERTY = re.compile(
    r"^\s+public\s+(?:required\s+|override\s+|virtual\s+|new\s+)*(?P<type>[\w<>?,.\[\]() ]+?)\s+(?P<name>\w+)\s*\{\s*get;",
    re.M,
)
_WORD = re.compile(r"\w+")


@dataclass(frozen=True)
class Slot:
    owner: str
    name: str
    holds: str  # a node type name
    many: bool
    optional: bool

    def __str__(self) -> str:
        return f"{self.owner}.{self.name}"


@dataclass
class Grammar:
    bases: Dict[str, Optional[str]] = field(default_factory=dict)
    abstract: Set[str] = field(default_factory=set)
    own_slots: Dict[str, List[Slot]] = field(default_factory=dict)

    # ---- types ------------------------------------------------------------------------------
    def is_a(self, name: str, ancestor: str) -> bool:
        seen = name
        while seen is not None:
            if seen == ancestor:
                return True
            seen = self.bases.get(seen)
        return False

    def concrete(self, ancestor: str) -> List[str]:
        return sorted(
            n for n in self.bases if n not in self.abstract and self.is_a(n, ancestor)
        )

    def slots(self, name: str) -> List[Slot]:
        out: List[Slot] = []
        seen: Optional[str] = name
        while seen is not None:
            out = self.own_slots.get(seen, []) + out
            seen = self.bases.get(seen)
        return out

    def fills(self, slot: Slot) -> List[str]:
        """The concrete node types that can stand in `slot`."""
        return self.concrete(slot.holds)

    # ---- reachability -----------------------------------------------------------------------
    def children(self, name: str) -> Iterator[Tuple[Slot, str]]:
        for slot in self.slots(name):
            for child in self.fills(slot):
                yield slot, child

    def reaches(self, a: str, b: str) -> bool:
        return b in self.descendants(a)

    def descendants(self, a: str) -> FrozenSet[str]:
        seen: Set[str] = set()
        work = [a]
        while work:
            for _, child in self.children(work.pop()):
                if child not in seen:
                    seen.add(child)
                    work.append(child)
        return frozenset(seen)

    def paths(
        self, a: str, b: str, through: Optional[Set[str]] = None, limit: int = 4
    ) -> List[Tuple[Slot, ...]]:
        """Simple slot paths from a to b of at most `limit` slots (a node type is not revisited)."""
        found: List[Tuple[Slot, ...]] = []

        def walk(at: str, trail: Tuple[Slot, ...], visited: FrozenSet[str]) -> None:
            if len(trail) >= limit:
                return
            for slot, child in self.children(at):
                step = trail + (slot,)
                if child == b:
                    found.append(step)
                elif child not in visited and (through is None or child in through):
                    walk(child, step, visited | {child})

        walk(a, (), frozenset({a}))
        return sorted(set(found), key=lambda p: (len(p), [str(s) for s in p]))

    def node_slots(self) -> List[Slot]:
        """Every slot, on a concrete type, that holds statements, expressions or patterns."""
        out = []
        for name in sorted(self.bases):
            if name in self.abstract:
                continue
            for slot in self.slots(name):
                if any(
                    self.is_a(slot.holds, root)
                    for root in ("Statement", "Expression", "Pattern")
                ):
                    out.append(
                        Slot(name, slot.name, slot.holds, slot.many, slot.optional)
                    )
        return out


def _strip_comments(text: str) -> str:
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def _slot(owner: str, type_text: str, name: str, known: Set[str]) -> List[Slot]:
    many = bool(
        re.search(r"ImmutableArray|IReadOnlyList|List<|ImmutableList|\[\]", type_text)
    )
    optional = "?" in type_text
    return [
        Slot(owner, name, word, many, optional)
        for word in _WORD.findall(type_text)
        if word in known
    ]


def load(ast_dir: Path = AST_DIR) -> Grammar:
    grammar = Grammar()
    bodies: List[Tuple[str, str, str]] = []
    for file in AST_FILES:
        text = _strip_comments((ast_dir / file).read_text(encoding="utf-8"))
        matches = list(_RECORD.finditer(text))
        for i, m in enumerate(matches):
            end = matches[i + 1].start() if i + 1 < len(matches) else len(text)
            name = m.group("name")
            grammar.bases[name] = m.group("base")
            if "abstract" in (m.group("mods") or ""):
                grammar.abstract.add(name)
            bodies.append((name, m.group("params") or "", text[m.end() : end]))
    known = set(grammar.bases)
    for name in known:
        if grammar.bases[name] not in known:
            grammar.bases[name] = None
    for name, params, body in bodies:
        slots: List[Slot] = []
        for part in re.split(r",(?![^<]*>)", params.strip("()")):
            bits = part.strip().rsplit(" ", 1)
            if len(bits) == 2:
                slots += _slot(name, bits[0], bits[1], known)
        for m in _PROPERTY.finditer(body):
            slots += _slot(name, m.group("type"), m.group("name"), known)
        grammar.own_slots[name] = slots
    return grammar


if __name__ == "__main__":
    g = load()
    stmts, exprs = g.concrete("Statement"), g.concrete("Expression")
    print(
        f"{len(stmts)} statement types, {len(exprs)} expression types, {len(g.node_slots())} slots"
    )
    inside = sorted(
        e for e in exprs if any(g.is_a(d, "Statement") for d in g.descendants(e))
    )
    print("expressions that can contain a statement:", inside or "none")
    for slot in g.node_slots():
        print(
            f"  {slot}: {slot.holds}{'*' if slot.many else ''}{'?' if slot.optional else ''}"
        )
