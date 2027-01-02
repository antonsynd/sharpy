"""Piece 3 of the semantic model, slice 2: the fields of an object while its `__init__` runs.

An object exists before its fields have values. So whatever reads a field during `__init__` may come too early: a statement of
the `__init__`, a method it calls, a function that is given `self`, or a base class's `__init__` that calls an overridden method.

    SLOTS     how the field or property `x` is declared: has its type a default, can it be set again.
    HOSTS     what declares it: a class, a struct, a `@dataclass`.
    BASES     its base class: has that an `__init__`, and does it call a method that the derived class overrides.
    CLAIMS    one record per sentence. Each answers one QUESTION about a shape; two answers are a clash, none is a gap.

A shape is a slot, a host, a base and what each `__init__` does, in order. `_Object` builds one. It knows of each field whether
it holds a value, and whether the text of `__init__` has assigned it by now, which is what the rulings R-RM to R-RU ask. "On
every path" is asked by building the object along every path. What the compiler does instead is in fields_today.py.
"""

from __future__ import annotations

import itertools
from dataclasses import dataclass, field
from functools import cached_property, lru_cache
from typing import Callable, Dict, FrozenSet, Iterator, List, Mapping, NamedTuple, Optional, Set, Tuple

from build_tools import ruling_evidence as evidence

from .binding import Claim, Verdict, fire
from .csharp import _ind
from .flow import _Leave
from .later import _mixed, says

PYTHON = True
OPTIONS = ()

# --------------------------------------------------------------------------------------------
# Definitions: the declaration of `x`.
#
#   type       "text", "number", "nullable" (`str | None`) or "optional" (`str?`)
#   again      it can be set after `__init__`: a `var` field, a property with a setter
#   property   it is an auto-property
#   init_only  its setter is an `init`, which may set it in `__init__` only
# --------------------------------------------------------------------------------------------
def _s(type: str, again: bool = True, property: bool = False, init_only: bool = False) -> Dict[str, object]:
    return {"type": type, "again": again, "property": property, "init_only": init_only}


SLOTS: Dict[str, Dict[str, object]] = {
    "str": _s("text"),
    "int": _s("number"),
    "maybe": _s("nullable"),
    "opt": _s("optional"),
    "let": _s("number", again=False),  # spelled `@final` today
    "prop": _s("text", property=True),
    "prop-int": _s("number", property=True),
    "get": _s("number", again=False, property=True),
    "init": _s("number", again=False, property=True, init_only=True),
}
DECLARED = {"let": "@final\nx: int", "prop": "property x: str", "prop-int": "property x: int", "get": "property get x: int",
            "init": "property init x: int", "maybe": "x: str | None", "opt": "x: str?"}  # fmt: skip
ZERO = {"text": "None", "number": "0", "nullable": "None", "optional": "None"}  # what the CLR has there, as it prints

# --------------------------------------------------------------------------------------------
# Definitions: a host and a base.
#
#   value      a struct: a value type, which .NET can make with no constructor of its own
#   generated  the compiler writes its `__init__`, with a parameter for each field
#
#   field      the base has a field `n`, which its `__init__` sets
#   has_init   it has an `__init__`
#   parameter  that has one, the value of `n`
#   calls      that calls `self.show()`, which the derived class overrides and which reads `x`
# --------------------------------------------------------------------------------------------
HOSTS: Dict[str, Dict[str, bool]] = {
    "class": {"value": False, "generated": False},
    "struct": {"value": True, "generated": False},
    "data": {"value": False, "generated": True},
}
BASES: Dict[str, Dict[str, bool]] = {
    "none": {"field": False, "has_init": False, "parameter": False, "calls": False},
    "bare": {"field": False, "has_init": False, "parameter": False, "calls": False},
    "sets": {"field": True, "has_init": True, "parameter": False, "calls": False},
    "calls": {"field": True, "has_init": True, "parameter": False, "calls": True},
    "takes": {"field": True, "has_init": True, "parameter": True, "calls": False},
}

# What an `__init__` does. A store:
#   s    self.x = a value        ?s   the same under `if k == 1:`      t    in a `try` that swallows what its value raises
#   s:h  self.x = self.hello()   y    self.y = a value (then the class has a field `y: str`, which needs one)
# A use of `self`, `SORT` says of which kind:
#   r    print(self.x)           m    self.show(), which reads x       n    self.note(), which reads nothing
#   w    self.fill(), which stores to x                                p    a property of `self` that reads x
#   v    shown(self), a function that reads x                          l    a lambda that reads x, made and called
#   b    print(self.n), the base's field                               h    self.hello(), the base's method, which reads n
# To leave:  ?r  return   ?x  raise, both under `if k == 1:`
# A chaining call:  c  self.__init__(k, 0), the other one   ^  super().__init__()   ^x  with self.x   ^h  with self.hello()
SORT = {"r": "read", "b": "read", "^x": "read", "m": "call", "n": "call", "w": "call", "h": "call", "s:h": "call",
        "^h": "call", "p": "property", "v": "value", "l": "capture"}  # fmt: skip
STORES = ("s", "?s", "t", "s:h", "y")
CHOICES = ("?s", "t", "?r", "?x")  # a path of the text may do each of them or not

