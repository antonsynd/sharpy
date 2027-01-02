"""Piece 6 of the semantic model, slice 1: may a value of type S stand where a T is expected.

The specification answers this in many places: the numeric coercions in overload_resolution.md, the
constant ones in integer_literals.md and float_literals.md, the base class in type_casting.md, `object` in
type_hierarchy.md, the two nullable forms in nullable_types.md, the type arguments in generic_variance.md.
Each is written for the position its document is about. This slice states one relation over the types and
asks it at every position, then reuses it for the one rule built on it, the common type of two values.

    NUMERIC   the definitions of the numbers: a family, a width, a sign. Which of them convert is read off
              the values they hold, not listed.
    HEADS     the definitions of every type constructor: what it is the top of, whether it wraps a payload
              and how strictly, what its type arguments allow.
    TYPES     the types of the slice, each a head with its arguments, and a value of it.
    SLOTS     the positions, each with the one thing it may change: the code of a refusal.
    CLAIMS    one record per sentence, a guard over the facts and a verdict (binding.py's types).

A shape is a source (a variable of a type, or a literal or constant), a target type and a position; or two
sources with no target, whose common type is asked for. `accepts(S, T)` is the relation the claims give,
and the claims that lift it through a payload, and the common type, call it: there is no second list.
"""

from __future__ import annotations

import itertools
import re
from dataclasses import dataclass, field, replace
from functools import lru_cache
from typing import Dict, Iterator, List, Mapping, Optional, Sequence, Set, Tuple

from . import pieces
from .binding import Claim, Verdict, fire, refuse, run
from .pieces import Divergence

PYTHON = False  # "No twin, no vote": python checks no declared type, so it has no answer to ask for
OPTIONS = ()


# --------------------------------------------------------------------------------------------
# Definitions: the numbers. `bits` is the magnitude an integer holds, or the width of a binary float;
# a decimal holds every integer of the slice and is no binary float. `digits` is how many a binary float
# shows before it takes an exponent (Str.cs).
# --------------------------------------------------------------------------------------------
NUMERIC: Dict[str, Dict[str, object]] = {
    "uint8": {"family": "integer", "bits": 8, "signed": False},
    "int": {"family": "integer", "bits": 31, "signed": True},
    "uint32": {"family": "integer", "bits": 32, "signed": False},
    "int64": {"family": "integer", "bits": 63, "signed": True},
    "uint64": {"family": "integer", "bits": 64, "signed": False},
    "float32": {"family": "binary", "bits": 32, "signed": True, "digits": 9},
    "float": {"family": "binary", "bits": 64, "signed": True, "digits": 16},
    "decimal": {"family": "decimal", "bits": 96, "signed": True},
}


# --------------------------------------------------------------------------------------------
# Definitions: a type constructor.
#
#   top       every type converts to it
#   value     it is a value type (the CLR's `struct`): a null has no place in its slot
#   loose     it is `T | None`, and its one argument is the payload
#   strict    it is `T?`, and its one argument is the payload
#   null      a bare `None` may be stored in it
#   args      what its type arguments allow: "exact", "out" (a more derived one may stand for a base), or
#             "each" (a value of it is rebuilt, so each argument converts as a value of its own does)
#   bases     the types it derives from or implements; a generic one takes this one's own arguments
#   interface it is an interface
#   made      `T()` makes one: it has a public constructor without parameters
# --------------------------------------------------------------------------------------------
def _h(value=False, top=False, loose=False, strict=False, null=False, args="exact", bases=(), interface=False,
       made=True) -> Dict[str, object]:  # fmt: skip
    return {"value": value, "top": top, "loose": loose, "strict": strict, "null": null, "args": args,
            "bases": tuple(bases), "interface": interface, "made": made and not interface}  # fmt: skip


HEADS: Dict[str, Dict[str, object]] = {
    **{name: _h(value=True) for name in NUMERIC},
    "bool": _h(value=True),
    "str": _h(made=False),
    "object": _h(top=True),
    "Base": _h(),
    "Derived": _h(bases=("Base", "IShape")),
    "Other": _h(),
    "IShape": _h(interface=True),
    "Point": _h(value=True, bases=("IShape",)),
    "Color": _h(value=True),
    "loose": _h(loose=True, null=True),
    "strict": _h(value=True, strict=True),
    "list": _h(bases=("Seq",)),
    "tuple": _h(value=True, args="each"),
    "Seq": _h(args="out", interface=True),
}


@dataclass(frozen=True)
class Ty:
    head: str
    args: Tuple["Ty", ...] = ()

    @property
    def spelled(self) -> str:
        inner = ", ".join(a.spelled for a in self.args)
        return {"loose": f"{inner} | None", "strict": f"{inner}?", "Seq": f"IEnumerable[{inner}]"}.get(
            self.head, f"{self.head}[{inner}]" if self.args else self.head)  # fmt: skip


@lru_cache(maxsize=None)
def ty(text: str) -> Ty:
    """`int`, `loose(int)`, `tuple(int,int)`: the slice's own spelling of a type."""
    if "(" not in text:
        return Ty(text)
    head, inner = text[:-1].split("(", 1)
    return Ty(head, tuple(ty(a) for a in inner.split(",")))


VARIABLES = ("T", "U")  # the heads of the type parameters, which only piece 7 has


def is_value(t: Ty) -> bool:
    return is_value(t.args[0]) if t.head == "loose" else bool(HEADS[t.head]["value"])


def filled(t: Ty, by: Mapping[str, Ty]) -> Ty:
    """The type with its type parameters closed. "`T | None` closed at a value type is that value type"."""
    if t.head in VARIABLES:
        return by.get(t.head, t)
    args = tuple(filled(a, by) for a in t.args)
    if t.head == "loose" and t.args[0].head in by and (args[0].head == "loose" or args[0].head in HEADS and is_value(args[0])):
        return args[0]
    return replace(t, args=args)


