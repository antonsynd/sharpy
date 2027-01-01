"""Piece 7 of the semantic model, slice 2: which of several overloads a call picks.

overload_resolution.md answers it in two steps, which candidates are applicable and which of those is best, and
method_overloading.md says which candidates may stand beside each other. This slice adds only the ranking. Which
argument fills which parameter of a candidate is slice 1 (`calls.judge`), and whether it converts to the parameter's
type is slice 1 of piece 6 (`typemodel.conversion`): a candidate is applicable where both say yes.

    ROUTES    the callees, each with how its candidates are written and called. The claim is that it changes nothing.
    CRITERIA  the ways one candidate is better than another, in the order C# asks them: each a comparison of two candidates
              at one argument, or as a whole.
    CLAIMS    one record per sentence, a guard over the facts and a verdict (binding.py's types).

A shape is a route, the candidates in the order they are declared, and the arguments. "Where Sharpy and C# could
disagree, match C#", so Roslyn is the oracle: it resolves the same call of the same signatures, and where the page's own
order of the criteria gives another candidate the model has C#'s (semantic-model.md, Piece 7). Python has no overloads.
"""

from __future__ import annotations

import itertools
import re
from dataclasses import dataclass, field, replace
from functools import cached_property, lru_cache
from typing import Callable, Dict, Iterator, List, Mapping, Optional, Tuple

from . import calls, typemodel
from .binding import Claim, Verdict, fire, refuse, run
from .csharp import _ind
from .typemodel import LITERALS, Source, Ty, ty

PYTHON = False  # "Overloading is a .NET-side concept": a later `def` rebinds the name

VARIABLE = "T"  # the head of a type parameter


@dataclass(frozen=True)
class Param:
    type: str  # typemodel.ty's spelling; `T` is the candidate's own type parameter
    name: str = "a"
    kind: str = "plain"  # a row of calls.KINDS
    optional: bool = False


Candidate = Tuple[Param, ...]


@dataclass(frozen=True)
class Arg:
    source: str  # a type (a variable of it), or a row of typemodel.LITERALS
    name: str = ""  # the keyword


@dataclass(frozen=True)
class Shape:
    route: str
    candidates: Tuple[Candidate, ...]
    args: Tuple[Arg, ...]

    def key(self) -> str:
        given = ", ".join((f"{a.name}=" if a.name else "") + a.source for a in self.args)
        return f"{self.route} " + " | ".join(f"({label(c)})" for c in self.candidates) + f" <- ({given})"


def _listed(c: Candidate, spelled: Callable[[str], str], default: Callable[[str], str]) -> str:
    out: List[str] = []
    for p in c:
        if p.kind == "named" and not any(x.startswith("*") for x in out):
            out.append("*")
        out.append(("*" if p.kind == "rest" else "") + f"{p.name}: {spelled(p.type)}" + (default(p.type) if p.optional else ""))
    return ", ".join(out)


def label(c: Candidate) -> str:
    """A candidate's name in a key, and what its body prints."""
    return _listed(c, str, lambda _: "=")


def ran(c: Candidate) -> str:
    """What is observed where the candidate runs."""
    return f"runs:{label(c) or '-'}\n"


# --------------------------------------------------------------------------------------------
# Definitions: what is called.
#
#   one     a function's body: it allows one candidate only
#   code    what an argument no candidate takes is refused with
#   lone    an operator: its one operand is the one argument, written without a name
#   bare    it has no type parameter of its own (generics.md): a constructor, an operator, an indexer
#   parted  the first candidate is the base class's, the others the derived class's
# --------------------------------------------------------------------------------------------
def _r(
    one: bool = False, code: str = "SPY0220", lone: bool = False, bare: bool = False, parted: bool = False
) -> Dict[str, object]:
    return {"one": one, "code": code, "lone": lone, "bare": bare, "parted": parted}


ROUTES: Dict[str, Dict[str, object]] = {
    "function": _r(),
    "nested": _r(one=True),
    **{r: _r() for r in ("method", "self", "inherited", "static", "interface", "call")},
    **{r: _r(bare=True) for r in ("constructor", "struct", "self-init", "super-init")},
    "split": _r(parted=True),
    "add": _r(code="SPY0222", lone=True, bare=True),  # arithmetic_operators.md
    "getitem": _r(lone=True, bare=True),
}  # fmt: skip

LEFT_OUT: Dict[str, str] = {
    "`super().m`": "it calls the method that is overridden (inheritance.md), which is one callee: slice 1",
    "a type parameter of a constructor, an operator or an indexer": "the first two have none of their own "
    "(SPY0705), and C# has no generic indexer; the class's is the next slice's",
    "a CLR member and a builtin": "criterion 4 (CLR-level specificity) ranks types that have one Sharpy spelling, which no "
    "two Sharpy candidates can have (SPY0701); the candidates are the library's",
    "a lambda argument": "R-JP; the lambda slice's (#2394)",
    "a display as an argument": "it is typed alone (the page's second section), then it is a variable of that type",
    "a struct made of nothing": "slice 1: `C()` takes no candidate that is written",
    "a spread argument": "slice 1 gives what it fills, and its items are values like any other",
    "a candidate with two type parameters, a constraint or written type arguments": "the next slice, which is inference",
    "`T !E`, `tuple`, a user's `__implicit__`": "typemodel.LEFT_OUT",
    "`object` beside a type parameter for None": "a type parameter takes its type from a value, and `None` has none",
    "a type parameter in two parameters, or in a `*rest`": "what several arguments say of it together, or none, is "
    "inference, the next slice's",
    "two `*rest` of different types that take nothing": "no argument compares them, and the page has no rule; Roslyn still takes "
    "the narrower: of `f(*xs: Base)` and `f(*xs: Derived)`, `f()` runs the second",
    "three candidates": "the best of them is the one better than each other, which two at a time decide; but for an override "
    "in the derived class, which C# asks as the base class's",
}


