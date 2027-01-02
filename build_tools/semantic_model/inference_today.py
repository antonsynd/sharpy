"""What `sharpyc` does with a call of a generic callee (inference.py), stated as the model with defects.

Four steps, as in the compiler: the arguments are typed, the type parameters are inferred from them, the constraints are
asked, and each argument is checked against its closed slot. What the compiler does on the way is a table, STEPS: for each
route, what is right there. In the model all of it is; a defect is the cells the compiler has instead. `today` with no
defect does what the model allows, and with all of them what was measured, to the last error code.
"""

from __future__ import annotations

from dataclasses import dataclass, field, replace
from functools import cached_property, lru_cache, partial
from typing import Callable, Dict, Iterable, Iterator, List, Mapping, Optional, Set, Tuple

from . import typemodel
from .inference import ARITY, BASE, BLANK, CONSTRAINTS, ROUTES, TOP, VARIABLES, Bound, Facts, Model, Shape, facts, printed, said
from .pieces import Divergence, cells, compiler
from .typemodel import HEADS, Source, Ty, filled, holds, is_value, ty

# The arguments:
#   typed     a display of nothing and a `None()` wait until the type parameters are closed
#   void      a bare `None` says nothing of a type parameter
#   item      an item of a `*rest` has a slot
#   display   a display of nothing has a type at an `IEnumerable[T]`
#   named     a keyword argument is "asked" as a position is; or that, but "alone", with no slot; or "checked" only, or "unread"
#   rest      each argument of a `*rest` is asked
# the inference:
#   kept      of two types "all" convert to one; or the "first" stays, where one of the two converts to the other
#   told      a failure is reported
#   default   a default stands in where nothing is said: True, or only with an "argument"
# the constraints:
#   native    a number, a `bool` and a `str` are asked whether they implement the interface
#   made      `new()` is asked
#   nullable  `int | None` is no `struct`
# the written type arguments:
#   index     "types"; or a `T | None` and a `T?` in them make them an index, or they are "always" one
#   picked    a callee with written type arguments is found
# the closed slot:
#   inner     `list[T | None]` is another type than `list[T]` where `T` is a class
#   (and piece 6's relation, whose defects are cells of its own table)
# and the C#:
#   array     a lone `None` is an item of the `*rest`, not its array
#   written   the call is written with its type arguments
#   held      a bare value is not converted to a `T?`
#   ranked    beside another overload, a slot of the closed type is compared with the other's
RIGHT_STEPS: Dict[str, object] = {
    "typed": True, "void": True, "item": True, "display": True, "named": "asked", "rest": True, "kept": "all",
    "told": True, "default": True, "native": True, "made": True, "nullable": True, "index": "types", "picked": True,
    "inner": True, "array": True, "written": True, "held": True, "ranked": True,
}  # fmt: skip


@dataclass(frozen=True)
class Compiler(Model):
    steps: Mapping[str, Mapping[str, object]] = field(default_factory=dict)
    heads: Mapping[str, Mapping[str, object]] = field(default_factory=lambda: HEADS)

    @cached_property
    def refusal(self) -> Callable[[Source, Ty], Optional[str]]:
        """Piece 6's relation, with the cells the compiler has."""
        return lru_cache(maxsize=None)(partial(typemodel.refusal, model=replace(typemodel.BASE, heads=self.heads)))


RIGHT = Compiler(ROUTES, CONSTRAINTS, BASE.claims, dict.fromkeys(ROUTES, RIGHT_STEPS))
MEMBERS = ("method", "inherited", "static", "interface")
BUILT = ("constructor", "struct")
INFERRED = ("function", "nested", *BUILT, *MEMBERS)  # all but `__call__`, whose type parameters the checker leaves open