def holds(t: Ty) -> Set[str]:
    return {t.head} if t.head in VARIABLES else set().union(*map(holds, t.args))


# The types of the slice. `every` marks the ones asked at every position; the others are asked at a
# declaration only (one of each relation the claims name is marked).
_EVERY = ("uint8", "int", "int64", "uint64", "float32", "float", "decimal", "bool", "str", "object", "Base", "Derived",
          "IShape", "Point", "loose(int)", "loose(int64)", "loose(Derived)", "strict(int)", "strict(int64)",
          "list(int)", "list(int64)")  # fmt: skip
_ONCE = ("uint32", "Other", "Color", "loose(Base)", "strict(Derived)", "strict(Base)", "list(object)", "list(Derived)",
         "list(Base)", "tuple(int,int)", "tuple(int64,int64)", "Seq(Derived)", "Seq(Base)", "Seq(Point)", "Seq(IShape)", "Seq(object)")  # fmt: skip
TYPES: Dict[str, Dict[str, object]] = {
    **{name: {"type": ty(name), "every": True} for name in _EVERY},
    **{name: {"type": ty(name), "every": False} for name in _ONCE},
}

# --------------------------------------------------------------------------------------------
# Definitions: a source that is not a variable.
#
#   text     how it is written
#   type     its own type; None for a value no type is written for (`None`, `None()`)
#   value    the number it is, where it is a constant one
#   literal  it is written at the place itself, unsuffixed (integer_literals.md: "Only a literal does")
#   none     "bare" for `None`, "call" for `None()`
#   wraps    the literal a `Some(...)` holds: the slot's payload directs it
# --------------------------------------------------------------------------------------------
LITERALS: Dict[str, Dict[str, object]] = {
    "7": {"text": "7", "type": "int", "value": 7, "literal": True, "none": ""},
    "300": {"text": "300", "type": "int", "value": 300, "literal": True, "none": ""},
    "-1": {"text": "-1", "type": "int", "value": -1, "literal": True, "none": ""},
    "3000000000": {"text": "3000000000", "type": "int64", "value": 3000000000, "literal": True, "none": ""},
    "1.5": {"text": "1.5", "type": "float", "value": 1.5, "literal": True, "none": ""},
    "const int": {"text": "K", "type": "int", "value": 7, "literal": False, "none": ""},
    "const int64": {"text": "W", "type": "int64", "value": 7, "literal": False, "none": ""},
    "None": {"text": "None", "type": None, "value": None, "literal": True, "none": "bare"},
    "None()": {"text": "None()", "type": None, "value": None, "literal": True, "none": "call"},
    "Some(7)": {"text": "Some(7)", "type": "strict(int)", "value": None, "literal": False, "none": "", "wraps": "7"},
}

# The positions. `code` is what a refused conversion is reported with there.
SLOTS: Dict[str, Dict[str, object]] = {
    "decl": {"code": "SPY0220"},  # t: T = s
    "store": {"code": "SPY0220"},  # t = s
    "field": {"code": "SPY0220"},  # b.v = s
    "arg": {"code": "SPY0220"},  # show(s)
    "return": {"code": "SPY0260"},  # return s
    "element": {"code": "SPY0220"},  # t: list[T] = [s]
    "arm": {"code": "SPY0220"},  # t: T = s if c else t0
}
# Two values with no slot to direct them: one's type is the common type if it accepts the other (R-W).
#   wraps   a `T?` accepts any value there, which no slot of its type does
#   mutual  two types that accept each other are one: the type whose slot needs no check (R-W names neither)
JOINS: Dict[str, Dict[str, object]] = {
    "conditional": {"wraps": False, "mutual": True},  # a if c else b
    "display": {"wraps": False, "mutual": True},  # [a, b]
}

LEFT_OUT: Dict[str, str] = {
    "a `T | None` of a reference type as the argument of an `IEnumerable`": "one CLR type with and without it, so "
    "`IEnumerable[D | None]` into `IEnumerable[D]` runs today and `accepts` refuses it; as ruled the `None` inside would "
    "pass no check, which no sentence decides",
    "a CLR parameter": "a value crosses it by C#'s own overload resolution; the overload slice's",
    "which overload a call picks": "the next slice: it ranks the conversions this one decides",
    "a function type": "its parameters are compared in either direction by design (function_types.md), a relation "
    "of its own; the lambda slice's (#2394)",
    "`T !E`": "a second strict wrapper; a generic parameter's slot and its inference come with it",
    "a user's `__implicit__`": "a row of the relation that a program adds",
    "a display or a comprehension as the source": "the slot directs its elements (R-W), each of them an `element` shape",
    "the narrower and wider integers (int8, int16, uint16)": "the same two properties at other widths",
    "a CLR `char`": "no Sharpy spelling of its own (primitive_types.md)",
}


@dataclass(frozen=True)
class Shape:
    source: str  # a row of TYPES (a variable) or of LITERALS
    target: str  # a row of TYPES; for a common type, the second source
    slot: str

    def key(self) -> str:
        return f"{self.source} & {self.target} @ {self.slot}" if self.joins else f"{self.source} -> {self.target} @ {self.slot}"

    @property
    def joins(self) -> bool:
        return self.slot in JOINS


def shapes() -> Iterator[Shape]:
    for source, target in itertools.product([*TYPES, *LITERALS], TYPES):
        every = TYPES[target]["every"] and (source in LITERALS or TYPES[source]["every"])
        for slot in SLOTS:
            if slot == "decl" or every:
                yield Shape(source, target, slot)
    for (a, b), slot in itertools.product(itertools.product([*(t for t in TYPES if TYPES[t]["every"]), "None"], repeat=2), JOINS):
        if a != "None" or b != "None":
            yield Shape(a, b, slot)


