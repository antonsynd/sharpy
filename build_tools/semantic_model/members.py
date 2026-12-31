"""Piece 4 of the semantic model, slice 1: a member of a class body, used through a receiver.

Pieces 1 and 2 (binding.py) are about a bare name. A method never reads a class member bare (the
class body is closed, `member-not-bare`), so they decide nothing about a member; this slice is about
the qualified use `r.x`, where the class-body rulings of 2026-12-12 live. The same four layers:

    Shape     a program: one type that declares one member `x`, and one use of `x` through a receiver
              at a site. Shapes are enumerated (`shapes()`), never listed.
    tables    the definitions: one row per member kind (MEMBER_KINDS), receiver (RECEIVERS), site
              (SITES), path through `__init__` (PATHS) and host (HOSTS). A claim reads a property of
              a row and never a row's name.
    CLAIMS    one record per sentence that says what a use of a member does: a guard over the facts
              and a verdict. A claim does not know the other claims exist.
    measured  what sharpyc and python did with each shape (`measured/members.json`).

`judge()` applies every claim in force at a stage to a shape: one verdict is derived, none is a gap,
a run against a refusal is a clash. The types (`Claim`, `Resolution`, verdicts, stages) are
binding.py's, so both pieces are read the same way.

What a shape varies, and what it does not (the limits of the slice are LEFT_OUT):

    host      a class or a struct
    kind      what the class body declares (MEMBER_KINDS)
    first     where the member gets its first value: its declaration's initializer (`decl`), one
              `self.x = 10` in the declaring type's `__init__` (`ctor`), or nowhere (`none`)
    use       `read` (print it), `store` (`r.x = 1`) or `aug` (`r.x += 5`)
    receiver  `self`, the type's name, or another instance
    site      where the use is written (SITES)
    path      for a store through `self` directly in `__init__`: the statements around it (PATHS)
"""

from __future__ import annotations

import itertools
from dataclasses import dataclass, field
from typing import Dict, Iterator, List, Mapping, Optional, Tuple

from .binding import STAGES, Claim, Resolution, Verdict, refuse, run, value_at

FIRST_VALUE = 10  # the initializer's, or the `__init__` assignment's
STORE_VALUE = (
    1  # what a store writes (a second store in the same path writes STORE_VALUE + 1)
)
AUG_VALUE = 5  # what an augmented store adds
DEFAULT = 0  # the CLR default of an `int` slot nothing assigned


def _stage(today: object, ruled: object) -> Dict[str, object]:
    return {"today": today, "ruled": ruled}


# --------------------------------------------------------------------------------------------
# Definitions: the properties of a member kind. A value is a bool or a string, or one per stage.
#
#   exists       the class body may declare it. A `let` is refused today (statements.md, SPY0340) and
#                `@static` on one is SPY0105; as ruled they are the assign-once members (owner,
#                2026-12-12). `@final` on a field exists today and is removed as ruled (owner,
#                2026-12-12 "keep let only"; R-TQ, 2026-12-21: removed, not deprecated)
#   absent_code  the code its declaration is refused with where it does not exist; "*" where no
#                sentence names one, "*removed" for a removed spelling (R-UH: every removed spelling
#                shares one code, its number the implementation's)
#   shared       one slot for the type, not one per instance (statements.md: a class-level constant
#                is implicitly `@static`)
#   once         assign-once: an instance member is assigned in its initializer or in `__init__` and
#                nowhere else; a static one by its initializer alone
#   constant     a compile-time constant (owner, 2026-12-11, "give const its usual meaning"): it has
#                no slot a store could write
#   strict       exactly once on every path through `__init__` (owner, 2026-12-12, "i would do strict
#                once-only"). False for today's `@final`, which C# `readonly` lets a constructor set
#                any number of times
#   first        where its first value may come from (the `first` axis's values it takes)
# --------------------------------------------------------------------------------------------
def _kind(decl, static, once, constant=False, strict=False, exists=True, absent_code="*",
          first=("decl",)) -> Dict[str, object]:  # fmt: skip
    return {
        "decl": decl, "exists": exists, "absent_code": absent_code, "shared": static, "once": once,
        "constant": constant, "strict": strict, "first": first,
    }  # fmt: skip


INSTANCE_FIRST = ("decl", "ctor", "none")
# A code no sentence names starts with `*`: the implementation allocates its number. `*removed` is the
# one code every removed spelling shares (rulings.yaml R-UH, owner 2026-12-22: "sure, one shared code").
REMOVED_CODE = "*removed"
# fmt: off
MEMBER_KINDS: Dict[str, Dict[str, object]] = {
    "field": _kind(("x: int",), False, False, first=INSTANCE_FIRST),
    "static": _kind(("@static", "x: int"), True, False),
    "const": _kind(("const x: int",), True, True, constant=True),
    "let": _kind(("let x: int",), False, True, strict=True, exists=_stage(False, True), absent_code="SPY0340",
                 first=INSTANCE_FIRST),
    "static_let": _kind(("@static", "let x: int"), True, True, exists=_stage(False, True), absent_code="SPY0105"),
    "final": _kind(("@final", "x: int"), False, True, exists=_stage(True, False), absent_code=REMOVED_CODE,
                   first=INSTANCE_FIRST),
    "static_final": _kind(("@static", "@final", "x: int"), True, True, exists=_stage(True, False),
                          absent_code=REMOVED_CODE),
}
# fmt: on

