"""Piece 1 of the semantic model: what a store to a bare name does (N6 and its neighbours).

Three things, kept apart:

    Config   a program shape: the scopes between the module and one store of `x`, and what binds
             `x` at each of them. Shapes are enumerated (`configs()`), never listed, from the frame
             grammar below, which `acceptance.py` checks against the compiler.
    facts()  the definitions: which frame is the store's own function, which bindings its bare
             name can see, and what each binding allows. These are not rulings. They are the
             vocabulary every claim is written in: one row of SCOPE_KINDS per scope kind, one row
             of BINDING_KINDS per binding kind.
    CLAIMS   one record per sentence of the specification that says what a store does. A claim has
             a guard over the facts and a verdict. It does not know the other claims exist.

`judge()` applies every claim to a config. Exactly one verdict: the answer is derived, and the
claims that gave it are its derivation. None: the text is silent (a gap). Two different verdicts:
two sentences of the specification disagree about a program that can be written (a clash). A clash
is settled in one of the two ways the model allows, and both are data: the shape is removed from
the grammar (it cannot be written), or one claim's guard gains a condition (RESOLUTIONS).
"""

from __future__ import annotations

import itertools
from dataclasses import dataclass, field, replace
from typing import Callable, Dict, Iterator, List, Mapping, Optional, Tuple


# --------------------------------------------------------------------------------------------
# Definitions: the properties of a scope. Claims may read these and nothing else about a frame's
# kind, so a sentence that treats one kind specially has to say which property it means.
#
#   function   a store written here belongs to this frame (N6: "a binding of the same function")
#   closed     its bindings are NOT visible by bare name to the bodies nested in it (N1: the
#              methods rule); every other frame's are
#   declares   a `global` / `nonlocal` statement can be written directly in it
#   statements it holds statements (a lambda and a comprehension hold one expression); read by
#              the enumeration only, never by a claim
# --------------------------------------------------------------------------------------------
# fmt: off
SCOPE_KINDS: Dict[str, Dict[str, bool]] = {
    "def": {"function": True, "closed": False, "declares": True, "statements": True},
    "lambda": {"function": True, "closed": False, "declares": False, "statements": False},
    "comp": {"function": False, "closed": False, "declares": False, "statements": False},
    "block": {"function": False, "closed": False, "declares": True, "statements": True},
    "class": {"function": False, "closed": True, "declares": True, "statements": True},
}
# fmt: on

# What each frame kind may hold beneath it. `acceptance.py` measures this against the compiler:
# a class in a def is SPY0708, so "a method's `nonlocal` reaching past its class into a function"
# is a shape that cannot be written, and no claim needs to cover it.
FRAME_GRAMMAR: Dict[str, Tuple[str, ...]] = {
    "module": ("def", "class"),
    "def": ("def", "block", "lambda", "comp"),
    "block": ("def", "block", "lambda", "comp"),
    "class": ("def",),
    "lambda": (),
    "comp": (),
}

NONE = "none"  # nothing binds `x` in that frame: an absence, not a kind, so it has no row below
MODULE_BINDINGS = (NONE, "var", "const", "def", "class")
FRAME_BINDINGS: Dict[str, Tuple[str, ...]] = {
    "def": (
        NONE,
        "var",
        "let",
        "param",
        "var_after",
    ),  # var_after: declared below the nested def
    "class": (NONE, "field", "static", "const"),
    "block": (NONE,),
    "lambda": (NONE,),
    "comp": (NONE,),
}
USES = ("store", "aug", "walrus", "global", "nonlocal")