LEFT_OUT: Dict[str, str] = {
    "a value of a class, and in what order classes get theirs": "rule N3, which InitializerDependencyDifferentialTests holds",
    "a `let` set twice": "R-TX, members.py's (PATHS)",
    "the spelling `var x: int`, `let x: int`": "does not parse yet on a field. As ruled, `x: int` here is the `var`, and "
    "`@final` the `let`",
    "a store to `self.x` in a nested function": "a capture of `self`, as the lambda is",
    "`property set`": "nothing can read it; R-RP asks the same of it as of `property`",
    "a property of a struct": "not ruled (R-RP's record)",
    "a property of a `@dataclass`": "dataclass.md speaks of fields: the generated `__init__` has no parameter for one",
    "a `T?` with an initializer in a struct or a `@dataclass`": "`Some(...)` is no constant there (SPY0401)",
    "a `T?` of a `@dataclass`": "`P(Some(1))` is refused (SPY0227): #2146, an argument of a generated constructor has no slot",
    "a struct that no constructor made (`default`, an element of an array), and `S()` beside an `__init__`": "R-RR: a documented "
    "limit of .NET; #2023",
    "a lambda that captures `self` in a struct": "#2434: C# has no such capture (CS1673, SPY0908)",
    "`super().__init__()` of a base with no `__init__`": "refused today, #2508",
    "a field whose type is a type parameter": "R-RQ's list of types with a default has none, so it must be assigned, as `str`",
    "a base that is a .NET class": "not ruled (R-RO's and R-RS's records)",
    "two derived classes deep": "the middle one is the base of the last: its own `__init__` is judged alone",
    "a stored or returned `self`": "the kind `value`, as the argument",
}


class Use(NamedTuple):
    """A use of `self` in an `__init__`, and what the text has not assigned by then. (A store and a chaining call are none.)"""

    sort: str
    read: str  # the field it names, if it is a read
    missing: FrozenSet[str]  # the fields that have no value from their declaration and that no statement has assigned


@dataclass(frozen=True)
class Shape:
    slot: str  # a row of SLOTS
    host: str  # a row of HOSTS
    base: str  # a row of BASES
    events: Optional[Tuple[str, ...]]  # what `__init__(self, k)` does; None: the type has no `__init__`
    other: Optional[Tuple[str, ...]] = None  # what a second one does, `__init__(self, k, j)`
    given: bool = False  # `x` has an initializer

    def key(self) -> str:
        head = f"{self.slot}{' given' if self.given else ''} {self.host}{'' if self.base == 'none' else f'({self.base})'}"
        return " ".join([f"{head}: {'-' if self.events is None else ' '.join(self.events)}".rstrip(),
                         *(["|", *self.other] if self.other is not None else [])])  # fmt: skip

    @property
    def tokens(self) -> Tuple[str, ...]:
        return (self.events or ()) + (self.other or ())

    @property
    def second(self) -> bool:
        return "y" in self.tokens


LONG = ("str", "int")  # asked in the long programs, the other slots in short ones
USES = ("r", "m", "n", "p", "v", "l")


def _kept(s: Shape) -> bool:
    """A method may store only to what can be set again, and two stores to what cannot are members.py's. `hello` gives a
    `str`, which is no `str?`, and the base takes none."""
    row, tokens = SLOTS[s.slot], s.tokens
    return (
        tokens.count("y") <= 1
        and (row["again"] or ("w" not in tokens and sum(e in STORES and e != "y" for e in (*tokens, *["s"] * s.given)) <= 1))
        and not (HOSTS[s.host]["value"] and (row["property"] or "l" in tokens))
        and not (HOSTS[s.host]["generated"] and row["property"])
        and not (row["type"] == "optional" and {"s:h", "^x"} & set(tokens))
        and not (row["type"] == "optional" and (HOSTS[s.host]["generated"] or (HOSTS[s.host]["value"] and s.given)))
    )


def shapes() -> Iterator[Shape]:
    yield from (s for s in dict.fromkeys(_shapes()) if _kept(s))


def _shapes() -> Iterator[Shape]:
    others = ("s", "?s", "t", "y", "?r", "?x", "w")
    for slot, host, given in itertools.product(SLOTS, HOSTS, (False, True)):
        yield Shape(slot, host, "none", None, given=given)
        if HOSTS[host]["generated"]:
            continue
        long = slot in LONG and not given and not HOSTS[host]["value"]
        for events in _mixed((), others, 2 if slot in LONG and not given else 1):
            yield Shape(slot, host, "none", events, given=given)
        for use in USES:
            for events in _mixed((use,), others, 2 if long and use in ("r", "m") else 1):
                yield Shape(slot, host, "none", events, given=given)
    yield from _overloaded()
    yield from _derived()


def _overloaded() -> Iterator[Shape]:
    """Two constructors, of which the first may chain to the second."""
    second = ((), ("s",), ("?s",), ("y",), ("s", "y"), ("?r", "s"), ("m", "s"))
    for host, slot, other in itertools.product(("class", "struct"), LONG, second):
        for first in ((), ("s",), ("?s",), ("s", "y"), ("c",), ("c", "s"), ("c", "r"), ("c", "m"), ("c", "?r", "s")):
            yield Shape(slot, host, "none", first, other)


def _derived() -> Iterator[Shape]:
    for base, row in BASES.items():
        if base == "none":
            continue
        for slot, given in itertools.product(SLOTS, (False, True)):
            yield from (Shape(slot, host, base, None, given=given) for host in ("class", "data"))
        for slot, given in (("str", False), ("maybe", False), ("int", False), ("str", True), ("prop", False), ("let", False)):
            text = SLOTS[slot]["type"] != "number"
            others = ("s", "y", "?s", "r", "m", "h", *(["b"] if row["field"] else []), *(["s:h"] if text else []))
            calls = [(), *([("^",)] if row["has_init"] else []), *([("^x",), ("^h",)] if row["parameter"] and text else [])]
            longest = 2 if slot in ("str", "maybe") and not given and not row["parameter"] else 1
            for call in calls:
                yield from (Shape(slot, "class", base, e, given=given) for e in _mixed(call, others, longest))
        for first, other in ((("c",), ("s", "^")), (("c", "m"), ("^", "s")), (("c",), ("s",)), (("s",), ("s", "^"))):
            if row["has_init"]:
                yield Shape("str", "class", base, first, other)