# --------------------------------------------------------------------------------------------
# Definitions: a receiver, the expression before the dot.
#
#   instance   it is an object of the type (`self`, another instance), not the type's name
#   this       it is the object the enclosing method runs on: the one `__init__` constructs
# --------------------------------------------------------------------------------------------
RECEIVERS: Dict[str, Dict[str, bool]] = {
    "self": {"instance": True, "this": True},
    "type": {"instance": False, "this": False},
    "other": {"instance": True, "this": False},
}


# --------------------------------------------------------------------------------------------
# Definitions: a site, where the use is written.
#
#   constructor  it is in an `__init__` (the declaring type's or a subclass's)
#   declaring  it is in the body of the type that declares the member (a method of it, or a def
#              nested in one), not in a subclass or outside the type
#   direct     it is a statement of the method's own body, not of a def nested in it
#   receivers  the receivers a use there can be written with (the enumeration reads it; no claim)
#   hosts      the hosts it exists for (a struct has no subclass)
# --------------------------------------------------------------------------------------------
def _site(
    init, declaring, direct, receivers, hosts=("class", "struct")
) -> Dict[str, object]:
    return {
        "constructor": init,
        "declaring": declaring,
        "direct": direct,
        "receivers": receivers,
        "hosts": hosts,
    }


# fmt: off
SITES: Dict[str, Dict[str, object]] = {
    "init": _site(True, True, True, ("self", "type")),
    "method": _site(False, True, True, ("self", "type", "other")),
    "nested": _site(True, True, False, ("self",)),  # a def nested in the declaring type's `__init__`
    "sub_init": _site(True, False, True, ("self",), hosts=("class",)),
    "sub_method": _site(False, False, True, ("self",), hosts=("class",)),
    "outside": _site(False, False, True, ("type", "other")),  # a module-level function
}
# fmt: on


# --------------------------------------------------------------------------------------------
# Definitions: a path, the statements around a store through `self` written directly in the
# declaring type's `__init__`. The properties are what "exactly once on every path" reads; they
# count the stores the path's own statements make, before any `first` value.
#
#   least      the fewest stores a path through it makes (0: some path stores nothing)
#   most       the most (2 stands for "more than one": a loop's back edge reaches the store again)
#   exits      an exception edge may leave between two of its stores (the ruled `try` row: refused,
#              conservatively)
#   reads      it reads the member before its first store
#   stores     the values the run with `f = True` stores, in order (what the program prints)
#   params     what `__init__` takes beside `self` to choose a path (the rendering's; no claim)
# --------------------------------------------------------------------------------------------
def _path(
    body, least, most, stores, exits=False, reads=False, flag=False
) -> Dict[str, object]:
    return {
        "body": body,
        "least": least,
        "most": most,
        "exits": exits,
        "reads": reads,
        "stores": stores,
        "params": "f: bool" if flag else "",
    }


# fmt: off
PATHS: Dict[str, Dict[str, object]] = {
    "": _path(("self.x = 1",), 1, 1, (1,)),
    "twice": _path(("self.x = 1", "self.x = 2"), 2, 2, (1, 2)),
    "if-else": _path(("if f:", "    self.x = 1", "else:", "    self.x = 2"), 1, 1, (1,), flag=True),
    "if-only": _path(("if f:", "    self.x = 1"), 0, 1, (1,), flag=True),
    "loop": _path(("for i in range(3):", "    self.x = i"), 0, 2, (0, 1, 2)),
    "return-before": _path(("if f:", "    return", "self.x = 1"), 0, 1, (), flag=True),
    "return-after": _path(("self.x = 1", "if f:", "    return"), 1, 1, (1,), flag=True),
    "try-except": _path(("try:", "    self.x = 1", "except ValueError:", "    self.x = 2"), 1, 1, (1,), exits=True),
    "read-before": _path(("print(self.x)", "self.x = 1"), 1, 1, (1,), reads=True),
}
# fmt: on

HOSTS: Dict[str, Dict[str, object]] = {
    # checks_init: an `__init__` of it assigns every field without an initializer (structs.md: "When a
    #              constructor is defined, it must initialize all fields"; SPY0252). A class's is
    #              unchecked today (#2788), and R-RT lets a class's `var` field of a value type rest on
    #              its default
    # copies:      an instance passed as an argument is a copy (a value type), so a store through the
    #              parameter does not reach the caller's instance; read by the value a run prints, by
    #              no claim
    "class": {"keyword": "class", "checks_init": False, "copies": False},
    "struct": {"keyword": "struct", "checks_init": True, "copies": True},
}
USES = ("read", "store", "aug")

# What the slice does not vary, each with its reason (the next slices' list).
LEFT_OUT: Dict[str, str] = {
    "an interface host": "an interface's `@static` field crashes and its `const` is computed (#2383); the 8 "
    "interface `const`s wait on that fix (owner, 2026-12-12)",
    "a property, an event, a method as the member": "member kinds of the next slice (host identity, R-KG); a "
    "static method or property through an instance is refused as ruled (R-UK)",
    "inheritance beyond one subclass": "hiding, `@override` and `super()` chains are the inheritance slice's",
    "a generic host": "a generic type's statics are per construction (the generic-statics slice)",
    "a nested type": "the nested-types slice; `self.N()` is refused as ruled (R-UL, superseding R-LQ)",
    "a derived type's name as the receiver": "R-KU's other half (a store through a derived type); the "
    "inheritance slice's",
    "a bare use": "piece 2: a method never names a member bare (`member-not-bare`)",
    "the initializer's kind": "every initializer is the literal 10, so `const` and `@static let` differ only "
    "in `constant` (binding.py's limit for the module `let`, restated)",
    "a second constructor": "one `__init__` per type; overloads are piece 6's",
    "a `@static` method as the site": "it has no `self`; its uses through the type are `method`'s",
}


