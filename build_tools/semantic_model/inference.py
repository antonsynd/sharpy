"""Piece 7 of the semantic model, slice 3: what a type parameter stands for.

generics.md gives the inference by example, overload_resolution.md says when it fails, type_parameter_defaults.md what
stands in where nothing is said. This slice adds only what the arguments say of a type parameter together. Which argument
fills which parameter is slice 1, and whether it converts to the parameter's type, once that is closed, is slice 1 of piece
6 (`typemodel.conversion`): "every argument is checked against the closed slot exactly as at a non-generic callee".

    ROUTES       the callees. The claim is that the callee changes nothing.
    CONSTRAINTS  what a constraint asks of the type.
    `says`       what one argument says of the type parameters its parameter's type holds: an exact type, or a lower bound.
    CLAIMS       one record per sentence, a guard over the facts and a verdict (binding.py's types).

A shape is a route, the type parameters, the parameters, the written type arguments and the arguments. The page cites C#
§12.6.3 for the inference, so Roslyn is the oracle: it infers for the same call of the same signature. Python infers nothing.
"""

from __future__ import annotations

import itertools
import re
from dataclasses import dataclass, field, replace
from functools import cached_property
from typing import Dict, Iterator, List, Mapping, Optional, Set, Tuple

from . import overloads, typemodel
from .binding import Claim, Verdict, fire, run
from .csharp import _ind
from .overloads import Arg, Param
from .typemodel import HEADS, LITERALS, Source, Ty, ty

PYTHON = False  # it has type parameters, and no call gives them a type
VARIABLES = ("T", "U")  # the heads of the type parameters
EMPTY = "[]"  # a display of nothing: it has no type of its own
DISPLAYED = ("list", *HEADS["list"]["bases"])  # type: ignore[misc]  # what it can be
TOP = next(Ty(head) for head, row in HEADS.items() if row["top"])  # what every value converts to


@dataclass(frozen=True)
class Variable:
    name: str = "T"
    constraint: str = ""  # a row of CONSTRAINTS
    default: str = ""  # a type, which may hold an earlier type parameter

    def __str__(self) -> str:
        spelled = f" = {ty(self.default).spelled}" if self.default else ""
        return self.name + (f": {self.constraint}" if self.constraint else "") + spelled


@dataclass(frozen=True)
class Shape:
    route: str
    variables: Tuple[Variable, ...]
    params: Tuple[Param, ...]
    args: Tuple[Arg, ...]
    written: Tuple[str, ...] = ()  # the type arguments the call writes
    beside: bool = False  # another overload stands beside it, which takes an `object` for each parameter

    def key(self) -> str:
        given = ", ".join((f"{a.name}=" if a.name else "") + a.source for a in self.args)
        types = f"[{', '.join(self.written)}]" if self.written else ""
        return (f"{self.route} [{', '.join(map(str, self.variables))}]({overloads.label(self.params)})"
                f"{' | objects' if self.beside else ''} <- {types}({given})")  # fmt: skip


# --------------------------------------------------------------------------------------------
# Definitions: what is called. `own` says whose the type parameters are: the callee's, or its class's.
# --------------------------------------------------------------------------------------------
ROUTES: Dict[str, Dict[str, object]] = {
    **{r: {"own": True} for r in ("function", "nested", "method", "inherited", "static", "interface", "call")},
    **{r: {"own": False} for r in ("constructor", "struct")},
}

# --------------------------------------------------------------------------------------------
# Definitions: a constraint. `value` is what it asks of a type: to be a value type, or not to be one; `base` the interface it
# implements; `made` that `T()` makes one. A nullable value type is none of the first (C# §8.4.5): `int | None` is no `struct`.
# --------------------------------------------------------------------------------------------
CONSTRAINTS: Dict[str, Dict[str, object]] = {
    "IShape": {"value": None, "base": "IShape", "made": False},
    "class": {"value": False, "base": "", "made": False},
    "struct": {"value": True, "base": "", "made": False},
    "notnull": {"value": None, "base": "", "made": False},
    "new()": {"value": None, "base": "", "made": True},
}
ANY_CALLEE = next(iter(ROUTES))  # which argument fills which parameter is the same at each of them
UNMADE = ("str", "IShape", "Seq")  # no public constructor without parameters