# --------------------------------------------------------------------------------------------
# The program a shape is.
# --------------------------------------------------------------------------------------------
PRELUDE = '''from system.collections.generic import IEnumerable
const K: int = 7
const W: int64 = 7
interface IShape:
    def area(self) -> int: ...
class Base:
    def __repr__(self) -> str:
        return "base"
class Derived(Base, IShape):
    def area(self) -> int:
        return 1
    def __repr__(self) -> str:
        return "derived"
class Other:
    def __repr__(self) -> str:
        return "other"
struct Point(IShape):
    def area(self) -> int:
        return 2
    def __repr__(self) -> str:
        return "point"
enum Color:
    RED = 1
'''
_VALUES = {"float32": "1.5", "float": "1.5", "decimal": "1.5", "bool": "True", "str": '"a"', "object": "Other()",
           "IShape": "Derived()", "Color": "Color.RED"}  # fmt: skip


def value_of(t: Ty) -> str:
    if t.head in _VALUES:
        return _VALUES[t.head]
    if t.head in NUMERIC:
        return "7"
    if t.head == "loose":
        return value_of(t.args[0])
    if t.head == "strict":
        return f"Some({value_of(t.args[0])})"
    if t.head in ("list", "Seq"):
        return f"[{value_of(t.args[0])}]"
    if t.head == "tuple":
        return f"({', '.join(value_of(a) for a in t.args)})"
    return f"{t.head}()"


def _needs(text: str) -> str:
    """The prelude's declarations a program names (each is a block of its own)."""
    blocks: List[List[str]] = []
    for line in PRELUDE.splitlines():
        if line.startswith((" ", "\t")):
            blocks[-1].append(line)
        else:
            blocks.append([line])
    kept: List[str] = []
    for block in reversed(blocks):
        name = block[0].replace("(", " ").replace(":", " ").split()[-1 if block[0].startswith("from") else 1]
        if re.search(rf"\b{name}\b", text + "\n".join(kept)):
            kept = block + kept
    return "\n".join(kept) + ("\n" if kept else "")


def render(s: Shape) -> str:
    a = LITERALS[s.source]["text"] if s.source in LITERALS else "s"
    params: List[Tuple[str, str]] = []  # (the parameter, its argument)
    if s.source in TYPES:
        t = TYPES[s.source]["type"]
        params.append((f"s: {t.spelled}", value_of(t)))
    before: List[str] = []
    if s.joins:
        b = LITERALS[s.target]["text"] if s.target in LITERALS else "u"
        if s.target in TYPES:
            u = TYPES[s.target]["type"]
            params.append((f"u: {u.spelled}", value_of(u)))
        if s.slot == "conditional":
            params.append(("c: bool", ""))
            body = [f"t = {a} if c else {b}", "print(t)"]
        else:
            body = [f"t = [{a}, {b}]", "print(t[0])", "print(t[1])"]
    else:
        target = TYPES[s.target]["type"]
        spelled, other = target.spelled, value_of(target)
        body = {
            "decl": [f"t: {spelled} = {a}", "print(t)"],
            "store": [f"t = {a}", "print(t)"],
            "field": [f"b.v = {a}", "print(b.v)"],
            "arg": [f"show({a})"],
            "return": [f"return {a}"],
            "element": [f"t: list[{spelled}] = [{a}]", "print(t[0])"],
            "arm": [f"t: {spelled} = {a} if c else u", "print(t)"],
        }[s.slot]
        if s.slot == "store":
            params.append((f"t: {spelled}", other))
        elif s.slot == "field":
            before = ["class Box:", f"    v: {spelled}", f"    def __init__(self, v: {spelled}) -> None:", "        self.v = v"]
            params.append(("b: Box", f"Box({other})"))
        elif s.slot == "arg":
            before = [f"def show(t: {spelled}) -> None:", "    print(t)"]
        elif s.slot == "arm":
            params += [(f"u: {spelled}", other), ("c: bool", "True")]
    returns = TYPES[s.target]["type"].spelled if s.slot == "return" else "None"
    lines = before + [f"def f({', '.join(p for p, _ in params)}) -> {returns}:"] + ["    " + line for line in body]
    lines += ["def main() -> None:"]
    for c in ("True", "False") if s.slot == "conditional" else ("",):
        call = f"f({', '.join(v or c for _, v in params)})"
        lines += ["    " + (f"print({call})" if s.slot == "return" else call)]
    text = "\n".join(lines) + "\n"
    return _needs(text) + text


TYPE_RE = re.compile(r"Cannot assign type '([^']+)' to variable of type 'Hole'")


def probe(s: Shape) -> Optional[Tuple[str, str, "re.Pattern[str]"]]:
    """For a common type, the same program with `t` stored where no value fits: the refusal names the type `t`
    was given, which a printed value does not show (a `Derived` prints alike as a `Base`)."""
    if not s.joins:
        return None
    first, print_t, rest = render(s).partition("    print(t")
    return "type", "class Hole:\n    pass\n" + first + "    hole: Hole = t\n" + print_t + rest, TYPE_RE
SAID = {"int": "int32", "float": "float64"}  # a type the compiler's messages name by its CLR width


def called(t: Ty) -> str:
    """The type as the compiler's messages write it."""
    return SAID.get(t.head, Ty(t.head, tuple(Ty(called(x)) for x in t.args)).spelled)


def named(s: Shape, t: Ty) -> str:
    """The type of `t` in the program of a join whose common type is `t`, as the compiler's message writes it."""
    return f"list[{called(t)}]" if s.slot == "display" else called(t)


# ---- C#: the relation the compiler's output is checked with (Axiom 1) --------------------------
CLR = {"uint8": "System.Byte", "int": "System.Int32", "uint32": "System.UInt32", "int64": "System.Int64",
       "uint64": "System.UInt64", "float32": "System.Single", "float": "System.Double", "decimal": "System.Decimal",
       "bool": "System.Boolean", "str": "System.String", "object": "System.Object",
       "loose": "System.Nullable`1", "list": "System.Collections.Generic.List`1",
       "Seq": "System.Collections.Generic.IEnumerable`1"}  # fmt: skip