PIECE_6 = {d.id: d.cells for d in typemodel.DIVERGENCES}
DEFECTS: Tuple[Divergence, ...] = (
    Divergence("the-first-argument-decides", "#3070",
               "the first type an argument gives `T` stays: `f(a_base, a_derived)` runs and `f(a_derived, a_base)` is refused; "
               "`f(a_uint8, 7)` takes `T` for `uint8`, and `f(an_int, an_int_or_none)` is a conflict",
               cells("kept", INFERRED, "first")),
    Divergence("a-rest-says-one-thing", "#3070", "of the arguments of a `*rest` only the first is asked for `T`",
               cells("rest", ("function",))),
    Divergence("an-untyped-argument-does-not-wait", "#3070",
               "`[]` and `None()` are typed before `T` is closed: `f(7, [])` for `(T, Seq[T])` is SPY0227, `f(Some(7), None())` "
               "is SPY0237 and SPY0244, and `f([])` for a `list[T]` is a `List<T>` in C#, which knows no `T` there: CS0246",
               cells("typed", INFERRED)),
    Divergence("an-item-has-no-slot", "#2146",
               "a `None()` in a `*rest: T?` is SPY0227, generic or not", cells("item", ("function",))),
    Divergence("an-iterable-is-no-slot", "#2146",
               "`[]` is refused for an `IEnumerable[int]` (SPY0227), generic or not", cells("display", ("function",))),
    Divergence("a-constraint-is-half-asked", "#2212",
               "any number, `bool` or `str` passes an interface constraint, any type `new()`, and `int | None` is a `struct`: "
               "CS0315, CS0311, CS0310, CS0453",
               (*cells("native", ("function",)), *cells("made", ("function",)), *cells("nullable", ("function",)))),
    Divergence("a-member-goes-on", "#2950",
               "where the inference fails at a method, no error says so: the arguments are checked against the open `T`, or "
               "C# is asked to infer and cannot (CS0411); a default is not used either",
               (*cells("told", MEMBERS), *cells("default", MEMBERS), *cells("void", MEMBERS))),
    Divergence("a-constructor-without-arguments", "#2950",
               "a constructor called with no argument does not use the default of its class's type parameter: SPY0227",
               cells("default", BUILT, "argument")),
    Divergence("a-member-call-is-written-bare", "#2950",
               "the C# call of a method has no type arguments, so C# infers again: `o.m(a_uint8, 7)` is typed as of `uint8` and "
               "runs with `int`, and for `(list[T], T)` it is CS0411",
               cells("written", MEMBERS)),
    Divergence("a-generic-call-dunder-is-open", "#2950",
               "the checker never infers for `__call__`: the result is of type `R[T]`, `Some(7)` has no slot to say its "
               "type, and C# infers",
               cells("kept", ("call",), "never")),
    Divergence("a-keyword-is-not-asked", "#2976",
               "a keyword argument says nothing of `T`: at a constructor that is SPY0237, and at a method the argument is not "
               "checked, and where all are keywords the result has no type; at a function `a=None()` is typed without its slot",
               (*cells("named", ("function", "nested"), "alone"), *cells("named", BUILT, "checked"),
                *cells("named", MEMBERS, "unread"))),
    Divergence("type-arguments-are-an-index", "#2959",
               "the type arguments of a static method and of a `__call__` are read as an index (SPY0320), and so are those of a "
               "function where one is a `T | None` or a `T?`",
               (*cells("index", ("static", "call"), "always"), *cells("index", ("function",), "nullable"))),
    Divergence("an-interface-method-is-two", "#2974",
               "a method called through its interface with written type arguments is ambiguous (SPY0353), or unchecked",
               cells("picked", ("interface",))),
    Divergence("a-list-of-nullables-is-a-list", "#2674",
               "a `list[Base]` is taken for a `list[Base | None]`", cells("inner", ("function",))),
    Divergence("none-is-an-object", "#2674", "a bare `None` is stored in an `object`", PIECE_6["none-is-an-object"]),
    Divergence("an-optional-varies", "#2961",
               "a `T?` is accepted for a `U?` where a `T` is for a `U`: CS1503", PIECE_6["an-optional-varies"]),
    Divergence("a-lone-none-is-the-array", "#1985",
               "a `None` that is all of a `*rest` is C#'s array itself, and the callee's loop throws",
               cells("array", ("function",))),
    Divergence("csharp-wraps-a-bare-value", "#2961",
               "the checker gives a bare `int` to no `T?` and calls the overload for `object`s, but C# converts it to an "
               "`Optional<int>` and runs the generic one",
               cells("held", ("function",))),
    Divergence("a-closed-slot-ties", "#2806",
               "`f(a: list[T], b: T)` with `T` an `object` ties with `f(a: object, b: object)`: SPY0353",
               cells("ranked", ("function",))),
)  # fmt: skip