# --------------------------------------------------------------------------------------------
# The shapes.
# --------------------------------------------------------------------------------------------
# One parameter: the types a pair of candidates is made of, and what is passed. Every pair is asked with every source at
# least one of the two takes, and with `None`, in both orders of declaration.
NUMBERS = ("uint8", "int", "int64", "uint64", "float32", "float", "decimal")
ONE = (*NUMBERS, "str", "object", "Base", "Derived", "IShape", "loose(int)", "loose(int64)", "strict(int)",
       "list(int)", "Seq(int)", "Seq(Base)")  # fmt: skip
GENERIC = ("T", "list(T)", "Seq(T)", "list(list(T))")
VARIABLES = (*NUMBERS, "bool", "str", "Base", "Derived", "Point", "loose(int)", "strict(int)", "list(int)", "list(Derived)",
             "list(list(int))")  # fmt: skip
REFUSED = (("int", "str", "Base"), ("str", "Base", "7"), ("int", "str", "None"), ("strict(int)", "str", "None"),
           ("int", "str", "None()"), ("int", "loose(int)", "None()"), ("int", "loose(int)", "Some(7)"),
           ("int", "strict(int)", "str"), ("int", "uint8", "1.5"), ("int", "decimal", "1.5"), ("str", "float32", "1.5"),
           ("uint8", "str", "300"), ("uint8", "uint64", "-1"))  # fmt: skip
SAME = (("int", "int"), ("str", "loose(str)"), ("Base", "loose(Base)"), ("list(int)", "list(int)"), ("T", "T"))


def source_of(name: str) -> Source:
    """What is passed. "A candidate set contributes no contextual type to any argument", so a float literal is a `float` and
    takes no slot's type; an integer constant converts by its value, which the page lists."""
    if name not in LITERALS:
        return Source(ty(name))
    found = typemodel.source_of(name, typemodel.BASE)
    return replace(found, literal=False) if isinstance(found.value, float) else found


def _taken(target: str, source: str) -> bool:
    return closed(ty(target), source_of(source)) is not None


def _one(source: str, name: str = "") -> Tuple[Arg, ...]:
    return (Arg(source, name),)


def _both(route: str, x: Candidate, y: Candidate, args: Tuple[Arg, ...]) -> Iterator[Shape]:
    yield from (Shape(route, pair, args) for pair in ((x, y), (y, x)))


def _singles() -> Iterator[Shape]:
    sources = (*VARIABLES, *LITERALS)
    pairs = [*itertools.combinations(ONE, 2), *itertools.product(GENERIC, ("int", "object", "list(int)", "Seq(int)")),
             *itertools.combinations(GENERIC, 2)]  # fmt: skip
    for (a, b), source in itertools.product(pairs, sources):
        if source == "str" and "Seq" in a + b:
            continue  # a `str` is a sequence of CLR `char`, which is outside the types of the slice
        if _taken(a, source) or _taken(b, source) or source == "None":
            yield from _both("function", (Param(a),), (Param(b),), _one(source))
    for a, b, source in REFUSED:
        yield from _both("function", (Param(a),), (Param(b),), _one(source))
    for a, b in SAME:
        yield Shape("function", ((Param(a),), (Param(b),)), _one("7"))


def _crosses() -> Iterator[Shape]:
    """Two parameters of numbers, where one candidate can be better at one and the other at the other."""
    signatures = [(Param(x), Param(y, "b")) for x, y in itertools.product(("int", "int64", "float"), repeat=2)]
    for x, y in itertools.permutations(signatures, 2):
        for s, t in itertools.product(("7", "uint8", "int64"), repeat=2):
            yield Shape("function", (x, y), (Arg(s), Arg(t)))
    for x, y in itertools.permutations(((Param("int"), Param("str", "b")), (Param("str"), Param("int", "b"))), 2):
        for s, t in itertools.product(("7", "str", "Base"), repeat=2):
            yield Shape("function", (x, y), (Arg(s), Arg(t)))


def _p(text: str) -> Candidate:
    """`a b= *rest * c`: parameters of `int`."""
    out, kind = [], "plain"
    for word in text.split():
        if word == "*":
            kind = "named"
        elif word.startswith("*"):
            out.append(Param("int", word[1:], "rest"))
            kind = "named"
        else:
            out.append(Param("int", word.rstrip("="), kind, word.endswith("=")))
    return tuple(out)