@dataclass(frozen=True)
class Shape:
    host: str
    kind: str
    first: str
    use: str
    receiver: str
    site: str
    path: str = ""

    def key(self) -> str:
        return (
            f"{self.use} {self.receiver}.x @ {self.host}:{self.kind}[{self.first}]/{self.site}"
            + (f"~{self.path}" if self.path else "")
        )


def shapes() -> Iterator[Shape]:
    """Every shape the tables allow: the plain uses, then the paths through `__init__`."""
    for host, (kind, row) in itertools.product(HOSTS, MEMBER_KINDS.items()):
        for first in row["first"]:
            for site, srow in SITES.items():
                if host not in srow["hosts"]:
                    continue
                for receiver, use in itertools.product(srow["receivers"], USES):
                    yield Shape(host, kind, first, use, receiver, site)
            if row["shared"]:
                continue  # a path is about an instance member's stores in `__init__`
            for path in PATHS:
                if (
                    path and first != "ctor"
                ):  # with `ctor` the first store is already there: "" is the pair
                    yield Shape(host, kind, first, "store", "self", "init", path)


# --------------------------------------------------------------------------------------------
# The program a shape is, and its python twin.
# --------------------------------------------------------------------------------------------
TYPE, SUB = "C", "D"


def _use(s: Shape, receiver: str) -> List[str]:
    target = f"{receiver}.x"
    if s.use == "read":
        return [f"print({target})"]
    if s.use == "aug":
        return [f"{target} += {AUG_VALUE}"]
    return [line.replace("self.x", target) for line in PATHS[s.path]["body"]]


def _indent(lines: List[str], by: int = 1) -> List[str]:
    return ["    " * by + line for line in lines]


# The declaration's spelling at each stage. As ruled the keywordless declaration is retired (owner,
# 2026-12-12; semantic-model.md counts 748 class-body fields among its lines), so a `ruled` verdict of
# a field or an `@static` field is about `var x: int`; the keywordless program is refused as ruled
# before any claim here applies (binding.KEYWORDLESS_AS_RULED).
SPELLING = {"today": "keywordless", "ruled": "var"}


def render(s: Shape, py: bool = False, spelling: str = "keywordless") -> str:
    """The Sharpy program, or with `py` the python program that means the same (python_twin says
    whether one exists). With `spelling="var"` a keywordless declaration is written `var x: int`: the
    program a `ruled` verdict is about (SPELLING)."""
    row, site = MEMBER_KINDS[s.kind], SITES[s.site]
    flag = bool(PATHS[s.path]["params"]) and s.site == "init"
    receiver = {"self": "self", "type": TYPE, "other": "o"}[s.receiver]
    use = _use(s, receiver)
    decl = list(row["decl"])
    if py:
        decl = [d for d in decl if not d.startswith("@")]
    if spelling == "var" and not py and decl[-1].startswith("x:"):
        decl[-1] = "var " + decl[-1]
    if s.first == "decl":
        decl[-1] += f" = {FIRST_VALUE}"
    out = [] if not py else ["from __future__ import annotations"]
    out += [f"{HOSTS[s.host]['keyword'] if not py else 'class'} {TYPE}:"] + _indent(
        decl
    )
    params = "self, f: bool" if flag else "self"
    ctor = [f"self.x = {FIRST_VALUE}"] if s.first == "ctor" else []
    if s.site == "init":
        ctor += use
    elif s.site == "nested":
        ctor += ["def g() -> None:"] + _indent(use) + ["g()"]
    if ctor:
        out += _indent([f"def __init__({params}) -> None:"]) + _indent(ctor, 2)
    if s.site == "method":
        extra = f", o: {TYPE}" if s.receiver == "other" else ""
        out += _indent([f"def m(self{extra}) -> None:"]) + _indent(use, 2)
    made = TYPE
    if s.site in ("sub_init", "sub_method"):
        made = SUB
        out += [f"class {SUB}({TYPE}):"]
        if s.site == "sub_init":
            out += _indent(["def __init__(self) -> None:"]) + _indent(
                ["super().__init__()"] + use, 2
            )
        else:
            out += _indent(["def m(self) -> None:"]) + _indent(use, 2)
    main = [f"c = {made}({'True' if flag else ''})"]
    shown = "c"
    if s.receiver == "other":
        main += [f"o = {TYPE}()"]
        shown = "o"
    if s.site in ("method", "sub_method"):
        main += [f"c.m({'o' if s.receiver == 'other' else ''})"]
    elif s.site == "outside":
        main += use
    if s.use != "read":
        main += [f"print({TYPE if row['shared'] else shown}.x)"]
    out += ["def main() -> None:"] + _indent(main)
    if py:
        out += ["main()"]
    return "\n".join(out) + "\n"


def python_twin(s: Shape) -> Optional[str]:
    """None where python has a program that means the same; else why it has none ("No twin, no vote").

    A python class-body `x: int = 10` is a class attribute an instance reads through, and `self.x = 1`
    makes an instance attribute: the same observable program as an instance field used through an
    instance, and as a static one used through the type. Every other pairing means something else
    (a store through an instance to a class attribute shadows it for that instance), and python has
    no assign-once member."""
    row = MEMBER_KINDS[s.kind]
    if row["once"]:
        return "python has no assign-once member"
    if bool(row["shared"]) == bool(RECEIVERS[s.receiver]["instance"]):
        return "python's class attribute and instance attribute are two bindings; Sharpy's member is one"
    if HOSTS[s.host]["copies"] and s.receiver == "other" and s.site == "method":
        return "python has no value type: an argument is never a copy"
    return None