@lru_cache(maxsize=None)
def made(defects: Tuple[Divergence, ...]) -> Compiler:
    return compiler(RIGHT, defects)


right = lru_cache(maxsize=None)(facts)  # what the model says of a shape, whatever the defects


# --------------------------------------------------------------------------------------------
# The checker.
# --------------------------------------------------------------------------------------------
UNKNOWN = Ty("?")  # the type of what was refused: it goes with any
VOID = Ty("void")  # the type of a bare `None`, where that is a type
NEVER = Ty("strict", (Ty("~"),))  # the type of a `None()` no slot has given one


def _odd(t: Ty) -> bool:
    return t in (UNKNOWN, VOID, *NEVER.args) or t.head in VARIABLES or any(map(_odd, t.args))


@lru_cache(maxsize=None)
def related(a: Ty, b: Ty) -> bool:
    """The compiler's `IsAssignableTo`, which is not the relation of a store: it knows no `int` for an `int | None`, and no
    `list` for an `IEnumerable`."""
    if a == b or b == TOP or UNKNOWN in (a, b):
        return True
    if a.head == "loose":
        (inner,), both = a.args, b.head == "loose"
        return related(inner, b.args[0] if both else b) and (both or not (is_value(inner) or inner.args))
    return not (a.args or b.args or _odd(a) or _odd(b)) and typemodel.accepts(Source(a), b)


def says(declared: Ty, given: Ty, above: bool = False) -> Iterator[Tuple[str, Ty, bool]]:
    """What the compiler reads of an argument; `above` where it was found through a base type, whose arguments may vary."""
    if declared.head in VARIABLES:
        yield declared.head, given, above
    elif declared.head == "loose":
        yield from says(declared.args[0], given.args[0] if given.head == "loose" else given)
    elif given.head == declared.head or given.head in HEADS and declared.head in HEADS[given.head]["bases"]:
        for d, g in zip(declared.args, given.args):
            yield from says(d, g, given.head != declared.head)