ARITY = ("", "a", "a=", "a b", "a b=", "a= b=", "*rest", "a *rest", "a= *rest", "a b *rest", "a= b= *rest", "a * c", "a * c=")
GIVEN = ("", "1", "1 1", "1 1 1", "a=", "1 b=", "a= b=", "1 c=", "z=", "1 a=", "1 z=", "rest=", "b=", "c=")


def _arities() -> Iterator[Shape]:
    """Parameters of one type, where the candidates differ in how many they take and how they are marked."""
    for x, y in itertools.permutations(ARITY, 2):
        a, b = _p(x), _p(y)
        if clr(a) == clr(b):
            continue
        for given in GIVEN:
            yield Shape("function", (a, b), tuple(Arg("7", w[:-1]) if w.endswith("=") else Arg("7") for w in given.split()))


def _mixed() -> Iterator[Shape]:
    """A type parameter on one side, and a default or a `*rest` on the other: which criterion is asked first."""
    b, rest = Param("int", "b", optional=True), Param("int", "rest", "rest")
    generic = ((Param("T"),), (Param("T"), b), (Param("T"), rest))
    plain = ((Param("int"),), (Param("int"), b), (Param("int"), rest), (Param("int64"), b), (Param("int64"), rest))
    for x, y in itertools.product(generic, plain):
        for n in (1, 2):
            yield from _both("function", x, y, (Arg("7"),) * n)


CROSSED = ("T, int64 b | int64, int b", "int, int64 b | int64, *int", "T, int64 b | int64, *int",
           "int64, int b, *int | int, *int64",
           "int, int64 b | int64, int b, int c=", "int, int64 b, int c= | int64, *int", "T, int64 b, int c= | int64, int b",
           "list(T), int64 b, int c | T, int b, int64 c", "T, int b, *int | list(T), *int",
           # both need a default, and not as many: a tie, whatever else tells them apart
           "T, int b= | int, int b=, int c=", "int, int b= | int, int b=, int c=, *int",
           "list(T), int b= | T, int b=, int c=")  # fmt: skip


def _crossed() -> Iterator[Shape]:
    """Each candidate is better at one argument, so nothing but a criterion that asks no equal types can decide."""

    def one(text: str) -> Param:
        t, _, name = text.partition(" ")
        return Param(t[1:], "rest", "rest") if t[0] == "*" else Param(t, name.rstrip("=") or "a", optional=name.endswith("="))

    for text in CROSSED:
        x, y = (tuple(map(one, c.split(", "))) for c in text.split(" | "))
        needed = max(sum(p.kind != "rest" and not p.optional for p in c) for c in (x, y))
        args = (Arg("list(int)" if "list" in text else "7"),) + (Arg("7"),) * (needed - 1)
        yield from _both("function", x, y, args)


def _tailed(route: str) -> Iterator[Shape]:
    """A `*rest` on one candidate, and a parameter of another name and type on the other."""
    for tail, other in (("a *rest", "b"), ("a b *rest", "c")):
        for source in ("7", "str"):
            yield from _both(route, _p(tail), (Param("str", other),), _one(source))


# C# has a required parameter before an optional one, so these two have the same C# types
BEHIND = (Param("int", "a", optional=True), Param("str", "b", "named")), (Param("str", "b"), Param("int", "a", optional=True))


def _names() -> Iterator[Shape]:
    """A keyword takes part with its name and its type."""
    yield from _both("function", *BEHIND, _one("str"))
    for (x, n), (y, m) in itertools.product(itertools.product(("int", "str", "float"), "ab"), repeat=2):
        if x != y:
            for name, source in itertools.product("abz", ("7", "str")):
                yield Shape("function", ((Param(x, n),), (Param(y, m),)), _one(source, name))


ROUTED = (("int", "str"), ("int", "float"), ("int64", "float"), ("uint8", "int"), ("int64", "uint64"), ("Base", "Derived"),
          ("object", "int"), ("T", "int"), ("int", "loose(int)"))  # fmt: skip


PICKED = (("int", "decimal", "1.5"), ("object", "strict(int)", "7"), ("int64", "strict(int)", "7"), ("str", "object", "None"),
          ("loose(int64)", "strict(int)", "7"),
          ("int", "str", "None"))  # the C# call picks again
COMPLAINTS = (((Param("int"), Param("int", "b")), (Param("str"), Param("int", "b")), (Arg("7", "z"),)),
              ((Param("int"), Param("int", "b")), (Param("str"), Param("int", "b")), (Arg("int64"), Arg("7"))),
              ((Param("int", "b"),), (Param("str"), Param("int", "b")), (Arg("7", "a"),)),
              ((Param("int"), Param("int", "b", optional=True)), (Param("str"),), (Arg("7", "b"),)))  # fmt: skip
KEYED = (("list(int)", "list(str)"), ("int", "strict(int)"))  # what tells two indexers apart