# --------------------------------------------------------------------------------------------
# The program a shape is: a type `P`, made for k = 0 and 1. A store gives `x` the next of s1, s2, ... (1, 2, ... for a number),
# so what is printed names the store it comes from.
# --------------------------------------------------------------------------------------------
GIVEN, FILLED, RISKY = 7, 9, 5  # the numbers of the initializer, of `fill` and of what a `try` stores


class _Writer:
    """The Sharpy or python text of a shape."""

    end, this = "", "self"

    def __init__(self, s: Shape, py: bool = False):
        self.s, self.py, self.stores = s, py, 0
        self.slot, self.host, self.base = SLOTS[s.slot], HOSTS[s.host], BASES[s.base]
        self.type = {"text": "str", "number": "int", "nullable": "str | None", "optional": "str?"}[str(self.slot["type"])]

    def literal(self, n: int) -> str:
        text = str(n) if self.slot["type"] == "number" else f'"s{n}"'
        return f"Some({text})" if self.slot["type"] == "optional" and not self.py else text

    # ---- statements ----
    def put(self, name: str, value: str) -> List[str]:
        return [f"{self.this}.{name} = {value}{self.end}"]

    def show(self, label: str, value: str) -> List[str]:
        return [f'print("{label}", {value})']

    def block(self, test: str, lines: List[str]) -> List[str]:
        return [f"if {test}:", *_ind(lines)]

    def attempt(self, lines: List[str]) -> List[str]:
        return ["try:", *_ind(lines), "except ValueError:", "    pass"]

    def capture(self) -> List[str]:
        return ["f = lambda: self.x", *self.show("l", "f()")]

    def boom(self) -> List[str]:
        return ['raise ValueError("a")']

    def chain(self, token: str) -> List[str]:
        if token == "c":
            return ["self.__init__(k, 0)"]
        given = {"^x": "self.x", "^h": "self.hello()"}.get(token, '"n"' if self.base["parameter"] else "")
        return [f"super().__init__({given})"]

    def store(self, value: str = "") -> List[str]:
        if not value:
            self.stores += 1
            value = self.literal(self.stores)
        return self.put("x", value)

    def statement(self, token: str) -> List[str]:
        t, e = self.this, self.end
        if token in ("c", "^", "^x", "^h"):
            return self.chain(token)
        if token[0] == "?":
            inner = {"?r": ["return" + e], "?x": self.boom()}.get(token) or self.store()
            return self.block("k == 1", inner)
        return {
            "s": self.store, "s:h": lambda: self.store(f"{t}.hello()"), "y": lambda: self.put("y", '"y"'),
            "t": lambda: self.attempt(self.store("risky(k)")), "r": lambda: self.show("r", f"{t}.x"),
            "b": lambda: self.show("b", f"{t}.n"), "h": lambda: self.show("h", f"{t}.hello()"),
            "p": lambda: self.show("p", f"{t}.seen"), "v": lambda: [f"shown({t}){e}"], "l": self.capture,
            "m": lambda: [f"{t}.show(){e}"], "n": lambda: [f"{t}.note(){e}"], "w": lambda: [f"{t}.fill(){e}"],
        }[token]()  # fmt: skip

    def body(self, events: Tuple[str, ...]) -> List[str]:
        self.stores = 0
        return [line for e in events for line in self.statement(e)]

    # ---- the type ----
    def declared(self) -> List[str]:
        if self.py:
            return [f"x: object{f' = {self.literal(GIVEN)}' if self.s.given else ''}"]
        text = DECLARED.get(self.s.slot, f"x: {self.type}")
        return [*text.split("\n")[:-1], text.split("\n")[-1] + (f" = {self.literal(GIVEN)}" if self.s.given else "")]

    def fields(self) -> List[str]:
        """In a struct no field without an initializer follows one that has one (SPY0435)."""
        x, y = self.declared(), ["y: str"] * self.s.second
        return [*y, *x] if self.host["value"] and self.s.given else [*x, *y]

    def method(self, head: str, lines: List[str], over: str = "") -> List[str]:
        return [*([over] if over and not self.py else []), f"def {head}:", *_ind(lines or ["pass"])]

    def inits(self) -> List[str]:
        s = self.s
        if s.events is None:
            return []
        if s.other is None:
            return self.method("__init__(self, k: int)", self.body(s.events))
        if self.py:  # which constructor a call means is a test here
            return self.method("__init__(self, k, j=None)", [
                "if j is None:", *_ind(self.body(s.events) or ["pass"]),
                 "else:", *_ind(self.body(s.other) or ["pass"])])  # fmt: skip
        return [*self.method("__init__(self, k: int)", self.body(s.events)),
                *self.method("__init__(self, k: int, j: int)", self.body(s.other))]  # fmt: skip

    def members(self) -> List[str]:
        """The methods that the events need, and `show` where the base calls it."""
        has, over = set(self.s.tokens), "@override" if self.base["calls"] else ""
        out: List[str] = []
        if "m" in has or self.base["calls"]:
            out += self.method("show(self) -> None", self.show("m", "self.x"), over)
        if "n" in has:
            out += self.method("note(self) -> None", self.show("n", '"note"'))
        if "w" in has:
            out += self.method("fill(self) -> None", self.put("x", self.literal(FILLED)))
        if "p" in has:
            seen = ["return self.x"]
            out += ["@property", *self.method("seen(self)", seen)] if self.py else [
                f"property get seen(self) -> {self.type}:", *_ind(seen)]  # fmt: skip
        return out

    def bases(self) -> List[str]:
        row = self.base
        if self.s.base == "none":
            return []
        out = ["n: str"] * row["field"]
        if row["has_init"]:
            out += self.method(f"__init__(self{', n: str | None' if row['parameter'] else ''})",
                               [*self.put("n", '"n"'), *(self.show("took", "n") if row["parameter"] else []),
                                *(["self.show()"] if row["calls"] else [])])  # fmt: skip
        if row["calls"]:
            out += self.method("show(self) -> None", self.show("m", '"base"'), "@virtual")
        out += self.method("hello(self) -> str", ["return self.n" if row["field"] else 'return "h"'])
        return ["class Base:", *_ind(out)]

    def make(self) -> str:
        """The arguments that make a `P`."""
        if self.s.events is not None:
            return "k"
        if self.host["generated"]:
            return "" if self.s.given else self.literal(1)
        return '"n"' if self.base["parameter"] else ""

    def text(self) -> str:
        s = self.s
        kind = "struct" if self.host["value"] and not self.py else "class"
        head = [*(["@dataclass"] if self.host["generated"] else []), f"{kind} P{'' if s.base == 'none' else '(Base)'}:"]
        out = ["from dataclasses import dataclass"] * (self.py and self.host["generated"])
        if "t" in s.tokens:
            out += self.method(f"risky(k: int) -> {'object' if self.py else self.type}",
                               [*self.block("k == 1", self.boom()), f"return {self.literal(RISKY)}"])  # fmt: skip
        out += [*self.bases(), *head, *_ind([*self.fields(), *self.inits(), *self.members()])]
        if "v" in s.tokens:
            out += self.method("shown(p: P) -> None", self.show("v", "p.x"))
        out += ["def main() -> None:", "    for k in range(2):", "        try:", f"            p = P({self.make()})",
                '            print("x", p.x)', "        except ValueError:", '            print("caught")']  # fmt: skip
        return "\n".join([*out, *["main()"] * self.py]) + "\n"


