"""What `sharpyc` does with a call of several overloads (overloads.py), stated as the model with defects.

Four steps, as in the compiler: the declarations are compared, the checker picks a candidate or refuses the call, the
call is written in C#, and C# picks again among the C# signatures. What the compiler does on the way is a table, STEPS:
for each route, what is right there. In the model all of it is; a defect is the cells the compiler has instead. `today`
with no defect does what the model allows, and with all of them what was measured, to the last error code.
"""

from __future__ import annotations

from dataclasses import dataclass, field, replace
from functools import cached_property, lru_cache
from typing import Dict, Iterable, List, Mapping, Optional, Sequence, Tuple

from . import calls, calls_today, typemodel
from .overloads import BASE, ROUTES, Candidate, Facts, Fill, Model, Shape, _generic, _signed, bound, closed, label
from .pieces import Divergence, compiler
from .typemodel import Source, Ty, ty

# The declarations:
#   apart     a `*rest` tells two signatures apart
#   repeated  the code of a signature written twice
#   sizes     an interface may declare overloads that take different numbers of parameters
#   kept      which of the candidates a call is still asked against once they are refused: none
# the checker:
#   typed     the types of the arguments are read
#   above     the base class's candidates are asked where the derived class has none
#   placed    a position does not fill a keyword-only parameter
#   literal   a float literal is a `float` for the checker, as it is for C#: it takes no overload's type
#   blamed    "first": only the first complaint of each candidate whose count fits is compared
# and the C#:
#   written   the call is written with the parameter names of the candidate that was picked, not of the first
#   apiece    each overload is a C# member of its own
#   held      a bare value is not converted to a `T?`
#   marked    a position does not fill a keyword-only parameter there either
RIGHT_STEPS: Dict[str, object] = {
    "apart": True, "repeated": "SPY0355", "sizes": True, "kept": "none",
    "typed": True, "above": True, "placed": True, "literal": True, "blamed": "every",
    "written": True, "apiece": True, "held": True, "marked": True,
}  # fmt: skip


@dataclass(frozen=True)
class Compiler(Model):
    steps: Mapping[str, Mapping[str, object]] = field(default_factory=dict)


BUILT = ("constructor", "struct", "self-init", "super-init", "call")
RIGHT = Compiler(BASE.routes, BASE.criteria, BASE.claims, None, dict.fromkeys(ROUTES, RIGHT_STEPS))


def _cells(step: str, routes: Iterable[str], value: object = False) -> Tuple[Tuple[str, str, str, object], ...]:
    return tuple(("steps", r, step, value) for r in routes)


def _signed_if_bare(f: Facts, x: Fill, y: Fill) -> bool:
    return _signed(f, x, y) and x.type.head != "loose"


def _declared(f: Facts, x: int, y: int) -> bool:
    """A `*rest` counts as one parameter, whatever it takes."""
    return len(f.shape.candidates[x]) == len(f.shape.args) != len(f.shape.candidates[y])


def _never(f: Facts, x: int, y: int) -> bool:
    return False