# --------------------------------------------------------------------------------------------
# Definitions: the properties of a binding. Claims read these and never a binding kind's name, so
# a sentence that treats one kind specially has to say which property it means. A value is a
# bool, or a dict with one value per stage (see STAGES) where a ruling that has not landed
# changes it.
#
#   variable    it holds a value a store can write (a def or a class name does not: SPY0622)
#   rebindable  a store after its declaration may write it (#1974: a `let` is immutable once the
#               ruling lands; R-TB: so is a parameter, which is `let`-like)
#   declarable  another function may write it after declaring it `global` / `nonlocal`, so a bare
#               store from there crosses a function boundary (SPY0621). False: "a `const` or a
#               `let` binding is never written from another function" (SPY0225); and, once R-TB
#               lands, a parameter: the owner's ruling of 2026-12-09, "SPY0225 like a let"
#   reachable   a bare name in a scope nested below its frame sees it (N5: a local is visible from
#               its declaration, so one bound below the nested def is not)
#   fixed_code  the code a store over it is refused with once it cannot be rebound; "*" where no
#               sentence names one (R-TB rules parameters `let`-like and names no code)
# --------------------------------------------------------------------------------------------
def _kind(variable, rebindable, declarable, reachable, fixed_code) -> Dict[str, object]:
    return {
        "variable": variable,
        "rebindable": rebindable,
        "declarable": declarable,
        "reachable": reachable,
        "fixed_code": fixed_code,
    }


def _until_ruled() -> Dict[str, bool]:
    """True today, False once the pending rulings land (#1974, R-TB)."""
    return {"today": True, "ruled": False}


# fmt: off
BINDING_KINDS: Dict[str, Dict[str, object]] = {
    #                   variable rebindable      declarable reachable code
    "var": _kind(True, True, True, True, "*"),
    "var_after": _kind(True, True, True, False, "*"),
    "let": _kind(True, _until_ruled(), False, True, "SPY0225"),
    "param": _kind(True, _until_ruled(), _until_ruled(), True, "*"),
    "field": _kind(True, True, True, True, "*"),  # a class body's members
    "static": _kind(True, True, True, True, "*"),
    "const": _kind(True, False, False, True, "SPY0225"),  # a class body's or the module's
    "def": _kind(False, False, False, True, "SPY0622"),  # the module's
    "class": _kind(False, False, False, True, "SPY0622"),
}
# fmt: on

# Cells of BINDING_KINDS no sentence states: the compiler was measured to behave so. Each is a
# sentence to write.
UNWRITTEN: Dict[Tuple[str, str, str], str] = {
    ("param", "rebindable", "today"): (
        "a store to the function's own parameter runs, and so does `nonlocal` over an enclosing "
        "function's plain parameter; the text speaks only of `ref`, `out` and `in`"
    ),
}


# The forms a `block` frame takes: each is a statement-list slot of Layer S (syntax.py) that a
# function body can hold, and they share the `block` row of SCOPE_KINDS. The `if` body is the
# first and its key is the plain `block`. A form varies only on the block that holds the store
# (the last frame); a block with a frame below it is an `if` body. TEST_FORMS put the walrus in
# the header's test instead of the body: an expression of the enclosing scope, so walrus only.
BLOCK_FORMS: Dict[str, str] = {
    "if": "IfStatement.ThenBody",
    "else": "IfStatement.ElseBody",
    "while": "WhileStatement.Body",
    "for": "ForStatement.Body",
    "try": "TryStatement.Body",
    "except": "ExceptHandler.Body",
    "finally": "TryStatement.FinallyBody",
    "match": "MatchCase.Body",
    "with": "WithStatement.Body",
}
TEST_FORMS: Dict[str, str] = {
    "if-test": "IfStatement.Test",
    "while-test": "WhileStatement.Test",
}
# Statement-list slots of a statement that is not a definition, left out, with the reason.
BLOCK_SLOTS_LEFT_OUT: Dict[str, str] = {
    "ElifClause.Body": "a body behind a false test, as `else` is; left out to bound the shapes",
    "WhileStatement.ElseBody": "runs after the loop ends; left out to bound the shapes",
    "ForStatement.ElseBody": "runs after the loop ends; left out to bound the shapes",
    "TryStatement.ElseBody": "runs after the `try` body; left out to bound the shapes",
    "DeferStatement.Body": "Sharpy only, so no python twin; and it runs at scope exit, which is "
    "piece 3's phase",
}


