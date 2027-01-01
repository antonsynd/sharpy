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
from .overloads import BASE, ROUTES, Candidate, Facts, Fill, Model, Param, Shape, bound, closed, clr, ran
from .overloads import _filled, _generic, _holds, _infer, _narrower, _signed
from .pieces import Divergence, cells, compiler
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
#   again     the one that was picked is checked as a single candidate is
#   literal   a float literal is a "float"; or it is "taken" for the type of an overload, or "written" so in C# too
#   null      `None` is no `object`, as where there is one signature
#   blamed    "first": only the first complaint of each candidate whose count fits is compared; "both": and an unknown keyword
#             has its code beside the one for the call
# and the C#:
#   written   whose parameter names the call is written with: the candidate's that was "picked", the "first" one's, or the
#             first one's whose "count" fits
#   sorted    two signatures are compared in the order C# has them: required, optional, `params`
#   asked     each required parameter is asked for
#   keyed     two indexers are two members where their parameters have another "type", or another type "name"
#   held      a bare value is not converted to a `T?`
#   marked    a position does not fill a keyword-only parameter there either
RIGHT_STEPS: Dict[str, object] = {
    "apart": True, "repeated": "SPY0355", "sizes": True, "kept": "none",
    "typed": True, "above": True, "placed": True, "again": True, "literal": "float", "null": True, "blamed": "every",
    "written": "picked", "keyed": "type", "sorted": True, "asked": True, "held": True, "marked": True,
}  # fmt: skip


@dataclass(frozen=True)
class Compiler(Model):
    steps: Mapping[str, Mapping[str, object]] = field(default_factory=dict)


# the route of slice 1 for what it does not have
ONE = {**dict.fromkeys(("super-init", "self-init"), "constructor"), **dict.fromkeys(("split", "add", "getitem"), "method")}
NAMED = ("function", "method", "self", "inherited", "static")
BUILT = ("constructor", "struct", "self-init", "super-init", "call")
RIGHT = Compiler(BASE.routes, BASE.criteria, BASE.claims, dict.fromkeys(ROUTES, RIGHT_STEPS))


def _signed_if_bare(f: Facts, x: Fill, y: Fill) -> bool:
    return _signed(f, x, y) and x.type.head != "loose"


def _declared(f: Facts, x: int, y: int) -> bool:
    """The number of parameters as they are declared is the number of arguments."""
    return len(f.shape.candidates[x]) == len(f.shape.args) != len(f.shape.candidates[y])


def _shaped(f: Facts, x: Fill, y: Fill) -> bool:
    """A declared shape is compared at each argument, before a default is asked for."""
    return x.type == y.type and _narrower(ty(x.param.type), ty(y.param.type))


def _never(f: Facts, x: int, y: int) -> bool:
    return False