SLICE1 = calls_today.made(calls_today.DEFECTS)  # what the compiler does with one candidate
SEVERAL = tuple(r for r in ROUTES if not ROUTES[r]["lone"] and ROUTES[r]["host"] != "function")
DEFECTS: Tuple[Divergence, ...] = (
    Divergence("a-rest-is-no-part-of-a-signature", "#2145",
               "`f(a: int)` and `f(*rest: int)`, or `f(a, b)` and `f(a, *rest)`, are refused as one signature",
               _cells("apart", (r for r in SEVERAL if r != "split"))),
    Divergence("a-repeat-has-three-codes", "#2145",
               "a signature written twice is SPY0204 for a function and SPY0701 for an `__init__` or a `__call__`",
               (*_cells("repeated", ("function",), "SPY0204"), *_cells("repeated", BUILT, "SPY0701"))),
    Divergence("a-refused-declaration-cascades", "#2075",
               "once two overloads are refused, the call is asked against what is left of them, and its errors are reported too",
               (*_cells("kept", ("function", "nested", "method", "self", "inherited", "static"), "first"),
                *_cells("kept", ("interface",), "last"), *_cells("kept", BUILT, "all"))),
    Divergence("an-interface-has-one-size", "#2974",
               "a class that implements two overloads with different numbers of parameters does not implement the "
               "interface (SPY0282)",
               _cells("sizes", ("interface",))),
    Divergence("an-interface-reads-no-types", "#2974",
               "a call through an interface is ambiguous wherever two overloads take as many arguments, and is "
               "unchecked elsewhere",
               _cells("typed", ("interface",))),
    Divergence("the-base-class-is-not-asked", "#2974",
               "where the derived class has an overload of the name, those of its base class are not found",
               _cells("above", ("split",))),
    Divergence("a-position-fills-a-keyword-only", "#2969",
               "an overload is picked with a position in its keyword-only parameter",
               _cells("placed", ("function",))),
    Divergence("a-literal-takes-an-overloads-type", "#3011",
               "a literal `1.5` is taken for a `decimal` or a `float32` overload, and the C# literal is a `double`: CS1503",
               _cells("literal", ("function",))),
    Divergence("only-first-complaints-are-compared", "#2969",
               "a keyword no candidate binds, or an argument every candidate rejects, is SPY0354 where one of them has another "
               "complaint first; and a keyword one of them binds is SPY0234 where that one's count does not fit",
               _cells("blamed", ("function",), "first")),
    Divergence("a-call-names-the-first-overload", "#2944",
               "the C# call is written with the parameter names of the overload declared first, if that has a `*rest` or a `*`: "
               "with `f(a: int, *rest: int)` before `f(b: str)`, `f(\"x\")` is `F(a: \"x\")`, CS1503",
               _cells("written", ("function", "constructor", "struct"))),
    Divergence("csharp-knows-no-keyword-only", "#2944",
               "C# picks again, and a keyword-only parameter is an ordinary one there: were the checker right, `F(7, 7)` would "
               "still run `f(a, *, c)` and not the `f(*rest)` it picked",
               _cells("marked", ("function",))),
    Divergence("csharp-wraps-a-bare-value", "#2961",
               "the checker gives a bare `int` to no `int?` overload, but C# converts it to an `Optional<int>`: beside an "
               "`object` one the `int?` one runs, and beside a wider number the call is CS0121",
               _cells("held", ("function",))),
    Divergence("one-indexer-for-two", "#2941",
               "`__getitem__` with an `int` and an `int | None` overload is one indexer, the one declared last",
               _cells("apiece", ("getitem",))),
    Divergence("unsigned-ties-with-nullable", "#2806",
               "a signed `T | None` does not beat an unsigned type: SPY0353",
               (("criteria", "signed-target", "better", _signed_if_bare),)),
    Divergence("two-rests-tie", "#2806",
               "of two overloads with a `*rest`, the one with more parameters is not better: SPY0353",
               (("criteria", "no-default", "better", _declared), ("criteria", "longer-variadic", "better", _never))),
)  # fmt: skip


@lru_cache(maxsize=None)
def made(defects: Tuple[Divergence, ...]) -> Compiler:
    return compiler(RIGHT, defects)


# ---- the declarations ----------------------------------------------------------------------------
def declared(s: Shape, m: Compiler) -> Tuple[List[str], Optional[Shape]]:
    """The codes of the declarations, and the call with the candidates that are left, if any is."""
    does, f, codes = m.steps[s.route], Facts(s, m), []
    twins, kept = f.twins, str(does["kept"])
    types = {tuple(p.type for p in c) for c in s.candidates}
    if twins == "name":
        codes.append("SPY0204")
    elif twins == "written" or not does["apart"] and len(types) < len(s.candidates):
        codes.append(str(does["repeated"]))
    elif twins == "clr" or not does["sizes"] and len(set(map(len, s.candidates))) > 1:
        codes.append("SPY0701" if twins else "SPY0282")
        kept = kept if kept == "none" else "all"
    if codes and kept == "none":
        return codes, None
    left = {"first": s.candidates[:1], "last": s.candidates[-1:], "all": s.candidates}[kept] if codes else s.candidates
    return codes, replace(s, candidates=left if does["above"] else left[1:])


# ---- the checker ---------------------------------------------------------------------------------
def checker(s: Shape, m: Compiler) -> Facts:
    f = Facts(s, m)
    if not m.steps[s.route]["literal"]:
        f.sources = [typemodel.source_of(a.source, typemodel.BASE) if a.source in typemodel.LITERALS else x
                     for a, x in zip(s.args, f.sources)]  # fmt: skip
    return f


def alone(s: Shape, m: Compiler) -> List[str]:
    """The codes of a call that has one candidate."""
    found = calls_today.refused(bound(s.candidates[0], s.args), SLICE1)
    return found or [str(v) for v in (checker(s, m).blamed or ())[-1:]]


def complaint(s: Shape, m: Compiler, c: Candidate) -> Optional[object]:
    """What candidate `c` says of the call first: a keyword's code, or the place of an argument; None where its count does
    not fit."""
    f = checker(replace(s, candidates=(c,)), m)
    if not sum(not p.optional and p.kind != "rest" for p in c) <= len(s.args) or not (f.variadic(0) or len(s.args) <= len(c)):
        return None
    row = f.fills[0]
    return f.misnamed or (next((at for at, (_, t) in enumerate(row) if t is None), None) if row is not None else "count")