LEFT_OUT: Dict[str, str] = {
    "a function value or a lambda": "a parameter `(T) -> U` takes what converts to it, which is typemodel.LEFT_OUT's and the "
    "lambda slice's (#2394)",
    "a display with items": "it is typed alone (overload_resolution.md), then it is a variable of that type",
    "a type parameter of the enclosing function or class": "a type like any other in the body (#2971)",
    "the base class of `super().__init__`": "its reference writes the type arguments",
    "a CLR member and a builtin": "the signature is the library's (#2800, #2950)",
    "`T !E` and `tuple`": "typemodel.LEFT_OUT; a tuple's elements say what a list's do, but C# reads a tuple literal by element",
    "a spread argument": "slice 1 gives what it fills; its items have one type",
    "a default that breaks its constraint": "refused at the declaration (SPY0396)",
    "two overloads that are both generic": "overloads.CRITERIA ranks them once each is closed",
}


# --------------------------------------------------------------------------------------------
# The shapes.
# --------------------------------------------------------------------------------------------
T, U = Variable(), Variable("U")
FORMS = ("T", "list(T)", "Seq(T)", "loose(T)", "strict(T)", "list(list(T))", "list(loose(T))", "loose(list(T))")
NUMBERS = ("uint8", "int", "int64", "uint64", "float32", "float", "decimal")
PLAIN = (*NUMBERS, "bool", "str", "object", "Base", "Derived", "Other", "IShape", "Point", "loose(int)", "loose(int64)",
         "loose(Base)", "loose(Derived)", "strict(int)", "strict(Base)")  # fmt: skip
BUILT = ("list(int)", "list(int64)", "list(Base)", "list(Derived)", "Seq(int)", "Seq(Derived)", "list(list(int))",
         "list(loose(int))", "list(loose(Base))", "loose(list(int))")  # fmt: skip
CONSTANTS = ("7", "300", "-1", "1.5", "const int")
NOTHING = ("None", "None()", EMPTY)
SOURCES = (*PLAIN, *BUILT, *CONSTANTS, "Some(7)", *NOTHING)


def _call(params: str, args: str = "", variables: Tuple[Variable, ...] = (T,), route: str = "function", written: str = "",
          beside: bool = False) -> Shape:  # fmt: skip
    """`T, *list(T)` and `7, b=int64`: a parameter is named by its place."""
    ps = tuple(Param(p.lstrip("*"), n, "rest" if p[0] == "*" else "plain") for p, n in zip(params.split(", "), "abcd"))
    given = tuple(Arg(a.split("=")[-1], a.split("=")[0] if "=" in a else "") for a in args.split(", ") if a)
    return Shape(route, variables, ps, given, tuple(written.split(", ")) if written else (), beside)


def _singles() -> Iterator[Shape]:
    for form, source in itertools.product(FORMS, SOURCES):
        yield _call(form, source)


def _pairs() -> Iterator[Shape]:
    """Two arguments for one type parameter, in both orders."""
    for a, b in itertools.product((*PLAIN, *BUILT, *CONSTANTS, "Some(7)", *NOTHING), repeat=2):
        if not (a in BUILT and b in BUILT and a != b and "Seq" not in a + b) and not (a in CONSTANTS and b in CONSTANTS):
            yield _call("T, T", f"{a}, {b}")
    inner = ("uint8", "int", "int64", "object", "Base", "Derived", "IShape", "loose(int)")
    for form in ("list", "Seq", "strict", "loose"):
        held = [f"{form.replace('Seq', 'list')}({t})" for t in inner if "loose" not in t or form in ("list", "Seq")]
        for a, b in itertools.product((*held, *NOTHING), (*inner, *CONSTANTS, *NOTHING, "str")):
            yield _call(f"{form}(T), T", f"{a}, {b}")
            yield _call(f"T, {form}(T)", f"{b}, {a}")
    for form, a, b in itertools.product(("list(T)", "Seq(T)"), ("int", "str", "Base", "7"), ("int", "str", EMPTY)):
        yield _call(f"{form}, T", f"{a}, {b}")
        yield _call(f"T, {form}", f"{b}, {a}")
    held = tuple(f"list({t})" for t in inner)
    for forms in ("list(T), list(T)", "Seq(T), Seq(T)", "list(T), Seq(T)", "Seq(T), list(T)"):
        for a, b in itertools.product((*held, EMPTY), repeat=2):
            yield _call(forms, f"{a}, {b}")


THREE = (("Derived", "Base", "IShape"), ("uint8", "int", "int64"), ("Derived", "Base", "object"), ("Point", "Derived", "IShape"),
         ("None", "Base", "loose(Base)"), ("7", "uint8", "float"), ("int", "loose(int)", "None"),
         ("int", "str", "object"))  # fmt: skip