def clr(t: Ty) -> str:
    """What `typeof` prints for the type in the C# twin."""
    return CLR.get(t.head, t.head) + (f"[{','.join(clr(a) for a in t.args)}]" if t.args else "")


CS = {"uint8": "byte", "int": "int", "uint32": "uint", "int64": "long", "uint64": "ulong", "float32": "float",
      "float": "double", "decimal": "decimal", "bool": "bool", "str": "string", "object": "object", "Base": "Base",
      "Derived": "Derived", "Other": "Other", "IShape": "IShape", "Point": "Point", "Color": "Color"}  # fmt: skip
CS_PRELUDE = ("using System;\nusing System.Collections.Generic;\ninterface IShape { }\nclass Base { }\n"
              "class Derived : Base, IShape { }\nclass Other { }\nstruct Point : IShape { }\nenum Color { RED }\n")  # fmt: skip


def _cs(t: Ty) -> Optional[str]:
    if t.head in CS or t.head in VARIABLES:
        return CS.get(t.head, t.head)
    inner = [_cs(a) for a in t.args]
    if None in inner or t.head == "strict" or t.head == "loose" and (holds(t) or not is_value(t)):
        return None
    return {"loose": f"{inner[0]}?", "list": f"List<{inner[0]}>", "Seq": f"IEnumerable<{inner[0]}>",
            "tuple": f"({', '.join(inner)})"}[t.head]  # fmt: skip


def no_csharp(s: Shape) -> Optional[str]:
    """None where C# answers the same question; else why not. C# is asked once per pair, at a declaration."""
    if s.slot not in ("decl", "conditional"):
        return "C# is asked at a declaration and a conditional"
    for name in (s.source, s.target):
        if name in LITERALS:
            if LITERALS[name]["none"] == "call" or "Some" in name:
                return "C# has no `Optional[T]`"
        elif _cs(TYPES[name]["type"]) is None:
            return "a `T?` is Sharpy's own type, and a reference type's `T | None` is a C# annotation"
    return None


def cs_value(name: str, variable: str) -> Tuple[str, str]:
    """A literal, or a variable of the type, in C#: what to write for it, and the variable's declaration."""
    if name in LITERALS:
        text = str(LITERALS[name]["text"]) + ("L" if LITERALS[name]["type"] == "int64" and LITERALS[name]["literal"] else "")
        return {"None": "null"}.get(text, text), ""
    t = _cs(ty(name))
    return variable, f"{t} {variable} = default({t});"


def render_cs(s: Shape) -> str:
    (a, first), (b, second) = cs_value(s.source, "s"), cs_value(s.target, "u")
    body = f"bool c = args.Length == 0; {second} var t = c ? {a} : {b};" if s.joins else f"{_cs(TYPES[s.target]['type'])} t = {a};"
    name = "static Type Of<T>(T t) => typeof(T); " if s.joins else ""
    return (CS_PRELUDE + "static class P { const int K = 7; const long W = 7; " + name + "static void Main(string[] args) { "
            + f"{first} {body} Console.WriteLine({'Of(t)' if s.joins else 1}); }} }}\n")  # fmt: skip


# --------------------------------------------------------------------------------------------
# Facts: what the claims read.
# --------------------------------------------------------------------------------------------
@dataclass(frozen=True)
class Model:
    numeric: Mapping[str, Mapping[str, object]]
    heads: Mapping[str, Mapping[str, object]]
    literals: Mapping[str, Mapping[str, object]]
    slots: Mapping[str, Mapping[str, object]]
    joins: Mapping[str, Mapping[str, object]]
    claims: Tuple[Claim, ...] = ()


@dataclass(frozen=True)
class Source:
    """What a shape converts: its type (None for `None` and `None()`) and, for a constant, its value."""

    type: Optional[Ty]
    value: object = None
    literal: bool = False
    none: str = ""
    wraps: Optional["Source"] = None


def source_of(name: str, model: "Model") -> Source:
    """A literal, or a variable of the type."""
    row = model.literals.get(name)
    if row is None:
        return Source(ty(name))
    return Source(ty(row["type"]) if row["type"] else None, row["value"], bool(row["literal"]), str(row["none"]),
                  source_of(row["wraps"], model) if row.get("wraps") else None)  # fmt: skip