SLICE1 = calls_today.made(calls_today.DEFECTS)  # what the compiler does with one candidate
DEFECTS: Tuple[Divergence, ...] = (
    Divergence("a-rest-is-no-part-of-a-signature", "#2145",
               "`f(a: int)` and `f(*rest: int)`, or `f(a, b)` and `f(a, *rest)`, are refused as one signature",
               cells("apart", (r for r in ROUTES if r not in ("split", "nested") and not ROUTES[r]["lone"]))),
    Divergence("a-repeat-has-three-codes", "#2145",
               "a signature written twice is SPY0204 for a function and SPY0701 for an `__init__` or a `__call__`",
               (*cells("repeated", ("function",), "SPY0204"), *cells("repeated", BUILT, "SPY0701"))),
    Divergence("a-refused-declaration-cascades", "#2075",
               "once two overloads are refused, the call is asked against what is left of them, and its errors are reported too",
               (*cells("kept", ("function", "nested", "method", "self", "inherited", "static"), "first"),
                *cells("kept", ("interface",), "last"), *cells("kept", BUILT, "all"))),
    Divergence("an-interface-has-one-size", "#2974",
               "a class that implements two overloads with different numbers of parameters does not implement the "
               "interface (SPY0282)",
               cells("sizes", ("interface",))),
    Divergence("an-interface-reads-no-types", "#2974",
               "a call through an interface is ambiguous wherever two overloads take as many arguments, and is "
               "unchecked elsewhere",
               cells("typed", ("interface",))),
    Divergence("the-base-class-is-not-asked", "#2974",
               "where the derived class has an overload of the name, those of its base class are not found",
               cells("above", ("split",))),
    Divergence("a-position-fills-a-keyword-only", "#2969",
               "an overload is picked with a position in its keyword-only parameter",
               (*cells("placed", (*NAMED, *BUILT, "interface")), *cells("again", ("function",)))),
    Divergence("a-literal-takes-an-overloads-type", "#3011",
               "a literal `1.5` is taken for a `decimal` or a `float32` overload, and the C# literal is a `double`: CS1503",
               (*cells("literal", (*NAMED, "nested"), "taken"), *cells("literal", (*BUILT, "split", "add"), "written"))),
    Divergence("missing-is-only-counted", "#2969",
               "an overload is picked though a required parameter got nothing, where the count fits: CS7036 or CS1501",
               cells("asked", (*NAMED, *BUILT, "interface", "nested"))),
    Divergence("signatures-are-compared-as-written", "#2145",
               "two overloads whose C# signatures are one only once the required parameters stand first are both written: CS0111",
               cells("sorted", (*NAMED, *BUILT, "interface"))),
    Divergence("only-first-complaints-are-compared", "#2969",
               "a keyword no candidate binds, or an argument every candidate rejects, is SPY0354 where one of them has another "
               "complaint first; and a keyword one of them binds is SPY0234 where that one's count does not fit",
               (*cells("blamed", (*NAMED, "constructor", "struct", "call", "interface"), "first"),
                *cells("blamed", ("self-init", "super-init"), "both"))),
    Divergence("a-call-names-the-first-overload", "#2944",
               "the C# call is written with the parameter names of the overload declared first, if that has a `*rest` or a `*`: "
               "with `f(a: int, *rest: int)` before `f(b: str)`, `f(\"x\")` is `F(a: \"x\")`, CS1503",
               (*cells("written", ("function",), "first"), *cells("written", ("constructor", "struct"), "count"))),
    Divergence("csharp-knows-no-keyword-only", "#2944",
               "C# picks again, and a keyword-only parameter is an ordinary one there: were the checker right, `F(7, 7)` would "
               "still run `f(a, *, c)` and not the `f(*rest)` it picked",
               cells("marked", (*NAMED, "split"))),
    Divergence("csharp-wraps-a-bare-value", "#2961",
               "the checker gives a bare `int` to no `int?` overload, but C# converts it to an `Optional<int>`: beside an "
               "`object` one the `int?` one runs, and beside a wider number the call is CS0121 (CS9342 for an operator)",
               cells("held", (*NAMED, *BUILT, "getitem", "add"))),
    Divergence("none-is-an-object", "#2674",
               "`None` is taken for an `object` overload, which no `T | None` is, and C# passes the `null` to the more specific "
               "one: `f(x: str)` beside `f(x: object)` runs the `str` one with a null",
               cells("null", (r for r in ROUTES if r != "interface"))),
    Divergence("one-indexer-for-two", "#2941",
               "`__getitem__` with an `int` and an `int | None` overload is one indexer, the one declared last",
               cells("keyed", ("getitem",), "name")),
    Divergence("unsigned-ties-with-nullable", "#2806",
               "a signed `T | None` does not beat an unsigned type: SPY0353",
               (("criteria", "signed-target", "better", _signed_if_bare),)),
    Divergence("a-shape-is-compared-first", "#2806",
               "with `f[T](x: T)` beside `f(x: int, y: int = 0)` the checker takes `f(7)` for the second, which needs a default, "
               "and C# runs the first",
               (("criteria", "declared-shape", "at", True), ("criteria", "declared-shape", "even", False),
                ("criteria", "declared-shape", "better", _shaped))),
    Divergence("a-rest-counts-as-one", "#2806",
               "the checker counts a `*rest` as one parameter, whatever it takes, and ranks no two of them: it takes `f(7)` for "
               "`f(*rest: int)` beside `f(a: int, b: int = 0)`, and C# runs the other; of two with a `*rest`, SPY0353",
               (("criteria", "not-variadic-of-another-size", "better", _never), ("criteria", "no-default", "better", _declared),
                ("criteria", "longer-variadic", "better", _never),
                *(("criteria", r, "counts", False) for r in ("not-generic", "not-variadic", "declared-shape")))),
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
    elif (twins == "clr" and (does["sorted"] or len({clr(c, False) for c in s.candidates}) == 1)
          or not does["sizes"] and len(set(map(len, s.candidates))) > 1):  # fmt: skip
        codes.append("SPY0701" if twins else "SPY0282")
        kept = kept if kept == "none" else "all"
    if codes and kept == "none":
        return codes, None
    left = {"first": s.candidates[:1], "last": s.candidates[-1:], "all": s.candidates}[kept] if codes else s.candidates
    return codes, replace(s, candidates=left if does["above"] else left[1:])


# ---- the checker ---------------------------------------------------------------------------------
class Checker(Facts):
    def misfit(self, i: int) -> Tuple[str, ...]:
        f, asked = self._bound[i].facts, self.model.steps[self.shape.route]["asked"]  # type: ignore[attr-defined]
        others = f.miscounted or f.surplus or f.nameless or f.barred or f.twice or f.repeated
        return super().misfit(i) if asked or others else ()

    def closed(self, t: Ty, source: Source) -> Optional[Ty]:
        null = self.model.steps[self.shape.route]["null"]  # type: ignore[attr-defined]
        return t if not null and source.none == "bare" and t.head == "object" else super().closed(t, source)


def checker(s: Shape, m: Compiler) -> Facts:
    f = Checker(s, m)
    if m.steps[s.route]["literal"] != "float":
        f.sources = [typemodel.source_of(a.source, typemodel.BASE) if a.source in typemodel.LITERALS else x
                     for a, x in zip(s.args, f.sources)]  # fmt: skip
    return f


def single(s: Shape, i: int) -> calls.Shape:
    """The call of candidate `i`, as if there were no other."""
    return bound(s.candidates[i], s.args, ONE.get(s.route, s.route))


def alone(s: Shape, m: Compiler) -> List[str]:
    """The codes of a call that has one candidate."""
    found, f = calls_today.refused(single(s, 0), SLICE1), checker(s, m)
    if found == ["SPY0224"] and s.route == "split":  # a method's keywords are typed also where its count is wrong
        types = {p.name: ty(p.type) for p in s.candidates[0]}
        found += ["SPY0220"] * any(a.name in types and not f.converts(x, types[a.name]) for a, x in zip(s.args, f.sources))
    return found or [str(v) for v in (f.blamed or ())[-1:]]


NO_T = -1  # no place of an argument: the type parameter got none


def fits(c: Candidate, s: Shape) -> bool:
    """Whether the count of the arguments does, which the compiler asks before anything else."""
    return not calls.facts(bound(c, s.args)).miscounted


def complaint(s: Shape, m: Compiler, c: Candidate) -> Optional[object]:
    """What candidate `c` says of the call first: a keyword's code, the place of an argument, or that its `T` is not found;
    None where its count does not fit."""
    f = checker(replace(s, candidates=(c,)), m)
    if not fits(c, s):
        return None
    row = f.fills[0]
    if any(x.none == "bare" and _holds(ty(p.type)) for x, (p, _) in zip(f.sources, row or ())):
        return NO_T
    return f.misnamed or (next((at for at, (_, t) in enumerate(row) if t is None), None) if row is not None else "count")


def _unknown(s: Shape) -> bool:
    """Whether a keyword is no parameter's name."""
    return any(a.name and all(p.name != a.name for c in s.candidates for p in c) for a in s.args)


def picked(s: Shape, m: Compiler) -> Tuple[List[str], int]:
    """What the checker does with the candidates that are left: its codes, or the one it picks."""
    does = m.steps[s.route]
    if len(s.candidates) == 1:
        return alone(s, m), 0
    whole = s
    if not does["placed"]:
        s = replace(
            s, candidates=tuple(tuple(replace(p, kind="plain") if p.kind == "named" else p for p in c) for c in s.candidates)
        )
    f = checker(s, m)
    if not does["typed"] and not any(map(_generic, s.candidates)):
        plain = tuple(tuple(replace(p, type="int") for p in c) for c in s.candidates)
        f = Checker(replace(s, candidates=plain, args=tuple(replace(a, source="7") for a in s.args)), m)
    if f.applicable:
        if f.best is None:
            return ["SPY0353"], 0
        return calls_today.refused(single(whole, f.best), SLICE1) if does["again"] else [], f.best
    if does["blamed"] != "every":
        said = {complaint(s, m, c) for c in s.candidates} - {None}
        said = {x for x in said if isinstance(x, int)} or said
        if len(said) != 1 or NO_T in said:
            return ["SPY0354", *["SPY0234"] * (does["blamed"] == "both" and _unknown(s))], 0
        if isinstance(why := said.pop(), tuple):
            return [why[1]], 0
    if f.misnamed:
        return [f.misnamed[1]], 0
    codes = f.blamed or ("SPY0354",)
    return ["SPY0244" if "SPY0244" in codes else codes[0]], 0


# ---- C# ------------------------------------------------------------------------------------------
class CSharp(Facts):
    """The same facts of the C# call: its arguments as they are written, its type argument where the checker found one, as in
    `F<int>(7)`, and `int` converts to `Optional<int>`."""

    def __init__(self, shape: Shape, model: Compiler, written: Sequence[calls_today.Arg], sources: List[Source],
                 given: Optional[Ty]):  # fmt: skip
        super().__init__(shape, model)
        self.given = given  # the type argument the call is written with
        self.sources = sources
        self.got = [calls_today.bind(calls_today.csharp_order(bound(c, shape.args)), written) for c in shape.candidates]

    def converts(self, source: Source, target: Ty) -> bool:
        wraps = target.head == "strict" and not self.model.steps[self.shape.route]["held"]  # type: ignore[attr-defined]
        null = source.none == "bare" and target.head != "strict" and not (_holds(target) or typemodel.HEADS[target.head]["value"])
        return super().converts(source, target) or null or wraps and super().converts(source, target.args[0])

    def closed(self, t: Ty, source: Source) -> Optional[Ty]:
        t = _filled(t, self.given) if self.given else t
        return closed(t, source) or (t if self.converts(source, t) else None)

    @cached_property
    def takes(self) -> List[Optional[List[Param]]]:
        """The same, by C#'s own binding: `got` has the value slice 1 stands for each argument with."""
        places = iter(range(1, 10))
        values = [calls.BY_NAME[a.name] if a.name else next(places) for a in self.shape.args]
        marked, out = self.model.steps[self.shape.route]["marked"], []  # type: ignore[attr-defined]
        for c, got in zip(self.shape.candidates, self.got):
            row = None
            if not isinstance(got, str) and (not self.given or _generic(c)):
                by = {v: p for p in c for v in (got[p.name] if p.kind == "rest" else (got[p.name],))}
                row = [by[v] for v in values]
                if marked and any(p.kind == "named" and not a.name for p, a in zip(row, self.shape.args)):
                    row = None
            out.append(row)
        return out


def _bare(t: Ty) -> Ty:
    return t.args[0] if t.head in ("loose", "strict") else t


REPORTS = ("CS1503", "CS7036", "CS1739", "CS8323", "CS1501")  # C# reports the candidate that came closest


def _nullable(t: Ty) -> bool:
    """A C# `Nullable<T>`: an argument for one is cast, `F((int?)x)`."""
    return t.head == "loose" and bool(typemodel.HEADS[t.args[0].head]["value"])


def run_csharp(s: Shape, m: Compiler, pick: int) -> str:
    does = m.steps[s.route]
    counted = [i for i, c in enumerate(s.candidates) if fits(c, s)]
    names = {"picked": pick, "first": 0, "count": next(iter(counted), 0)}[str(does["written"])]
    first = single(s, names)
    written = calls_today.lower(first, SLICE1, calls.facts(first))
    plain, fills = Facts(s, m).sources, checker(s, m).fills[pick] or ()
    literal = does["literal"] == "written"
    sources = [Source(ty(p.type)) if _nullable(ty(p.type)) or literal and isinstance(x.value, float) else x
               for x, (p, _) in zip(plain, fills)]  # fmt: skip
    if does["keyed"] == "name" and len({_bare(ty(c[0].type)).head for c in s.candidates}) == 1:
        s = replace(s, candidates=s.candidates[-1:])
    given = next((_infer(ty(p.type), t) for p, t in fills if _holds(ty(p.type)) and t is not None), None)
    f = CSharp(s, replace(m, criteria=BASE.criteria), written, sources, given)
    one = "CS0111," if f.twins else ""
    if f.best is not None and not one:
        return ran(s.candidates[f.best])
    if f.applicable:
        return f"{one}{'CS9342' if s.route == 'add' else 'CS0121'},SPY0908"
    codes = [got if isinstance(got, str) else "CS1503" for got in f.got]
    few = len(codes) > 1 and set(codes) == {"CS7036"}  # each wants more arguments: no one of them is the closest
    worst = "CS1501" if few else min(codes, key=REPORTS.index)
    return f"{one}{'CS1729' if worst == 'CS1501' and first.route in ('constructor', 'struct') else worst},SPY0908"


def today(s: Shape, defects: Iterable[Divergence] = DEFECTS) -> str:
    """What the compiler with these defects does: `runs:` and the candidate's name, or every error code it reports."""
    m = made(tuple(defects))
    codes, left = declared(s, m)
    if left is None:
        return ",".join(codes)
    more, pick = picked(left, m)
    codes = codes + more
    return ",".join(sorted(set(codes))) if codes else run_csharp(left, m, pick)


def picks(s: Shape, defects: Iterable[Divergence] = DEFECTS) -> Optional[str]:
    """The candidate the checker of a compiler with these defects picks, as the cache has it; None where it refuses the call."""
    m = made(tuple(defects))
    codes, left = declared(s, m)
    more, pick = picked(left, m) if left is not None else ([], 0)
    if left is None or codes + more:
        return None
    return str(s.candidates.index(left.candidates[pick])) if m.steps[s.route]["typed"] else "CS0029"