def _several() -> Iterator[Shape]:
    """Three arguments, where the type that takes each of them may come first, last or between; and a `*rest`."""
    for some in THREE:
        for args in itertools.permutations(some):
            for params in ("T, T, T", "*T", "T, *T"):
                yield _call(params, ", ".join(args))
    for a, b in itertools.product(("int", "int64", "Base", "Derived", "str", "7", "None", "loose(int)", "1.5"), repeat=2):
        yield _call("*T", f"{a}, {b}")
        yield _call("T, *T", f"{a}, {b}")
    for params, args in (("*T", ""), ("*T", "7"), ("*T", "None"), ("T, *T", "int"), ("*list(T)", "list(int), list(int)"),
                         ("*list(T)", "list(int), list(int64)"), ("*strict(T)", "Some(7), None()"),
                         ("*strict(T)", "None(), Some(7)"), ("list(T), *T", "list(int64), int"), ("list(T), *T", "list(int)"),
                         ("list(T), *T", "list(int), int64")):  # fmt: skip
        yield _call(params, args)


KEYED = ("7", "int64", "None")


def _two() -> Iterator[Shape]:
    """Two type parameters, each inferred by itself; and arguments in another order than the parameters."""
    for params in ("T, U", "list(T), U", "T, list(U)", "U, T", "loose(T), strict(U)"):
        for a, b in itertools.product(("7", "str", "list(int)", "loose(int)", "strict(int)", "None", "None()"), repeat=2):
            yield _call(params, f"{a}, {b}", (T, U))
    for params, args in (("T", "7"), ("T, U, T", "int, str, int64"), ("T, U, T", "int, str, str"),
                         ("T, U, U", "7, Base, Derived"),
                         ("T, U, U", "7, Derived, Base")):  # fmt: skip
        yield _call(params, args, (T, U))
    for a, b in itertools.permutations((*KEYED, "int", "Base", "Derived", "str"), 2):
        for args in (f"a={a}, b={b}", f"b={b}, a={a}", f"{a}, b={b}"):
            yield _call("T, T", args)


def _constrained() -> Iterator[Shape]:
    for constraint in CONSTRAINTS:
        one = (Variable(constraint=constraint),)
        for source in (*PLAIN, "list(int)", "7", "None"):
            yield _call("T", source, one)
            if source in PLAIN:
                yield _call("list(T)", f"list({source})", one)
        yield _call("T", EMPTY, one)
        for args in ("Base, Derived", "Derived, Base", "Derived, IShape", "Point, IShape", "int, loose(int)"):
            yield _call("T, T", args, one)
        for written, source in (("Base", "Derived"), ("int", "7"), ("Derived", "Derived"), ("str", "str"), ("Point", "Point")):
            yield _call("T", source, one, written=written)


def _defaulted() -> Iterator[Shape]:
    for default in ("int", "object", "str", "Base"):
        one = (Variable(default=default),)
        for source in ("", "7", "str", "None", "Derived", "int64"):
            yield _call("*T", source, one)
        for source in ("None()", "Some(7)"):
            yield _call("strict(T)", source, one)
        for source in ("None", EMPTY, "list(int)"):
            yield _call("loose(list(T))", source, one)
        yield _call("T", "7", (T, Variable("U", default=default)))
        yield _call("T, loose(U)", "7, None", (T, Variable("U", default=default)))
    for default in ("T", "list(T)", "loose(T)"):
        two = (T, Variable("U", default=default))
        for source in ("7", "str", "None"):
            yield _call("T", source, two)
        yield _call("T, U", "7, str", two)
        for written in ("int64", "int64, str"):
            yield _call("T", "7", two, written=written)


def _explicit() -> Iterator[Shape]:
    """Type arguments written at the call."""
    types = ("uint8", "int", "int64", "str", "object", "Base", "loose(int)", "strict(int)")
    for written, source in itertools.product(types, SOURCES):
        yield _call("T", source, written=written)
    for form, written in itertools.product(("list(T)", "Seq(T)", "loose(T)", "strict(T)"), ("int", "Base", "str")):
        for source in ("7", "Derived", "str", "list(int)", "list(Derived)", "loose(int)", "strict(int)", "Some(7)", *NOTHING):
            yield _call(form, source, written=written)
    for params, args, written in (("T, T", "Derived, Base", "Base"), ("T, T", "int, int64", "int64"),
                                  ("T, T", "int, str", "object"),
                                  ("*T", "", "int"), ("*T", "int, int64", "int64"), ("T", "7", "int, str")):  # fmt: skip
        yield _call(params, args, written=written)
    for written in ("int", "int, str", "int, str, str"):
        yield _call("T, U", "7, str", (T, U), written=written)