# --------------------------------------------------------------------------------------------
# Facts: what the claims read. Derived from the tables; no claim reads a row's name.
# --------------------------------------------------------------------------------------------
@dataclass(frozen=True)
class Model:
    kinds: Mapping[str, Mapping[str, object]]
    receivers: Mapping[str, Mapping[str, bool]]
    sites: Mapping[str, Mapping[str, object]]
    paths: Mapping[str, Mapping[str, object]]
    hosts: Mapping[str, Mapping[str, object]]
    claims: Tuple[Claim, ...] = ()
    resolutions: Tuple[Resolution, ...] = ()


@dataclass(frozen=True)
class Facts:
    shape: Shape
    stage: str
    model: Model = field(repr=False)

    def kind(self, prop: str) -> object:
        return value_at(self.model.kinds[self.shape.kind][prop], self.stage)

    def receiver(self, prop: str) -> bool:
        return bool(self.model.receivers[self.shape.receiver][prop])

    def site(self, prop: str) -> bool:
        return bool(self.model.sites[self.shape.site][prop])

    def host(self, prop: str) -> object:
        return self.model.hosts[self.shape.host][prop]

    @property
    def writes(self) -> bool:
        return self.shape.use != "read"

    @property
    def constructing(self) -> bool:
        """The use is on the object under construction, in the declaring type's own `__init__` body: the
        one place an assign-once instance member is assigned."""
        return (
            self.site("constructor")
            and self.site("declaring")
            and self.site("direct")
            and self.receiver("this")
        )

    @property
    def before(self) -> int:
        """The stores that precede the use on every path: the initializer's, or the one `__init__` makes
        first (written above the use only where the use is in that `__init__`)."""
        if self.shape.first == "decl":
            return 1
        if self.shape.first == "ctor" and self.site("constructor") and self.site("declaring"):
            return 1
        return 0

    @property
    def assigned(self) -> bool:
        """Some store gives the member a value on every path of construction, wherever the use is."""
        return self.shape.first != "none"

    def stores(self, bound: str) -> int:
        """The stores a path through construction makes to the member, at least or at most, where the use
        is `__init__`'s own; an augmented store is one store (and a read, `reads_first`)."""
        own = (
            self.model.paths[self.shape.path][bound] if self.shape.use == "store" else 1
        )
        return self.before + int(own)

    @property
    def reads_first(self) -> bool:
        """The use reads the member where no store precedes it (a read, an augmented store, or a path that
        reads first)."""
        reads = self.shape.use != "store" or bool(
            self.model.paths[self.shape.path]["reads"]
        )
        return reads and self.before == 0

    @property
    def reads_default(self) -> bool:
        """The run reads the member's slot before any store reached it: what it prints rests on the
        slot's default."""
        if self.shape.use != "store":
            return True
        path = self.model.paths[self.shape.path]
        return bool(path["reads"]) or not path["stores"]

    @property
    def has_init(self) -> bool:
        """The declaring type declares an `__init__` (it makes the first store, or holds the use)."""
        return self.shape.first == "ctor" or (self.site("constructor") and self.site("declaring"))

    @property
    def init_assigns(self) -> bool:
        """Every path through the declaring type's `__init__` leaves the member with a value: it has an
        initializer, the `__init__` stores it first, or the use is a store there on every path."""
        if self.shape.first != "none":
            return True
        own = self.site("constructor") and self.site("declaring") and self.site("direct") and self.receiver("this")
        return own and self.shape.use == "store" and int(self.model.paths[self.shape.path]["least"]) >= 1

    @property
    def exits(self) -> bool:
        return self.shape.use == "store" and bool(
            self.model.paths[self.shape.path]["exits"]
        )


def facts(s: Shape, stage: str = "today", model: Optional[Model] = None) -> Facts:
    return Facts(s, stage, BASE if model is None else model)


# --------------------------------------------------------------------------------------------
# Claims. Every guard reads the facts' properties, never a kind's, receiver's, site's or host's name.
# --------------------------------------------------------------------------------------------
ST = "docs/language_specification/statements.md"
VS = "docs/language_specification/variable_scoping.md"
CL = "docs/language_specification/classes.md"
SU = "docs/language_specification/structs.md"
FR = "docs/language_specification/feature_roadmap.md"
SM = "docs/design/semantic-model.md"
RY = "docs/process/rulings/rulings.yaml"
MEASURED = "no sentence; measured"
ALL = USES
READ = ("read",)
WRITES = ("store", "aug")
NEW_CODE = "*"  # a refusal whose code no sentence names (the implementation allocates it)


def _sources(*sentences: str) -> str:
    return " | ".join(sentences)


def _claim(id, law, source, uses, guard, verdict, **more) -> Claim:
    """A claim about a member the class body may declare; `absent` and the two measured refusals of a
    member that may not be declared are written without this wrapper."""
    return Claim(id, law, source, uses, lambda s, f: bool(f.kind("exists")) and guard(s, f), verdict, **more)


def _suits(f: Facts) -> bool:
    """The receiver can name the member: an instance for a per-instance one; for a static one the type,
    or an instance (the read through an instance works, statements.md)."""
    return bool(f.kind("shared")) or f.receiver("instance")