def value_at(value: object, stage: str) -> object:
    """A table value at a stage: a dict holds one per stage, anything else holds at every stage."""
    return value[stage] if isinstance(value, dict) else value


@dataclass(frozen=True)
class Frame:
    kind: str
    binding: str = NONE
    form: str = ""  # a block's form (BLOCK_FORMS); "" and "if" are the `if` body


@dataclass(frozen=True)
class Config:
    module: str
    frames: Tuple[Frame, ...]
    use: str

    def key(self) -> str:
        chain = "/".join(
            f.kind
            + (f"[{f.form}]" if f.form not in ("", "if") else "")
            + (f":{f.binding}" if f.binding != NONE else "")
            for f in self.frames
        )
        return f"{self.use} @ module:{self.module}/{chain}"


def configs(max_frames: int = 3, max_bindings: int = 2) -> Iterator[Config]:
    """Every shape the frame grammar allows, up to the bounds."""

    def chains(parent: str, depth: int) -> Iterator[Tuple[str, ...]]:
        yield ()
        if depth == 0:
            return
        for kind in FRAME_GRAMMAR[parent]:
            for rest in chains(kind, depth - 1):
                yield (kind,) + rest

    for chain in chains("module", max_frames):
        for use in USES:
            last = chain[-1] if chain else "module"
            declaration_only = last in ("module", "class")
            if declaration_only and use not in ("global", "nonlocal"):
                continue  # a store at module or class level is a declaration there, not N6's store
            if (
                not declaration_only
                and not SCOPE_KINDS[last]["statements"]
                and use != "walrus"
            ):
                continue  # Layer S: an expression holds no statement, so only the walrus stores here
            choices = [FRAME_BINDINGS[k] for k in chain]
            for module in MODULE_BINDINGS:
                for picked in itertools.product(*choices):
                    if sum(b != NONE for b in picked) + (module != NONE) > max_bindings:
                        continue
                    if any(
                        b == "var_after"
                        and (i + 1 >= len(chain) or chain[i + 1] != "def")
                        for i, b in enumerate(picked)
                    ):
                        continue  # "below the nested def" needs a nested def
                    frames = tuple(
                        Frame(k, b, "if" if k == "block" else "")
                        for k, b in zip(chain, picked)
                    )
                    if last != "block":
                        yield Config(module, frames, use)
                        continue
                    forms = list(BLOCK_FORMS) + (
                        list(TEST_FORMS) if use == "walrus" else []
                    )
                    for form in forms:
                        yield Config(
                            module, frames[:-1] + (replace(frames[-1], form=form),), use
                        )


# --------------------------------------------------------------------------------------------
# Facts: derived from a config by the definitions alone.
# --------------------------------------------------------------------------------------------
@dataclass(frozen=True)
class Facts:
    site: str  # the kind of the innermost frame ("module" with none)
    fn: Optional[int]  # index of the store's own function frame
    fn_kind: Optional[str]
    own: str  # what the own function binds `x` as
    nested: bool  # the own function lies inside another function
    enclosing: Tuple[
        Tuple[int, str], ...
    ]  # (frame, binding) of enclosing open frames, nearest first
    members: Tuple[
        Tuple[int, str], ...
    ]  # (frame, binding) of enclosing closed frames, nearest first
    module: str
    fn_declares: bool = (
        False  # the own function's scope can hold a `global` / `nonlocal`
    )
    stage: str = "today"
    model: "Model" = field(default=None, compare=False, repr=False)  # type: ignore[assignment]

    def bound(self, kind: str) -> bool:
        """Something binds `x` there."""
        return kind != NONE

    def has(self, kind: str, prop: str) -> object:
        """A property of a binding kind at this stage. An absent binding has none."""
        if not self.bound(kind):
            return False
        return value_at(self.model.bindings[kind][prop], self.stage)

    def writable_by_declaration(self, kind: str) -> bool:
        """A `global x` / `nonlocal x` that resolves to this binding writes it."""
        return bool(
            self.has(kind, "variable")
            and self.has(kind, "declarable")
            and self.has(kind, "rebindable")
            and self.has(kind, "reachable")
        )

    @property
    def nearest_enclosing(self) -> Optional[Tuple[int, str]]:
        return self.enclosing[0] if self.enclosing else None

    @property
    def near(self) -> str:
        """What the nearest enclosing open frame binds `x` as (what `nonlocal x` names)."""
        return self.enclosing[0][1] if self.enclosing else NONE

    @property
    def visible_enclosing(self) -> Optional[Tuple[int, str]]:
        """N5: a local is visible from its declaration, so one bound below the nested def is not."""
        for frame, binding in self.enclosing:
            if self.has(binding, "reachable"):
                return frame, binding
        return None

    @property
    def outer(self) -> Tuple[str, Optional[int]]:
        """The nearest binding a bare `x` can see outside the own function: (kind, frame)."""
        seen = self.visible_enclosing
        if seen:
            return seen[1], seen[0]
        return self.module, None

    def other(self, use: str) -> str:
        """The binding of another function, or of the module, that `use` would write.

        `global x` names the module's; `nonlocal x` the nearest enclosing function's; a bare store
        the nearest one it can see, and only where the own function does not bind `x` itself.
        """
        if use == "global":
            return self.module
        if use == "nonlocal":
            return self.near
        return NONE if self.bound(self.own) else self.outer[0]