ROUTED = ("T <- 7", "T <- str", "T <- loose(int)", "T <- strict(int)", "T <- None", "T <- None()", "list(T) <- list(int)",
          "Seq(T) <- list(Derived)", "loose(T) <- 7", "loose(T) <- loose(int)", "strict(T) <- Some(7)", "strict(T) <- 7",
          "T, T <- int, int64", "T, T <- int64, int", "T, T <- Derived, Base", "T, T <- Base, Derived", "T, T <- int, str",
          "T, T <- uint8, 7", "T, T <- a=7, b=7", "T, T <- 7, b=int64", "T, T <- b=int64, a=int", "T, T <- int, None",
          "strict(T), T <- None(), 7", "strict(T), T <- Some(7), 7", "strict(T), T <- a=None(), b=7", "*T <- int, int64",
          "*T <- int64, int", "*T <- 7", "*T <- ", "list(T), T <- list(uint8), 7")  # fmt: skip


def _routed() -> Iterator[Shape]:
    for route in ROUTES:
        for text in ROUTED:
            params, args = text.split(" <- ")
            yield _call(params, args, route=route)
        if route != "function":
            for params, args, written in (("T", "7", "int"), ("T", "7", "int64"), ("T", "str", "int"), ("*T", "", "int"),
                                          ("T", "7", "int, str"), ("loose(T)", "None", "str")):  # fmt: skip
                yield _call(params, args, route=route, written=written)
            yield _call("T, U", "7, str", (T, U), route)
            yield _call("T", "7", (T, U), route)
            yield _call("T", "7", (T, Variable("U", default="str")), route)
            yield _call("*T", "", (Variable(default="int"),), route)
            for source in ("Derived", "Base"):
                yield _call("T", source, (Variable(constraint="IShape"),), route)


def _beside() -> Iterator[Shape]:
    """An overload that takes everything: it is called where the inference fails."""
    some = ("int", "int64", "7", "uint8", "str", "Base", "Derived", "IShape", "object", "list(int)")
    for a, b in itertools.product(some, repeat=2):
        yield _call("T, T", f"{a}, {b}", beside=True)
        yield _call("list(T), T", f"list({a.replace('7', 'int')}), {b}", beside=True)
        yield _call("strict(T), T", f"{a}, {b}", beside=True)
    for source in ("Base", "Derived", "int", "str"):
        yield _call("T", source, (Variable(constraint="IShape"),), beside=True)


def shapes() -> Iterator[Shape]:
    yield from dict.fromkeys(itertools.chain(_singles(), _pairs(), _several(), _two(), _constrained(), _defaulted(), _explicit(),
                                             _routed(), _beside()))  # fmt: skip


# --------------------------------------------------------------------------------------------
# The program a shape is: the callee prints each value as the parameter's type holds it, and returns an `R[T]`.
# --------------------------------------------------------------------------------------------
def _text(source: str, at: int) -> str:
    return EMPTY if source == EMPTY else str(LITERALS[source]["text"]) if source in LITERALS else f"s{at}"


def _variable(source: str) -> bool:
    return source != EMPTY and source not in LITERALS