class Checker:
    def __init__(self, s: Shape, m: Compiler):
        self.shape, self.does, self.right, self.refusal = s, m.steps[s.route], right(s), m.refusal
        self.codes: List[str] = []  # the errors of the arguments themselves
        self.failed = ""  # why the inference fails: a "conflict", "nothing", a "constraint"
        self.closed: Dict[str, Ty] = {}
        self.places = [s.params.index(p) for p in self.right.takes]  # where the parameter of each argument stands

    # ---- the arguments -----------------------------------------------------------------------
    @property
    def untyped(self) -> bool:
        """An argument has no type without its slot."""
        return any(x is None or x.none == "call" or x.wraps is not None for x in self.right.sources)

    def type_of(self, source: Optional[Source], declared: Ty) -> Optional[Ty]:
        """The type an argument has for the inference; None where it says nothing."""
        if self.does["typed"] and (source is None or source.none == "call"):
            return None
        if source is None:
            if declared.head == "list":
                return declared
            self.codes.append(typemodel.NO_COMMON)
            return UNKNOWN
        if source.none == "call" and declared.head != "strict":
            self.codes.append(typemodel.EMPTY_REFUSED)
        if source.none:
            void = VOID if source.none == "bare" else Ty("strict", (VOID,))
            return NEVER if source.none == "call" and declared.head != "strict" else None if self.does["void"] else void
        return source.type

    # ---- the inference -----------------------------------------------------------------------
    def infer(self) -> None:
        s, does = self.shape, self.does
        places = self.places
        asked: Set[int] = set()
        bounds: List[Bound] = []
        for i in sorted(range(len(s.args)), key=places.__getitem__):
            (source, declared), named = self.right.fills[i], bool(s.args[i].name)
            loose = named and does["named"] in ("alone", "unread") or not does["item"] and s.params[places[i]].kind == "rest"
            if loose and (source is None or source.none == "call"):
                self.codes.append(typemodel.NO_COMMON)
            given = self.type_of(source, declared)
            again = places[i] in asked and not does["rest"]
            asked.add(places[i])
            if given is None or again or named and does["named"] in ("checked", "unread"):
                continue
            if does["kept"] == "all":
                bounds += () if _odd(given) else said(source, declared)
                continue
            for variable, t, above in says(declared, given):
                old = self.closed.setdefault(variable, t)
                if not (related(old, t) or related(t, old)):
                    self.failed = "conflict"
                elif above and related(old, t):
                    self.closed[variable] = t
        if does["kept"] == "all":
            settled = {b.variable: self.right.settle(b.variable, bounds) for b in bounds}
            self.closed = {k: t for k, t in settled.items() if t is not None}
            self.failed = "conflict" if len(self.closed) < len(settled) else ""
        self.default()

    def default(self) -> None:
        for v in self.shape.variables:
            if v.name not in self.closed:
                if v.default and (self.does["default"] is True or self.does["default"] and self.shape.args):
                    self.closed[v.name] = filled(ty(v.default), self.closed)
                else:
                    self.failed = self.failed or "nothing"

    def meets(self, t: Ty, constraint: str) -> bool:
        row, does = CONSTRAINTS[constraint], self.does
        if t == UNKNOWN:
            return not (row["base"] or row["value"])
        if _odd(t) or not does["native"] and row["base"] and (t.head in typemodel.NUMERIC or t.head in ("bool", "str")):
            return True
        if not does["made"] and row["made"] or not does["nullable"] and row["value"] and is_value(t):
            return True
        return self.right.meets(t, constraint)

    @property
    def unmet(self) -> bool:
        return any(v.constraint and v.name in self.closed and not self.meets(self.closed[v.name], v.constraint)
                   for v in self.shape.variables)  # fmt: skip

    # ---- the closed slots --------------------------------------------------------------------
    def misfit(self, source: Optional[Source], declared: Ty, by: Mapping[str, Ty]) -> Optional[str]:
        slot = filled(declared, by)
        if source is None:
            return typemodel.NO_COMMON if not self.does["display"] and slot.head == "Seq" else self.right.misfit(source, slot)
        if slot.head in VARIABLES and slot.head not in by:  # an open one takes nothing
            return typemodel.refusal(source, ty("Other")) or str(typemodel.SLOTS["arg"]["code"])
        if _odd(slot):
            inner = slot.args[0] if slot.args else slot
            given = source.type is not None or source.none == "bare"
            if slot.head == "strict" and given and (inner == UNKNOWN or inner.head in VARIABLES):
                return typemodel.NOT_OPTIONAL
            if slot.head not in ("list", "Seq") or inner != UNKNOWN or not given:
                return None
            if source.none:
                return typemodel.NONE_REFUSED
            fits = source.type.head == slot.head or slot.head in HEADS[source.type.head]["bases"]
            return None if fits else str(typemodel.SLOTS["arg"]["code"])
        if not self.does["inner"] and _plain(slot) == _plain(source.type):
            return None
        return self.refusal(source, slot)

    def misfits(self, by: Mapping[str, Ty]) -> List[str]:
        fills = [f for f, a in zip(self.right.fills, self.shape.args) if not a.name or self.does["named"] != "unread"]
        return [c for source, declared in fills if (c := self.misfit(source, declared, by))]