def facts(c: Config, stage: str = "today", model: Optional["Model"] = None) -> Facts:
    """The facts of a shape under `model`'s tables (the baseline's when None) at `stage`."""
    model = BASE if model is None else model
    scopes = model.scopes
    fn = next(
        (
            i
            for i in reversed(range(len(c.frames)))
            if scopes[c.frames[i].kind]["function"]
        ),
        None,
    )
    own = c.frames[fn].binding if fn is not None else NONE
    enclosing, members = [], []
    limit = fn if fn is not None else len(c.frames)
    nested = False
    for i in reversed(range(limit)):
        frame = c.frames[i]
        if scopes[frame.kind]["function"]:
            nested = True
        if frame.binding == NONE:
            continue
        (members if scopes[frame.kind]["closed"] else enclosing).append(
            (i, frame.binding)
        )
    return Facts(
        site=c.frames[-1].kind if c.frames else "module",
        fn=fn,
        fn_kind=c.frames[fn].kind if fn is not None else None,
        own=own,
        nested=nested,
        enclosing=tuple(enclosing),
        members=tuple(members),
        module=c.module,
        fn_declares=bool(fn is not None and scopes[c.frames[fn].kind]["declares"]),
        stage=stage,
        model=model,
    )


# --------------------------------------------------------------------------------------------
# Verdicts and claims.
# --------------------------------------------------------------------------------------------
Verdict = Tuple[
    str, object
]  # ("refuse", "SPY0621") | ("refuse", "*") | ("run", target)
#   target: ("own",) | ("frame", i) | ("module",) | ("new",)


def refuse(code: str) -> Verdict:
    return ("refuse", code)


def run(*target: object) -> Verdict:
    return ("run", tuple(target))


@dataclass(frozen=True)
class Claim:
    """One sentence of the specification, as a guard over the facts and the verdict it gives.

    stage      "always"   in force today and under every ruling made
               "now"      in force today; a ruling that has not landed retires it (`issue`)
               "pending"  ruled, not landed (`issue`)
               A ruling that changes a property of a kind, not a sentence, is a per-stage value in
               BINDING_KINDS instead, and the claims reading it stay "always".
    unwritten  no sentence says it: the compiler was measured to do it. A sentence to write.
    """

    id: str
    law: str
    source: str
    uses: Tuple[str, ...]
    guard: Callable[[Config, Facts], bool]
    verdict: Callable[[Config, Facts], Verdict]
    stage: str = "always"
    issue: str = ""
    unwritten: bool = False