def _routed() -> Iterator[Shape]:
    """What the other routes are asked: one pair for each criterion, and a few of each other kind."""
    for route, row in ROUTES.items():
        if route == "function":
            continue
        for (a, b), source in itertools.product(ROUTED, ("7", "uint8", "str", "Derived")):
            if "T" not in (a, b) or not row["bare"]:
                yield from _both(route, (Param(a),), (Param(b),), _one(source))
        for a, b, source in PICKED:
            yield from _both(route, (Param(a),), (Param(b),), _one(source))
        for a, b in KEYED if row["lone"] else ():
            for source in (a, b):
                yield from _both(route, (Param(a),), (Param(b),), _one(source))
        if row["lone"]:
            continue
        for a, b, args in COMPLAINTS:
            yield from _both(route, a, b, args)
        for x in ("*rest", "a"):
            yield from _both(route, _p(x), _p("a * c="), (Arg("7"),) * 2)
        yield from _both(route, _p("*rest"), _p("a b="), (Arg("7"), Arg("7", "a")))
        yield from _both(route, _p("a"), _p("a *rest"), _one("7", "rest"))
        for a, b in itertools.permutations(("a", "a b", "a b=", "a *rest"), 2):
            if clr(_p(a)) != clr(_p(b)):
                for n in (1, 2, 3):
                    yield Shape(route, (_p(a), _p(b)), (Arg("7"),) * n)
        for name in "abz":
            yield Shape(route, ((Param("int"),), (Param("str", "b"),)), _one("7", name))
        yield from _tailed(route)
        if not row["parted"]:  # there it is an override
            yield Shape(route, ((Param("int"),), (Param("int"),)), _one("7"))
            yield from _both(route, *BEHIND, _one("str"))


def shapes() -> Iterator[Shape]:
    yield from dict.fromkeys(
        itertools.chain(_singles(), _crosses(), _arities(), _mixed(), _crossed(), _tailed("function"), _names(), _routed())
    )


# --------------------------------------------------------------------------------------------
# The program a shape is: each candidate prints its label.
# --------------------------------------------------------------------------------------------
def _generic(c: Candidate) -> bool:
    return any(_holds(ty(p.type)) for p in c)


def signature(c: Candidate) -> str:
    return _listed(c, lambda t: ty(t).spelled, lambda _: " = -1")


def _define(name: str, c: Candidate, this: bool = True, by: str = "", returns: str = "None", value: str = "") -> List[str]:
    sig = ", ".join(x for x in ("self" if this else "", signature(c)) if x)
    lines = [f"def {name}{'[T]' if _generic(c) else ''}({sig}) -> {returns}:", f"    {by or f'print({label(c) or chr(45)!r})'}"]
    return lines + ([f"    return {value}"] if value and not by else [])


WRITTEN: Dict[str, Tuple[str, str]] = {  # the name the candidates have, and the call
    "function": ("f", "f({})"), "nested": ("f", "f({})"), "static": ("m", "C.m({})"), "self": ("m", "self.m({})"),
    **dict.fromkeys(("method", "inherited", "split"), ("m", "o: C = C(); o.m({})")), "interface": ("m", "o: I = C(); o.m({})"),
    **dict.fromkeys(("constructor", "struct"), ("__init__", "C({})")),
    "self-init": ("__init__", "self.__init__({})"), "super-init": ("__init__", "super().__init__({})"),
    "call": ("__call__", "o: C = C(); o({})"), "add": ("__add__", "o: C = C(); r: int = o + {}"),
    "getitem": ("__getitem__", "o: C = C(); r: int = o[{}]"),
}  # fmt: skip


def render(s: Shape, typed: bool = False) -> str:
    """The program; `typed` where each candidate returns a class of its own and the call stands where none of them fits."""
    params: List[Tuple[str, str]] = []
    written: List[str] = []
    for i, a in enumerate(s.args):
        text = LITERALS[a.source]["text"] if a.source in LITERALS else f"s{i}"
        if a.source not in LITERALS:
            params.append((f"s{i}: {ty(a.source).spelled}", typemodel.value_of(ty(a.source))))
        written.append((f"{a.name}=" if a.name else "") + str(text))
    args, r, cs = ", ".join(written), s.route, s.candidates
    sig, passed = ", ".join(p for p, _ in params), ", ".join(p.split(":")[0] for p, _ in params)
    with_self = ", ".join(x for x in ("self", sig) if x)
    name, call = WRITTEN[r]
    if typed:
        *first, last = call.split("; ")
        call = "; ".join([*first, f"hole: Hole = {last.split(' = ')[-1]}"])
    static = r in ("function", "nested", "static")

    def all_(some: Tuple[Candidate, ...] = cs, by: str = "") -> List[str]:
        out: List[str] = []
        for c in some:
            lone = ("int", "0") if ROUTES[r]["lone"] else ("None", "")
            returns, value = (f"R{cs.index(c)}", f"R{cs.index(c)}()") if typed else lone
            out += [*["@static"] * (r == "static"), *_define(name, c, not static, by, returns, value)]
        return out

    def calling(head: str, args: str = args) -> List[str]:
        return [f"def {name if '__' in name else 'go'}({head}) -> None:", f"    {call.format(args)}"]

    marks = [f"mark{i}" for i in range(5)]
    host = {
        "interface": lambda: ["interface I:", *_ind(all_(by="...")), "class C(I):", *_ind(all_())],
        "inherited": lambda: ["class B:", *_ind(all_()), "class C(B):", "    pass"],
        "split": lambda: ["class B:", *_ind(all_(cs[:1])), "class C(B):", *_ind(all_(cs[1:]))],
        "super-init": lambda: ["class B:", *_ind(all_()), "class C(B):", *_ind(calling(with_self))],
        "self": lambda: ["class C:", *_ind(all_() + calling(with_self))],
        # its marker parameters keep the calling constructor out of the candidates: no call has so many arguments; and the name
        # `a` is every first parameter's
        "self-init": lambda: ["class Mark:", "    pass", "class C:",
                              *_ind(all_() + calling(", ".join([with_self.replace("s0", "a"), *(f"{m}: Mark" for m in marks)]),
                                                     args.replace("s0", "a")))],
        "function": all_, "nested": list, "struct": lambda: ["struct C:", *_ind(all_())],
    }.get(r, lambda: ["class C:", *_ind(all_())])  # fmt: skip
    go = {"nested": [*all_(), call.format(args)], "self": [f"C().go({passed})"], "super-init": [f"C({passed})"],
          "self-init": [f"C({', '.join([*filter(None, [passed]), *(f'{m}=Mark()' for m in marks)])})"]}.get(r, call.format(args).split("; "))  # fmt: skip
    lines = [*host(), f"def go({sig}) -> None:", *_ind(go)]
    lines += ["def main() -> None:", f"    go({', '.join(v for _, v in params)})"]
    if typed:
        lines = [x for name in ("Hole", *(f"R{i}" for i in range(len(cs)))) for x in (f"class {name}:", "    pass")] + lines
    text = "\n".join(lines) + "\n"
    return typemodel._needs(text) + text