def _plain(t: Optional[Ty]) -> Optional[Ty]:
    """A `list[Base | None]` as a `list[Base]`: C# has one type for the two."""
    if t is None or not t.args:
        return t
    inner = t.args[0]
    return Ty(t.head, (inner.args[0],)) if t.head == "list" and inner.head == "loose" and not is_value(inner) else t


# --------------------------------------------------------------------------------------------
# C#.
# --------------------------------------------------------------------------------------------
def broken(f: Facts, t: Ty, constraint: str) -> Optional[str]:
    """The code of a type that does not meet a constraint."""
    if _odd(t) or f.meets(t, constraint):
        return None
    row = CONSTRAINTS[constraint]
    if row["made"]:
        return "CS0310"
    if row["base"]:
        return "CS0311" if not is_value(t) else "CS0313" if t.head == "loose" else "CS0315"
    return "CS0453"


def wraps(source: Optional[Source], slot: Ty) -> bool:
    """C# converts the value to the `Optional<T>`, by the operator the type declares: of an interface there is none. An
    `Optional<object>` is made of an `Optional<int>` too, which is an object."""
    if source is None or source.type is None or slot.head != "strict" or HEADS[source.type.head]["interface"]:
        return False
    return typemodel.accepts(source, slot.args[0])


def inferred(s: Shape, held: bool = True) -> Tuple[Optional[Dict[str, Ty]], str]:
    """What C# infers for a call that is written without type arguments, or its code: it has no default, and a literal is of its
    own type beside an exact one. A `T | None` of a bare type parameter is a `T` there."""
    bare = facts(replace(s, params=tuple(replace(p, type=p.type.replace("loose(T)", "T")) for p in s.params),
                         variables=tuple(replace(v, default="", constraint="") for v in s.variables)))  # fmt: skip
    if not bare.known:
        return None, "CS0411"
    left = [(x, declared, t) for (x, declared), (_, t) in zip(bare.fills, bare.slots)
            if t != TOP and (held or not wraps(x, t))]  # fmt: skip  # an `object` takes any value, a null too
    if any(x is not None and x.type is not None and any(said(x, declared)) and typemodel.refusal(Source(x.type), t)
           for x, declared, t in left):  # fmt: skip
        return None, "CS0411"  # what one argument says of the type parameter, another does not convert to
    return bare.closed, "CS1503" if any(bare.misfit(x, t) for x, _, t in left) else ""


def ran(s: Shape, by: Mapping[str, Ty]) -> str:
    """What the callee prints, or how its loop over the `*rest` stops."""
    f = facts(s)
    f.closed = dict(by)
    return "runs:" + printed(f)


def lowered(s: Shape, c: Checker) -> str:
    """What the accepted call does."""
    by, does = c.closed, c.does
    if not s.written and (not does["written"] or does["kept"] == "never"):
        by, code = inferred(s, held=False)
        if code:
            return f"{code},SPY0908"
    codes = [x for v in s.variables if v.constraint and (x := broken(c.right, by[v.name], v.constraint))]
    if any(t.head in VARIABLES for t in by.values()):  # the `T` of the callee
        codes.append("CS0246")
    for source, declared in c.right.fills:
        slot = filled(declared, by)
        if source is None and holds(slot) and slot.args[0].head == "loose":  # a `List<T>` for a `List<T?>`
            codes.append("CS1503")
        if source is None or source.type is None:
            continue
        fits = slot.head != "strict" or source.type == slot or source.wraps is not None or wraps(source, slot)
        if holds(slot) or not fits:
            codes.append("CS1503")
    if codes:
        return ",".join(sorted({*codes, "SPY0908"}))
    rest = [x for (x, _), p in zip(c.right.fills, c.places) if s.params[p].kind == "rest"]
    if not does["array"] and len(rest) == 1 and rest[0] is not None and rest[0].none == "bare":
        first = ran(replace(s, params=s.params[:-1], args=s.args[:-1]), by)[len("runs:"):]
        return "raises:NullReferenceException" + (first and f"\n{first}")
    return ran(s, by)