@dataclass(frozen=True)
class Facts:
    source: Source
    target: Optional[Ty]
    slot: str
    stage: str
    model: Model = field(repr=False)
    other: Optional[Source] = None  # the second value of a common type

    # ---- properties of the two types --------------------------------------------------------
    def head(self, t: Optional[Ty], prop: str) -> object:
        return self.model.heads[t.head][prop] if t is not None else False

    def of(self, prop: str) -> object:
        """A property of the source's type."""
        return self.head(self.source.type, prop)

    def to(self, prop: str) -> object:
        """A property of the target's type."""
        return self.head(self.target, prop)

    def numbers(self) -> Optional[Tuple[Mapping[str, object], Mapping[str, object]]]:
        a, b = self.source.type, self.target
        if a is None or b is None or a.head not in self.model.numeric or b.head not in self.model.numeric:
            return None
        return self.model.numeric[a.head], self.model.numeric[b.head]

    @property
    def same(self) -> bool:
        return self.source.type == self.target

    @property
    def wraps(self) -> bool:
        return bool(self.of("loose") or self.of("strict") or self.to("loose") or self.to("strict"))

    @property
    def widens(self) -> bool:
        """Every value of the source's number type is one of the target's (an integer into a binary float or
        a decimal counts, "even where precision may be lost")."""
        pair = self.numbers()
        if pair is None:
            return False
        a, b = pair
        if a["family"] == b["family"]:
            return a["bits"] <= b["bits"] and (b["signed"] or not a["signed"])
        return a["family"] == "integer"

    @property
    def fits(self) -> bool:
        """The source is a constant integer whose value the target's integer type holds, and may convert by it."""
        pair, value = self.numbers(), self.source.value
        if pair is None or not isinstance(value, int) or pair[1]["family"] != "integer":
            return False
        low = -(2 ** pair[1]["bits"]) if pair[1]["signed"] else 0
        if not low <= value < 2 ** pair[1]["bits"]:
            return False
        # an int64 constant that is not a literal converts to uint64 alone (C# §10.2.11)
        return self.source.literal or pair[0]["bits"] <= 31 or (not pair[1]["signed"] and pair[1]["bits"] == 64)

    @property
    def reshapes(self) -> bool:
        """The source is a float literal, which takes the slot's own floating type."""
        pair = self.numbers()
        return pair is not None and self.source.literal and isinstance(self.source.value, float) and pair[1]["family"] != "integer"

    def stands(self, a: Ty, b: Ty) -> bool:
        """A reference of type `a` is one of type `b` as it is: the type itself, a base, a base's argument that
        may vary. Only a reference varies (C# §18.2.3.3): an `IEnumerable[int]` is no `IEnumerable[object]`."""
        if a == b:
            return True
        if a.head != b.head and b.head not in self.head(a, "bases"):
            return False
        return len(a.args) == len(b.args) and (not b.args or self.head(b, "args") == "out" and all(
            x == y or not self.is_value(x) and (bool(self.head(y, "top")) or self.stands(x, y))
            for x, y in zip(a.args, b.args)))  # fmt: skip

    def is_value(self, t: Ty) -> bool:
        """A value type, and so the `T | None` of one (`Nullable<T>`)."""
        return self.is_value(t.args[0]) if self.head(t, "loose") else bool(self.head(t, "value"))

    @property
    def derives(self) -> bool:
        a, b = self.source.type, self.target
        return a is not None and b is not None and a.head != b.head and self.stands(a, b)

    @property
    def varies(self) -> bool:
        """One generic type with other arguments, each of which its declaration lets stand for the target's."""
        a, b = self.source.type, self.target
        return a is not None and b is not None and a != b and a.head == b.head and self.stands(a, b)

    @property
    def rebuilt(self) -> bool:
        """A value made of values (a tuple), each of which converts."""
        a, b = self.source.type, self.target
        return (a is not None and b is not None and a != b and a.head == b.head and self.of("args") == "each"
                and len(a.args) == len(b.args)
                and all(accepts(Source(x), y, self.stage, self.model) for x, y in zip(a.args, b.args)))  # fmt: skip

    # ---- the relation, one payload down -----------------------------------------------------
    def payload(self, source: bool, target: bool) -> bool:
        """The relation between the payloads: of the source, of the target, or of both."""
        s, t = self.source, self.target
        if source:
            s = replace(s, type=s.type.args[0])
        if target:
            t = t.args[0]
        return accepts(s, t, self.stage, self.model)

    # ---- a common type ----------------------------------------------------------------------
    @property
    def common(self) -> Optional[Ty]:
        """The type of one of the two values, where it accepts the other (R-W); None where neither does."""
        pair = (self.source, self.other)
        if any(x.none == "bare" for x in pair):
            return None  # "`None` is untyped and has no best common type with any value"
        return common(pair, self.stage, self.model, **self.model.joins[self.slot])


def common(values: Sequence[Source], stage: str, model: Model, wraps: bool = False, mutual: bool = True) -> Optional[Ty]:
    """The type of the one value that takes each of the others; of two such, the one whose slot needs no check."""
    found: Dict[Ty, bool] = {}
    for one in values:
        if one.type is not None:
            hows = [conversion(x, one.type, stage, model) or ("wrapped" if wraps and model.heads[one.type.head]["strict"] else None)
                    for x in values if x is not one]  # fmt: skip
            if None not in hows:
                found.setdefault(one.type, CHECKED in hows)
    return min(found, key=found.__getitem__) if found and (mutual or len(found) == 1) else None


def facts(s: Shape, stage: str = "today", model: Optional[Model] = None) -> Facts:
    model = BASE if model is None else model
    if s.joins:
        return Facts(source_of(s.source, model), None, s.slot, stage, model, source_of(s.target, model))
    return Facts(source_of(s.source, model), TYPES[s.target]["type"], s.slot, stage, model)


# --------------------------------------------------------------------------------------------
# Claims. A guard reads the facts, never the name of a type, a literal or a position.
# --------------------------------------------------------------------------------------------
DOC = "docs/language_specification/"
OR = DOC + "overload_resolution.md"
IL = DOC + "integer_literals.md"
NT = DOC + "nullable_types.md"
TO = DOC + "tagged_unions_optional.md"
GV = DOC + "generic_variance.md"
RY = "docs/process/rulings/rulings.yaml"
MEASURED = "no sentence; measured"
CONVERT, COMMON = ("convert",), ("common",)
CHECKED = "payload, if there is one"  # accepted, and wrong where the value is `None`
NOT_OPTIONAL, NONE_REFUSED, EMPTY_REFUSED, NO_COMMON = "SPY0604", "SPY0229", "SPY0244", "SPY0227"


def _code(f: Facts) -> str:
    return str(f.model.slots[f.slot]["code"])


def _refused(s, f: Facts) -> Verdict:
    return refuse(_code(f))


def _typed(f: Facts) -> bool:
    """The source has a type of its own, and neither side wraps a payload."""
    return f.source.type is not None and not f.wraps