def picked(s: Shape, m: Compiler) -> Tuple[List[str], int]:
    """What the checker does with the candidates that are left: its codes, or the one it picks."""
    does = m.steps[s.route]
    if len(s.candidates) == 1:
        return alone(s, m), 0
    if not does["placed"]:
        s = replace(
            s, candidates=tuple(tuple(replace(p, kind="plain") if p.kind == "named" else p for p in c) for c in s.candidates)
        )
    f = checker(s, m)
    if not does["typed"] and not any(map(_generic, s.candidates)):
        plain = tuple(tuple(replace(p, type="int") for p in c) for c in s.candidates)
        f = Facts(replace(s, candidates=plain, args=tuple(replace(a, source="7") for a in s.args)), m)
    if f.applicable:
        return ([], f.best) if f.best is not None else (["SPY0353"], 0)
    if does["blamed"] == "first":
        said = {complaint(s, m, c) for c in s.candidates} - {None}
        said = {x for x in said if isinstance(x, int)} or said
        if len(said) != 1:
            return ["SPY0354"], 0
        if isinstance(why := said.pop(), tuple):
            return [why[1]], 0
    if f.misnamed:
        return [f.misnamed[1]], 0
    codes = f.blamed or ("SPY0354",)
    return ["SPY0244" if "SPY0244" in codes else codes[0]], 0


# ---- C# ------------------------------------------------------------------------------------------
class CSharp(Facts):
    """The same facts of the C# call: its arguments as they are written, and `int` converts to `Optional<int>`."""

    def __init__(self, shape: Shape, model: Compiler, written: Sequence[calls_today.Arg], sources: List[Source]):
        super().__init__(shape, model)
        self.sources = sources
        self.got = [calls_today.bind(calls_today.csharp_order(bound(c, shape.args)), written) for c in shape.candidates]

    def converts(self, source: Source, target: Ty) -> bool:
        wraps = target.head == "strict" and not self.model.steps[self.shape.route]["held"]  # type: ignore[attr-defined]
        return super().converts(source, target) or wraps and super().converts(source, target.args[0])

    def _closed(self, t: Ty, source: Source) -> Optional[Ty]:
        return closed(t, source) or (t if self.converts(source, t) else None)

    @cached_property
    def fills(self):
        marked = self.model.steps[self.shape.route]["marked"]  # type: ignore[attr-defined]
        out: List[Optional[list]] = []
        for c, got in zip(self.shape.candidates, self.got):
            named = {p.name: p for p in c}
            row = None if isinstance(got, str) else {v: named[n] for n, x in got.items() if n in named
                                                     for v in (x if isinstance(x, tuple) else (x,))}  # fmt: skip
            if row and marked and any(row[v].kind == "named" and not a.name for v, a in zip(self._values, self.shape.args)):
                row = None
            out.append(
                row if row is None else [(row[v], self._closed(ty(row[v].type), x)) for v, x in zip(self._values, self.sources)]
            )
        return out

    @cached_property
    def _values(self) -> List[object]:
        """The value slice 1 stands for each argument with."""
        places = iter(range(1, 10))
        return [calls.BY_NAME[a.name] if a.name else next(places) for a in self.shape.args]


REPORTS = ("CS1503", "CS7036", "CS1739", "CS8323", "CS1501")  # C# reports the candidate that came closest


def _nullable(t: Ty) -> bool:
    """A C# `Nullable<T>`: an argument for one is cast, `F((int?)x)`."""
    return t.head == "loose" and bool(typemodel.HEADS[t.args[0].head]["value"])


def run_csharp(s: Shape, m: Compiler, pick: int) -> str:
    does = m.steps[s.route]
    first = bound(s.candidates[pick if does["written"] else 0], s.args)
    written = calls_today.lower(first, SLICE1, calls.facts(first))
    plain, fills = Facts(s, m).sources, checker(s, m).fills[pick] or ()
    sources = [Source(ty(p.type)) if _nullable(ty(p.type)) else x for x, (p, _) in zip(plain, fills)]
    if (
        not does["apiece"]
        and len({str(t.args[0] if t.head == "loose" else t) for c in s.candidates for t in [ty(c[0].type)]}) == 1
    ):
        s = replace(s, candidates=s.candidates[-1:])
    f = CSharp(s, replace(m, criteria=BASE.criteria), written, sources)
    if f.best is not None:
        return f"runs:{label(s.candidates[f.best]) or '-'}\n"
    if f.applicable:
        return "CS0121,SPY0908"
    codes = {got if isinstance(got, str) else "CS1503" for got in f.got}
    return f"{min(codes, key=REPORTS.index)},SPY0908"


def today(s: Shape, defects: Iterable[Divergence] = DEFECTS) -> str:
    """What the compiler with these defects does: `runs:` and the candidate's name, or every error code it reports."""
    m = made(tuple(defects))
    codes, left = declared(s, m)
    if left is None:
        return ",".join(codes)
    more, pick = picked(left, m)
    codes = codes + more
    return ",".join(sorted(set(codes))) if codes else run_csharp(left, m, pick)


def did(seen: Mapping[str, str]) -> str:
    """The same of an entry of the cache."""
    return seen["sharpy"] if seen["sharpy"].startswith("runs:") else seen["codes"]