def render(s: Shape, py: bool = False) -> str:
    return _Writer(s, py).text()


def no_csharp(s: Shape) -> Optional[str]:
    """None where C# has the same program; else why not."""
    inits = [e for e in (s.events, s.other) if e is not None]
    if any(e[0] == "^" for events in inits for e in events[1:]):
        return "`: base(...)` stands ahead of the body"
    if {"^x", "^h"} & set(s.tokens):
        return "`this` is not there in `: base(...)` (CS0027)"
    if BASES[s.base]["parameter"] and not inits:
        return "a class does not get the constructor of its base"
    if BASES[s.base]["parameter"] and any(e[:1] not in (("^",), ("c",)) for e in inits):
        return "the base needs an argument (CS7036)"
    if HOSTS[s.host]["value"] and s.given and not inits:
        return "a struct with an initializer has a constructor (CS8983)"
    if HOSTS[s.host]["generated"]:
        return "C# generates no such constructor for a class"
    if SLOTS[s.slot]["type"] == "optional":
        return "Sharpy's type"
    return None


class _CSharp(_Writer):
    end, this = ";", "this"
    fields = {"let": "readonly int x", "prop": "string x { get; set; }", "prop-int": "int x { get; set; }",
              "get": "int x { get; }", "init": "int x { get; init; }"}  # fmt: skip

    def __init__(self, s: Shape):
        super().__init__(s)
        self.type = "int" if self.slot["type"] == "number" else "string"

    def show(self, label: str, value: str) -> List[str]:
        return [f'P0.W("{label}", {value});']

    def block(self, test: str, lines: List[str]) -> List[str]:
        return [f"if ({test}) {{", *_ind(lines), "}"]

    def attempt(self, lines: List[str]) -> List[str]:
        return ["try {", *_ind(lines), "} catch (ArgumentException) { }"]

    def capture(self) -> List[str]:
        return [f"Func<{self.type}> f = () => this.x;", *self.show("l", "f()")]

    def boom(self) -> List[str]:
        return ['throw new ArgumentException("a");']

    def statement(self, token: str) -> List[str]:
        lines = super().statement(token)
        return [line.replace("shown(", "P0.Shown(").replace("risky(", "P0.Risky(") for line in lines]

    def declared(self) -> List[str]:
        text = self.fields.get(self.s.slot, f"{self.type} x")
        tail = f" = {self.literal(GIVEN)};" if self.s.given else ""
        return [f"public {text}{tail or ('' if text.endswith('}') else ';')}"]

    def member(self, head: str, lines: List[str]) -> List[str]:
        return [f"public {head} {{", *_ind(lines), "}"]

    def inits(self) -> List[str]:
        out: List[str] = []
        named = {"c": " : this(k, 0)", "^": f" : base({'"n"' if self.base['parameter'] else ''})"}
        for events, more in ((self.s.events, ""), (self.s.other, ", int j")):
            if events is not None:
                chained = events[:1] if events[:1] in (("c",), ("^",)) else ()
                out += self.member(f"P(int k{more}){named.get(''.join(chained), '')}", self.body(events[len(chained):]))
        return out

    def members(self) -> List[str]:
        has, out = set(self.s.tokens), []
        if "m" in has or self.base["calls"]:
            out += self.member(f"{'override ' if self.base['calls'] else ''}void show()", self.show("m", "this.x"))
        if "n" in has:
            out += self.member("void note()", self.show("n", '"note"'))
        if "w" in has:
            out += self.member("void fill()", self.put("x", self.literal(FILLED)))
        if "p" in has:
            out += [f"public {self.type} seen => this.x;"]
        return out

    def bases(self) -> List[str]:
        row = self.base
        if self.s.base == "none":
            return []
        out = ["public string n;"] * row["field"]
        if row["has_init"]:
            out += self.member(f"Base({'string n' if row['parameter'] else ''})", [
                *self.put("n", '"n"'), *(self.show("took", "n") if row["parameter"] else []),
                *["this.show();"] * row["calls"]])  # fmt: skip
        if row["calls"]:
            out += self.member("virtual void show()", self.show("m", '"base"'))
        out += self.member("string hello()", [f"return {'this.n' if row['field'] else '"h"'};"])
        return ["class Base {", *_ind(out), "}"]

    def text(self) -> str:
        s = self.s
        fields = [*self.declared(), *["public string y;"] * s.second]
        return "\n".join([
            "using System;", *self.bases(),
            f"{'struct' if self.host['value'] else 'class'} P{'' if s.base == 'none' else ' : Base'} {{",
            *_ind([*fields, *self.inits(), *self.members()]), "}", "static class P0 {",
            '  public static void W(string l, object v) { Console.WriteLine(l + " " + (v ?? "None")); }',
            '  public static void Shown(P p) { W("v", p.x); }',
            f"  public static {self.type} Risky(int k) {{"
            f' if (k == 1) {{ throw new ArgumentException("a"); }} return {self.literal(RISKY)}; }}',
            "  static void Main() { foreach (var k in new[] { 0, 1 }) {",
            f'    try {{ var p = new P({self.make()}); W("x", p.x); }}'
            ' catch (ArgumentException) { Console.WriteLine("caught"); } } }',
            "}",
        ]) + "\n"  # fmt: skip