CLAIMS: List[Claim] = [
    Claim("identity", "A3", f"{OR}: a type converts to itself (the identity match)",
          CONVERT, lambda s, f: f.same, lambda s, f: run("as is")),
    # ---- numbers ---------------------------------------------------------------------------
    Claim("number-widens", "A1",
          f"{OR}: any integer converts to a wider one of its sign, an unsigned one to a signed integer strictly wider "
          "than it, any integer to a floating type or `decimal`, `float32` to `float`",
          CONVERT, lambda s, f: f.widens and not f.same, lambda s, f: run("converted")),
    Claim("number-does-not-narrow", "A1",
          f"{OR}: narrowing conversions are never implicit; a signed integer never converts to an unsigned one; "
          "`decimal` and the binary floats never convert to each other",
          CONVERT, lambda s, f: f.numbers() is not None and not f.widens and not f.fits and not f.reshapes, _refused),
    Claim("constant-fits", "A1",
          f"{IL}: an unsuffixed literal converts by its value, wherever it is stored; {OR}: a `const` reference "
          "participates (C# §10.2.11)",
          CONVERT, lambda s, f: f.fits and not f.widens, lambda s, f: run("converted")),
    Claim("float-literal-takes-the-slot", "A1",
          f"{DOC}float_literals.md: an unsuffixed float literal may narrow to `float32` or `decimal` at every store "
          "position",
          CONVERT, lambda s, f: f.reshapes and not f.same and not f.widens, lambda s, f: run("converted")),
    # ---- nominal types ---------------------------------------------------------------------
    Claim("to-object", "A1", f"{DOC}type_hierarchy.md: all primitives and all Sharpy-defined types are assignable to `object`",
          CONVERT, lambda s, f: bool(f.to("top")) and f.source.type is not None and not f.same and not f.of("loose"),
          lambda s, f: run("as is")),
    Claim("to-a-base", "A1", f"{DOC}type_casting.md: upcasts (derived to base) can be implicit through assignment",
          CONVERT, lambda s, f: f.derives, lambda s, f: run("as is")),
    Claim("type-argument-varies", "A1", f"{GV}: a covariant argument allows a more derived type where a base is expected",
          CONVERT, lambda s, f: f.varies, lambda s, f: run("as is")),
    Claim("unrelated-types", "A2",
          f"{OR}: a non-numeric type converts only to itself; {GV}: an invariant type argument requires an exact match; "
          f"{DOC}type_casting.md: a downcast is written `as!`",
          CONVERT, lambda s, f: _typed(f) and not f.same and f.numbers() is None and not f.to("top") and not f.derives
          and not f.varies and not f.rebuilt, _refused),
    Claim("tuple-converts-by-element", "A1", f"{MEASURED}: a tuple converts where each element does (C# §10.2.13)",
          CONVERT, lambda s, f: f.rebuilt, lambda s, f: run("converted"), unwritten=True),
    # ---- T | None --------------------------------------------------------------------------
    Claim("into-loose", "R-OP", f"{NT}: a `T | None` slot takes the bare value",
          CONVERT, lambda s, f: bool(f.to("loose")) and f.source.type is not None and not f.of("loose") and not f.of("strict"),
          lambda s, f: run("payload") if f.payload(False, True) else refuse(_code(f))),
    Claim("loose-to-loose", "R-OP", f"{MEASURED}: the payload's relation decides",
          CONVERT, lambda s, f: bool(f.to("loose") and f.of("loose")) and not f.same,
          lambda s, f: run("payload") if f.payload(True, True) else refuse(_code(f)), unwritten=True),
    Claim("loose-into-plain-value", "R-OP",
          f"{NT}: `T | None` is C#'s nullable; for a value type a `T?` does not convert to a `T` (C# §10.3.5)",
          CONVERT, lambda s, f: bool(f.of("loose")) and not f.to("loose") and not f.to("strict") and not f.to("top")
          and bool(f.head(f.source.type.args[0], "value")), _refused, stage="now", issue="#2674"),
    Claim("loose-into-plain-reference", "R-Z",
          "docs/design/nullability.md: today a `T | None` of a reference type is stored into a plain `T` silently",
          CONVERT, lambda s, f: bool(f.of("loose")) and not f.to("loose") and not f.to("strict")
          and (bool(f.to("top")) or not f.head(f.source.type.args[0], "value")),
          lambda s, f: run(CHECKED) if f.to("top") or f.payload(True, False) else refuse(_code(f)), stage="now", issue="#2674"),
    Claim("loose-into-plain", "R-OP",
          "docs/design/nullability.md: a `T | None` value may be stored or passed into a `T`, with a warning, and raises "
          f"`TypeError` there if it is `None` ({RY} R-OP, R-OU, R-OV)",
          CONVERT, lambda s, f: bool(f.of("loose")) and not f.to("loose") and not f.to("strict"),
          lambda s, f: run(CHECKED) if f.payload(True, False) else refuse(_code(f)), stage="pending", issue="#2674"),
    # ---- T? --------------------------------------------------------------------------------
    Claim("into-strict", "R-G",
          f"{NT}: a bare `T` is not an `Optional[T]` (SPY0604): construct it with `Some(...)`. For a value that is "
          f"no `T` either: {MEASURED}",
          CONVERT, lambda s, f: bool(f.to("strict")) and f.source.type is not None and not f.of("strict") and not f.of("loose"),
          lambda s, f: refuse(NOT_OPTIONAL)),
    Claim("loose-and-strict-do-not-cross", "R-G",
          f"{TO}: `T | None` and `T?` are different types, and neither converts to the other implicitly",
          CONVERT, lambda s, f: bool(f.of("loose") and f.to("strict") or f.of("strict") and f.to("loose")), _refused),
    Claim("strict-to-strict", "R-G", f"{GV}: `T?` is `Optional[T]`, an invariant wrapper; the code: {MEASURED}",
          CONVERT, lambda s, f: bool(f.of("strict") and f.to("strict")) and not f.same and f.source.wraps is None
          and not f.rebuilt, lambda s, f: refuse(NOT_OPTIONAL)),
    Claim("some-into-strict", "R-G", f"{TO}: `Some(v)` constructs the slot's `T?`, and the slot's payload takes `v`",
          CONVERT, lambda s, f: f.source.wraps is not None and bool(f.to("strict")) and not f.same,
          lambda s, f: run("payload") if accepts(f.source.wraps, f.target.args[0], f.stage, f.model) else refuse(_code(f))),
    Claim("strict-into-plain", "R-OP", f"{TO}: the payload is never reached implicitly: narrow it or unwrap it",
          CONVERT, lambda s, f: bool(f.of("strict")) and not f.to("strict") and not f.to("loose") and not f.to("top"), _refused),
    # ---- None and None() -------------------------------------------------------------------
    Claim("none-into-loose", "R-OP", f"{NT}: assigning `None` requires `T | None`",
          CONVERT, lambda s, f: f.source.none == "bare" and bool(f.to("null")), lambda s, f: run("none")),
    Claim("none-into-strict", "R-G", f"{NT}: bare `None` is not an `Optional[T]` (SPY0604)",
          CONVERT, lambda s, f: f.source.none == "bare" and bool(f.to("strict")), lambda s, f: refuse(NOT_OPTIONAL)),
    Claim("none-into-plain", "R-OP", f"{NT}: a type is non-nullable by default: `None` is refused (SPY0229); {DOC}type_hierarchy.md: `None` is "
          "assignable to `object?` but not to `object`",
          CONVERT, lambda s, f: f.source.none == "bare" and not f.to("strict") and not f.to("null"),
          lambda s, f: refuse(NONE_REFUSED)),
    Claim("empty-into-strict", "R-G", f"{NT}: the empty value of a `T?` is `None()`",
          CONVERT, lambda s, f: f.source.none == "call" and bool(f.to("strict")), lambda s, f: run("empty")),
    Claim("empty-elsewhere", "R-G", f"{MEASURED}: `None()` is an `Optional` constructor, and no other slot takes one",
          CONVERT, lambda s, f: f.source.none == "call" and not f.to("strict"),
          lambda s, f: refuse(EMPTY_REFUSED), unwritten=True),
    # ---- a common type ---------------------------------------------------------------------
    Claim("one-accepts-both", "R-W",
          f"{DOC}expressions.md: without a slot, if one branch's type accepts the other, that type is the result",
          COMMON, lambda s, f: f.common is not None, lambda s, f: run("common")),
    Claim("no-common-type", "R-W",
          f"{DOC}expressions.md: if neither branch accepts the other, the compiler refuses; `None` is untyped and has no "
          "best common type with any value",
          COMMON, lambda s, f: f.common is None, lambda s, f: refuse(NO_COMMON)),
]
BASE = Model(NUMERIC, HEADS, LITERALS, SLOTS, JOINS, tuple(CLAIMS))