def render(s: Shape, typed: bool = False) -> str:
    """The program; `typed` where the call stands where no result fits, and the refusal names its type."""
    names = ", ".join(v.name for v in s.variables)
    declared = f"[{', '.join(map(str, s.variables))}]"
    own = bool(ROUTES[s.route]["own"])
    shown = [line for p in s.params
             for line in ((f"for v in {p.name}:", "    print(v)") if p.kind == "rest" else (f"print({p.name})",))]  # fmt: skip
    sig = ", ".join(("*" if p.kind == "rest" else "") + f"{p.name}: {ty(p.type).spelled}" for p in s.params)

    def callee(name: str, this: bool, static: bool = False, body: bool = True) -> List[str]:
        returns = f"R[{names}]" if own else "None"
        head = f"def {name}{declared if own else ''}({'self, ' if this else ''}{sig}) -> {returns}:"
        lines = [*shown, *[f"return R[{names}]()"] * own] if body else ["..."]
        return [*["@static"] * static, head, *_ind(lines)]

    written = f"[{', '.join(ty(w).spelled for w in s.written)}]" if s.written else ""
    args = ", ".join((f"{a.name}=" if a.name else "") + _text(a.source, i) for i, a in enumerate(s.args))
    hosts: Dict[str, Tuple[List[str], List[str], str]] = {
        "function": (callee("f", False), [], "f"),
        "nested": ([], callee("f", False), "f"),
        "method": (["class C:", *_ind(callee("m", True))], ["o: C = C()"], "o.m"),
        "inherited": (["class B:", *_ind(callee("m", True)), "class C(B):", "    pass"], ["o: C = C()"], "o.m"),
        "static": (["class C:", *_ind(callee("m", False, True))], [], "C.m"),
        "interface": (["interface I:", *_ind(callee("m", True, body=False)), "class C(I):", *_ind(callee("m", True))],
                      ["o: I = C()"], "o.m"),
        "call": (["class C:", *_ind(callee("__call__", True))], ["o: C = C()"], "o"),
        "constructor": ([f"class C{declared}:", *_ind(callee("__init__", True))], [], "C"),
        "struct": ([f"struct C{declared}:", *_ind(callee("__init__", True))], [], "C"),
    }  # fmt: skip
    host, before, name = hosts[s.route]
    if s.beside:
        host = [*host, f"def f({', '.join(f'{p.name}: object' for p in s.params)}) -> None:", "    print('objects')"]
    call = f"{name}{written}({args})"
    given = [(f"s{i}", ty(a.source)) for i, a in enumerate(s.args) if _variable(a.source)]
    lines = [*([f"class R[{names}]:", "    pass"] if own else []), *(["class Hole:", "    pass"] if typed else []), *host,
             f"def go({', '.join(f'{name}: {t.spelled}' for name, t in given)}) -> None:",
             *_ind([*before, f"hole: Hole = {call}" if typed else call]),
             "def main() -> None:", f"    go({', '.join(typemodel.value_of(t) for _, t in given)})"]  # fmt: skip
    text = "\n".join(lines) + "\n"
    return typemodel._needs(text) + text


# CS0029 where the checker has no type for the result, and C# is the first to refuse it: C# has inferred. The overload beside
# it returns None.
TYPE_RE = re.compile(r"(?:type '[RC]\[(?=.+\]' to variable of type 'Hole')|compile \(|assign ')"
                     r"(CS0029|None(?=' to non)|.+(?=\]' to variable))")  # fmt: skip


def probe(s: Shape) -> Tuple[str, str, "re.Pattern[str]"]:
    """What the checker takes the type parameters for, which the values do not show (a `Derived` prints alike as a `Base`)."""
    return "type", render(s, typed=True), TYPE_RE


def _cs(t: Ty) -> Optional[str]:
    if t.head in VARIABLES:
        return t.head
    if not t.args:
        return typemodel.CS[t.head]
    inner = _cs(t.args[0])
    if inner is None or t.head == "strict" or t.head == "loose" and (holds(t) or not is_value(t)):
        return None
    return {"loose": f"{inner}?", "list": f"List<{inner}>", "Seq": f"IEnumerable<{inner}>"}[t.head]


def no_csharp(s: Shape) -> Optional[str]:
    """None where C# answers the same question; else why not."""
    if s.route != "function":
        return "C# is asked of a static method; its constructors infer nothing"
    if any(v.default for v in s.variables):
        return "C# has no default for a type parameter"
    spelled = (*(p.type for p in s.params), *s.written, *(a.source for a in s.args if _variable(a.source)))
    if any(_cs(ty(t)) is None for t in spelled):
        return "a `T?` is Sharpy's own type, and a reference type's `T | None` is a C# annotation"
    for a in s.args:
        if a.source == EMPTY or a.source in LITERALS and (LITERALS[a.source]["none"] == "call" or "Some" in a.source):
            return "C# has no `Optional[T]` and no display without a type"
    for source, slot in facts(s).slots:
        if source is not None and source.none and not holds(slot) and not is_value(slot):
            return "every C# reference type takes `null`"
    if any(p.kind == "rest" for p in s.params) and any(a.source == "None" for a in s.args):
        return "a `null` is C#'s array of the rest"
    if any(a.source == "str" and p.type == "Seq(T)" for a, p in zip(s.args, s.params)):
        return "a C# `string` is an `IEnumerable<char>`"
    return None