VS = "docs/language_specification/variable_scoping.md"
VD = "docs/language_specification/variable_declaration.md"
NR = "docs/design/name-resolution.md"
WO = "docs/language_specification/walrus_operator.md"
RY = "docs/process/rulings/rulings.yaml"
MEASURED = "no sentence; measured"

BARE = ("store", "aug", "walrus")
DECLARATIONS = ("global", "nonlocal")
STAGES = {"today": ("always", "now"), "ruled": ("always", "pending")}


def in_function(c: Config, f: Facts) -> bool:
    """The store has a function of its own (at module level and in a class body it has none)."""
    return f.fn is not None


def _claim(id, law, source, uses, guard, verdict, **more) -> Claim:
    return Claim(
        id,
        law,
        source,
        uses,
        lambda c, f: in_function(c, f) and guard(c, f),
        verdict,
        **more,
    )


def _sources(*sentences: str) -> str:
    return " | ".join(sentences)


# fmt: off
CLAIMS: List[Claim] = [
    # Every guard reads the facts' properties (`f.has`, `f.bound`, `f.other`, `f.members`, ...),
    # never a scope or binding kind's name; test_no_claim_names_a_kind holds that, against an
    # exemption list that is empty today. A claim that merges several sentences cites them all.

    # ---- the own function's binding --------------------------------------------------------
    _claim("own-rebindable", "N6",
           _sources(f"{NR}: `=` (and every augmented, tuple, star and walrus store) assigns a binding of the same function",
                    f"{VD}: `let` introduces a fresh, mutable, block-scoped local (#1974: true until it lands)",
                    f"parameter: {MEASURED} (UNWRITTEN)"),
           BARE, lambda c, f: f.has(f.own, "variable") and f.has(f.own, "rebindable"), lambda c, f: run("own"),
           issue="#1974"),
    _claim("own-fixed", "R-QS",
           _sources(f"{NR}: SPY0225: a store or declaration over a `const` or a `let`; R-QS's record: the let binding is "
                    "immutable and an attempt to rebind it is an error",
                    f"{RY} R-TB: the rule that parameters are `let`-like (B3)"),
           BARE, lambda c, f: f.has(f.own, "variable") and not f.has(f.own, "rebindable"),
           lambda c, f: refuse(str(f.has(f.own, "fixed_code"))), issue="#1974"),
    # The walrus is a use, not a kind: these two sentences are about the walrus form only.
    _claim("walrus-on-fixed", "R-QS",
           f"{NR}: a walrus on a `let` or a parameter is an error",
           ("walrus",), lambda c, f: f.has(f.own, "variable") and not f.has(f.own, "rebindable"),
           lambda c, f: refuse("*"), issue="#2425"),
    _claim("walrus-follows-store", "R-QS",
           f"{WO}: the walrus is an assignment, so it follows the rules of `=`",
           ("walrus",), lambda c, f: _as_store(c, f) is not None, lambda c, f: _as_store(c, f)),

    # ---- another function's binding, or the module's ----------------------------------------
    _claim("never-written-from-another-function", "N6",
           _sources(f"{VS}: a `const` or a `let` binding is never written from another function (SPY0225)",
                    f"{VS}: a `const` is never written from another function: declaring it is refused (SPY0225)",
                    f"{VS}: a `let` binding is never written from another function: declaring it is refused (SPY0225)",
                    "owner ruling 2026-12-09 (R-TB's let-like parameter, ruled stage): a bare store from another "
                    "function to an enclosing parameter is refused \"SPY0225 like a let\""),
           BARE + DECLARATIONS, lambda c, f: f.has(f.other(c.use), "variable") and not f.has(f.other(c.use), "declarable"),
           lambda c, f: refuse("SPY0225")),
    _claim("crossing", "N6",
           f"{NR}: a bare store that would cross a function boundary is refused (SPY0621), in every store form",
           BARE, lambda c, f: f.has(f.other(c.use), "variable") and f.has(f.other(c.use), "declarable"),
           lambda c, f: refuse("SPY0621")),
    _claim("not-a-variable", "N6",
           _sources(f"{NR}: SPY0622: a store to a name that is not a variable: a def, a type",
                    f"{VS}: a store, declared or not, to a name that is not a variable is refused (SPY0622)"),
           BARE + DECLARATIONS, lambda c, f: f.bound(f.other(c.use)) and not f.has(f.other(c.use), "variable"),
           lambda c, f: refuse("SPY0622")),
    _claim("new-local", "#1974",
           f"{VD}: bare `x = e` on a name that is not yet bound declares it inside a function",
           ("store", "walrus"), lambda c, f: not f.bound(f.own) and not f.bound(f.outer[0]), lambda c, f: run("new")),
    _claim("augmented-reads-first", "-", MEASURED,
           ("aug",), lambda c, f: not f.bound(f.own) and not f.bound(f.outer[0]), lambda c, f: refuse("SPY0200"),
           unwritten=True),
    _claim("member-not-bare", "N1",
           f"{VS}: methods cannot read or write class-body names by bare name (SPY0606); every store form is refused",
           BARE + DECLARATIONS, lambda c, f: bool(f.members), lambda c, f: refuse("SPY0606")),
    # The sentence names the lambda; the property it rests on is that the lambda cannot declare.
    _claim("cannot-declare-crossing", "N6",
           f"{NR}: a lambda cannot declare, so its crossing walrus is always SPY0621",
           BARE, lambda c, f: not f.fn_declares and f.has(f.other(c.use), "variable")
           and f.has(f.other(c.use), "declarable"), lambda c, f: refuse("SPY0621")),

    # ---- `global x` / `nonlocal x` -----------------------------------------------------------
    _claim("declaration-writes", "N6",
           _sources(f"{NR}: to write a module binding from a function, declare `global x`",
                    f"{NR}: to write an enclosing function's local, declare `nonlocal x`",
                    f"`nonlocal` over a parameter: {MEASURED} (UNWRITTEN)"),
           DECLARATIONS, lambda c, f: f.writable_by_declaration(f.other(c.use)),
           lambda c, f: run("module") if c.use == "global" else run("frame", f.nearest_enclosing[0])),
    _claim("declaration-over-fixed", "R-TB",
           f"{RY} R-TB: parameters are `let`-like (B3), and a `let` is never written from another function",
           DECLARATIONS, lambda c, f: f.has(f.other(c.use), "variable") and not f.has(f.other(c.use), "rebindable"),
           lambda c, f: refuse("SPY0225"), issue="#1974"),
    _claim("global-names-a-variable", "R-RK",
           f"{VS}: `global x` must name a module variable or module property; it never creates one (SPY0623)",
           ("global",), lambda c, f: not f.writable_by_declaration(f.module), lambda c, f: refuse("SPY0623")),
    _claim("nonlocal-names-a-local", "N6",
           f"{VS}: `nonlocal x` names a local of an enclosing function; with no enclosing binding it is refused (SPY0623)",
           ("nonlocal",), lambda c, f: not f.bound(f.near), lambda c, f: refuse("SPY0623")),
    _claim("nonlocal-not-nested", "N6",
           f"{NR}: SPY0623: `nonlocal` outside a nested function",
           ("nonlocal",), lambda c, f: not f.nested, lambda c, f: refuse("SPY0623")),
    _claim("nonlocal-bound-below", "R-SZ",
           f"{VS}: a binding made after the nested def stays refused, and where a nearer enclosing function binds "
           "`x` later the declaration is refused, never captured from the outer function (SPY0623)",
           ("nonlocal",), lambda c, f: f.bound(f.near) and not f.has(f.near, "reachable"), lambda c, f: refuse("SPY0623")),
    _claim("declaration-over-own-binding", "R-KX",
           _sources(f"{VS}: a declaration must precede every use of the name in that function (SPY0623)",
                    f"{NR}: SPY0623: a declaration that names the function's own parameter"),
           DECLARATIONS, lambda c, f: f.bound(f.own), lambda c, f: refuse("SPY0623")),
    Claim("declaration-outside-function", "N6",
          f"{VS}: a declaration at module level or in a class body is refused (SPY0623)",
          DECLARATIONS, lambda c, f: f.fn is None, lambda c, f: refuse("SPY0623")),
]
# fmt: on