# --------------------------------------------------------------------------------------------
# The call.
# --------------------------------------------------------------------------------------------
def _codes(codes: Iterable[str]) -> str:
    return ",".join(sorted(set(codes)))


def _written(s: Shape, m: Compiler) -> Tuple[List[str], Checker]:
    """A call with its type arguments."""
    c, heads = Checker(s, m), [ty(w).head for w in s.written]
    if c.does["index"] == "always":
        return ["SPY0320"], c
    if c.does["index"] == "nullable" and {"loose", "strict"} & set(heads):
        return ["SPY0320", "SPY0342", *[typemodel.NO_COMMON] * c.untyped], c
    if c.right.miscounted:
        return [ARITY], c
    c.closed = c.right.closed
    if c.unmet:
        return [BLANK], c
    codes = c.misfits(c.closed)
    if not c.does["picked"]:
        return ["CS1503", "SPY0908"] if codes else ["SPY0353"], c
    return codes, c


def _bare(s: Shape, m: Compiler) -> Tuple[List[str], Checker]:
    """A call without them."""
    c = Checker(s, m)
    if c.does["kept"] == "never":
        return [typemodel.NO_COMMON] * c.untyped, c
    c.infer()
    if c.failed and c.does["told"]:
        nothing = typemodel.NO_COMMON if not (s.args or ROUTES[s.route]["own"]) else BLANK
        return [*c.codes, nothing], c
    if c.unmet:
        return [*c.codes, *[BLANK] * bool(c.does["told"])], c
    return [*c.codes, *c.misfits({} if c.failed == "conflict" else c.closed)], c


@lru_cache(maxsize=1)
def _called(s: Shape, defects: Tuple[Divergence, ...]) -> Tuple[List[str], Checker]:
    """The checker on the call, which `today` and `typed` each read."""
    return (_written if s.written else _bare)(s, made(defects))


def today(s: Shape, defects: Iterable[Divergence] = DEFECTS) -> str:
    """What the compiler with these defects does: what runs, or every error code it reports."""
    codes, c = _called(s, tuple(defects))
    if s.beside:
        closed = [(declared, filled(declared, c.closed)) for _, declared in c.right.fills]
        if codes or all(t == TOP for _, t in closed):  # and C# picks again
            found, code = inferred(s, bool(c.does["held"]))
            again = [] if code else [filled(t, found) for _, t in c.right.fills]
            if all(t == TOP for t in again) or any(
                    v.constraint and broken(c.right, found[v.name], v.constraint) for v in s.variables):  # fmt: skip
                return "runs:objects\n"
            # an `object` and an `Optional<object>` are each converted to the other, and an `object` is one of the two
            tied = [x for x, t in zip(c.right.sources, again) if t == ty("strict(object)")]
            if tied:
                return "runs:objects\n" if tied[0].type == TOP else "CS0121,SPY0908"
            return ran(s, found)
        # the generic one is better where its slot is not an `object`, and the other where a bare `T` is closed at one
        if not c.does["ranked"] and any(declared.head in VARIABLES and t == TOP for declared, t in closed):
            return "SPY0353"
    return _codes(codes) if codes else lowered(s, c)


def typed(s: Shape, defects: Iterable[Divergence] = DEFECTS) -> str:
    """The type the checker gives the call, as the cache has it."""
    codes, c = _called(s, tuple(defects))
    if s.beside and (codes or all(filled(t, c.closed) == TOP for _, t in c.right.fills)):
        return "None"
    if c.does["kept"] == "never":
        return ", ".join(v.name for v in s.variables)
    each = [c.closed.get(v.name) for v in s.variables]
    return ", ".join(typemodel.called(t) for t in each if t is not None) if all(each) else "CS0029"