def _assigning(f: Facts) -> bool:
    """A write on the object under construction to a per-instance member: where an assign-once member is
    assigned."""
    return f.writes and f.constructing and not f.kind("shared")


# fmt: off
CLAIMS: List[Claim] = [
    # ---- whether the class body may declare it ----------------------------------------------
    Claim("absent", "B6",
          _sources(f"{ST}: `let` is likewise refused in a class, struct or interface body (SPY0340)",
                   f"{SM}: `@static` is refused on a `let` (SPY0105)",
                   f"{RY} R-TQ with the owner's \"keep let only\" (2026-12-12): `@final` on a field is removed "
                   "in the change that lands the class-body `let`, with an error that names the replacement",
                   f"{RY} R-UH: every removed spelling shares one code (`*removed`), its number the implementation's"),
          ALL, lambda s, f: not f.kind("exists"), lambda s, f: refuse(str(f.kind("absent_code")))),
    Claim("absent-member-unknown", "B6",
          f"{MEASURED}: the checker does not record a class-body `let` as a member, so a use of its name "
          "is SPY0203 beside SPY0340 (a read through the type's name is SPY0340 alone)",
          ALL, lambda s, f: not f.kind("exists") and not f.kind("shared") and (f.receiver("instance") or f.writes),
          lambda s, f: refuse("SPY0203"),
          stage="now", issue="#1974", unwritten=True),
    Claim("let-needs-initializer", "B6",
          "docs/language_specification/variable_declaration.md: a `let` has an initializer (SPY0104); the "
          "class-body `let` of 2026-12-12 may take its one assignment in `__init__` instead",
          ALL, lambda s, f: not f.kind("exists") and f.kind("strict") and s.first != "decl",
          lambda s, f: refuse("SPY0104"), stage="now", issue="#1974"),

    # ---- the receiver ----------------------------------------------------------------------
    _claim("instance-member-through-type", "N7",
           f"{VS}: an instance field reached through the type name is a different error (SPY0290)",
           ALL, lambda s, f: not f.kind("shared") and not f.receiver("instance"), lambda s, f: refuse("SPY0290")),

    # ---- reads -----------------------------------------------------------------------------
    _claim("read-instance-member", "N7",
           f"{CL}: a field is reached through `self.name`",
           READ, lambda s, f: not f.kind("shared") and f.receiver("instance"), lambda s, f: run("member")),
    _claim("read-static-member", "N7",
           f"{CL}: a `const` or `@static` member [is reached] through `ClassName.name`",
           READ, lambda s, f: f.kind("shared") and not f.receiver("instance"), lambda s, f: run("member")),
    _claim("read-static-through-instance", "N7",
           _sources(f"{ST}: `print(m.PI)` works but discouraged; prefer `Math.PI` (its example is a `const`)",
                    f"for an `@static` field: {MEASURED} (UNWRITTEN); the compiler warns SPY0459 (\"Accessing "
                    "static field ... via instance\"), which R-UJ turns into an error (whether it reuses "
                    "SPY0459 is the implementation's)"),
           READ, lambda s, f: f.kind("shared") and f.receiver("instance"), lambda s, f: run("member"),
           stage="now", issue="#2147", unwritten=True),
    _claim("static-read-through-instance-refused", "R-UJ",
           f"{RY} R-UJ: a static member read through an instance is a compile error that steers to the type's "
           "name, a `const` and a `@static` field alike (owner, 2026-12-22: \"feels like too much machinery, B is "
           "my choice\"; \"yes, both const and @static\"). It names no code",
           READ, lambda s, f: f.kind("shared") and f.receiver("instance"), lambda s, f: refuse(NEW_CODE),
           stage="pending", issue="#2147"),

    # ---- stores ----------------------------------------------------------------------------
    _claim("store-instance-member", "N7",
           _sources(f"{CL}: `self.age += 1` in a method", f"from outside the type: {MEASURED} (UNWRITTEN)"),
           WRITES, lambda s, f: not f.kind("shared") and not f.kind("once") and f.receiver("instance"),
           lambda s, f: run("member")),
    _claim("store-static-member", "N7",
           f"{VS}: `Registry.total += 1` is OK: an `@static` field via the class name",
           WRITES, lambda s, f: f.kind("shared") and not f.kind("once") and not f.receiver("instance"),
           lambda s, f: run("member")),
    _claim("store-static-through-self", "R-KU",
           f"{MEASURED}: a store through `self` to an `@static` field writes the type's one slot; the compiler "
           "warns SPY0459 (\"Accessing static field ... via instance\"), which R-KU as amended (R-UI) turns "
           "into an error (whether it reuses SPY0459 is the implementation's)",
           WRITES, lambda s, f: f.kind("shared") and not f.kind("once") and f.receiver("this"),
           lambda s, f: run("member"), stage="now", issue="#2435", unwritten=True),
    _claim("static-store-through-instance-refused", "R-KU",
           _sources(f"{RY} R-KU: storing to a static field or property through self or a derived type is a "
                    "compile error steering to write through the declaring type",
                    "src/Sharpy.Compiler.Tests/Conformance/NameResolutionDifferentialTests.Axes.cs reads it for "
                    "every receiver that is not the type's name (`Refuse(python, \"R-KU\")`; the instance-local "
                    "row of its allowlist is `SilentWrong # #2435 missing-refusal`), which N7 gives: spelling "
                    "never changes the verdict. R-KU's own words name `self` and a derived type; R-UI amends them to any "
                    "instance or a derived type (owner, 2026-12-22: \"sure the amendment makes sense\")"),
           WRITES, lambda s, f: f.kind("shared") and not f.kind("once") and f.receiver("instance"),
           lambda s, f: refuse(NEW_CODE), stage="pending", issue="#2435"),
    _claim("store-static-through-another-instance", "R-KU",
           f"{MEASURED}: a store through another instance to an `@static` field writes the type's one slot, "
           "with the same SPY0459 warning",
           WRITES, lambda s, f: f.kind("shared") and not f.kind("once") and f.receiver("instance")
           and not f.receiver("this"),
           lambda s, f: run("member"), stage="now", issue="#2435", unwritten=True),
    _claim("constant-not-stored", "N7",
           _sources(f"{VS}: a constant cannot be assigned through any spelling",
                    f"{ST}: constants cannot be reassigned (SPY0225)"),
           WRITES, lambda s, f: bool(f.kind("constant")), lambda s, f: refuse("SPY0225")),

    # ---- assign-once members ---------------------------------------------------------------
    _claim("once-outside-init", "B6",
           _sources(f"{FR}: `@final` on a field means it can only be assigned in `__init__` (SPY0440); a derived "
                    "class cannot reassign a base `@final` field",
                    f"{SM}: the rule's \"by a plain `self.x = …` written directly in `__init__`'s own body\"; "
                    "SPY0440 stays for \"assigned outside `__init__`\" (owner, 2026-12-12: \"sure\")"),
           WRITES, lambda s, f: f.kind("once") and not f.kind("shared") and _suits(f) and not _assigning(f),
           lambda s, f: refuse("SPY0440")),
    _claim("static-once-not-stored", "B6",
           f"derived (UNWRITTEN): {FR}'s `@final` rule \"applies to instance fields only\", and the 2026-12-12 "
           "answers keep SPY0440 for \"assigned outside `__init__`\"; a static member is never assigned in an "
           "`__init__`, so every store to an assign-once one is outside one. No sentence names the code for "
           f"today's `@static @final`; as ruled, for a `@static let`, {RY} R-UG (owner, 2026-12-22: \"B\"): SPY0225, the "
           "code a store to a `const` gets",
           WRITES, lambda s, f: f.kind("once") and f.kind("shared") and not f.kind("constant") and _suits(f),
           lambda s, f: refuse("SPY0225" if f.stage == "ruled" else "SPY0440"), unwritten=True),
    _claim("once-in-init-any-number", "B6",
           f"{FR}: `@final` mirrors C# `readonly`, which a constructor may set any number of times "
           "(the CLR default the strict rule departs from)",
           WRITES, lambda s, f: f.kind("once") and not f.kind("strict") and _assigning(f),
           lambda s, f: run("member")),
    _claim("strict-assigned-once", "B6",
           f"{SM}: on every path through `__init__`, the member is assigned exactly once, by a plain "
           "`self.x = …` written directly in `__init__`'s own body, and it is not read before that; an "
           "initializer at the declaration counts as the one assignment (owner, 2026-12-12: \"accept\")",
           ("store",), lambda s, f: f.kind("strict") and _assigning(f) and f.stores("least") == 1
           and f.stores("most") == 1 and not f.exits and not f.reads_first,
           lambda s, f: run("member")),
    _claim("strict-assigned-twice", "B6",
           f"{SM}: a second assignment is a compile error (owner, 2026-12-12: \"i would do strict once-only\"); "
           "an augmented assignment after the first is a second one; a `try` whose handler assigns is refused "
           "conservatively (an exception edge may leave the `try` after its store); one new code",
           WRITES, lambda s, f: f.kind("strict") and _assigning(f) and (f.stores("most") > 1 or f.exits),
           lambda s, f: refuse(NEW_CODE)),
    _claim("strict-not-on-every-path", "B6",
           f"{SM}: SPY0252 is reused for \"not assigned on every path\"; no initializer and never assigned is "
           "refused: no path assigns it",
           ALL, lambda s, f: f.kind("strict")
           and (f.stores("least") == 0 if _assigning(f) and s.use == "store" else not f.assigned and not _assigning(f)),
           lambda s, f: refuse("SPY0252")),
    _claim("strict-read-before-assignment", "B6",
           f"{SM}: a read in `__init__` before the assignment is SPY0252 too (owner, 2026-12-12: \"fold it into "
           "SPY0252\")",
           ALL, lambda s, f: f.kind("strict") and f.constructing and f.reads_first,
           lambda s, f: refuse("SPY0252")),

    # ---- a struct's `__init__` -------------------------------------------------------------
    _claim("struct-init-assigns-every-field", "R-RR",
           _sources(f"{SU}: when a constructor is defined, it must initialize all fields",
                    f"the code, SPY0252: {MEASURED}"),
           ALL, lambda s, f: f.host("checks_init") and not f.kind("shared") and f.has_init and not f.init_assigns,
           lambda s, f: refuse("SPY0252")),
]