@dataclass(frozen=True)
class Resolution:
    """A clash settled by a condition on one claim's guard: where a winner applies, `loser` does not.

    basis  "text"      another sentence of the specification states the condition; the loser's
                       sentence is the one to reword
           "compiler"  no sentence does; the condition is what the compiler was measured to do
    """

    loser: str
    winners: Tuple[str, ...]
    basis: str
    reason: str

    @property
    def key(self) -> str:
        return f"{self.loser} < {', '.join(self.winners)}"


RUNS_OWN = ("own-rebindable", "walrus-follows-store")

# fmt: off
RESOLUTIONS: List[Resolution] = [
    Resolution("member-not-bare", RUNS_OWN, "text",
               "N1: the innermost scope wins. A local of the method is not the member (variable_scoping.md's own "
               "example binds `let count` in a method of a class with a member `count`)."),
    Resolution("member-not-bare", ("declaration-writes",), "text",
               "R-RK: a declaration gives the name one meaning for the whole function, the module's or the "
               "enclosing function's binding. A member is not in the method's scope chain."),
    Resolution("new-local", ("member-not-bare",), "text",
               "variable_scoping.md: `count = ...` in a method of a class with a member `count` is SPY0606, "
               "never a new local."),
    Resolution("declaration-writes", ("declaration-over-own-binding",), "text",
               "The declaration must precede every use of the name in the function, and never names its parameter."),
]
# fmt: on