def render_cs(s: Shape) -> str:
    return _CSharp(s).text()


# --------------------------------------------------------------------------------------------
# What a shape does, given the answers to the questions.
# --------------------------------------------------------------------------------------------
QUESTIONS = (
    "rests",  # may `x` be left to the default of its type: "yes" or "no"
    "call",  # a derived `__init__` does not write the base's: that runs "first", it is "skipped", or the program is "refused"
    "builds",  # the generated `__init__` of a derived class assigns its fields "before" the base's runs, or "after"
    "ends",  # an `__init__` may end, or a type have none, with a field unassigned: may the program be written, "yes" or "no"
    "order",  # what stands around a `super().__init__()`: "yes" or "no"
    "early",  # the uses of `self` ahead of the last assignment: "yes" or "no"
    "unset",  # what reading a field does that holds no value and may not rest on a default: "raises", or the "default"
)
REFUSALS = ("ends", "order", "early")
Answers = Mapping[str, str]


@dataclass
class _Object:
    """A `P` under construction. `choose` says whether a thing that the text may do or not is done."""

    shape: Shape
    answers: Answers
    choose: Callable[[str], bool]
    model: "Model"
    out: List[str] = field(default_factory=list)
    holds: Dict[str, str] = field(default_factory=dict)  # the fields that hold a value
    assigned: Set[str] = field(default_factory=set)  # those that the text has assigned
    empty: Set[str] = field(default_factory=set)  # the fields that were read, hold nothing, and may not rest on a default
    rested: bool = False  # one was read that rests on its default
    uses: List[Use] = field(default_factory=list)
    ends: List[FrozenSet[str]] = field(default_factory=list)  # what each `__init__` that ended had not assigned
    at_base: List[FrozenSet[str]] = field(default_factory=list)  # the own fields not assigned where the base's is called

    def __post_init__(self) -> None:
        m, s = self.model, self.shape
        self.slot, self.host, self.base = m.slots[s.slot], m.hosts[s.host], m.bases[s.base]
        if s.given:
            self.store("x", self.value(GIVEN))

    def value(self, n: int) -> str:
        return str(n) if self.slot["type"] == "number" else f"s{n}"

    def store(self, name: str, value: str, text: bool = True) -> None:
        self.holds[name] = value
        if text:
            self.assigned.add(name)

    def read(self, name: str) -> str:
        if name in self.holds:
            return self.holds[name]
        rests = name == "x" and self.answers["rests"] == "yes"
        if rests:
            self.rested = True
        else:
            self.empty.add(name)
            if self.answers["unset"] == "raises":
                raise _Leave("unset")
        return ZERO[str(self.slot["type"])] if name == "x" else "None"

    def show(self, label: str, name: str) -> None:
        self.out.append(f"{label} {self.read(name)}")

    def missing(self, inherited: bool = True) -> FrozenSet[str]:
        """The fields that the text has not assigned and that do not rest on a default."""
        need = {"x": self.answers["rests"] == "no", "y": self.shape.second, "n": inherited and self.base["field"]}
        return frozenset(name for name, needed in need.items() if needed and name not in self.assigned)

    def hello(self) -> str:
        return self.read("n") if self.base["field"] else "h"

    # ---- constructors ----
    def parent(self, token: str = "^") -> None:
        """The base's `__init__`. Its own text is right: it assigns its field first."""
        given = self.read("x") if token == "^x" else self.hello() if token == "^h" else "n"
        self.store("n", "n")
        if self.base["parameter"]:
            self.out.append(f"took {given}")
        if self.base["calls"]:
            self.show("m", "x")

    def init(self, events: Tuple[str, ...]) -> None:
        chained = bool({"c", "^", "^x", "^h"} & set(events))
        if self.base["has_init"] and not chained and self.answers["call"] == "first":
            self.parent()
        stores = 0
        try:
            for token in events:
                stores += token in ("s", "?s")
                if token not in CHOICES or self.choose(token):
                    self.step(token, stores)
        except _Leave as how:
            if how.how != "return":
                raise
        self.ends.append(self.missing(inherited=False))

    def step(self, token: str, stores: int) -> None:
        if token in SORT:
            read = {"r": "x", "^x": "x", "b": "n"}.get(token, "")
            self.uses.append(Use(SORT[token], read, self.missing()))
        if token[0] == "^":
            self.at_base.append(self.missing(inherited=False))
            self.parent(token)
        elif token == "c":
            self.init(self.shape.other or ())
        elif token in ("s", "?s"):
            self.store("x", self.value(stores))
        elif token == "t":
            self.store("x", self.value(RISKY))
        elif token == "s:h":
            self.store("x", self.hello())
        elif token == "y":
            self.store("y", "y")
        elif token == "w":
            self.store("x", self.value(FILLED), text=False)
        elif token == "n":
            self.out.append("n note")
        elif token == "h":
            self.out.append(f"h {self.hello()}")
        elif token in ("?r", "?x"):
            raise _Leave("return" if token == "?r" else "raise")
        else:
            self.show(token, "n" if token == "b" else "x")

    def build(self) -> None:
        s, builds = self.shape, self.host["generated"]
        if builds and self.answers["builds"] == "before":
            self.generated()
        if s.events is not None:
            self.init(s.events)
        else:
            if self.base["has_init"] and not (builds and self.answers["call"] == "skipped"):
                self.parent()
            if not builds:
                self.ends.append(self.missing(inherited=False))
        if builds and self.answers["builds"] == "after":
            self.generated()

    def generated(self) -> None:
        if not self.shape.given:
            self.store("x", self.value(1))

    def function(self) -> None:
        """What making one and printing its field does."""
        self.build()
        self.show("x", "x")