def render_cs(s: Shape) -> str:
    first = [f"{_cs(ty(a.source))} s{i} = default({_cs(ty(a.source))});" for i, a in enumerate(s.args) if _variable(a.source)]
    texts = [{"None": "null"}.get(x := _text(a.source, i), x) for i, a in enumerate(s.args)]
    args = ", ".join((f"{a.name}: " if a.name else "") + x for a, x in zip(s.args, texts))
    names = ", ".join(v.name for v in s.variables)
    where = "".join(f" where {v.name} : {v.constraint}" for v in s.variables if v.constraint)
    sig = ", ".join(f"params {t}[] {p.name}" if p.kind == "rest" else f"{t} {p.name}"
                    for p in s.params for t in [_cs(ty(p.type))])  # fmt: skip
    printed = ' + "," + '.join(f"typeof({v.name})" for v in s.variables)
    other = ", ".join(f"object {p.name}" for p in s.params)
    beside = f'static void F({other}) {{ Console.WriteLine("objects"); }} ' if s.beside else ""
    written = f"<{', '.join(str(_cs(ty(w))) for w in s.written)}>" if s.written else ""
    return (f"{typemodel.CS_PRELUDE}static class P {{ const int K = 7; static void F<{names}>({sig}){where} "
            f"{{ Console.WriteLine({printed}); }} {beside}static void Main() {{ {' '.join(first)} F{written}({args}); }} }}"
            "\n")  # fmt: skip


# --------------------------------------------------------------------------------------------
# Facts.
# --------------------------------------------------------------------------------------------
@dataclass(frozen=True)
class Model:
    routes: Mapping[str, Mapping[str, object]]
    constraints: Mapping[str, Mapping[str, object]]
    claims: Tuple[Claim, ...] = ()


@dataclass(frozen=True)
class Bound:
    """What one argument says of a type parameter: it is this type, or one this type converts to."""

    variable: str
    type: Ty
    exact: bool


def is_value(t: Ty) -> bool:
    return is_value(t.args[0]) if t.head == "loose" else bool(HEADS[t.head]["value"])


def says(declared: Ty, given: Ty, exact: bool = False) -> Iterator[Bound]:
    """What a value of type `given` says of the type parameters in `declared`. An invariant type argument is the type
    itself; one that may vary, and the value as a whole, is a lower bound (C# §12.6.3.10)."""
    if declared.head in VARIABLES:
        yield Bound(declared.head, given, exact)
    elif HEADS[declared.head]["loose"]:  # "binds `T` from the argument's payload", and a bare value is one
        yield from says(declared.args[0], given.args[0] if HEADS[given.head]["loose"] else given, exact)
    elif given.head == declared.head or declared.head in HEADS[given.head]["bases"]:
        for d, g in zip(declared.args, given.args):
            yield from says(d, g, exact or HEADS[declared.head]["args"] != "out" or is_value(g))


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