RUNS = ("read-instance-member", "store-instance-member", "once-in-init-any-number")
RESOLUTIONS: List[Resolution] = [
    *(Resolution(loser, ("strict-not-on-every-path", "strict-read-before-assignment"), "text",
                 "The class-body ruling (2026-12-12): an assign-once member no path assigns, or one read in "
                 "`__init__` before its assignment, refuses the program; no use of it runs.")
      for loser in ("read-instance-member",)),
    *(Resolution(loser, ("struct-init-assigns-every-field",), "text",
                 "structs.md: a struct's constructor that leaves a field unassigned is refused; no use of the "
                 "field runs.")
      for loser in RUNS),
]
# fmt: on

BASE = Model(MEMBER_KINDS, RECEIVERS, SITES, PATHS, HOSTS, tuple(CLAIMS), tuple(RESOLUTIONS))


@dataclass
class Judgement:
    shape: Shape
    fired: List[Tuple[Claim, Verdict]]
    stage: str = "today"

    @property
    def verdicts(self) -> List[Verdict]:
        """One verdict per way of running; every refusal folded into one that names all the codes
        (binding.Judgement's rule: two refusals never clash)."""
        runs: List[Verdict] = []
        codes: List[str] = []
        for _, v in self.fired:
            if v[0] == "run" and v not in runs:
                runs.append(v)
            elif v[0] == "refuse" and v[1] not in codes:
                codes.append(str(v[1]))
        return runs + ([("refuse", tuple(sorted(codes)))] if codes else [])

    @property
    def status(self) -> str:
        return {0: "gap", 1: "derived"}.get(len(self.verdicts), "clash")