class Found(NamedTuple):
    """What all the paths through the program come to."""

    uses: FrozenSet[Use]
    ends: FrozenSet[FrozenSet[str]]  # also of a second `__init__` that the program does not call
    at_base: FrozenSet[FrozenSet[str]]
    empty: FrozenSet[str]
    rested: bool


def _hashed(table: Mapping[str, Mapping[str, object]], row: str) -> Tuple[Tuple[str, object], ...]:
    return tuple(table[row].items())


@lru_cache(maxsize=None)
def _paths(s: Shape, slot: tuple, host: tuple, base: tuple, answers: tuple) -> Found:
    given = {**dict(answers), "unset": "default"}
    model = Model({s.slot: dict(slot)}, {s.host: dict(host)}, {s.base: dict(base)}, ())
    built: List[_Object] = []
    for choices in itertools.product((True, False), repeat=sum(e in CHOICES for e in s.tokens)):
        for alone in (False, True) if s.other is not None else (False,):
            does = iter(choices)
            o = _Object(s, given, lambda token: next(does, True), model)
            try:
                if alone:  # the second constructor, called from outside
                    o.init(s.other or ())
                else:
                    o.function()
            except _Leave:
                pass
            built.append(o)
    return Found(frozenset(u for o in built for u in o.uses), frozenset(e for o in built for e in o.ends),
                 frozenset(a for o in built for a in o.at_base), frozenset(x for o in built for x in o.empty),
                 any(o.rested for o in built))  # fmt: skip


def paths(s: Shape, model: "Model", answers: Answers) -> Found:
    return _paths(s, _hashed(model.slots, s.slot), _hashed(model.hosts, s.host), _hashed(model.bases, s.base),
                  tuple(sorted(answers.items())))  # fmt: skip


def execute(s: Shape, model: "Model", answers: Answers) -> str:
    """What the program does, where it is not refused."""
    out: List[str] = []
    for k in range(2):
        o = _Object(s, answers, lambda token: (token == "t") == (k == 0), model)
        try:
            o.function()
        except _Leave as how:
            if how.how == "unset":
                return evidence.raised("AttributeError", "".join(line + "\n" for line in [*out, *o.out]))
            o.out.append("caught")
        out += o.out
    return "runs:" + "".join(line + "\n" for line in out)


# --------------------------------------------------------------------------------------------
# Facts and claims.
# --------------------------------------------------------------------------------------------
@dataclass(frozen=True, eq=False)  # one is itself: `judge` keeps what it has judged by
class Model:
    slots: Mapping[str, Mapping[str, object]]
    hosts: Mapping[str, Mapping[str, bool]]
    bases: Mapping[str, Mapping[str, bool]]
    claims: Tuple[Claim, ...]


@dataclass
class Facts:
    shape: Shape
    model: Model = field(repr=False)
    answers: Answers = field(default_factory=dict)  # to the questions before those that are asked of the paths

    def slot(self, prop: str) -> object:
        return self.model.slots[self.shape.slot][prop]

    def host(self, prop: str) -> bool:
        return self.model.hosts[self.shape.host][prop]

    def base(self, prop: str) -> bool:
        return self.model.bases[self.shape.base][prop]

    @property
    def defaults(self) -> bool:
        """The type of `x` has a default: a value type, `T | None`, `T?`."""
        return self.slot("type") != "text"

    @property
    def unwritten_call(self) -> bool:
        """The base has an `__init__`, and one of this class neither calls it nor chains to another of its own."""
        inits = [e for e in (self.shape.events, self.shape.other) if e is not None]
        return self.base("has_init") and any(not {"c", "^", "^x", "^h"} & set(e) for e in inits)

    @property
    def generated_over(self) -> bool:
        """The compiler writes the `__init__` of a class whose base has one."""
        return self.host("generated") and self.base("has_init")

    @cached_property
    def found(self) -> Found:
        return paths(self.shape, self.model, self.answers)

    @property
    def unassigned(self) -> FrozenSet[str]:
        """The fields that do not rest on a default and that some `__init__` may leave unassigned, or that no `__init__` is
        there to assign."""
        return frozenset(x for end in self.found.ends for x in end)

    @property
    def unassigned_or_resting(self) -> bool:
        """The same where no field may rest on a default: what a struct's `__init__` is asked."""
        return any(paths(self.shape, self.model, {**self.answers, "rests": "no"}).ends - {frozenset()})

    @property
    def ahead(self) -> Tuple[str, ...]:
        """What stands ahead of a `super().__init__()`."""
        return tuple(e for events in (self.shape.events or (), self.shape.other or ())
                     for i, e in enumerate(events) if any(then[0] == "^" for then in events[i + 1:]))  # fmt: skip

    @property
    def calls_base(self) -> bool:
        return any(e[0] == "^" for e in self.shape.tokens)

    @property
    def late(self) -> bool:
        """Where the base's `__init__` is called, one of the class's own fields has not been assigned."""
        return any(self.found.at_base - {frozenset()})

    @property
    def early(self) -> FrozenSet[Use]:
        """The uses of `self` ahead of the last assignment."""
        return frozenset(u for u in self.found.uses if u.missing)

    @property
    def too_early(self) -> bool:
        """One of them is no read of a field that has been assigned."""
        return any(u.sort != "read" or u.read in u.missing for u in self.early)

    @property
    def empty(self) -> FrozenSet[str]:
        return self.found.empty