@dataclass
class Facts:
    shape: Shape
    stage: str
    model: Model = field(repr=False)

    is_value = staticmethod(is_value)

    def how(self, source: Source, target: Ty) -> Optional[str]:
        return typemodel.conversion(source, target, self.stage, typemodel.BASE)

    @cached_property
    def sources(self) -> List[Optional[Source]]:
        """What is passed; None for a display of nothing."""
        return [None if a.source == EMPTY else typemodel.source_of(a.source, typemodel.BASE) if a.source in LITERALS
                else Source(ty(a.source)) for a in self.shape.args]  # fmt: skip

    @cached_property
    def takes(self) -> List[Param]:
        """The parameter of each argument (slice 1)."""
        (row,) = overloads.Facts(overloads.Shape(ANY_CALLEE, (self.shape.params,), self.shape.args), overloads.BASE).takes
        return list(row or ())

    @cached_property
    def fills(self) -> List[Tuple[Optional[Source], Ty]]:
        """Each argument with the declared type of its parameter."""
        return [(x, ty(p.type)) for x, p in zip(self.sources, self.takes)]

    @cached_property
    def bounds(self) -> List[Bound]:
        out: List[Bound] = []
        for x, declared in self.fills:
            if x is None or x.type is None:
                continue  # "an argument that carries no payload binds nothing"
            if x.wraps is not None and HEADS.get(declared.head, {}).get("strict"):
                out += says(declared.args[0], x.wraps.type)  # type: ignore[arg-type]  # `Some(v)` constructs the slot's `T?`
            else:
                out += says(declared, x.type)
        return out

    def settle(self, variable: str) -> Optional[Ty]:
        """The one type the bounds allow: the exact one, or the lower bound every other converts to."""
        bounds = [b for b in self.bounds if b.variable == variable]
        exact = {b.type for b in bounds if b.exact}
        if exact:
            return exact.pop() if len(exact) == 1 else None
        types = dict.fromkeys(b.type for b in bounds)
        hows = {t: [self.how(Source(u), t) for u in types] for t in types}
        found = [t for t, row in hows.items() if None not in row]
        free = [t for t in found if typemodel.CHECKED not in hows[t]]  # a slot that needs no check is before one that does
        return (free or found)[0] if len(free or found) == 1 else None

    @cached_property
    def given(self) -> bool:
        """The type arguments are written."""
        return bool(self.shape.written)

    @property
    def miscounted(self) -> bool:
        """More type arguments are written than there are type parameters, or fewer than have no default."""
        needed = sum(not v.default for v in self.shape.variables)
        return self.given and not needed <= len(self.shape.written) <= len(self.shape.variables)

    @cached_property
    def closed(self) -> Dict[str, Optional[Ty]]:
        out: Dict[str, Optional[Ty]] = {}
        for i, v in enumerate(self.shape.variables):
            if i < len(self.shape.written):
                out[v.name] = ty(self.shape.written[i])
            elif not self.given and any(b.variable == v.name for b in self.bounds):
                out[v.name] = self.settle(v.name)
            else:
                known = {k: t for k, t in out.items() if t is not None}
                out[v.name] = filled(ty(v.default), known) if v.default and holds(ty(v.default)) <= set(known) else None
        return out

    @property
    def unsaid(self) -> bool:
        """Nothing says what a type parameter is."""
        return not self.given and any(
            not v.default and all(b.variable != v.name for b in self.bounds) for v in self.shape.variables)  # fmt: skip

    @property
    def torn(self) -> bool:
        """What the arguments say of a type parameter is no one type."""
        return not self.unsaid and not self.miscounted and None in self.closed.values()

    @property
    def known(self) -> bool:
        return not self.miscounted and not self.unsaid and not self.torn

    def meets(self, t: Ty, constraint: str) -> bool:
        row, nullable = self.model.constraints[constraint], t.head == "loose" and is_value(t)
        if row["base"] and not (t.head != "loose" and self.how(Source(t), ty(str(row["base"])))):
            return False
        if row["made"] and (t.args[0] if t.head == "loose" else t).head in UNMADE:
            return False
        return row["value"] is None or is_value(t) == row["value"] and not (row["value"] and nullable)

    @property
    def unmet(self) -> bool:
        return self.known and any(v.constraint and not self.meets(self.closed[v.name], v.constraint)  # type: ignore[arg-type]
                                  for v in self.shape.variables)  # fmt: skip

    @cached_property
    def slots(self) -> List[Tuple[Optional[Source], Ty]]:
        """Each argument with its closed slot."""
        by = {k: t for k, t in self.closed.items() if t is not None}
        return [(x, filled(declared, by)) for x, declared in self.fills]

    @cached_property
    def refused(self) -> List[str]:
        """The code of each argument its closed slot refuses."""
        if not self.known:
            return []
        each = [c for x, t in self.slots if (c := self.misfit(x, t))]
        return [*each, BLANK] if each and self.split else each

    def misfit(self, source: Optional[Source], slot: Ty) -> Optional[str]:
        """The code of an argument its slot refuses."""
        if source is None:
            held = slot.args[0] if slot.head == "loose" else slot
            return None if held.head in DISPLAYED else typemodel.NO_COMMON
        return typemodel.refusal(source, slot, self.stage)

    @cached_property
    def split(self) -> bool:
        """Two arguments say different types of one type parameter: either the type parameter or an argument is to blame."""
        said = {(b.variable, b.type) for b in self.bounds}
        return not self.given and len(said) > len({v for v, _ in said})

    @property
    def applies(self) -> bool:
        return self.known and not self.unmet and not self.refused

    @property
    def other(self) -> bool:
        """The overload for `object`s is called: the generic one does not apply, or has the same types and is generic."""
        return self.shape.beside and not (self.applies and any(t != TOP for _, t in self.slots))

    @property
    def unsaid_codes(self) -> Tuple[str, ...]:
        """That nothing says the type, or what is wrong with an argument whatever the type is."""
        whatever = dict.fromkeys(VARIABLES, TOP)
        each = [typemodel.NO_COMMON if x is None else self.misfit(x, filled(t, whatever)) if t.head not in VARIABLES
                else typemodel.EMPTY_REFUSED if x.none == "call" else None for x, t in self.fills]  # fmt: skip
        if not self.shape.args and not self.model.routes[self.shape.route]["own"]:
            each.append(typemodel.NO_COMMON)  # a constructor is asked for the type of what it makes
        return (BLANK, *filter(None, each))