@dataclass
class Judgement:
    shape: Shape
    fired: List[Tuple[Claim, Verdict]]
    stage: str
    facts: Facts

    @property
    def verdicts(self) -> List[Verdict]:
        kinds = {v[0] if v[0] == "run" else v for _, v in self.fired}
        return [next(v for _, v in self.fired if (v[0] if v[0] == "run" else v) == k) for k in kinds]

    @property
    def status(self) -> str:
        return {0: "gap", 1: "derived"}.get(len(self.verdicts), "clash")


def _apply(s, f: Facts) -> List[Tuple[Claim, Verdict]]:
    use = "common" if f.other is not None else "convert"
    return fire(f.model.claims, f.stage, use, s, f)


def conversion(source: Source, target: Ty, stage: str, model: Model) -> Optional[str]:
    """How a value of the source becomes one of the target's; None where it does not. The position says only
    what a refusal is reported with, so any will do."""
    fired = _apply(None, Facts(source, target, next(iter(model.slots)), stage, model))
    return next((str(v[1][0]) for _, v in fired if v[0] == "run"), None)


def accepts(source: Source, target: Ty, stage: str = "today", model: Optional[Model] = None) -> bool:
    """The relation: a value of the source may stand where the target is expected."""
    return conversion(source, target, stage, BASE if model is None else model) is not None


def refusal(source: Source, target: Ty, stage: str = "today", model: Optional[Model] = None) -> Optional[str]:
    """The code an argument of the source is refused with where the target is expected; None where it is taken."""
    fired = _apply(None, Facts(source, target, "arg", stage, BASE if model is None else model))
    return next((str(v[1]) for _, v in fired if v[0] == "refuse"), None)


def judge(s: Shape, stage: str = "today", model: Optional[Model] = None) -> Judgement:
    f = facts(s, stage, model)
    return Judgement(s, _apply(s, f), stage, f)


# --------------------------------------------------------------------------------------------
# What a run prints: the value, as the type it arrived in shows it.
# --------------------------------------------------------------------------------------------
_SHOWN = {"bool": "True", "str": "a", "object": "other", "Base": "base", "Derived": "derived", "Other": "other",
          "IShape": "derived", "Point": "point", "Color": "Color.RED"}  # fmt: skip


def shown(source: Source, target: Ty, stage: str, model: Model, inside: bool = False) -> str:
    """The source's value after its conversion to `target`. `inside` a container a value shows its `repr`."""
    t = source.type
    if source.none:
        return {"bare": "None", "call": "None" if stage == "today" and not inside else "None()"}[source.none]
    if t.head == "strict":
        inner = shown(Source(t.args[0]), t.args[0], stage, model)
        # R-CH today: `str` of an Optional is its payload's; R-QY as ruled: its constructor spelling
        return inner if stage == "today" and not inside else f"Some({inner})"
    if t.head == "loose":
        return shown(Source(t.args[0]), target.args[0] if target.head == "loose" else target, stage, model, inside)
    if target.head == "loose":
        return shown(source, target.args[0], stage, model, inside)
    if t.head in model.numeric:
        value = source.value
        if value is None:
            value = 7 if model.numeric[t.head]["family"] == "integer" else 1.5
        digits = model.numeric.get(target.head, {}).get("digits")
        if digits and abs(value) >= 10**digits:
            return re.sub(r"\.?0*e", "e", f"{value:.15e}")
        return repr(float(value)) if digits else str(value)
    if t.head in ("list", "Seq"):
        return f"[{shown(Source(t.args[0]), t.args[0], stage, model, True)}]"
    if t.head == "tuple":
        return f"({', '.join(shown(Source(a), a, stage, model, True) for a in t.args)})"
    return repr(_SHOWN[t.head]) if inside and t.head == "str" else _SHOWN[t.head]