DOC = "docs/language_specification/"
ST, CN, IH, SR, PR = (DOC + x for x in ("statements.md", "constructors.md", "inheritance.md", "structs.md", "properties.md"))
IN, DV, RY, DC = DOC + "introduction.md", "docs/deviations.yaml", "docs/process/rulings/rulings.yaml", DOC + "dataclass.md"
FIRST, THEN = ("first",), ("then",)
EMPTY, BASE_FIRST = "#2788", "#2789"
CLAIMS: List[Claim] = [
    # ---- may `x` rest on the default of its type
    Claim("a-var-field-rests-on-its-default", "R-RQ",
          f"{RY} R-RQ: a `var` field whose type has a default may be left unassigned and reads as that default; {DV} "
          "field-without-initializer-reads-default; R-RP: an auto-property of a value type takes its zero default",
          FIRST, lambda s, f: f.defaults and f.slot("again"), says("rests", "yes")),
    Claim("a-type-with-no-default", "R-RQ",
          f"{RY} R-RQ: a field of a non-nullable reference type has an initializer or is assigned on every path of every "
          f"`__init__`; {ST}: all fields without defaults must be assigned in `__init__`; {PR}: a reference type",
          FIRST, lambda s, f: not f.defaults, says("rests", "no")),
    Claim("an-assign-once-field-is-assigned", "R-RQ", f"{RY} R-RQ: a `let` field has an initializer or is assigned on every path",
          FIRST, lambda s, f: f.defaults and not f.slot("again") and not f.slot("property"), says("rests", "no")),
    Claim("an-init-property-is-set", "CR7",
          f"{PR}: a `property init` must be set at its declaration or in every constructor (no zero-initialization)",
          FIRST, lambda s, f: f.defaults and f.slot("init_only"), says("rests", "no")),
    Claim("a-get-only-property-is-zero", "CR7", f"{PR}: `property get` of a value type is zero-initialized",
          FIRST, lambda s, f: f.defaults and not f.slot("again") and f.slot("property") and not f.slot("init_only"),
          says("rests", "yes"), stage="now", issue=EMPTY),
    Claim("a-get-only-property-is-assigned", "R-RU",
          f"{RY} R-RU: a get-only auto-property has an initializer or is assigned in every `__init__`, whatever its type",
          FIRST, lambda s, f: f.defaults and not f.slot("again") and f.slot("property") and not f.slot("init_only"),
          says("rests", "no"), stage="pending", issue=EMPTY),
    # ---- the base's `__init__` where nothing calls it
    Claim("the-base-runs-first", "A1",
          f"{IN}: what C# defines is inherited: a constructor that names no other calls the base's parameterless one, first",
          FIRST, lambda s, f: f.unwritten_call and not f.base("parameter"), says("call", "first"), stage="now", issue=BASE_FIRST),
    Claim("the-base-needs-an-argument", "A1", f"{IN}: as above; where the base has no parameterless constructor that is an error",
          FIRST, lambda s, f: f.unwritten_call and f.base("parameter"), says("call", "refused"), stage="now", issue=BASE_FIRST),
    Claim("the-call-is-written", "R-RS",
          f"{RY} R-RS: a derived class's `__init__` writes `super().__init__(...)` when its base class has an `__init__`",
          FIRST, lambda s, f: f.unwritten_call, says("call", "refused"), stage="pending", issue=BASE_FIRST),
    Claim("a-dataclass-runs-its-base", "A1", f"{RY} R-RV's record: the base's runs implicitly; a base constructor always runs",
          FIRST, lambda s, f: f.generated_over and not f.base("parameter"), says("call", "first")),
    Claim("a-dataclass-cannot-write-the-call", "R-RV",
          f"{RY} R-RV: a `@dataclass` whose base class's `__init__` has a required parameter is refused at its declaration",
          FIRST, lambda s, f: f.generated_over and f.base("parameter"), says("call", "refused")),
    Claim("generated-after-the-base", "A1", 
          f"{DC}: the child constructor delegates to `base()`, and assigns its own fields in its body",
          FIRST, lambda s, f: f.generated_over, says("builds", "after"), stage="now", issue=BASE_FIRST),
    Claim("generated-ahead-of-the-base", "R-RO",
          f"{RY} R-RO orders an `__init__` that is written, and lists the generated one as not ruled; the same order for it",
          FIRST, lambda s, f: f.generated_over, says("builds", "before"), stage="pending", issue=BASE_FIRST, unwritten=True),
    # ---- is every field assigned at the end
    Claim("assigned-by-every-init", "R-RM",
          f"{RY} R-RM, R-RQ: a field is assigned on every path of every `__init__`, or rests on its default",
          THEN, lambda s, f: not f.unassigned and not (f.host("value") and s.events is not None and f.unassigned_or_resting),
          says("ends", "yes")),
    Claim("not-assigned-by-some-init", "R-RM",
          f"{RY} R-RM, R-RQ, R-RP: one that is not is a compile error, also where the class has no `__init__`; {ST}; {PR}",
          THEN, lambda s, f: bool(f.unassigned) and not f.host("value"), says("ends", "no")),
    Claim("a-struct-init-assigns-all", "CR7", f"{SR}: when a constructor is defined, it must initialize all fields (SPY0252)",
          THEN, lambda s, f: f.host("value") and s.events is not None and f.unassigned_or_resting, says("ends", "no")),
    Claim("a-struct-with-no-init-is-zero", "CR7", f"{SR}: if no constructor is defined, fields are zero-initialized",
          THEN, lambda s, f: f.host("value") and s.events is None and bool(f.unassigned), says("ends", "yes"),
          stage="now", issue=EMPTY),
    Claim("a-struct-field-needs-a-value", "R-RR",
          f"{RY} R-RR: a struct with a field of a reference type that has none of the four is a compile error",
          THEN, lambda s, f: f.host("value") and s.events is None and bool(f.unassigned), says("ends", "no"),
          stage="pending", issue=EMPTY),
    # ---- what stands around the base call
    Claim("nothing-is-ahead", "R-ML", f"{CN}: the chaining call must be the first statement (SPY0292)",
          THEN, lambda s, f: f.calls_base and bool(f.ahead), says("order", "no"), stage="now", issue=BASE_FIRST),
    Claim("the-call-is-first", "R-ML", f"{CN}: after the chained constructor returns, the rest of the body runs in source order",
          THEN, lambda s, f: f.calls_base and not f.ahead, says("order", "yes"), stage="now", issue=BASE_FIRST),
    Claim("own-fields-are-ahead", "R-RO",
          f"{RY} R-RO: `__init__` assigns every field its own class declares without an initializer before the call",
          THEN, lambda s, f: f.calls_base and f.late, says("order", "no"), stage="pending", issue=BASE_FIRST),
    Claim("only-assignments-are-ahead", "R-RO",
          f"{RY} R-RO: those assignments are the only statements allowed ahead of the call; one under `if` is not",
          THEN, lambda s, f: f.calls_base and bool(set(f.ahead) - {"s", "s:h", "y"}), says("order", "no"), stage="pending",
          issue=BASE_FIRST),
    Claim("the-swift-order", "R-RO", f"{RY} R-RO: as Swift does, fields first, the base's constructor next",
          THEN, lambda s, f: f.calls_base and not f.late and not set(f.ahead) - {"s", "s:h", "y"}, says("order", "yes"),
          stage="pending", issue=BASE_FIRST),
    # ---- `self` ahead of the last assignment
    Claim("nothing-refuses-self", "A1", f"{IN}: no page restricts `self` in `__init__`, and C# does not",
          THEN, lambda s, f: bool(f.early), says("early", "yes"), stage="now", issue=EMPTY, unwritten=True),
    Claim("self-waits-for-every-field", "R-RN",
          f"{RY} R-RN: until every field of the class has been assigned, reading one that is not, calling a method or reading a "
          "property on `self`, and using `self` as a value are compile errors",
          THEN, lambda s, f: bool(f.early) and f.too_early and not f.host("value"), says("early", "no"),
          stage="pending", issue=EMPTY),
    Claim("an-assigned-field-is-read", "R-RN", f"{RY} R-RN: `self` may be used to read a field already assigned",
          THEN, lambda s, f: bool(f.early) and not f.too_early, says("early", "yes"), stage="pending", issue=EMPTY),
    Claim("self-of-a-struct-waits-too", "R-RN",
          f"{RY} R-RN speaks of a class; #2788's contract is one rule for every host",
          THEN, lambda s, f: bool(f.early) and f.too_early and f.host("value"), says("early", "no"), stage="pending", issue=EMPTY,
          unwritten=True),
    # ---- what a read finds that comes too early all the same
    Claim("never-a-default", "A3", f"{IN}: what a read gives when the initializer has not run: never a default, it is an error",
          THEN, lambda s, f: bool(f.empty), says("unset", "raises")),
]  # fmt: skip
BASE = Model(SLOTS, HOSTS, BASES, tuple(CLAIMS))