# --------------------------------------------------------------------------------------------
# Claims.
# --------------------------------------------------------------------------------------------
DOC = "docs/language_specification/"
GE, OR, TD = DOC + "generics.md", DOC + "overload_resolution.md", DOC + "type_parameter_defaults.md"
BLANK, ARITY = "SPY0237", "SPY0224"


def refuse(*codes: str) -> Verdict:
    return ("refuse", *dict.fromkeys(codes))  # type: ignore[return-value]


CLAIMS: List[Claim] = [
    Claim("all-type-arguments-or-none", "A1",
          f"{GE}: partial type argument specification is not supported: all or none, where {TD}: those with a default may be "
          "omitted",
          "infer", lambda s, f: f.miscounted, lambda s, f: refuse(ARITY)),
    Claim("nothing-says-the-type", "A2",
          f"{GE}: an argument that carries no payload (`None()`, a bare `None`) binds nothing: it is refused with the "
          f"explicit-syntax steer (SPY0237); {OR}: a type parameter no argument binds and no PEP-696 default supplies",
          "infer", lambda s, f: f.unsaid and not s.beside, lambda s, f: refuse(*f.unsaid_codes)),
    Claim("no-one-type", "A1",
          f"{OR}: inference fails on a conflict between two arguments binding different concrete types to the same type "
          "parameter (C# §12.6.3), which in C# they do where no one of the types takes each of the others",
          "infer", lambda s, f: f.torn and not s.beside, lambda s, f: refuse(BLANK, str(typemodel.SLOTS["arg"]["code"]))),
    Claim("a-constraint-is-not-met", "A1", f"{GE}: `T: Interface` is `where T : Interface`; the code: no sentence; measured",
          "infer", lambda s, f: f.unmet and not s.beside, lambda s, f: refuse(BLANK)),
    Claim("the-closed-slot-refuses", "A1",
          f"{GE}: once inference, or a written type argument, closes `T`, every argument is checked against the closed slot "
          "exactly as at a non-generic callee",
          "infer", lambda s, f: f.known and not f.unmet and bool(f.refused) and not s.beside, lambda s, f: refuse(*f.refused)),
    Claim("the-type-is-inferred", "A1", f"{GE}: type inferred from the argument; {TD}: or the default's",
          "infer", lambda s, f: f.applies and not f.other, lambda s, f: run("inferred")),
    Claim("another-overload-is-called", "A1",
          f"{OR}: a candidate whose inference fails is not applicable; a non-generic overload beats a generic one of equal types "
          "(criterion 7)",
          "infer", lambda s, f: f.other, lambda s, f: run("objects")),
]  # fmt: skip
BASE = Model(ROUTES, CONSTRAINTS, tuple(CLAIMS))


def facts(s: Shape, stage: str = "today", model: Model = BASE) -> Facts:
    return Facts(s, stage, model)


@dataclass
class Judgement:
    fired: List[Tuple[Claim, Verdict]]
    facts: Facts

    @property
    def status(self) -> str:
        return {0: "gap", 1: "derived"}.get(len(self.fired), "clash")


def judge(s: Shape, stage: str = "today", model: Model = BASE) -> Judgement:
    f = facts(s, stage, model)
    return Judgement(fire(model.claims, stage, "infer", s, f), f)


def printed(f: Facts) -> str:
    """What the callee prints: each value, as its closed slot holds it, in the order of the parameters."""
    order = [p.name for p in f.shape.params]
    each = sorted(zip(f.takes, f.slots), key=lambda x: order.index(x[0].name))
    return "".join((EMPTY if x is None else typemodel.shown(x, t, f.stage, typemodel.BASE)) + "\n" for _, (x, t) in each)


def predict(j: Judgement) -> Tuple[str, ...]:
    """The observations a derived judgement allows: what is printed, or a refusal by any of the codes."""
    ((_, v),) = j.fired
    if v[0] == "refuse":
        return tuple(f"refused:{c}" for c in v[1:])
    return ("runs:" + ("objects\n" if v[1] == ("objects",) else printed(j.facts)),)


def typed(f: Facts) -> str:
    """The type parameters as the compiler's message has them."""
    return ", ".join(typemodel.called(t) for t in f.closed.values() if t is not None)