def _cs(t: Ty) -> Optional[str]:
    if t.head == VARIABLE:
        return VARIABLE
    if t.head in ("list", "Seq"):
        inner = _cs(t.args[0])
        return inner and f"{'List' if t.head == 'list' else 'IEnumerable'}<{inner}>"
    return typemodel._cs(t)


def no_csharp(s: Shape) -> Optional[str]:
    """None where C# answers the same question; else why not."""
    if s.route not in ("function", "split"):
        return "C# is asked of a static method, and of a method with one overload in each class"
    if any(p.kind == "named" for c in s.candidates for p in c):
        return "C# has no `*`"
    if any(_cs(ty(p.type)) is None for c in s.candidates for p in c):
        return "a `T?` is Sharpy's own type, and a reference type's `T | None` is a C# annotation"
    types = {p.type for c in s.candidates for p in c}
    for a in s.args:
        if a.source == "None" and any(not typemodel.HEADS.get(ty(t).head, {"value": False})["value"] and ty(t).head != "loose"
                                      for t in types):  # fmt: skip
            return "every C# reference type takes `null`"
        if a.source in LITERALS:
            if LITERALS[a.source]["none"] == "call" or "Some" in a.source:
                return "C# has no `Optional[T]`"
        elif _cs(ty(a.source)) is None:
            return "a `T?` is Sharpy's own type"
    return None


def render_cs(s: Shape) -> str:
    written, first = [], []
    for i, a in enumerate(s.args):
        if a.source in LITERALS:
            row = LITERALS[a.source]
            text = {"None": "null"}.get(str(row["text"]), str(row["text"])) + (
                "L" if row["type"] == "int64" and row["literal"] else ""
            )
        else:
            text, t = f"s{i}", _cs(ty(a.source))
            first.append(f"{t} s{i} = default({t});")
        written.append((f"{a.name}: " if a.name else "") + text)

    def define(c: Candidate, how: str) -> str:
        sig = ", ".join(
            ("params " if p.kind == "rest" else "")
            + str(_cs(ty(p.type)))
            + ("[] " if p.kind == "rest" else " ")
            + p.name
            + (" = -1" if p.optional else "")
            for p in c
        )
        return f'public {how}void F{"<T>" if _generic(c) else ""}({sig}) {{ Console.WriteLine("{label(c) or "-"}"); }} '

    split, cs = s.route == "split", s.candidates
    classes = f"class M {{ {define(cs[0], '')}}} class N : M {{ {define(cs[1], '')}}} " if split else ""
    members = "" if split else "".join(define(c, "static ") for c in cs)
    call = f"{'new N().' if split else ''}F({', '.join(written)});"
    return (f"{typemodel.CS_PRELUDE}{classes}static class P {{ const int K = 7; const long W = 7; {members}"
            f"static void Main() {{ {' '.join(first)} {call} }} }}\n")  # fmt: skip


# CS0029 where the checker has no type for the result, and C# is the first to refuse it
PICKED_RE = re.compile(r"(?:Cannot assign type 'R|\()(\d(?=')|CS0029)")


def probe(s: Shape) -> Optional[Tuple[str, str, "re.Pattern[str]"]]:
    """Which candidate the checker picked, where the count fits two: C# picks again, so the one that runs does not show it. The
    call stands where no result fits, and the refusal names the type of the one that was picked. A constructor has none."""
    if "__init__" in WRITTEN[s.route] or sum(not b.facts.miscounted for b in facts(s)._bound) < 2:
        return None
    return "picked", render(s, typed=True), PICKED_RE


