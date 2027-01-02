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
#   ordered    its locals are visible from their declaration on, not throughout it (N5: "a local
#              is visible from its declaration to the end of its block"); a class body's members
#              are visible throughout it (N1), as a module's names are
#   late       a function made here reads an enclosing function's binding when it runs, not when
#              it is made: the capture is by reference ("as in a C# closure"); the value of a
#              frame that is not a function is never read later than it is made
#   hides      a binding that belongs to it is not visible after it ends (N5: "a local is visible
#              from its declaration to the end of its block"; variable_scoping.md: "all compound
#              statement bodies introduce a new scope"; a comprehension's target, as in python 3)
# --------------------------------------------------------------------------------------------
# fmt: off
SCOPE_KINDS: Dict[str, Dict[str, bool]] = {
    "def": {"function": True, "closed": False, "declares": True, "statements": True, "ordered": True, "late": True, "hides": True},
    "lambda": {"function": True, "closed": False, "declares": False, "statements": False, "ordered": True, "late": True, "hides": True},
    "comp": {"function": False, "closed": False, "declares": False, "statements": False, "ordered": True, "late": False, "hides": True},
    "block": {"function": False, "closed": False, "declares": True, "statements": True, "ordered": True, "late": False, "hides": True},
    "class": {"function": False, "closed": True, "declares": True, "statements": True, "ordered": False, "late": False, "hides": True},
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
# `let` at the module: assign-once and read bare like a `const` (the owner, 2026-12-11, "give const
# its usual meaning"). Last, so no existing key moves.
MODULE_BINDINGS = (NONE, "var", "const", "def", "class", "let")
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
STORE_USES = ("store", "aug", "walrus", "global", "nonlocal")
USES = STORE_USES + ("read",)

# The read's bound (piece 2, slices 1 and 3): a read in a function, of the function's own
# binding, an enclosing function's, a class body's (slice 3: from a method, nested in it or not) or
# the module's. A read in a class body's own positions runs at load (piece 3); a block is an `if`
# body only (the other forms are the regions' axis); the module binds no def or class (reading one
# prints an address python and Sharpy spell differently). `var_after` at the module is a module
# variable declared below the functions; in the read's own function, below the read. A class body's
# `static_after` / `const_after` is that member declared below the method (slice 5, the rule
# table's "class-member-below" extension; a field below is left out: the table places none).
READ_MODULE_BINDINGS = (NONE, "var", "var_after", "const", "let")
READ_FRAME_BINDINGS: Dict[str, Tuple[str, ...]] = {
    "class": (NONE, "field", "static", "const", "static_after", "const_after"),  # a method's read
    "def": (NONE, "var", "let", "param", "var_after"),
    "block": (NONE,),
    "lambda": (NONE,),
    "comp": (NONE,),
}
# A frame is `rebound` only where it binds a `var` (a store there runs at every stage) and makes a
# function that runs later: a nested def or a lambda. A block or a comprehension runs where it is.
REBINDS = ("var",)
READ_MAX_BINDINGS = (
    3  # one more than a store's: own, enclosing and module together is innermost-wins
)
RUNS_LATER = ("def", "lambda")


# --------------------------------------------------------------------------------------------
# Definitions: the properties of a binding. Claims read these and never a binding kind's name, so
# a sentence that treats one kind specially has to say which property it means. A value is a
# bool, or a dict with one value per stage (see STAGES) where a ruling that has not landed
# changes it.
#
#   variable    it holds a value a store can write (a def or a class name does not: SPY0622)
#   rebindable  a store after its declaration may write it (#1974: a `let` is immutable once the
#               ruling lands). A parameter stays reassignable at every stage: the owner's ruling of
#               2026-12-11, "keep params reassignable", which supersedes R-GV's B3 ("parameters
#               are `let`-like") and makes the 2026-12-09 "SPY0225 like a let" ruling moot
#   declarable  another function may write it after declaring it `global` / `nonlocal`, so a bare
#               store from there crosses a function boundary (SPY0621). False: "a `const` or a
#               `let` binding is never written from another function" (SPY0225)
#   fixed_code  the code a store over it is refused with once it cannot be rebound; "*" where no
#               sentence names one (a kind that is always rebindable is never refused for it)
#   bare        bound at module level, a function names it by bare name with no `global x`. True for
#               every kind at every stage: the owner's ruling of 2026-12-12 ("yes", no-global: module
#               variables are the outermost scope) withdraws ruling 2 of 2026-12-11, which made it
#               false for a module variable as ruled (the counter-variant `global-kept` restores
#               it). Read only for the module binding
#   module      the module may bind it. False for a `let` until #1974 B9 lands (statements.md: a
#               module-level `let` is refused, SPY0340); the owner's ruling of 2026-12-11 ("give
#               const its usual meaning") makes the module `let` the assign-once binding whose
#               initializer is not a compile-time constant. Read only for the module binding
#
# Limit: at `ruled` a module `let` and a module `const` agree in every property above. What tells
# them apart is the initializer (a compile-time constant or not), which no shape varies: every
# shape's module initializer is the literal MODULE_VALUE.
# --------------------------------------------------------------------------------------------
def _kind(variable, rebindable, declarable, fixed_code, bare=True) -> Dict[str, object]:
    return {
        "variable": variable,
        "rebindable": rebindable,
        "declarable": declarable,
        "fixed_code": fixed_code,
        "bare": bare,
    }


# fmt: off
BINDING_KINDS: Dict[str, Dict[str, object]] = {
    #                   variable rebindable      declarable code
    "var": _kind(True, True, True, "*"),  # bare at every stage: no-global (owner, 2026-12-12)
    "let": _kind(True, False, False, "SPY0225"),  # a function's own (FRAME_BINDINGS)
    "param": _kind(True, True, True, "*"),  # the owner, 2026-12-11: "keep params reassignable"
    "field": _kind(True, True, True, "*"),  # a class body's members
    "static": _kind(True, True, True, "*"),
    "const": _kind(True, False, False, "SPY0225"),  # a class body's or the module's
    # The module's `let` (MODULE_ROWS): a `const` in every property (the owner, 2026-12-11; #1974 B9)
    "module_let": _kind(True, False, False, "SPY0225"),
    "def": _kind(False, False, False, "SPY0622"),  # the module's
    "class": _kind(False, False, False, "SPY0622"),
}
# fmt: on

# --------------------------------------------------------------------------------------------
# Definitions: where a binding sits in its frame's statement list, against the use. A binding
# written `<kind>_after` in a shape is that kind, placed `below`. Claims read the property, never
# the order's name.
#
#   above      the binding precedes the use, or the nested scope that holds the use
#   below      it follows them: in the use's own function, the read comes first; in an enclosing
#              function, the nested def (or lambda, comprehension, block) is written first and
#              run after; at module level, the functions are written first
#
#   precedes   the binding is written before the use. Whether the use sees it is a definition
#              (Facts.visible_at): in an ordered scope (SCOPE_KINDS.ordered) only if it precedes
#              (N5: a local is visible from its declaration), in any other throughout (N1)
# --------------------------------------------------------------------------------------------
AFTER = "_after"
# fmt: off
ORDERS: Dict[str, Dict[str, bool]] = {
    "above": {"precedes": True},
    "below": {"precedes": False},
}
# fmt: on


# How a shape spells a placement: the order with no suffix is the first row of ORDERS.
ORDER_SUFFIXES: Dict[str, str] = {"below": AFTER}


def split(binding: str) -> Tuple[str, str]:
    """(kind, order) of a binding as a shape writes it: `var_after` is a `var` placed below."""
    for order, suffix in ORDER_SUFFIXES.items():
        if binding.endswith(suffix):
            return binding[: -len(suffix)], order
    return binding, next(iter(ORDERS))


# A module binding whose row is not its own name: a shape writes `let` at the module (the keyword),
# and the module's `let` is another row than a function's.
MODULE_ROWS: Dict[str, str] = {"let": "module_let"}

# Cells of BINDING_KINDS no sentence states: the compiler was measured to behave so. Each is a
# sentence to write.
UNWRITTEN: Dict[Tuple[str, str, str], str] = {
    ("param", "rebindable", "today"): (
        "a store to the function's own parameter runs, and so does `nonlocal` over an enclosing "
        "function's plain parameter; the text speaks only of `ref`, `out` and `in`. The owner's "
        "ruling of 2026-12-11 keeps it at `ruled` too; no spec sentence states it yet"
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


# --------------------------------------------------------------------------------------------
# Definitions: a region. A construct written in a function's statement list before the read (or
# before the nested scope that holds it) binds `x` inside it: a declaration in a block body of
# each form, a construct's target, a comprehension's target or walrus. Whether the read after it
# sees that binding is a definition (Facts.region_seen), not a claim.
#
#   holder   the scope kind the binding belongs to (SCOPE_KINDS.hides decides whether it is seen
#            after the construct); "" is the function itself: a walrus has no scope of its own
#            (R-QS)
#   certain  every run of the construct to its end binds `x`, so a read after it has a value
#   target   it is a binder's own target (`for x`, `except ... as x`, `with ... as x`, a `case x`
#            capture, a comprehension's `for x`): a declaring position (design B, owner, 2026-12-13:
#            always a fresh binding that shadows, never a write)
#   unbinds  the construct removes the binding when it ends (python's `except ... as x`)
#   python_local  python makes the name a local of the whole function: every binder but a
#            comprehension's target (variable_scoping.md's interim refusal rests on it)
#   rebindable  a store to `x` in the construct's body writes the binding. Measured by hand,
#            no shape stores there: a `for`, `except` or `case` target and a block's declaration
#            are rebound today; a `with` target crashes (SPY0908, C#'s CS1656 on a `using`
#            variable), python rebinds it; a comprehension's target is rebound (python: a SyntaxError);
#            a comprehension walrus's name is rebound today and a `let` under R-QS. Ruled: every binder
#            target is var-like (owner, 2026-12-11 and 2026-12-13); a comprehension walrus's name, spelled `(let x := e)` as ruled, is a `let`.
#   fixed_code  the code a store to `x` in the construct's body is refused with where it is not
#            rebindable (BINDING_KINDS' column of the same name); "*" where none is named. Measured
#            today: a `with` target crashes the compiler (SPY0908: C#'s CS1656 on a `using`
#            variable; #2858, an IDisposable manager only). A walrus's `(let x := e)` is a `let` (SPY0225, #1974)
#   slot     the Layer S slot that binds (an `as` name and a walrus target are a string field of
#            their node, so the slot is the node's body or value); read by a test, never a claim
# --------------------------------------------------------------------------------------------
def _region(
    slot, holder, certain, target=False, unbinds=False, python_local=True, rebindable=True, fixed_code="*"
) -> Dict[str, object]:
    return {
        "holder": holder,
        "certain": certain,
        "target": target,
        "unbinds": unbinds,
        "python_local": python_local,
        "rebindable": rebindable,
        "fixed_code": fixed_code,
        "slot": slot,
    }


# fmt: off
REGIONS: Dict[str, Dict[str, object]] = {
    # a declaration `x: int = v` in a block body of each form (the block-scoping-* rows)
    **{form: _region(slot, "block", form in ("finally", "with")) for form, slot in BLOCK_FORMS.items()},
    # a construct's own binder
    "for-target": _region("ForStatement.Target", "block", False, target=True),
    "except-as": _region("ExceptHandler.Body", "block", False, target=True, unbinds=True),
    "with-as": _region("WithItem.Target", "block", True, target=True, rebindable={"today": False, "ruled": True},
                       fixed_code="SPY0908"),
    "match-capture": _region("BindingPattern.Name", "block", True, target=True),
    # reassignable, like every binder: a walrus onto it writes the fresh target (owner,
    # 2026-12-13, "i agree to all": B's one exception dropped, superseding 2026-12-12's "keep the
    # exception, comprehension target stays a compile error"); landed with plan-892fe0. Python's is a
    # SyntaxError; C# runs the twin (a lambda parameter is assignable). The code is the variant's that
    # keeps the exception (`comp-target-exception-kept`)
    "comp-target": _region("ForClause.Target", "comp", False, target=True, python_local=False, fixed_code="SPY0704"),
    "comp-walrus": _region("WalrusExpression.Value", "", False, rebindable={"today": True, "ruled": False},
                           fixed_code="SPY0225"),
    # A walrus in a statement's header, or in a plain statement (open item 21, 2026-12-13). Today a bare
    # walrus on a new name binds a local of the whole function (R-QS row 1); as ruled it is spelled
    # `(let x := e)` (a bare walrus never declares, design B), whose name lives in its construct (owner,
    # 2026-12-13, "i agree to all"): the block of the construct, or the enclosing block for a plain
    # statement ("yes enclosing block"). Where the use sees it, and whether it has a value there, is
    # WALRUS_SITES's; `certain` is the after-the-statement cell. `-var` is spelled `(var x := e)`.
    **{name: _region("WalrusExpression.Value", {"today": "", "ruled": "block"}, certain,
                     rebindable={"today": True, "ruled": False}, fixed_code="SPY0225")
       for name, certain in (("if-walrus", True), ("elif-walrus", False), ("and-walrus", False),
                             ("or-walrus", False), ("while-walrus", True))},
    "stmt-walrus": _region("WalrusExpression.Value", {"today": "", "ruled": "block"}, True,
                           rebindable={"today": True, "ruled": False}, fixed_code="SPY0225"),
    "stmt-walrus-var": _region("WalrusExpression.Value", {"today": "", "ruled": "block"}, True),
    # The other headers (#1974 step 5): a loop's iterable and a scrutinee, whose bare walrus is the function's today; a
    # `with` item, a `case` guard and an `except` filter, where the bare walrus is the construct's already
    **{name: _region("WalrusExpression.Value", {"today": "", "ruled": "block"}, True,
                     rebindable={"today": True, "ruled": False}, fixed_code="SPY0225")
       for name in ("for-walrus", "match-walrus", "match-expression-walrus")},
    **{name: _region("WalrusExpression.Value", "block", False,
                     rebindable={"today": True, "ruled": False}, fixed_code="SPY0225")
       for name in ("with-walrus", "guard-walrus", "except-walrus", "match-expression-guard-walrus")},
    # an expression that is the home of the names made in it: read in it only ("own")
    **{name: _region("WalrusExpression.Value", holder, False, python_local=holder == "comp",
                     rebindable={"today": True, "ruled": False}, fixed_code="SPY0225")
       for name, holder in (("list-walrus", "comp"), ("set-walrus", "comp"), ("dict-walrus", "comp"),
                            ("dict-spread-walrus", "comp"), ("generator-walrus", "comp"), ("lambda-walrus", "lambda"))},
}
# Where a use sits against a walrus-header region (Frame.at), and whether the name is definitely assigned
# there (DefiniteAssignmentAnalysis, SPY0600; the same at both stages). "after" is after the statement, where
# its holder decides whether the name is seen (today the function's, R-QS row 1; as ruled the construct's
# block); "next" is the statement after a plain statement, in the same block; "earlier" an arm above an
# `elif` test, which never sees it (today the declaration is below; as ruled an `elif`'s name runs from
# its own test down, C#'s `else if`), and "later" an arm below a `case` guard, whose name is its own arm's;
# "own" is the value of the expression that holds the walrus. The other arms of the construct see it at both stages.
WALRUS_SITES: Dict[Tuple[str, str], bool] = {
    ("if-walrus", "body"): True, ("if-walrus", "else"): True, ("if-walrus", "after"): True,
    ("elif-walrus", "earlier"): False, ("elif-walrus", "body"): True, ("elif-walrus", "else"): True,
    ("elif-walrus", "after"): False,
    ("and-walrus", "body"): True, ("and-walrus", "else"): False, ("and-walrus", "after"): False,
    ("or-walrus", "body"): False, ("or-walrus", "else"): True, ("or-walrus", "after"): False,
    ("while-walrus", "body"): True, ("while-walrus", "after"): True,
    ("stmt-walrus", "next"): True, ("stmt-walrus-var", "next"): True,
    ("while-walrus", "else"): True,
    ("for-walrus", "body"): True, ("for-walrus", "else"): True, ("for-walrus", "after"): True,
    ("with-walrus", "body"): True, ("with-walrus", "after"): False,
    ("match-walrus", "body"): True, ("match-walrus", "after"): True,
    ("guard-walrus", "body"): True, ("guard-walrus", "later"): False, ("guard-walrus", "after"): False,
    ("except-walrus", "body"): True, ("except-walrus", "after"): False,
    ("match-expression-walrus", "own"): True, ("match-expression-walrus", "after"): True,
    ("match-expression-guard-walrus", "own"): True, ("match-expression-guard-walrus", "after"): False,
    ("list-walrus", "own"): True, ("set-walrus", "own"): True, ("dict-walrus", "own"): True,
    ("dict-spread-walrus", "own"): True, ("generator-walrus", "own"): True, ("lambda-walrus", "own"): True,
}  # fmt: skip
WALRUS_HEADERS = tuple(dict.fromkeys(r for r, _ in WALRUS_SITES))
# A binder's body (open item 21): the use is a store in the construct's body, to its own target.
BINDER_BODY = "body"
# fmt: on


def value_at(value: object, stage: str) -> object:
    """A table value at a stage: a dict holds one per stage, anything else holds at every stage."""
    return value[stage] if isinstance(value, dict) else value


@dataclass(frozen=True)
class Frame:
    kind: str
    binding: str = NONE
    form: str = ""  # a block's form (BLOCK_FORMS); "" and "if" are the `if` body
    rebound: bool = False  # it stores `x` again after making the function nested in it, before running it
    region: str = ""  # a construct (REGIONS) before the use, or before the nested scope, binds `x`
    declared: str = ""  # "global" / "nonlocal": its body opens with that declaration of `x`
    inner: str = ""  # a binder of `x` (BINDERS) written inside the region's construct (slice 7)
    at: str = ""  # where the use sits against the region's construct (REGION_SITES): "" after it


@dataclass(frozen=True)
class Config:
    module: str
    frames: Tuple[Frame, ...]
    use: str

    def key(self) -> str:
        """The shape's name: its use, its module binding and its frames. Kept once computed (a frozen
        instance never changes; the judgements, the cache and the page look shapes up by it millions
        of times)."""
        cached = self.__dict__.get("_key")
        if cached is not None:
            return cached
        chain = "/".join(
            f.kind
            + (f"[{f.form}]" if f.form not in ("", "if") else "")
            + (f"<{f.region}" + (f"({f.inner})" if f.inner else "") + (f"~{f.at}" if f.at else "") + ">"
               if f.region else "")
            + (f":{f.binding}" if f.binding != NONE else "")
            + (f"+{f.declared}" if f.declared else "")
            + ("+rebound" if f.rebound else "")
            for f in self.frames
        )
        key = f"{self.use} @ module:{self.module}/{chain}"
        object.__setattr__(self, "_key", key)
        return key


def _chains(parent: str, depth: int) -> Iterator[Tuple[str, ...]]:
    yield ()
    if depth == 0:
        return
    for kind in FRAME_GRAMMAR[parent]:
        for rest in _chains(kind, depth - 1):
            yield (kind,) + rest


def configs(max_frames: int = 3, max_bindings: int = 2) -> Iterator[Config]:
    """Every shape the frame grammar allows, up to the bounds: the stores (piece 1), then the reads."""
    yield from _store_configs(max_frames, max_bindings)
    yield from read_configs(max_frames)
    yield from region_configs()
    yield from declared_read_configs(max_frames)
    yield from nested_binder_configs()
    yield from global_binder_configs()
    yield from global_workaround_configs(max_frames)
    yield from declared_write_configs()
    yield from reach_configs()


def _store_configs(max_frames: int, max_bindings: int) -> Iterator[Config]:
    chains = _chains
    for chain in chains("module", max_frames):
        for use in STORE_USES:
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


def read_configs(
    max_frames: int = 3, max_bindings: int = READ_MAX_BINDINGS
) -> Iterator[Config]:
    """The reads, under the bound stated at READ_MODULE_BINDINGS."""
    for chain in _chains("module", max_frames):
        if not chain or any(k not in READ_FRAME_BINDINGS for k in chain):
            continue
        if not any(SCOPE_KINDS[k]["function"] for k in chain):
            continue  # no function holds the read: it runs at load (piece 3)
        choices = [READ_FRAME_BINDINGS[k] for k in chain]
        for module in READ_MODULE_BINDINGS:
            for picked in itertools.product(*choices):
                if sum(b != NONE for b in picked) + (module != NONE) > max_bindings:
                    continue
                can = [
                    i
                    for i, b in enumerate(picked)
                    if b in REBINDS
                    and i + 1 < len(chain)
                    and chain[i + 1] in RUNS_LATER
                ]
                for rebound in itertools.product((False, True), repeat=len(can)):
                    again = {i for i, r in zip(can, rebound) if r}
                    frames = tuple(
                        Frame(k, b, "if" if k == "block" else "", i in again)
                        for i, (k, b) in enumerate(zip(chain, picked))
                    )
                    yield Config(module, frames, "read")


# The regions' bound (piece 2, slice 2): the region is written in the first function, and the
# read follows it there (to the rest of the function), or in a def or a lambda made after it (to
# nested functions). The function binds `x` above the region or not; the module as for reads.
REGION_CHAINS = (("def",), ("def", "def"), ("def", "lambda"))
REGION_OWN = (NONE, "var")
REGION_MODULE = (NONE, "var", "var_after")


def region_configs() -> Iterator[Config]:
    for chain in REGION_CHAINS:
        for region in REGIONS:
            if region in WALRUS_HEADERS:
                continue  # open item 21's (reach_configs), with the use's site
            for module in REGION_MODULE:
                for own in REGION_OWN:
                    if REGIONS[region]["holder"] == "" and (own, module) != (
                        NONE,
                        NONE,
                    ):
                        continue  # a walrus over a visible binding is piece 1's store, not a region
                    first = Frame(chain[0], own, region=region)
                    rest = tuple(Frame(k) for k in chain[1:])
                    yield Config(module, (first,) + rest, "read")


# The declared reads' bound (piece 2, slice 6): a read of the reads' bound, with `global x` or
# `nonlocal x` opening the body of a def on its path (its own function, or one enclosing it). Only
# the bindings the declaration is about are kept: the module's, and for `nonlocal` the def that
# directly encloses the declaring one; every other frame binds nothing and none is rebound.
DECLARATION_FRAMES = ("def",)


def declared_read_configs(max_frames: int = 3) -> Iterator[Config]:
    for c in read_configs(max_frames):
        if any(fr.rebound for fr in c.frames):
            continue
        fn = max(i for i, fr in enumerate(c.frames) if SCOPE_KINDS[fr.kind]["function"])
        for j, fr in enumerate(c.frames[: fn + 1]):
            if fr.kind not in DECLARATION_FRAMES:
                continue
            for declared in DECLARATIONS:
                target = {j - 1} if declared == "nonlocal" and j > 0 and c.frames[j - 1].kind == "def" else set()
                if any(b.binding != NONE and i not in target for i, b in enumerate(c.frames)):
                    continue
                frames = c.frames[:j] + (replace(fr, declared=declared),) + c.frames[j + 1 :]
                yield Config(c.module, frames, "read")


# The nested binders' bound (piece 2, slice 7): a binder of `x` written inside another binder's
# construct, both reusing the one name, in a def's body before the read; the def may bind `x`
# above them and the module may bind it. A comprehension holds no statement, so a comprehension's
# target holds only another comprehension (in its element).
BINDERS = ("for-target", "except-as", "with-as", "match-capture", "comp-target")
# The binders that wrote a visible variable under the binders-write ruling (owner, 2026-12-12, superseded
# 2026-12-13 by design B: the counter-variant `binders-write`); a comprehension's target was not among
# them. The table says which: a comprehension's target is the one binder Python does not bind in the
# function.
STATEMENT_BINDERS = tuple(b for b in BINDERS if REGIONS[b]["python_local"])
# The bed's variables are `int`; these binders bind an exception and a file, so writing one into the
# variable is the assignment's type error (measured: `x: int = 20` then `x = ValueError("v")`, or
# `x = open("/dev/null")`, is SPY0220).
TYPE_MISMATCH_BINDERS = ("except-as", "with-as")


def nested_binder_configs() -> Iterator[Config]:
    for outer in BINDERS:
        for inner in BINDERS:
            if outer == "comp-target" and inner != "comp-target":
                continue
            for module in (NONE, "var"):
                for own in REGION_OWN:
                    yield Config(module, (Frame("def", own, region=outer, inner=inner),), "read")


# The declared binders' bound (ruling 2 of 2026-12-11, superseded 2026-12-12): a def that declares
# `global x` over a module variable, then a binder of `x`, then the read. Ruling 2 counted the binder
# only under the declaration; design B (2026-12-13) makes the binder a fresh binding either way, and
# under the declaration R-MI refuses it.
def global_binder_configs() -> Iterator[Config]:
    for binder in BINDERS:
        yield Config("var", (Frame("def", NONE, region=binder, declared="global"),), "read")


# The declared writes' bound (ruling 2's open question, moot since 2026-12-12): a def nested in one that declares `global x`
# over a module variable writes `x`: bare, augmented, under its own `global x`, or under `nonlocal x`.
def declared_write_configs() -> Iterator[Config]:
    for use in ("store", "aug", "global", "nonlocal"):
        yield Config("var", (Frame("def", NONE, declared="global"), Frame("def")), use)


# The workarounds' bound (ruling 2, superseded 2026-12-12; kept for the superseded card): each read of a
# module variable whose functions bind nothing (a read in a def, a method, a nested def, lambda or
# comprehension, or after a region), with `global x` added to the innermost def at or around the read
# (also where a def enclosing it declares already: each def declares its own): the program ruling 2
# asked for, measured today.
def global_workaround_configs(max_frames: int = 3) -> Iterator[Config]:
    seen = {c.key() for c in itertools.chain(declared_read_configs(max_frames), global_binder_configs())}
    for c in itertools.chain(read_configs(max_frames), region_configs(), declared_read_configs(max_frames)):
        if c.module not in ("var", "var_after"):
            continue
        if any((f.binding != NONE and not SCOPE_KINDS[f.kind]["closed"]) or f.declared == "nonlocal" or f.rebound
               or f.inner for f in c.frames):
            continue  # a class member may stay: the method's `global x` does not name it
        fn = max(i for i, f in enumerate(c.frames) if SCOPE_KINDS[f.kind]["function"])
        j = max(i for i in range(fn + 1) if c.frames[i].kind in DECLARATION_FRAMES)
        if c.frames[j].declared:
            continue  # it declares already
        frames = c.frames[:j] + (replace(c.frames[j], declared="global"),) + c.frames[j + 1 :]
        w = Config(c.module, frames, "read")
        if w.key() not in seen:
            yield w


# Open item 21 (2026-12-13): the rulings the bed stated but no shape exercised, appended so that no key
# before them changes. (1) A binder in a def nested in one that binds the name (or nothing, the control),
# the read after it in the nested def; a binder over its own function's `let`, and over a module `const`
# or `let`. Left out: a binder in a lambda or a comprehension (an expression holds only a comprehension's
# target, slice 7's nested binder). (2) A store to a binder's own target in its body, the function binding
# the name above it or not: `x = e` in each statement binder, a walrus in a `for`, a `case` and a
# comprehension (whose element it is); the exception and file binders store a value of their type. (3) A
# walrus header's name read at each site of WALRUS_SITES, and stored again in the body of an `if` and a
# `while`, after them, and after a plain statement (`(let x := e)` and `(var x := e)` as ruled). Each
# function binds nothing else, and the module nothing: under a visible binding of the name today's bare
# walrus is a store (piece 1's: SPY0621 over a module variable, measured), which the codemod keeps bare,
# so a keyword walrus over an outer name (what the `elif` start decides) is spelled by no program today.
REACH_STORES = (("if-walrus", "body"), ("if-walrus", "after"), ("while-walrus", "body"), ("while-walrus", "after"),
                ("stmt-walrus", "next"), ("stmt-walrus-var", "next"))


def reach_configs() -> Iterator[Config]:
    for binder in BINDERS:
        for outer in (NONE, "var"):
            for module in (NONE, "var"):
                yield Config(module, (Frame("def", outer), Frame("def", NONE, region=binder)), "read")
    for binder in BINDERS:
        yield Config(NONE, (Frame("def", "let", region=binder),), "read")
        for module in ("const", "let"):
            yield Config(module, (Frame("def", NONE, region=binder),), "read")
    for binder in BINDERS:
        for own in (NONE, "var"):
            uses = () if binder == "comp-target" else ("store",)
            uses += ("walrus",) if binder in ("for-target", "match-capture", "comp-target") else ()
            for use in uses:
                yield Config(NONE, (Frame("def", own, region=binder, at=BINDER_BODY),), use)
    for region, at in WALRUS_SITES:
        yield Config(NONE, (Frame("def", region=region, at=at),), "read")
    for region, at in REACH_STORES:
        yield Config(NONE, (Frame("def", region=region, at=at),), "store")


# --------------------------------------------------------------------------------------------
# Facts: derived from a config by the definitions alone.
# --------------------------------------------------------------------------------------------
@dataclass(frozen=True)
class Facts:
    site: str  # the kind of the innermost frame ("module" with none)
    fn: Optional[int]  # index of the use's own function frame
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
    frames: Tuple["Frame", ...] = field(default=(), compare=False, repr=False)

    def bound(self, kind: str) -> bool:
        """Something binds `x` there."""
        return kind != NONE

    def has(self, binding: str, prop: str) -> object:
        """A property of a binding at this stage: of its kind (BINDING_KINDS), or of where it is
        placed (ORDERS). An absent binding has none."""
        if not self.bound(binding):
            return False
        kind, order = split(binding)
        if prop in self.model.orders[order]:
            return self.model.orders[order][prop]
        return value_at(self.model.bindings[kind][prop], self.stage)

    def visible_at(self, i: int) -> bool:
        """N5 and N1: frame i's binding is seen from the use nested in it (or written in it)."""
        frame = self.frames[i]
        return bool(
            self.has(frame.binding, "precedes")
            or not self.model.scopes[frame.kind]["ordered"]
        )

    def writable_by_declaration(self, kind: str) -> bool:
        """A `global x` / `nonlocal x` that resolves to this binding writes it."""
        return bool(
            self.has(kind, "variable")
            and self.has(kind, "declarable")
            and self.has(kind, "rebindable")
        )

    @property
    def nearest_enclosing(self) -> Optional[Tuple[int, str]]:
        return self.enclosing[0] if self.enclosing else None

    @property
    def near(self) -> str:
        """What the nearest enclosing open frame binds `x` as (what `nonlocal x` names)."""
        return self.enclosing[0][1] if self.enclosing else NONE

    @property
    def near_visible(self) -> bool:
        """The nearest enclosing open frame's binding is seen from the nested function."""
        return bool(self.enclosing) and self.visible_at(self.enclosing[0][0])

    def declared_visible(self, use: str) -> bool:
        """The binding a declaration names is seen from the function: the module's always (N1),
        the nearest enclosing function's where it precedes the nested def (N5)."""
        return use == "global" or self.near_visible

    @property
    def visible_enclosing(self) -> Optional[Tuple[int, str]]:
        """N5: a local is visible from its declaration, so one bound below the nested def is not."""
        for frame, binding in self.enclosing:
            if self.visible_at(frame) or self.region_visible == frame:
                return frame, binding
        return None

    @property
    def module_seen(self) -> bool:
        """A bare `x` in the use's function can name the module's binding: its kind is `bare` (every
        kind, at every stage, since no-global of 2026-12-12), or a `global x` in this function or one
        enclosing it names it (the declaration makes `x` a name of the declaring function's scope, and
        a nested def, lambda or comprehension reads it as it reads any name of an open enclosing scope;
        the counter-variant `global-kept` restores ruling 2, where only the declaration does).
        No special case: `declaring` is R-RK's nearest declaration, and FRAME_GRAMMAR puts no closed
        frame between a def and a function nested in it."""
        if not self.bound(self.module):
            return False
        if self.has(self.module, "bare"):
            return True
        return self.global_declared

    @property
    def writes_module(self) -> bool:
        """No-global (owner, 2026-12-12), with Stage 2: a bare store in a function that binds nothing of
        `x`, whose nearest visible binding is the module's variable, with no enclosing function binding
        `x` (seen or not: a store past a later enclosing binding stays refused, R-KX's nested half) and
        no `global x` (that is `write_through`'s own case, ruling B, now subsumed)."""
        if self.fn is None or self.bound(self.own) or self.global_declared:
            return False
        kind, frame = self.outer
        if frame is not None or not self.bound(kind) or any(self.bound(k) for _, k in self.enclosing):
            return False
        return self.writable_by_declaration(kind)

    @property
    def binder_reuses_module(self) -> bool:
        """A binder's target names `x` while the module binds a variable `x` (owner, 2026-12-12 morning: a
        bare binder may not reuse a visible module variable; "maybe compile error"; superseded)."""
        return any(self.region(i, "target") for i in self.regions) and bool(
            self.bound(self.module) and self.has(self.module, "variable")
        )

    @property
    def comp_binder(self) -> bool:
        """A comprehension's target is among the use's binders (outer or nested)."""
        rows = self.model.regions
        return any(
            not value_at(rows[name]["python_local"], self.stage)
            for i in self.regions
            for name in (self.frames[i].region, self.frames[i].inner)
            if name and value_at(rows[name]["target"], self.stage)
        )

    @property
    def binder_under_declaration(self) -> bool:
        """A binder is in or inside a function that declares `x` (R-MI's case)."""
        return self.declaring is not None and any(i >= self.declaring for i in self.regions)

    def region_writes(self, i: int) -> Optional[Tuple[object, str]]:
        """What a store at frame i's region would write: (the nearest visible binding there, a frame index
        or "module"; its kind), or None where nothing visible binds `x`. A function frame at or around
        it bound above it, else the module's."""
        for k in range(i, -1, -1):
            fr = self.frames[k]
            if self.model.scopes[fr.kind]["function"] and self.bound(fr.binding) and self.visible_at(k):
                return k, fr.binding
            if self.model.scopes[fr.kind]["closed"]:
                break
        if self.bound(self.module):
            return "module", self.module
        return None

    def binder_written(self, comprehensions: bool = False) -> Optional[Tuple[object, str]]:
        """The binders-write reading (owner, 2026-12-12; superseded 2026-12-13, the counter-variants
        `binders-write` and `keyword-only`): what the first bare binder on the use's path would write
        (`region_writes`), or None where it would declare. A comprehension's target counts only with
        `comprehensions`."""
        for i in self.regions:
            if self.region(i, "target") and (comprehensions or self.region(i, "python_local")):
                return self.region_writes(i)
        return None

    @property
    def walrus_declares(self) -> bool:
        """A region with no scope of its own (a comprehension's walrus: R-QS gives it to the function)
        binds `x` where nothing visible binds it: the walrus would make a new name."""
        return any(not self.region(i, "holder") and self.region_writes(i) is None and self.frames[i].region
                   not in WALRUS_HEADERS for i in self.regions)  # a walrus header is `(let x := e)` as ruled

    @property
    def outer(self) -> Tuple[str, Optional[int]]:
        """The nearest binding a bare `x` can see outside the own function: (kind, frame)."""
        seen = self.visible_enclosing
        if seen:
            return seen[1], seen[0]
        return (self.module if self.module_seen else NONE), None

    @property
    def write_through(self) -> Optional[Tuple[object, ...]]:
        """What a bare store writes once rulings A and B of 2026-12-11 land (Stage 2, #1974): with
        no binding of its own function, the nearest binding it sees outside, with no marker. That
        is an enclosing function's variable (A: `nonlocal` is retired) or the module's variable a
        def around it declared `global` (B), never one past a nearer binding it does not see (a
        binding made below the nested def, as nonlocal-bound-below and R-KX's nested half refuse),
        and never one another function may not write (a `let`, a `const`). None: no such binding.
        """
        if self.fn is None or self.bound(self.own):
            return None
        kind, frame = self.outer
        passed = [k for j, k in self.enclosing if (frame is None or j > frame) and self.bound(k)]
        if passed or not self.writable_by_declaration(kind):
            return None
        if frame is None:
            return ("module",) if self.global_declared else None
        return ("frame", frame)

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

    # ---- what a read sees ---------------------------------------------------------------------
    @property
    def own_visible(self) -> bool:
        """The own function binds `x`, and the read sees that binding (or a region's of its own)."""
        if self.fn is not None and self.region_visible == self.fn:
            return True
        return self.fn is not None and self.bound(self.own) and self.visible_at(self.fn)

    @property
    def own_below(self) -> bool:
        """The own function binds `x`, and the read does not see it (it comes first)."""
        return (
            self.fn is not None
            and self.bound(self.own)
            and not self.visible_at(self.fn)
        )

    @property
    def outer_visible(self) -> bool:
        """A binding outside the own function is seen: an enclosing function's, or the module's."""
        return self.visible_enclosing is not None or self.module_seen

    @property
    def sees_nothing(self) -> bool:
        return not self.own_visible and not self.outer_visible and not self.walrus_unassigned

    @property
    def path_binds_later(self) -> bool:
        """The own function, or a function enclosing it, binds `x` where the use does not see it:
        below the use (or the nested function that holds it), or in a region that hides it."""
        scoped = ([(self.fn, self.own)] if self.fn is not None else []) + list(
            self.enclosing
        )
        later = any(self.bound(b) and not self.has(b, "precedes") for _, b in scoped)
        return later or any(
            self.region(i, "python_local") and not self.region_seen(i)
            for i in self.regions
        )

    # ---- regions ----------------------------------------------------------------------------------
    def region(self, i: int, prop: str) -> object:
        return value_at(self.model.regions[self.frames[i].region][prop], self.stage)

    def region_seen(self, i: int) -> bool:
        """Frame i's region binding is visible after its construct (R-QS: a walrus belongs to the
        function; N5: a block's or a comprehension's binding ends with it)."""
        at = self.frames[i].at
        # an arm above an `elif` test: the name is below it (today) or not yet in scope; an arm below a guard's
        if at in ("earlier", "later"):
            return False
        if at and at != "after":  # an arm of the construct, a binder's body, the statement after a plain one
            return True
        holder = self.region(i, "holder")
        hidden = bool(holder) and self.model.scopes[holder]["hides"]
        return not hidden and not self.region(i, "unbinds")

    def region_certain(self, i: int) -> bool:
        """Frame i's region binding has a value where the use sees it: `certain` after the construct, or
        WALRUS_SITES's cell at a walrus header's site (DefiniteAssignmentAnalysis)."""
        fr = self.frames[i]
        if fr.region in WALRUS_HEADERS:
            return WALRUS_SITES[(fr.region, fr.at)]
        return True if fr.at else bool(self.region(i, "certain"))

    @property
    def walrus_unassigned(self) -> bool:
        """A walrus header's name is in scope at the use and may have no value there (SPY0600)."""
        return any(self.frames[i].region in WALRUS_HEADERS and self.region_seen(i) and not self.region_certain(i)
                   for i in self.regions)

    @property
    def walrus_name_seen(self) -> Optional[int]:
        """The frame whose walrus header's name the use sees (in scope at the use), if any."""
        return next((i for i in self.regions if self.frames[i].region in WALRUS_HEADERS and self.region_seen(i)),
                    None)

    @property
    def body_binder(self) -> Optional[int]:
        """The frame whose binder holds the use in its body, storing to its own target (open item 21)."""
        return next((i for i in self.regions if self.frames[i].at == BINDER_BODY and self.region(i, "target")), None)

    @property
    def regions(self) -> Tuple[int, ...]:
        """The frames on the use's path (its own function and those enclosing it) with a region."""
        return tuple(i for i in range(len(self.frames)) if self.frames[i].region)

    @property
    def region_visible(self) -> Optional[int]:
        """The nearest frame whose region binding the read sees, and which has a value there."""
        for i in reversed(self.regions):
            if self.region_seen(i) and self.region_certain(i):
                return i
        return None

    @property
    def region_unready(self) -> bool:
        """A region binding is seen after its construct, and the construct may not have bound it."""
        return any(
            self.region_seen(i) and not self.region_certain(i) and self.frames[i].region not in WALRUS_HEADERS
            for i in self.regions
        )

    @property
    def binder_reuses_local(self) -> bool:
        """The binders ruling (owner, 2026-12-11), point 2: a bare binder target reuses a name
        visible there as a local: a variable or parameter of the binder's function, bound above it,
        or of a function enclosing it, or another binder's target in scope at that point (the
        nested binder, ruled the same day). The module's names and class members do not count; a
        module variable the function declared `global x` is R-MI's (`binds_under_declaration`)."""
        for i in self.regions:
            if not self.region(i, "target"):
                continue
            if self.frames[i].inner:
                return True  # the inner binder reuses the outer one's target
            if any(
                self.model.scopes[self.frames[k].kind]["function"]
                and self.bound(self.frames[k].binding)
                and self.has(self.frames[k].binding, "variable")
                and self.visible_at(k)
                for k in range(i + 1)
            ):
                return True
        return False

    @property
    def interim_below(self) -> bool:
        """The interim refusal's condition (variable_scoping.md, until N5): the function, or one
        enclosing it, binds `x` where the read does not see it, nothing nearer is seen, and the
        module's variable is declared below the function. Measured: a read under `global x` meets it
        too (the refusal comes first, SPY0200), so `declaration-reads` gives way to it there."""
        return bool(
            self.path_binds_later and not self.own_visible and self.visible_enclosing is None
            and self.bound(self.module) and not self.has(self.module, "precedes")
        )

    @property
    def global_declared(self) -> bool:
        return self.declaring is not None and self.frames[self.declaring].declared == "global"

    @property
    def binds_under_declaration(self) -> bool:
        """A binder's target, or a block's annotated declaration, names `x` in a function that
        declares `global x` / `nonlocal x` (R-MI; R-RK): the name is the declared binding there."""
        j = self.declaring
        return j is not None and any(
            self.region(i, "target") or self.frames[i].region in BLOCK_FORMS for i in self.regions if i >= j
        )

    @property
    def declaring(self) -> Optional[int]:
        """The nearest frame at or outside the use's own function whose body declares `x`
        (`global x` / `nonlocal x`): the name means what that declaration names (R-RK)."""
        last = self.fn if self.fn is not None else len(self.frames) - 1
        return next((i for i in range(last, -1, -1) if self.frames[i].declared), None)

    @property
    def past_later_enclosing(self) -> bool:
        """A bare read in a nested function, past a binding a function enclosing it makes below the
        nested def (where the read does not see it), with no region before it and no declaration:
        R-KX's sibling (#2425 comment 7462820377). A read above its own function's binding is
        R-KX's own class."""
        if any(fr.region or fr.declared for fr in self.frames) or self.own_visible or self.own_below:
            return False
        seen = self.visible_enclosing[0] if self.visible_enclosing else -1
        return any(i > seen and self.bound(b) and not self.has(b, "precedes") for i, b in self.enclosing)

    @property
    def late(self) -> bool:
        """The own function reads an enclosing binding when it runs (SCOPE_KINDS.late)."""
        return bool(self.fn_kind and self.model.scopes[self.fn_kind]["late"])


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
        if frame.binding == NONE and not frame.region:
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
        module=MODULE_ROWS.get(c.module, c.module),
        fn_declares=bool(fn is not None and scopes[c.frames[fn].kind]["declares"]),
        stage=stage,
        model=model,
        frames=c.frames,
    )


# --------------------------------------------------------------------------------------------
# Verdicts and claims.
# --------------------------------------------------------------------------------------------
Verdict = Tuple[
    str, object
]  # ("refuse", "SPY0621") | ("refuse", "*") | ("run", target) | ("raise", "UnboundLocalError")
#   target: ("own",) | ("frame", i) | ("module",) | ("new",); a read's ("frame", i, when), when
#   "call" or "made"; "raise" (a run that stops with that exception) is a variant's only;
#   ("unsettled", "clash" | "gap"): a claim that defers to another judgement (a declared read, a walrus
#   that does what its store does) and found it unsettled, which leaves this one unsettled too


def refuse(*codes: str) -> Verdict:
    """Each of the codes may be reported."""
    return ("refuse", *dict.fromkeys(codes))  # type: ignore[return-value]


def unsettled(status: str) -> Verdict:
    return ("unsettled", status)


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
READ = ("read",)
DECLARATIONS = ("global", "nonlocal")
STAGES = {"today": ("always", "now"), "ruled": ("always", "pending")}
# The spelling of the mutable declaration each stage's verdicts are about (owner, 2026-12-12). Today it is
# the keywordless `x: int = 1`, the one form the compiler parses (`var` is SPY0103). As ruled it is
# `var x: int = 1` (#1974 B1; `var` a hard keyword, B11, "yes"), and the keywordless form does not survive
# Stage 2 ("no"): a compile error with a fix-it to `let` or `var`, in a function, a block and at module
# level (in a class body already by B6), never a typed store. The model has one `var` row, so the spelling
# moves no verdict: a ruled verdict is about `render(c, spelling="var")`, and the keywordless program itself
# is refused as ruled before any rule here applies (KEYWORDLESS_AS_RULED).
SPELLING = {"today": "keywordless", "ruled": "var"}
KEYWORDLESS_AS_RULED = "refused: a compile error with a fix-it to `let` or `var`"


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
                    "#1974 B1: a `let` is immutable once the ruling lands"),
           BARE, lambda c, f: f.has(f.own, "variable") and not f.has(f.own, "rebindable"),
           lambda c, f: refuse(str(f.has(f.own, "fixed_code"))), issue="#1974"),
    # The walrus is a use, not a kind: these two sentences are about the walrus form only.
    _claim("walrus-on-fixed", "R-QS",
           _sources(f"{NR}: a walrus on a `let` or a parameter is an error",
                    "its parameter half rests on B3 and is moot since the owner's 2026-12-11 ruling: a "
                    "parameter is rebindable, so the guard never holds for one"),
           ("walrus",), lambda c, f: f.has(f.own, "variable") and not f.has(f.own, "rebindable"),
           lambda c, f: refuse("*"), issue="#2425"),
    _claim("walrus-follows-store", "R-QS",
           f"{WO}: the walrus is an assignment, so it follows the rules of `=`",
           ("walrus",), lambda c, f: _as_store(c, f) is not None, lambda c, f: _as_store(c, f)),

    # ---- another function's binding, or the module's ----------------------------------------
    _claim("never-written-from-another-function", "N6",
           _sources(f"{VS}: a `const` or a `let` binding is never written from another function (SPY0225)",
                    f"{VS}: a `const` is never written from another function: declaring it is refused (SPY0225)",
                    f"{VS}: a `let` binding is never written from another function: declaring it is refused (SPY0225)"),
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
    # ---- Stage 2 (#1974) with rulings A and B of 2026-12-11 -----------------------------------
    _claim("bare-store-writes-through", "#1974",
           _sources("#1974 Stage 2: bare `x = e` is write-through only",
                    "owner, 2026-12-11, ruling A: `nonlocal` is retired with Stage 2; a bare store in a nested "
                    "scope writes the nearest visible binding of an enclosing function",
                    "owner, 2026-12-11, ruling B: under an enclosing function's `global x`, a nested scope's bare "
                    "store writes the module's variable"),
           BARE, lambda c, f: f.write_through is not None, lambda c, f: run(*f.write_through),
           stage="pending", issue="#1974"),
    _claim("bare-store-writes-module", "#1974",
           _sources("owner, 2026-12-12 (\"yes\", no-global, landing with Stage 2): a module variable is the outermost "
                    "scope; a bare store, augmented store or walrus in a function writes it with no `global x`",
                    "#1974 B9 as amended 2026-10-13: \"A function writes a module `var` with bare `=`\" (restated; it "
                    "supersedes N6's `global` half, #2424)"),
           BARE, lambda c, f: f.writes_module, lambda c, f: run("module"),
           stage="pending", issue="#1974"),
    _claim("bare-store-needs-let", "#1974",
           _sources("#1974 Stage 2: `let` (or `var`) is required for a new local; a bare store to a name nothing "
                    "binds visibly is refused (no sentence names the code)",
                    "owner, 2026-12-13 (design B, \"B\"): \"Declaring positions make new names; stores write existing "
                    "ones.\" A bare walrus is a store position: it never declares, and on an unbound name it is a "
                    "compile error that steers to `(let x := e)` or `(var x := e)` (2026-12-13: \"var x := e yes\")"),
           ("store", "walrus"), lambda c, f: not f.bound(f.own) and not f.bound(f.outer[0]), lambda c, f: refuse("*"),
           stage="pending", issue="#1974"),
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
           DECLARATIONS, lambda c, f: f.writable_by_declaration(f.other(c.use)) and f.declared_visible(c.use),
           lambda c, f: run("module") if c.use == "global" else run("frame", f.nearest_enclosing[0])),
    _claim("declaration-over-fixed", "#1974",
           f"{VS}: a `let` binding is never written from another function: declaring it is refused (SPY0225); "
           "#1974 B1: once ruled, a `let` cannot be rebound at all",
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
           ("nonlocal",), lambda c, f: f.bound(f.near) and not f.near_visible, lambda c, f: refuse("SPY0623")),
    _claim("declaration-over-own-binding", "R-KX",
           _sources(f"{VS}: a declaration must precede every use of the name in that function (SPY0623)",
                    f"{NR}: SPY0623: a declaration that names the function's own parameter"),
           DECLARATIONS, lambda c, f: f.bound(f.own), lambda c, f: refuse("SPY0623")),
    # ---- a read of a bare name (piece 2) ----------------------------------------------------
    _claim("read-own", "N5",
           _sources(f"{NR}: N5: a local is visible from its `let` / `var` (or first assignment) to the end of its block",
                    f"parameter: {MEASURED} (UNWRITTEN: a parameter is visible from the top of the body)"),
           READ, lambda c, f: f.own_visible, lambda c, f: run("own")),
    _claim("read-region-unready", "N5",
           _sources(f"{VS}: a name the walrus introduces inside a comprehension cannot be read after the comprehension (SPY0200)",
                    f"{NR}: N5: reading it after the comprehension is an error, since it has no value when the iterable is empty"),
           READ, lambda c, f: f.region_unready, lambda c, f: refuse("SPY0200")),
    # A comprehension's walrus (R-QS: it belongs to the function) is a store position too.
    _claim("comp-walrus-needs-let", "#1974",
           "owner, 2026-12-13 (design B): a store position never declares; a walrus in a comprehension on a name "
           "nothing visible binds is a compile error that steers to `(let x := e)` / `(var x := e)`",
           USES, lambda c, f: f.walrus_declares, lambda c, f: refuse("*"), stage="pending", issue="#1974"),
    _claim("read-enclosing", "N5",
           _sources(f"{VS}: across a function boundary a nested function writes the outer local only under "
                    "`nonlocal` (the capture is by reference, as in a C# closure). Reads need no declaration",
                    f"{VS}: `adder = lambda: count + 1` ... `count = 10` ... 11: the lambda sees the updated value"),
           READ, lambda c, f: f.visible_enclosing is not None,
           lambda c, f: run("frame", f.visible_enclosing[0], "call" if f.late else "made")),
    _claim("read-module", "N1",
           _sources(f"{VS}: every module-level declaration is visible throughout its module, above and below the declaration",
                    "owner, 2026-12-12 (no-global): a module variable is read by bare name, as today; ruling 2 of "
                    "2026-12-11 (`global x` for reads) is withdrawn"),
           READ, lambda c, f: f.module_seen, lambda c, f: run("module")),
    _claim("read-unbound", "N5",
           _sources(f"{VS}: `print(a, b)  # SPY0200`: a name no visible binding binds is undefined",
                    f"{NR}: N5: a local is visible from its declaration, so not above it"),
           READ, lambda c, f: f.sees_nothing, lambda c, f: refuse("SPY0200")),
    _claim("read-above-own-binding", "R-KX",
           f"{RY} R-KX: reading a name above its same-scope declaration while an outer binding exists is a compile "
           "error saying the name is declared later in this scope",
           READ, lambda c, f: f.own_below and f.outer_visible, lambda c, f: refuse("*"),
           stage="pending", issue="#2425"),
    _claim("read-past-later-enclosing-binding", "R-KX",
           _sources(f"{RY} R-KX, extended (owner, 2026-12-10, the review's option (a)): a read in a nested function "
                    "past a binding its enclosing function makes below the nested def is a compile error",
                    "#2425 comment 7462820377: R-KX's sibling, a nested function's read"),
           READ, lambda c, f: f.past_later_enclosing, lambda c, f: refuse("*"),
           stage="pending", issue="#2425"),
    _claim("interim-no-module-below", "N5",
           f"{VS}: interim refusal, until N5 (#2425): a read of a name the function binds after the read never "
           "binds a module variable of that name declared below the function (SPY0200); a read inside a lambda "
           "or nested def of the function is judged the same way",
           READ, lambda c, f: f.interim_below,
           lambda c, f: refuse("SPY0200"), stage="now", issue="#2425"),

    # ---- a read under `global x` / `nonlocal x` (slice 6) ------------------------------------
    _claim("declaration-reads", "R-RK",
           _sources(f"{VS}: a declaration gives the name one meaning for the whole function (R-RK)",
                    f"{VS}: `global x` must name a module variable; `nonlocal x` a local of an enclosing function",
                    f"a read in a lambda, comprehension or def nested in the declaring function: {MEASURED}"),
           READ, lambda c, f: f.declaring is not None and not (f.global_declared and f.interim_below),
           lambda c, f: _declared_read(c, f)),

    _claim("binding-under-declaration", "R-MI",
           _sources("R-MI (#2424): under `global x`, `for`, `with` and `except` targets naming `x` are refused, with the "
                    "steer to assign inside the body (SPY0623)",
                    f"{VS}: a declaration gives the name one meaning for the whole function (R-RK): an annotated "
                    f"declaration of it in a block after `global x` is refused, {MEASURED} (SPY0623)",
                    f"a `case` capture and a comprehension's target: {MEASURED} (SPY0623)",
                    "standing under design B (2026-12-13): `global` / `nonlocal` are deprecated with today's "
                    "meaning, so a binder of the declared name is still refused"),
           READ, lambda c, f: f.binds_under_declaration, lambda c, f: refuse("SPY0623")),

    # ---- what open item 21 adds (2026-12-13): a binder's body, a walrus header's name -------------
    _claim("binder-body-store", "R-QS",
           _sources("owner, 2026-12-11: a binder target is var-like (R-QS row 5 amended); 2026-12-13 (\"i agree to "
                    "all\"): a comprehension's target included, B's one exception dropped",
                    f"today: {MEASURED}: a `for`, `except`, `case` or comprehension's target is rebound (the last is "
                    "Python's SyntaxError); a `with` target crashes the compiler (SPY0908, C#'s CS1656; #2858)"),
           BARE, lambda c, f: f.body_binder is not None,
           lambda c, f: run("region") if f.region(f.body_binder, "rebindable")
           else refuse(str(f.region(f.body_binder, "fixed_code")))),
    _claim("walrus-name-unassigned", "N5",
           _sources(f"{WO}: `w` is definitely assigned regardless of the `and` result (the read where a short "
                    "circuit may skip the walrus is refused, SPY0600, DefiniteAssignmentAnalysis, #1559)",
                    "owner, 2026-12-13 (\"i agree to all\"): a read is allowed only where the name is definitely "
                    "assigned"),
           READ, lambda c, f: f.walrus_unassigned, lambda c, f: refuse("SPY0600")),
    _claim("walrus-name-store", "R-QS",
           _sources("owner, 2026-12-13 (\"B\"; \"var x := e yes\"): a walrus header on a new name is spelled "
                    "`(let x := e)`, immutable, or `(var x := e)`, which a later store writes",
                    "owner, 2026-12-13 (\"i agree to all\"; \"yes enclosing block\"): its name lives in its "
                    "construct, or the enclosing block for a plain statement",
                    f"today: {MEASURED}: the bare walrus binds a local of the function, which the store writes"),
           BARE, lambda c, f: f.walrus_name_seen is not None,
           # today the cell is true (a bare walrus's name is a `var`); as ruled `(let x := e)`'s is not (#1974)
           lambda c, f: run("region") if f.region(f.walrus_name_seen, "rebindable")
           else refuse(str(f.region(f.walrus_name_seen, "fixed_code")))),

    # Outside a function a declaration refuses the program, whatever the name is bound to.
    Claim("declaration-outside-function", "N6",
          f"{VS}: a declaration at module level or in a class body is refused (SPY0623)",
          DECLARATIONS, lambda c, f: f.fn is None, lambda c, f: refuse("SPY0623")),
]
# fmt: on


