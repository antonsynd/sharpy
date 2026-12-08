"""Piece 1 of the semantic model: what a store to a bare name does (N6 and its neighbours).

Three things, kept apart:

    Config   a program shape: the scopes between the module and one store of `x`, and what binds
             `x` at each of them. Shapes are enumerated (`configs()`), never listed, from the frame
             grammar below, which `acceptance.py` checks against the compiler.
    facts()  the definitions: which frame is the store's own function, which bindings its bare
             name can see. These are not rulings. They are the vocabulary every claim is written
             in, and each is one row of SCOPE_KINDS.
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
from dataclasses import dataclass, replace
from typing import Callable, Dict, Iterator, List, Optional, Tuple

# --------------------------------------------------------------------------------------------
# Definitions: the properties of a scope. Claims may read these and nothing else about a frame's
# kind, so a sentence that treats one kind specially has to say which property it means.
#
#   function   a store written here belongs to this frame (N6: "a binding of the same function")
#   closed     its bindings are NOT visible by bare name to the bodies nested in it (N1: the
#              methods rule); every other frame's are
#   declares   a `global` / `nonlocal` statement can be written directly in it
#   statements it holds statements (a lambda and a comprehension hold one expression)
# --------------------------------------------------------------------------------------------
SCOPE_KINDS: Dict[str, Dict[str, bool]] = {
    "def": {"function": True, "closed": False, "declares": True, "statements": True},
    "lambda": {
        "function": True,
        "closed": False,
        "declares": False,
        "statements": False,
    },
    "comp": {
        "function": False,
        "closed": False,
        "declares": False,
        "statements": False,
    },
    "block": {"function": False, "closed": False, "declares": True, "statements": True},
    "class": {"function": False, "closed": True, "declares": True, "statements": True},
}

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

MODULE_BINDINGS = ("none", "var", "const", "def", "class")
FRAME_BINDINGS: Dict[str, Tuple[str, ...]] = {
    "def": (
        "none",
        "var",
        "let",
        "param",
        "var_after",
    ),  # var_after: declared below the nested def
    "class": ("none", "field", "static", "const"),
    "block": ("none",),
    "lambda": ("none",),
    "comp": ("none",),
}
USES = ("store", "aug", "walrus", "global", "nonlocal")
VARIABLES = ("var", "param")


@dataclass(frozen=True)
class Frame:
    kind: str
    binding: str = "none"


@dataclass(frozen=True)
class Config:
    module: str
    frames: Tuple[Frame, ...]
    use: str

    def key(self) -> str:
        chain = "/".join(
            f.kind + (f":{f.binding}" if f.binding != "none" else "")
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
                    if (
                        sum(b != "none" for b in picked) + (module != "none")
                        > max_bindings
                    ):
                        continue
                    if any(
                        b == "var_after"
                        and (i + 1 >= len(chain) or chain[i + 1] != "def")
                        for i, b in enumerate(picked)
                    ):
                        continue  # "below the nested def" needs a nested def
                    yield Config(
                        module, tuple(Frame(k, b) for k, b in zip(chain, picked)), use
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
    ]  # (frame, binding) of enclosing functions, nearest first
    members: Tuple[
        Tuple[int, str], ...
    ]  # (frame, binding) of enclosing type bodies, nearest first
    module: str

    @property
    def nearest_enclosing(self) -> Optional[Tuple[int, str]]:
        return self.enclosing[0] if self.enclosing else None

    @property
    def visible_enclosing(self) -> Optional[Tuple[int, str]]:
        """N5: a local is visible from its declaration, so one bound below the nested def is not."""
        for frame, binding in self.enclosing:
            if binding != "var_after":
                return frame, binding
        return None

    @property
    def outer(self) -> Tuple[str, Optional[int]]:
        """The nearest binding a bare `x` can see outside the own function: (kind, frame)."""
        seen = self.visible_enclosing
        if seen:
            return seen[1], seen[0]
        return self.module, None


def facts(c: Config) -> Facts:
    fn = next(
        (
            i
            for i in reversed(range(len(c.frames)))
            if SCOPE_KINDS[c.frames[i].kind]["function"]
        ),
        None,
    )
    own = c.frames[fn].binding if fn is not None else "none"
    enclosing, members = [], []
    limit = fn if fn is not None else len(c.frames)
    nested = False
    for i in reversed(range(limit)):
        frame = c.frames[i]
        if SCOPE_KINDS[frame.kind]["function"]:
            nested = True
        if frame.binding == "none":
            continue
        (members if SCOPE_KINDS[frame.kind]["closed"] else enclosing).append(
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
MEASURED = "no sentence; measured"

BARE = ("store", "aug", "walrus")
PLAIN = ("store", "aug")
DECLARATIONS = ("global", "nonlocal")
STAGES = {"today": ("always", "now"), "ruled": ("always", "pending")}


def in_function(c: Config, f: Facts) -> bool:
    return f.fn is not None and f.site not in ("module", "class")


def _claim(id, law, source, uses, guard, verdict, **more) -> Claim:
    return Claim(id, law, source, uses, lambda c, f: in_function(c, f) and guard(c, f), verdict, **more)


def _near(f: Facts) -> str:
    return f.nearest_enclosing[1] if f.nearest_enclosing else "none"


STAGE_2 = {"stage": "pending", "issue": "#1974"}
STAGE_1 = {"stage": "now", "issue": "#1974"}

CLAIMS: List[Claim] = [
    # ---- an undeclared store --------------------------------------------------------------
    _claim("same-function", "N6",
           f"{NR}: `=` (and every augmented, tuple, star and walrus store) assigns a binding of the same function",
           BARE, lambda c, f: f.own == "var", lambda c, f: run("own")),
    _claim("let-is-mutable", "#1974",
           f"{VD}: `let` introduces a fresh, mutable, block-scoped local",
           PLAIN, lambda c, f: f.own == "let", lambda c, f: run("own"), **STAGE_1),
    _claim("let-is-immutable", "R-QS",
           f"{NR}: SPY0225: a store or declaration over a `const` or a `let`; R-QS's record: the let binding is "
           "immutable and an attempt to rebind it is an error",
           BARE, lambda c, f: f.own == "let", lambda c, f: refuse("SPY0225"), **STAGE_2),
    _claim("parameter-is-let-like", "R-TB",
           "docs/process/rulings/rulings.yaml R-TB: the rule that parameters are `let`-like (B3)",
           BARE, lambda c, f: f.own == "param", lambda c, f: refuse("*"), **STAGE_2),
    _claim("parameter-store", "-", MEASURED,
           PLAIN, lambda c, f: f.own == "param", lambda c, f: run("own"), unwritten=True, **STAGE_1),
    _claim("walrus-let-or-parameter", "R-QS",
           f"{NR}: a walrus on a `let` or a parameter is an error",
           ("walrus",), lambda c, f: f.own in ("let", "param"), lambda c, f: refuse("*"), stage="pending", issue="#2425"),
    _claim("walrus-follows-store", "R-QS",
           f"{WO}: the walrus is an assignment, so it follows the rules of `=`",
           ("walrus",), lambda c, f: _as_store(c) is not None, lambda c, f: _as_store(c)),
    _claim("immutable-outer", "N6",
           f"{VS}: a `const` or a `let` binding is never written from another function (SPY0225)",
           BARE, lambda c, f: f.own == "none" and f.outer[0] in ("let", "const"), lambda c, f: refuse("SPY0225")),
    _claim("crossing", "N6",
           f"{NR}: a bare store that would cross a function boundary is refused (SPY0621), in every store form",
           BARE, lambda c, f: f.own == "none" and f.outer[0] in VARIABLES, lambda c, f: refuse("SPY0621")),
    _claim("not-a-variable", "N6",
           f"{NR}: SPY0622: a store to a name that is not a variable: a def, a type",
           BARE, lambda c, f: f.own == "none" and f.outer[0] in ("def", "class"), lambda c, f: refuse("SPY0622")),
    _claim("new-local", "#1974",
           f"{VD}: bare `x = e` on a name that is not yet bound declares it inside a function",
           ("store", "walrus"), lambda c, f: f.own == "none" and f.outer[0] == "none", lambda c, f: run("new")),
    _claim("augmented-reads-first", "-", MEASURED,
           ("aug",), lambda c, f: f.own == "none" and f.outer[0] == "none", lambda c, f: refuse("SPY0200"),
           unwritten=True),
    _claim("member-not-bare", "N1",
           f"{VS}: methods cannot read or write class-body names by bare name (SPY0606); every store form is refused",
           BARE + DECLARATIONS, lambda c, f: bool(f.members), lambda c, f: refuse("SPY0606")),
    Claim("lambda-cannot-declare", "N6",
          f"{NR}: a lambda cannot declare, so its crossing walrus is always SPY0621",
          ("walrus",), lambda c, f: f.fn_kind == "lambda" and f.outer[0] in VARIABLES, lambda c, f: refuse("SPY0621")),

    # ---- `global x` ------------------------------------------------------------------------
    _claim("global-writes-module", "N6",
           f"{NR}: to write a module binding from a function, declare `global x`",
           ("global",), lambda c, f: f.module == "var", lambda c, f: run("module")),
    _claim("global-names-a-variable", "R-RK",
           f"{VS}: `global x` must name a module variable or module property; it never creates one (SPY0623)",
           ("global",), lambda c, f: f.module != "var", lambda c, f: refuse("SPY0623")),
    _claim("global-over-constant", "N6",
           f"{VS}: a `const` is never written from another function: declaring it is refused (SPY0225)",
           ("global",), lambda c, f: f.module == "const", lambda c, f: refuse("SPY0225")),
    _claim("global-not-a-variable", "N6",
           f"{VS}: a store, declared or not, to a name that is not a variable is refused (SPY0622)",
           ("global",), lambda c, f: f.module in ("def", "class"), lambda c, f: refuse("SPY0622")),

    # ---- `nonlocal x` ----------------------------------------------------------------------
    _claim("nonlocal-writes-enclosing", "N6",
           f"{NR}: to write an enclosing function's local, declare `nonlocal x`",
           ("nonlocal",), lambda c, f: _near(f) == "var", lambda c, f: run("frame", f.nearest_enclosing[0])),
    _claim("nonlocal-over-parameter", "-", MEASURED,
           ("nonlocal",), lambda c, f: _near(f) == "param", lambda c, f: run("frame", f.nearest_enclosing[0]),
           unwritten=True, **STAGE_1),
    _claim("nonlocal-over-let-like-parameter", "R-TB",
           "docs/process/rulings/rulings.yaml R-TB: parameters are `let`-like (B3), and a `let` is never written "
           "from another function",
           ("nonlocal",), lambda c, f: _near(f) == "param", lambda c, f: refuse("SPY0225"), **STAGE_2),
    _claim("nonlocal-names-a-local", "N6",
           f"{VS}: `nonlocal x` names a local of an enclosing function; with no enclosing binding it is refused (SPY0623)",
           ("nonlocal",), lambda c, f: _near(f) == "none", lambda c, f: refuse("SPY0623")),
    _claim("nonlocal-not-nested", "N6",
           f"{NR}: SPY0623: `nonlocal` outside a nested function",
           ("nonlocal",), lambda c, f: not f.nested, lambda c, f: refuse("SPY0623")),
    _claim("nonlocal-bound-below", "R-SZ",
           f"{VS}: a binding made after the nested def stays refused, and where a nearer enclosing function binds "
           "`x` later the declaration is refused, never captured from the outer function (SPY0623)",
           ("nonlocal",), lambda c, f: _near(f) == "var_after", lambda c, f: refuse("SPY0623")),
    _claim("nonlocal-over-let", "N6",
           f"{VS}: a `let` binding is never written from another function: declaring it is refused (SPY0225)",
           ("nonlocal",), lambda c, f: _near(f) == "let", lambda c, f: refuse("SPY0225")),

    # ---- either declaration ---------------------------------------------------------------
    _claim("declaration-own-parameter", "N6",
           f"{NR}: SPY0623: a declaration that names the function's own parameter",
           DECLARATIONS, lambda c, f: f.own == "param", lambda c, f: refuse("SPY0623")),
    _claim("declaration-after-use", "R-KX",
           f"{VS}: a declaration must precede every use of the name in that function (SPY0623)",
           DECLARATIONS, lambda c, f: f.own in ("var", "let"), lambda c, f: refuse("SPY0623")),
    Claim("declaration-outside-function", "N6",
          f"{VS}: a declaration at module level or in a class body is refused (SPY0623)",
          DECLARATIONS, lambda c, f: f.site in ("module", "class"), lambda c, f: refuse("SPY0623")),
]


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


RUNS_OWN = ("same-function", "let-is-mutable", "parameter-store", "walrus-follows-store")
DECLARED = ("global-writes-module", "nonlocal-writes-enclosing", "nonlocal-over-parameter")
REFUSED_DECLARATION = ("declaration-after-use", "declaration-own-parameter")

RESOLUTIONS: List[Resolution] = [
    Resolution("member-not-bare", RUNS_OWN, "text",
               "N1: the innermost scope wins. A local of the method is not the member (variable_scoping.md's own "
               "example binds `let count` in a method of a class with a member `count`)."),
    Resolution("member-not-bare", DECLARED, "text",
               "R-RK: a declaration gives the name one meaning for the whole function, the module's or the "
               "enclosing function's binding. A member is not in the method's scope chain."),
    Resolution("new-local", ("member-not-bare",), "text",
               "variable_scoping.md: `count = ...` in a method of a class with a member `count` is SPY0606, "
               "never a new local."),
    Resolution("global-writes-module", REFUSED_DECLARATION, "text",
               "The declaration must precede every use of the name in the function, and never names its parameter."),
    Resolution("nonlocal-writes-enclosing", REFUSED_DECLARATION, "text", "As for `global`."),
    Resolution("nonlocal-over-parameter", REFUSED_DECLARATION, "text", "As for `global`."),
]


@dataclass
class Judgement:
    config: Config
    fired: List[Tuple[Claim, Verdict]]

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


_stage = ["today"]


def judge(c: Config, resolutions: Optional[List[Resolution]] = None, stage: Optional[str] = None) -> Judgement:
    """Apply every claim in force at `stage` ("today": what landed; "ruled": every ruling landed)."""
    _stage.append(stage or _stage[-1])
    try:
        f = facts(c)
        live = STAGES[_stage[-1]]
        fired = [(claim, claim.verdict(c, f)) for claim in CLAIMS
                 if claim.stage in live and c.use in claim.uses and claim.guard(c, f)]
    finally:
        _stage.pop()
    ids = {claim.id for claim, _ in fired}
    for r in RESOLUTIONS if resolutions is None else resolutions:
        if r.loser in ids and ids & set(r.winners):
            fired = [(claim, v) for claim, v in fired if claim.id != r.loser]
    return Judgement(c, fired)


def _as_store(c: Config) -> Optional[Verdict]:
    """What the same program does with `x = 1` in place of the walrus, where that is derived and runs."""
    j = judge(replace(c, use="store"))
    return j.verdicts[0] if j.status == "derived" and j.verdicts[0][0] == "run" else None