# --------------------------------------------------------------------------------------------
# A candidate against the call.
# --------------------------------------------------------------------------------------------
def _infer(declared: Ty, given: Ty) -> Optional[Ty]:
    """What `T` stands for where the declared type holds it; None where the argument says nothing of it."""
    if declared.head == VARIABLE:
        return given
    if given.head == declared.head or declared.head in typemodel.HEADS[given.head]["bases"]:
        return next((found for d, g in zip(declared.args, given.args) if (found := _infer(d, g))), None)
    return None


def _filled(t: Ty, by: Ty) -> Ty:
    return by if t.head == VARIABLE else replace(t, args=tuple(_filled(a, by) for a in t.args))


def _holds(t: Ty) -> bool:
    return t.head == VARIABLE or any(map(_holds, t.args))


@lru_cache(maxsize=None)
def closed(declared: Ty, source: Source) -> Optional[Ty]:
    """The parameter's type for this argument, its type parameter inferred; None where the argument does not convert."""
    if _holds(declared):
        found = _infer(declared, source.type) if source.type is not None else None
        if found is None:
            return None
        declared = _filled(declared, found)
    return declared if typemodel.accepts(source, declared) else None


CLR_ONE = {"loose": lambda t: t.args[0] if not typemodel.HEADS[t.args[0].head]["value"] else t}


@lru_cache(maxsize=None)
def clr(c: Candidate, ordered: bool = True) -> Tuple[object, ...]:
    """The C# parameter types, in C#'s order (required, optional, `params`): a reference type's `T | None` is the type itself,
    and a marker or a default is no type."""

    def one(p: Param) -> object:
        t = ty(p.type)
        return (p.kind == "rest", CLR_ONE.get(t.head, lambda x: x)(t))

    return tuple(map(one, sorted(c, key=lambda p: (p.kind == "rest", ordered and p.optional))))


# --------------------------------------------------------------------------------------------
# Definitions: what makes one candidate better than another (overload_resolution.md, Betterness). A row with `at` compares
# the two parameters one argument fills. One without compares the candidates as a whole, and is asked where the arguments
# do not decide: an `even` row only where the two have equal types at every argument, and one with `counts` only where they
# have as many parameters for the call. Criterion 4 is in LEFT_OUT.
# --------------------------------------------------------------------------------------------
@dataclass(frozen=True)
class Fill:
    """One argument at one candidate."""

    source: Source
    param: Param
    type: Ty  # closed


def _identity(f: "Facts", x: Fill, y: Fill) -> bool:
    return x.type == x.source.type != y.type


def _target(f: "Facts", x: Fill, y: Fill) -> bool:
    return f.converts(Source(x.type), y.type) and not f.converts(Source(y.type), x.type)


def _narrower(x: Ty, y: Ty) -> bool:
    """`x` is the more specific declared shape: a constructed type or a named one beside a type parameter, at any depth."""
    if y.head == VARIABLE:
        return x.head != VARIABLE
    return (
        x.head == y.head
        and len(x.args) == len(y.args)
        and any(map(_narrower, x.args, y.args))
        and not any(map(_narrower, y.args, x.args))
    )


def _signed(f: "Facts", x: Fill, y: Fill) -> bool:
    def number(t: Ty) -> Mapping[str, object]:
        return typemodel.NUMERIC.get((t.args[0] if t.head == "loose" else t).head, {})

    a, b = number(x.type), number(y.type)
    return a.get("family") == b.get("family") == "integer" and bool(a["signed"]) and not b["signed"]


def _sized(f: "Facts", x: int, y: int) -> bool:
    """A default fills what the arguments do not, and a `*rest` takes them: C# asks for the first before it asks for none."""
    return f.used(x) != f.used(y) and not f.variadic(x) and f.variadic(y)


def _whole(f: "Facts", x: int, y: int) -> bool:
    return f.used(x) == len(f.shape.args) != f.used(y)


def _plain(f: "Facts", x: int, y: int) -> bool:
    return not _generic(f.shape.candidates[x]) and _generic(f.shape.candidates[y])


def _fixed(f: "Facts", x: int, y: int) -> bool:
    return not f.variadic(x) and f.variadic(y)


def _longer(f: "Facts", x: int, y: int) -> bool:
    return f.variadic(x) and f.variadic(y) and len(f.shape.candidates[x]) > len(f.shape.candidates[y])


def _shape(f: "Facts", x: int, y: int) -> bool:
    pairs = [(ty(a.type), ty(b.type)) for (a, _), (b, _) in zip(f.fills[x] or (), f.fills[y] or ())]
    return any(_narrower(a, b) for a, b in pairs) and not any(_narrower(b, a) for a, b in pairs)


CRITERIA: Dict[str, Dict[str, object]] = {
    "identity": {"at": True, "even": False, "counts": False, "better": _identity},  # criterion 1
    "better-target": {"at": True, "even": False, "counts": False, "better": _target},  # 2, and the assignability of 3
    "signed-target": {"at": True, "even": False, "counts": False, "better": _signed},  # 5
    "not-variadic-of-another-size": {"at": False, "even": False, "counts": False, "better": _sized},  # on no page
    "no-default": {"at": False, "even": False, "counts": False, "better": _whole},  # 6
    "not-generic": {"at": False, "even": True, "counts": True, "better": _plain},  # 7
    "not-variadic": {"at": False, "even": True, "counts": True, "better": _fixed},  # 8
    "longer-variadic": {"at": False, "even": True, "counts": True, "better": _longer},  # on no page
    "declared-shape": {"at": False, "even": True, "counts": True, "better": _shape},  # the declared shape of 3
}