def _by_question(fired: List[Tuple[Claim, Verdict]]) -> Dict[str, Set[str]]:
    out: Dict[str, Set[str]] = {}
    for _, (question, answer) in fired:  # type: ignore[misc]
        out.setdefault(question, set()).add(answer)
    return out


@dataclass
class Judgement:
    shape: Shape
    facts: Facts
    fired: List[Tuple[Claim, Verdict]]

    @property
    def asked(self) -> List[str]:
        """The questions the shape raises."""
        f = self.facts
        raised = {"call": f.unwritten_call or f.generated_over, "builds": f.generated_over, "order": f.calls_base,
                  "early": bool(f.early), "unset": bool(f.empty)}  # fmt: skip
        return [q for q in QUESTIONS if raised.get(q, True)]

    @property
    def answers(self) -> Dict[str, Set[str]]:
        return {**{q: set() for q in self.asked}, **_by_question(self.fired)}

    @property
    def status(self) -> str:
        many = [len(a) for a in self.answers.values()]
        return "gap" if 0 in many else "derived" if set(many) == {1} else "clash"


NO_ANSWER = {"rests": "yes", "call": "first", "builds": "after", "ends": "yes", "order": "yes", "early": "yes", "unset": "raises"}


def _one(answers: Mapping[str, Set[str]]) -> Dict[str, str]:
    return {**NO_ANSWER, **{q: min(a) for q, a in answers.items() if a}}


@lru_cache(maxsize=None)
def judge(s: Shape, stage: str = "today", model: Model = BASE) -> Judgement:
    fired = fire(model.claims, stage, "first", s, Facts(s, model))
    f = Facts(s, model, _one(_by_question(fired)))
    return Judgement(s, f, fired + fire(model.claims, stage, "then", s, f))


def settled(j: Judgement) -> Dict[str, str]:
    """The answers; for a question that has none, or two, one of them."""
    return _one(j.answers)


def refusals(answers: Answers) -> List[str]:
    """The questions whose answer refuses the program."""
    return [q for q in REFUSALS if answers[q] == "no"] + ["call"] * (answers["call"] == "refused")


def predict(j: Judgement) -> str:
    answers = settled(j)
    return "refused:*" if refusals(answers) else execute(j.shape, j.facts.model, answers)


def probe(s: Shape) -> None:
    """No shape asks the compiler a second question."""