@dataclass(frozen=True)
class Resolution:
    """A clash settled by a condition on one claim's guard: where a winner applies, `loser` does not.

    A winner applies where its guard holds, whether or not another resolution removes it: `judge`
    reads which claims fired once, before it removes any loser, so every resolution sees the same
    claims and their order changes nothing. It is not transitive: a loser stays removed when its
    winner is itself a loser (`crossing` yields to `bare-store-writes-module`, which yields to
    `member-not-bare`, so a member's bare store is SPY0606 alone, never SPY0621 too). Reading the
    winners after each removal instead would add a second refusal code to 144 shape-stages and
    decide nothing else (test_the_resolution_order_changes_nothing).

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
    *(Resolution(loser, ("bare-store-writes-module",), "text",
                 "No-global (2026-12-12): once Stage 2 lands, a bare store writes the module's variable it sees, "
                 "with no marker; it no longer crosses.")
      for loser in ("crossing", "cannot-declare-crossing")),
    Resolution("bare-store-writes-module", ("member-not-bare",), "text",
               "variable_scoping.md: a bare store in a method to a name the class binds stays SPY0606."),
    *(Resolution(loser, ("bare-store-writes-through",), "text",
                 "Rulings A and B (2026-12-11): once Stage 2 lands, a bare store writes the binding it sees, "
                 "with no marker; it no longer crosses.")
      for loser in ("crossing", "cannot-declare-crossing")),
    Resolution("member-not-bare", ("bare-store-writes-through",), "text",
               "N1: the enclosing function's binding is nearer than the class member it hides."),
    Resolution("new-local", ("bare-store-needs-let",), "text",
               "#1974 Stage 2: the keywordless declaration retires; a new local needs `let`."),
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
    Resolution("read-enclosing", ("read-own",), "text",
               "N1: the innermost scope wins. A function's own visible binding hides an enclosing function's."),
    Resolution("read-module", ("read-own", "read-enclosing"), "text",
               "N1: the innermost scope wins. A function's binding hides the module's."),
    Resolution("read-module", ("read-past-later-enclosing-binding",), "text",
               "R-KX (owner, 2026-12-10, option (a)): a nested read past a later enclosing binding is refused."),
    Resolution("read-enclosing", ("read-past-later-enclosing-binding",), "text",
               "R-KX (owner, 2026-12-10, option (a)): a nested read past a later enclosing binding is refused."),
    Resolution("read-module", ("interim-no-module-below",), "text",
               "variable_scoping.md's interim refusal states the condition: the module variable below is never "
               "bound in the local's place."),
    Resolution("read-enclosing", ("read-above-own-binding",), "text",
               "R-KX: the read above the same-scope declaration is refused, not resolved outward."),
    Resolution("read-module", ("read-above-own-binding",), "text",
               "R-KX: the read above the same-scope declaration is refused, not resolved outward."),
    Resolution("read-enclosing", ("declaration-reads",), "text",
               "R-RK: a declaration gives the name one meaning for the whole function: the binding it names, "
               "or the declaration's own refusal."),
    Resolution("read-module", ("declaration-reads",), "text",
               "R-RK: a declaration gives the name one meaning for the whole function: the binding it names, "
               "or the declaration's own refusal."),
    Resolution("declaration-reads", ("binding-under-declaration",), "text",
               "R-MI and R-RK: the declared name as a binder's target or a block's declaration refuses the program."),
    Resolution("read-module", ("binding-under-declaration",), "text",
               "R-MI and R-RK: the declared name as a binder's target or a block's declaration refuses the program."),
    # Open item 21 (2026-12-13): a store to a binder's own target in its body writes that target (or is
    # refused), whatever the function binds and whatever Stage 2 says of a new name; a store to a walrus
    # header's name in scope writes or is refused by its spelling, as ruled.
    *(Resolution(loser, ("binder-body-store",), "text",
                 "N1: the innermost binding wins: in a binder's body its target is the nearest binding.")
      for loser in ("new-local", "own-rebindable", "bare-store-needs-let")),
    *(Resolution(loser, ("walrus-name-store",), "text",
                 "owner, 2026-12-13: a keyword walrus declares the name (today a bare one), so a store in its scope "
                 "is not to a new name.")
      for loser in ("new-local", "bare-store-needs-let")),
    # Design B (2026-12-13) leaves no resolution for a binder: a binder declares, so the read after it is
    # an ordinary read. The binders rulings' resolutions are their counter-variants' (variants.py).
]
# fmt: on


@dataclass(frozen=True)
class Model:
    """Everything a judgement reads: the three tables, the claims and the resolutions.

    BASE is the model as written above. A variant (variants.py) is another Model built from
    copies, so judging under it never changes BASE.
    """

    scopes: Mapping[str, Mapping[str, bool]]
    bindings: Mapping[str, Mapping[str, object]]
    claims: Tuple[Claim, ...]
    resolutions: Tuple[Resolution, ...]
    orders: Mapping[str, Mapping[str, bool]] = field(default_factory=lambda: ORDERS)
    regions: Mapping[str, Mapping[str, object]] = field(default_factory=lambda: REGIONS)


BASE = Model(
    SCOPE_KINDS, BINDING_KINDS, tuple(CLAIMS), tuple(RESOLUTIONS), ORDERS, REGIONS
)

# BASE is memoized below `judge` (`memoized(BASE)`), once the memo exists.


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
            if v[0] == "unsettled":
                continue  # no verdict: `status` says the judgement is unsettled
            if v[0] in ("run", "raise") and v not in runs:
                runs.append(v)
            elif v[0] == "refuse" and v[1] not in codes:
                codes.append(str(v[1]))
        return runs + ([("refuse", tuple(sorted(codes)))] if codes else [])

    @property
    def status(self) -> str:
        """`derived` (one verdict), `gap` (none) or `clash` (more than one). A claim that defers to an
        unsettled judgement passes its status on: a derived answer is never built on an unsettled one."""
        deferred = [v[1] for _, v in self.fired if v[0] == "unsettled"]
        if deferred:
            return "clash" if "clash" in deferred else "gap"
        return {0: "gap", 1: "derived"}.get(len(self.verdicts), "clash")


# A model's tables never change once it is built, and the gate, the bed and the page judge the same
# model at every shape many times over; so BASE, and each registered variant's model
# (variants.variant_model), keeps its judgements. A model built for one sweep flip does not: 205 of
# them at 13k shapes and two stages would hold millions. The model is held with its memo, so its id
# is never reused while the memo lives.
_MEMO: Dict[int, Tuple["Model", Dict[Tuple[str, Config], "Judgement"]]] = {}


def memoized(model: "Model") -> "Model":
    """`model`, with its judgements kept from now on (judged without `resolutions`)."""
    _MEMO.setdefault(id(model), (model, {}))
    return model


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
    memo = _MEMO.get(id(model)) if resolutions is None else None
    if memo is not None:
        hit = memo[1].get((stage, c))
        if hit is not None:
            return hit
        j = _judge(c, None, stage, model)
        memo[1][(stage, c)] = j
        return j
    return _judge(c, resolutions, stage, model)


def fire(claims, stage: str, use: str, s, f, resolutions=()) -> List[Tuple[Claim, Verdict]]:
    """The claims in force at `stage` that hold for a shape `s` with the facts `f`, each with its verdict, but
    the losers of `resolutions`. Which claims fired is read once, before any loser is removed. Every piece's
    `judge` is this, so a resolution means the same in each."""
    live = STAGES[stage]
    fired = [(c, c.verdict(s, f)) for c in claims if c.stage in live and use in c.uses and c.guard(s, f)]
    ids = {c.id for c, _ in fired}
    for r in resolutions:
        if r.loser in ids and ids & set(r.winners):
            fired = [(c, v) for c, v in fired if c.id != r.loser]
    return fired


def _judge(c: Config, resolutions: Optional[List[Resolution]], stage: str, model: Model) -> Judgement:
    f = facts(c, stage, model)
    settled = model.resolutions if resolutions is None else resolutions
    return Judgement(c, fire(model.claims, stage, c.use, c, f, settled), stage, model)


memoized(BASE)


def _as_store(c: Config, f: Facts) -> Optional[Verdict]:
    """What the same program does with `x = 1` in place of the walrus, where that is derived and
    runs: judged at the same stage, under the same model and with all of its resolutions."""
    j = judge(replace(c, use="store"), stage=f.stage, model=f.model)
    if j.status != "derived":
        return unsettled(j.status)  # the store is unsettled, so what the walrus does is too
    return j.verdicts[0] if j.verdicts[0][0] == "run" else None


def _declared_read(c: Config, f: Facts) -> Verdict:
    """A read under a declaration reads what the declaration names: the same program with the
    declaring function's `global x` / `nonlocal x` as the use (piece 1's shape) gives the binding
    or the refusal, judged at the same stage under the same model."""
    j = f.declaring
    frames = tuple(replace(fr, declared="") for fr in c.frames[: j + 1])
    d = judge(Config(c.module, frames, c.frames[j].declared), stage=f.stage, model=f.model)
    if d.status != "derived":
        return unsettled(d.status)  # never a wildcard refusal: `*` agrees with any refused code
    v = d.verdicts[0]
    if v[0] == "refuse":
        return refuse("|".join(v[1]))
    target = v[1]
    return run("module") if target[0] == "module" else run("frame", target[1], "call")