@dataclass(frozen=True)
class Model:
    routes: Mapping[str, Mapping[str, object]]
    criteria: Mapping[str, Mapping[str, object]]
    claims: Tuple[Claim, ...] = ()


@lru_cache(maxsize=None)
def _slice1(c: Candidate, args: Tuple[Arg, ...]) -> calls.Judgement:
    """Which argument fills which parameter of one candidate."""
    return calls.judge(bound(c, args))


def bound(c: Candidate, args: Tuple[Arg, ...], route: str = "function") -> calls.Shape:
    gives, names = tuple("v" for a in args if not a.name), tuple(a.name for a in args if a.name)
    return calls.Shape(route, tuple(calls.Param(p.kind, p.name, p.optional) for p in c), gives, names)


@dataclass
class Facts:
    shape: Shape
    model: Model = field(repr=False)

    def converts(self, source: Source, target: Ty) -> bool:
        return closed(target, source) is not None

    @cached_property
    def sources(self) -> List[Source]:
        return [source_of(a.source) for a in self.shape.args]

    @cached_property
    def _bound(self) -> List[calls.Judgement]:
        return [_slice1(c, self.shape.args) for c in self.shape.candidates]

    def misfit(self, i: int) -> Tuple[str, ...]:
        """Why the arguments do not fill the parameters of candidate `i`, whatever their types."""
        return self._bound[i].codes

    @cached_property
    def takes(self) -> List[Optional[List[Param]]]:
        """For each candidate the parameter of each argument; None for one the arguments do not fill."""
        out: List[Optional[List[Param]]] = []
        for i, c in enumerate(self.shape.candidates):
            by_position = {at: name for name, values in self._bound[i].facts.walk[0].items() for at in values}
            named = {p.name: p for p in c}
            places = enumerate(self.shape.args, 1)
            out.append(None if self.misfit(i) else [named[a.name or by_position[at]] for at, a in places])
        return out

    def closed(self, t: Ty, source: Source) -> Optional[Ty]:
        return closed(t, source)

    @cached_property
    def fills(self) -> List[Optional[List[Tuple[Param, Optional[Ty]]]]]:
        """The same with each parameter's closed type, None where the argument does not convert."""
        return [[(p, self.closed(ty(p.type), x)) for p, x in zip(row, self.sources)] if row else row
                for row in self.takes]  # fmt: skip

    @cached_property
    def applicable(self) -> List[int]:
        """The candidates that could accept the call; a base class's only where the derived class has none."""
        found = [i for i, row in enumerate(self.fills) if row is not None and all(t is not None for _, t in row)]
        own = [i for i in found if i or not self.model.routes[self.shape.route]["parted"]]
        return own or found

    def used(self, i: int) -> int:
        """How many parameters candidate `i` has for this call, a `*rest` counting for what it takes: more than the arguments
        where a default stands for one."""
        taken = sum(p.kind == "rest" for p in self.takes[i] or ())
        return len(self.shape.candidates[i]) - self.variadic(i) + taken

    def variadic(self, i: int) -> bool:
        return any(p.kind == "rest" for p in self.shape.candidates[i])

    def _at(self, i: int) -> List[Fill]:
        return [Fill(source, p, t) for source, (p, t) in zip(self.sources, self.fills[i] or ()) if t is not None]

    def better_at(self, x: Fill, y: Fill) -> int:
        """1 where `x` is better for the argument, -1 where `y` is, by the first criterion that says."""
        for row in self.model.criteria.values():
            if row["at"]:
                better: Callable[..., bool] = row["better"]  # type: ignore[assignment]
                if better(self, x, y) or better(self, y, x):
                    return 1 if better(self, x, y) else -1
        return 0

    def better(self, i: int, j: int) -> bool:
        xs, ys = self._at(i), self._at(j)
        each = [self.better_at(x, y) for x, y in zip(xs, ys)]
        if any(each) and (min(each) >= 0 or max(each) <= 0):  # else each is better somewhere, and the call as a whole says
            return max(each) > 0
        even, counts = all(x.type == y.type for x, y in zip(xs, ys)), self.used(i) == self.used(j)
        for row in self.model.criteria.values():
            if not row["at"] and (even or not row["even"]) and (counts or not row["counts"]):
                better: Callable[..., bool] = row["better"]  # type: ignore[assignment]
                if better(self, i, j) or better(self, j, i):
                    return better(self, i, j)
        return False

    @cached_property
    def best(self) -> Optional[int]:
        return next((i for i in self.applicable if all(i == j or self.better(i, j) for j in self.applicable)), None)

    @property
    def twins(self) -> str:
        """Why the candidates may not stand beside each other: their host, or one signature, as written or only to C#."""
        if self.model.routes[self.shape.route]["one"]:
            return "name"
        for x, y in itertools.combinations(self.shape.candidates, 2):
            if [(p.type, p.kind == "rest") for p in x] == [(p.type, p.kind == "rest") for p in y]:
                return "written"
            if clr(x) == clr(y):
                return "clr"
        return ""

    # ---- why nothing is applicable -----------------------------------------------------------
    @cached_property
    def misnamed(self) -> Optional[Tuple[str, str]]:
        """A keyword no candidate can bind, with its code. The count is asked first: where no candidate's fits, that is why the
        call is refused."""
        each = [b.facts for b in self._bound]
        if all(f.miscounted for f in each):
            return None
        for name in (a.name for a in self.shape.args if a.name):
            having = [(f, p) for f in each if (p := f.named(name)) is not None]
            if not having:
                return name, calls.UNKNOWN
            if not any(f.has(p, "keyword") for f, p in having):
                return name, calls.BARRED
            if all(name in f.walk[0] for f, _ in having):
                return name, calls.TWICE
        return None

    @property
    def blamed(self) -> Optional[Tuple[str, ...]]:
        """The codes of the argument that every candidate it fills refuses: the one code they each give, or SPY0220."""
        rows = [row for row in self.fills if row is not None]
        for at, source in enumerate(self.sources):
            if rows and all(row[at][1] is None for row in rows):
                own = {typemodel.refusal(source, ty(row[at][0].type)) for row in rows if not _holds(ty(row[at][0].type))}
                if source.none not in ("", "bare"):
                    return tuple(map(str, own))  # `None()`: "by its own diagnostic"
                return (str(self.model.routes[self.shape.route]["code"]), *(own if len(own) == 1 else ()))
        return None