def predict(j: Judgement) -> str:
    """The observation a derived judgement predicts (ruling_evidence's spelling)."""
    (v,) = j.verdicts
    if v[0] == "refuse":
        return f"refused:{v[1]}"
    f = j.facts
    if f.other is not None:
        return "runs:" + "".join(shown(x, f.common, j.stage, f.model) + "\n" for x in (f.source, f.other))
    return "runs:" + shown(f.source, f.target, j.stage, f.model) + "\n"


def with_cell(table: str, row: str, prop: str, value: object, model: Optional[Model] = None) -> Model:
    return pieces.with_cell(BASE if model is None else model, table, row, prop, value)


# --------------------------------------------------------------------------------------------
# Where the compiler is not the model: the cells it has instead, and what it then accepts and C# has no
# conversion for.
# --------------------------------------------------------------------------------------------
def _no_csharp_conversion(f: Facts) -> bool:
    """The program was accepted with an `Optional<T>` made of a value C# does not convert to one."""
    target = f.target if f.other is None else f.common
    if not f.model.heads[target.head]["strict"]:
        return False
    for source in (f.source, f.other) if f.other is not None else (f.source,):
        if source.type is None or source.type == target or source.wraps is not None:
            continue
        if f.head(source.type, "strict") or not accepts(source, target.args[0], f.stage, f.model):
            return True
    return False


DIVERGENCES: Tuple[Divergence, ...] = (
    Divergence("an-optional-varies", "#2961",
               "a `T?` is accepted for a `U?` where a `T` is for a `U`; `Optional<T>` has no such conversion, so Roslyn "
               "refuses it (CS0029, CS1503, CS1950 behind SPY0908)",
               (("heads", "strict", "args", "each"),)),
    Divergence("none-is-an-object", "#2674", "a bare `None` is stored in an `object`", (("heads", "object", "null", True),)),
    Divergence("a-common-type-wraps", "#2961",
               "a `T?` is taken for the common type of itself and any other value but a bare `None`, related or not; where the value is no "
               "`T`, Roslyn refuses it (CS0173, CS1950 behind SPY0908), and where it is one the program runs, "
               "though no slot takes a bare `T` into a `T?`",
               tuple(("joins", j, "wraps", True) for j in JOINS)),
    Divergence("two-that-accept-each-other", "#2674",
               "two types that accept each other have no common type: a class and its `T | None`",
               tuple(("joins", j, "mutual", False) for j in JOINS)),
    Divergence("csharp-makes-no-such-optional", "#2961",
               "a program accepted by one of the cells above, where `Optional<T>` has no conversion from the value: "
               "the C# is refused (SPY0908)",
               guard=lambda s, f: _no_csharp_conversion(f), seen="crashes:SPY0908"),
)  # fmt: skip


def compiler(without: str = "") -> Model:
    return pieces.compiler(BASE, DIVERGENCES, without)


COMPILER = compiler()


def today(s: Shape, model: Optional[Model] = None, without: str = "") -> str:
    """What the compiler does with a shape today."""
    j = judge(s, "today", COMPILER if model is None else model)
    return pieces.lowered(DIVERGENCES, s, j.facts, predict(j), without)


def flips() -> Iterator[Tuple[Tuple[str, str, str, str], Model]]:
    """Every cell of the tables a claim reads, changed one at a time: ((table, row, property, which), the
    model). A boolean is turned, a base taken out, an integer's sign or a number's place among the widths of
    its family changed, a number moved to another family, what the arguments allow given each other value.
    Not turned: a cell no claim reads (the sign of a float, whether a type is a value type where no
    `T | None` or `IEnumerable[T]` of the slice holds it), and a wrapper made of a type with no payload."""
    widths = {f: [r["bits"] for r in NUMERIC.values() if r["family"] == f] for f in ("integer", "binary", "decimal")}
    for name, row in NUMERIC.items():
        if row["family"] == "integer":
            yield ("numeric", name, "signed", ""), with_cell("numeric", name, "signed", not row["signed"])
        if len(widths[row["family"]]) > 1:
            bits = 1000 if row["bits"] == min(widths[row["family"]]) else 1
            yield ("numeric", name, "bits", str(bits)), with_cell("numeric", name, "bits", bits)
        for family in widths:
            if family != row["family"]:
                yield ("numeric", name, "family", family), with_cell("numeric", name, "family", family)
    held = {t["type"].args[0].head for t in TYPES.values() if t["type"].head in ("loose", "Seq")}
    for name, row in HEADS.items():
        for prop in ("value", "top", "loose", "strict", "null"):
            if name in held if prop == "value" else row[prop] or prop in ("top", "null"):
                yield ("heads", name, prop, ""), with_cell("heads", name, prop, not row[prop])
        for base in row["bases"]:
            yield ("heads", name, "bases", base), with_cell(
                "heads", name, "bases", tuple(b for b in row["bases"] if b != base))  # fmt: skip
        if not row["loose"] and any(t["type"].head == name and t["type"].args for t in TYPES.values()):
            for allows in ("exact", "out", "each"):
                if allows != row["args"]:
                    yield ("heads", name, "args", allows), with_cell("heads", name, "args", allows)
    for name, row in LITERALS.items():
        if row["value"] is not None:
            yield ("literals", name, "literal", ""), with_cell("literals", name, "literal", not row["literal"])
    for name, row in JOINS.items():
        for prop in ("wraps", "mutual"):
            yield ("joins", name, prop, ""), with_cell("joins", name, prop, not row[prop])