def judge(s: Shape, stage: str = "today", model: Optional[Model] = None,
          resolutions: Optional[List[Resolution]] = None) -> Judgement:  # fmt: skip
    """Apply every claim of `model` in force at `stage`; `resolutions` replaces the model's when given.
    The claims that fired are read once, before any loser is removed (binding.judge's rule)."""
    model = BASE if model is None else model
    f = facts(s, stage, model)
    live = STAGES[stage]
    fired = [(c, c.verdict(s, f)) for c in model.claims if c.stage in live and s.use in c.uses and c.guard(s, f)]
    ids = {c.id for c, _ in fired}
    for r in model.resolutions if resolutions is None else resolutions:
        if r.loser in ids and ids & set(r.winners):
            fired = [(c, v) for c, v in fired if c.id != r.loser]
    return Judgement(s, fired, stage)


# --------------------------------------------------------------------------------------------
# What a run prints. Not a claim: the one slot's value, statement by statement, for `f = True`.
# --------------------------------------------------------------------------------------------
def output(s: Shape, model: Optional[Model] = None) -> str:
    """The stdout of the program when it runs: the slot starts at its first value (or the CLR default,
    where nothing assigns it), the use reads or writes it, and a write is followed by one print."""
    model = BASE if model is None else model
    slot = FIRST_VALUE if s.first != "none" else DEFAULT
    out: List[int] = []
    # a store through a by-value parameter writes the copy's slot; a static member has one slot, not a copy's
    lost = (bool(model.hosts[s.host]["copies"]) and not model.kinds[s.kind]["shared"]
            and s.receiver == "other" and s.site == "method")  # fmt: skip
    if s.use == "read":
        return f"{slot}\n"
    if s.use == "aug":
        written = slot + AUG_VALUE
    else:
        path = model.paths[s.path]
        if path["reads"]:
            out.append(slot)
        written = path["stores"][-1] if path["stores"] else slot
    out.append(slot if lost else written)
    return "".join(f"{v}\n" for v in out)


def _parser(code: str) -> bool:
    """A parser code (CLAUDE.md, Diagnostics: Parser 0100-0199)."""
    return not code.startswith(NEW_CODE) and int(code[3:]) < 200


def reported(codes) -> Tuple[str, ...]:
    """The codes of a refusal that one compile reports. A parse error ends the compile, so beside one no
    later code is seen; the semantic analysis and the validators report together (measured: SPY0203 with
    SPY0340, SPY0252 with SPY0290; test_today_the_model_is_the_compiler_but_for_its_defects)."""
    parser = [c for c in codes if _parser(c)]
    return tuple(sorted(parser or codes))


def predict(j: Judgement, model: Optional[Model] = None) -> str:
    """The observation a derived judgement predicts (ruling_evidence's spelling); a refusal names every
    code the compile reports (`reported`), `|`-separated, and `*` is a code no sentence names."""
    (v,) = j.verdicts
    if v[0] == "refuse":
        return "refused:" + "|".join(reported(v[1]))
    return "runs:" + output(j.shape, model)


def agrees(predicted: str, seen: Dict[str, str]) -> bool:
    """`seen` is a cache entry: its observation, and for a refusal every code the compile reported. A
    predicted refusal agrees when the compiler reports exactly its codes; a code that starts with `*`
    (unallocated) agrees with any."""
    if predicted.startswith("refused:") and seen["sharpy"].startswith("refused:"):
        codes = predicted.split(":", 1)[1].split("|")
        return any(c.startswith(NEW_CODE) for c in codes) or sorted(codes) == sorted(seen["codes"].split(","))
    return predicted == seen["sharpy"]


# --------------------------------------------------------------------------------------------
# Where today's compiler is not the model. Each class is a defect with its tracker: the model's
# `today` verdict is what the sentences give, and the compiler crashes instead (an internal error,
# SPY0908: the generated C# does not compile). A class is a guard over the facts, like a claim's;
# every shape it holds diverges, and every divergence is in a class. The C# compiler reports one
# error, so a shape two classes hold shows the first's (the order below): fixing the later class's
# tracker leaves it crashing (test_today_the_model_is_the_compiler_but_for_its_defects).
# --------------------------------------------------------------------------------------------
@dataclass(frozen=True)
class Divergence:
    id: str
    issue: str
    what: str
    cs: Tuple[str, ...]  # the C# compiler's errors behind SPY0908, each measured on a shape of the class
    guard: object  # (Shape, Facts at today) -> bool
    # the code the compiler leaves out where another rule refuses the shape first, so nothing crashes
    unreported: str = ""