@dataclass(frozen=True)
class Model:
    """Everything a judgement reads: the two tables, the claims and the resolutions.

    BASE is the model as written above. A variant (variants.py) is another Model built from
    copies, so judging under it never changes BASE.
    """

    scopes: Mapping[str, Mapping[str, bool]]
    bindings: Mapping[str, Mapping[str, object]]
    claims: Tuple[Claim, ...]
    resolutions: Tuple[Resolution, ...]


BASE = Model(SCOPE_KINDS, BINDING_KINDS, tuple(CLAIMS), tuple(RESOLUTIONS))


@dataclass
class Judgement:
    config: Config
    fired: List[Tuple[Claim, Verdict]]
    stage: str = "today"
    model: Model = field(default=BASE, repr=False)

    @property
    def verdicts(self) -> List[Verdict]:
        """One verdict per way of running; every refusal folded into one that names all the codes.

        Two refusals never clash: a program can be wrong twice, and the compiler reports whichever
        it reaches first. A clash is a refusal against a run, or two runs that write two bindings.
        """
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


def judge(
    c: Config,
    resolutions: Optional[List[Resolution]] = None,
    stage: Optional[str] = None,
    model: Optional[Model] = None,
) -> Judgement:
    """Apply every claim of `model` (BASE when None) in force at `stage` ("today": what landed;
    "ruled": every ruling landed). `resolutions` replaces the model's own when given."""
    model = BASE if model is None else model
    stage = stage or "today"
    f = facts(c, stage, model)
    live = STAGES[stage]
    fired = [
        (claim, claim.verdict(c, f))
        for claim in model.claims
        if claim.stage in live and c.use in claim.uses and claim.guard(c, f)
    ]
    ids = {claim.id for claim, _ in fired}
    for r in model.resolutions if resolutions is None else resolutions:
        if r.loser in ids and ids & set(r.winners):
            fired = [(claim, v) for claim, v in fired if claim.id != r.loser]
    return Judgement(c, fired, stage, model)


def _as_store(c: Config, f: Facts) -> Optional[Verdict]:
    """What the same program does with `x = 1` in place of the walrus, where that is derived and
    runs: judged at the same stage, under the same model and with all of its resolutions."""
    j = judge(replace(c, use="store"), stage=f.stage, model=f.model)
    return (
        j.verdicts[0] if j.status == "derived" and j.verdicts[0][0] == "run" else None
    )