# --------------------------------------------------------------------------------------------
# Claims.
# --------------------------------------------------------------------------------------------
DOC = "docs/language_specification/"
OR, MO = DOC + "overload_resolution.md", DOC + "method_overloading.md"


def _none(f: Facts) -> bool:
    return not f.twins and not f.applicable


CLAIMS: List[Claim] = [
    Claim("one-name-in-a-function", "A1",
          f"{OR}: a nested `def` that repeats a name inside one function is an error, not an overload",
          "choose", lambda s, f: f.twins == "name", lambda s, f: refuse("SPY0204")),  # fmt: skip
    Claim("one-signature", "A1", f"{MO}: two overloads with identical parameter signatures are refused (SPY0355)",
          "choose", lambda s, f: f.twins == "written", lambda s, f: refuse("SPY0355")),
    Claim("one-clr-signature", "A1", f"{MO}: two spellings that map to one C# parameter type are one signature (SPY0701)",
          "choose", lambda s, f: f.twins == "clr", lambda s, f: refuse("SPY0701")),
    Claim("best-candidate", "A1",
          f"{OR}: among the applicable candidates the one that is better than every other is called; one alone is selected. A "
          "base class's candidates are asked where the derived class has none that is applicable: C# §12.8.9.2, which the "
          "page says to match",
          "choose", lambda s, f: not f.twins and f.best is not None, lambda s, f: run(f.best)),
    Claim("ambiguous", "A1", f"{OR}: if no candidate is better than every other, the call is ambiguous (SPY0353)",
          "choose", lambda s, f: not f.twins and bool(f.applicable) and f.best is None, lambda s, f: refuse("SPY0353")),
    Claim("keyword-nobody-binds", "A1",
          f"{OR}: a keyword that no candidate can bind is reported by its own code, the one a single candidate gives",
          "choose", lambda s, f: _none(f) and f.misnamed is not None, lambda s, f: refuse(f.misnamed[1])),
    Claim("argument-nobody-takes", "A1",
          f"{OR}: where every candidate the arguments fill rejects the same argument, its type is refused (SPY0220), as "
          f"the single-signature member does; {MO}: `None()` by its own diagnostic (SPY0244)",
          "choose", lambda s, f: _none(f) and f.misnamed is None and f.blamed is not None, lambda s, f: ("refuse", *f.blamed)),
    Claim("candidates-disagree", "A1",
          f"{OR}: SPY0354 is for the calls the candidates disagree about: the arity, or different arguments",
          "choose", lambda s, f: _none(f) and f.misnamed is None and f.blamed is None, lambda s, f: refuse("SPY0354")),
]  # fmt: skip
BASE = Model(ROUTES, CRITERIA, tuple(CLAIMS))


def facts(s: Shape, model: Model = BASE) -> Facts:
    return Facts(s, model)


@dataclass
class Judgement:
    fired: List[Tuple[Claim, Verdict]]
    facts: Facts

    @property
    def status(self) -> str:
        return {0: "gap", 1: "derived"}.get(len(self.fired), "clash")


def judge(s: Shape, stage: str = "today", model: Model = BASE) -> Judgement:
    f = facts(s, model)
    return Judgement(fire(model.claims, stage, "choose", s, f), f)


def predict(j: Judgement) -> Tuple[str, ...]:
    """The observations a derived judgement allows: the label of the candidate that runs, or a refusal by any of the codes."""
    ((_, v),) = j.fired
    if v[0] == "refuse":
        return tuple(f"refused:{c}" for c in v[1:])
    return (ran(j.facts.shape.candidates[v[1][0]]),)