def _init_refused(f: Facts) -> bool:
    """The struct's `__init__` is refused for leaving the field unassigned (SPY0252), which the compiler
    reports before it reaches the defect."""
    return bool(f.host("checks_init")) and not f.kind("shared") and f.has_init and not f.init_assigns


def _captures_self_in_value_type(s: Shape, f: Facts) -> bool:
    return (bool(f.host("copies")) and f.receiver("this") and not f.site("direct") and bool(f.kind("exists"))
            and not _init_refused(f))  # fmt: skip


# fmt: off
DIVERGENCES: Tuple[Divergence, ...] = (
    Divergence("struct-self-in-nested-def", "#2434",
               "a `self` read or store in a def nested in a struct's method: CS1673 behind SPY0908 (a `@static` "
               "field through `self` is lowered to the type's name and captures nothing)",
               ("CS1673",),
               lambda s, f: _captures_self_in_value_type(s, f) and (not f.kind("shared") or bool(f.kind("constant")))),
    Divergence("constant-read-through-instance", "#2147",
               "a `const` read through an instance: CS0176 behind SPY0908, where statements.md says it works. As ruled "
               "(R-UJ) the expected result is a refusal that steers to the type's name; today's crash stands",
               ("CS0176",),
               lambda s, f: bool(f.kind("constant")) and not f.writes and f.receiver("instance")),
    Divergence("constant-store", "#2435",
               "a store to a `const` through any spelling: CS0131 / CS0176 behind SPY0908, not SPY0225",
               ("CS0131", "CS0176"),
               lambda s, f: bool(f.kind("constant")) and f.writes),
    Divergence("once-store-not-checked", "#2435",
               "a store to a `@final` field that is not `self.x` in a method or a subclass (another instance, a "
               "def nested in `__init__`, any store to a `@static @final`): CS0191 / CS0117 / CS0176 behind "
               "SPY0908, not SPY0440",
               ("CS0117", "CS0176", "CS0191"),
               lambda s, f: bool(f.kind("exists")) and f.kind("once") and not f.kind("constant") and f.writes
               and _suits(f) and not _assigning(f)
               and (bool(f.kind("shared")) and not (f.receiver("this") and f.site("direct")
                                                    and not (f.site("constructor") and f.site("declaring")))
                    or not f.kind("shared") and not (f.receiver("this") and f.site("direct"))),
               unreported="SPY0440"),
    Divergence("static-store-through-self-in-init", "#2435",
               "a plain store through `self` to an `@static` field directly in an `__init__`: CS0176 behind "
               "SPY0908 (the augmented store and the store in a method run)",
               ("CS0176",),
               lambda s, f: bool(f.kind("exists")) and f.kind("shared") and not f.kind("once") and s.use == "store"
               and f.receiver("this") and f.site("constructor") and f.site("direct")),
)

# Where a shape that runs in both prints something else in python (name-resolution.md's test for a
# deviation that docs/deviations.yaml must hold): (id, the deviations.yaml row, what, guard).
PYTHON_DEVIATIONS: Tuple[Tuple[str, str, str, object], ...] = (
    ("field-rests-on-its-default", "field-without-initializer-reads-default",
     "a field with no initializer that nothing assigns reads as its type's default (R-RQ); python has no "
     "attribute until one is stored (AttributeError)",
     lambda s, f: not f.kind("shared") and not f.kind("once") and not f.assigned and f.reads_default),
)
# fmt: on


def flips(model: Optional[Model] = None) -> Iterator[Tuple[Tuple[str, str, str, str], Model]]:
    """Every boolean cell of the tables, flipped, one at a time: ((table, row, property, stage), the
    model with that one cell flipped). A per-stage cell is flipped at one stage."""
    from dataclasses import replace

    model = BASE if model is None else model
    for table in ("kinds", "receivers", "sites", "paths", "hosts"):
        rows = getattr(model, table)
        for row, props in rows.items():
            for prop, value in props.items():
                stages = list(value) if isinstance(value, dict) else [""]
                for stage in stages:
                    cell = value[stage] if stage else value
                    if not isinstance(cell, bool):
                        continue
                    new = {**value, stage: not cell} if stage else not cell
                    yield (table, row, prop, stage), replace(model, **{table: {**rows, row: {**props, prop: new}}})


def main(argv=None) -> int:
    """Print the slice's summary from the committed cache: statuses, the divergences by class, and what
    the rulings change."""
    from collections import Counter

    from .measure import load

    seen = load(__import__("pathlib").Path(__file__).resolve().parent / "measured" / "members.json")["observations"]
    every = list(shapes())
    for stage in STAGES:
        status = Counter(judge(s, stage).status for s in every)
        verdicts = Counter(predict(judge(s, stage)).split(":")[0] for s in every if judge(s, stage).status == "derived")
        print(f"{stage}: {dict(status)}; {dict(verdicts)}")
    held = Counter(next((d.id for d in DIVERGENCES if d.guard(s, facts(s, "today"))), None) for s in every)
    differs = sum(not agrees(predict(judge(s, "today")), seen[s.key()]) for s in every if s.key() in seen)
    print(f"today the compiler differs on {differs} of {len(every)}:")
    for d in DIVERGENCES:
        print(f"  {held[d.id]:4}  {d.issue}  {d.id}: {d.what}")
    moved = Counter(s.kind for s in every if predict(judge(s, "today")) != predict(judge(s, "ruled")))
    print(f"the rulings change: {dict(moved)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
