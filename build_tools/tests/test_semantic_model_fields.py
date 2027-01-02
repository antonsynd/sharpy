"""Gates on piece 3 of the semantic model (build_tools/semantic_model/fields.py, fields_today.py), slice 2: the fields of an
object while its `__init__` runs.

The cache `measured/fields.json` holds what sharpyc, CPython and Roslyn did with each program, so these tests need no
compiler. test_semantic_model_pieces.py holds the gates all pieces share.
"""

from __future__ import annotations

import functools
from collections import Counter
from dataclasses import replace

from build_tools.semantic_model import fields, measure_pieces
from build_tools.semantic_model.fields import (
    BASE,
    BASES,
    CHOICES,
    CLAIMS,
    HOSTS,
    QUESTIONS,
    SLOTS,
    SORT,
    STORES,
    Facts,
    execute,
    judge,
    no_csharp,
    predict,
    refusals,
    render,
    settled,
    shapes,
)
from build_tools.semantic_model.fields_today import DEFECTS, today
from build_tools.semantic_model.measure import load
from build_tools.semantic_model.pieces import did as recorded
from build_tools.semantic_model.pieces import with_cell

from .semantic_model_support import LIVE_EVERY, names_of, readers

ALL = list(shapes())
BY_KEY = {s.key(): s for s in ALL}
SEEN = load(measure_pieces.cache_path("fields"))["observations"]
DID = {s: recorded(SEEN[s.key()]) for s in ALL}  # by the compiler


@functools.cache
def refused(s, stage: str = "ruled", model=BASE) -> tuple:
    """The questions whose answer refuses the program."""
    return tuple(refusals(settled(judge(s, stage, model))))


def holes(model=BASE) -> list:
    """The programs that are accepted as ruled, and that read on some path a field which holds no value and may not rest on
    the default of its type."""
    return [s for s in ALL if not refused(s, model=model) and judge(s, "ruled", model).facts.empty]


def without(name: str, **instead):
    """The model with a claim left out, or put otherwise."""
    there = [replace(c, **instead) if c.id == name else c for c in CLAIMS if c.id != name or instead]
    assert there != list(CLAIMS)
    return replace(BASE, claims=tuple(there))


# ---- the shapes ----------------------------------------------------------------------------------
def test_the_shapes():
    assert len(ALL) == len(BY_KEY) == 5160
    assert {s.slot for s in ALL} == set(SLOTS)
    assert {e for s in ALL for e in s.tokens} == {*SORT, *STORES, *CHOICES, "c", "^"}
    assert Counter((s.host, s.base) for s in ALL) == {
        ("class", "none"): 2381, ("struct", "none"): 919, ("data", "none"): 8,
        ("class", "bare"): 160, ("class", "sets"): 676, ("class", "calls"): 676, ("class", "takes"): 308,
        ("data", "bare"): 8, ("data", "sets"): 8, ("data", "calls"): 8, ("data", "takes"): 8}  # fmt: skip


def test_a_program_is_its_shape_written_out():
    assert render(BY_KEY["str class(calls): y s ^"]) == '''\
class Base:
    n: str
    def __init__(self):
        self.n = "n"
        self.show()
    @virtual
    def show(self) -> None:
        print("m", "base")
    def hello(self) -> str:
        return self.n
class P(Base):
    x: str
    y: str
    def __init__(self, k: int):
        self.y = "y"
        self.x = "s1"
        super().__init__()
    @override
    def show(self) -> None:
        print("m", self.x)
def main() -> None:
    for k in range(2):
        try:
            p = P(k)
            print("x", p.x)
        except ValueError:
            print("caught")
'''


REFUSED = "refused:*"


def test_the_rulings_by_their_recorded_cases():
    """rulings.yaml has a program for each of these; here is what the model says of the shape it is."""
    assert {k: predict(judge(BY_KEY[k], "ruled")) for k in (
        "str class:", "str class: ?s", "str class: s", "int class:", "maybe class:", "let class:",
        "str class: r s", "str class: m s", "str class: v s", "str class: l s", "str class: s r y", "int class: m s",
        "str class: c | s", "str class: s |",
        "str class(sets): s ^", "str class(calls): s ^", "str class(sets): ^ s", "str class(sets): h ^ s",
        "str class(sets): s", "str class(takes): s", "str class(calls): s", "str class(bare): s", "str class(takes): c | s ^",
        "prop-int class:", "prop class:", "prop class: s", "init class:", "get class:", "get class: s", "get given class:",
        "str struct: -", "int struct: -", "str struct: s", "maybe struct: -", "opt struct: -", "str given struct: -",
        "str data(takes): -",
    )} == {
        # R-RM and R-RQ
        "str class:": REFUSED, "str class: ?s": REFUSED, "str class: s": "runs:x s1\nx s1\n", "int class:": "runs:x 0\nx 0\n",
        "maybe class:": "runs:x None\nx None\n", "let class:": REFUSED, "str class: s |": REFUSED,
        "str class: c | s": "runs:x s1\nx s1\n",
        # R-RN
        "str class: r s": REFUSED, "str class: m s": REFUSED, "str class: v s": REFUSED, "str class: l s": REFUSED,
        "str class: s r y": "runs:r s1\nx s1\nr s1\nx s1\n", "int class: m s": "runs:m 0\nx 1\nm 0\nx 1\n",
        # R-RO
        "str class(sets): s ^": "runs:x s1\nx s1\n", "str class(calls): s ^": "runs:m s1\nx s1\nm s1\nx s1\n",
        "str class(sets): ^ s": REFUSED, "str class(sets): h ^ s": REFUSED,
        # R-RS
        "str class(sets): s": REFUSED, "str class(takes): s": REFUSED, "str class(calls): s": REFUSED,
        "str class(bare): s": "runs:x s1\nx s1\n", "str class(takes): c | s ^": "runs:took n\nx s1\ntook n\nx s1\n",
        # R-RP and R-RU
        "prop-int class:": "runs:x 0\nx 0\n", "prop class:": REFUSED, "prop class: s": "runs:x s1\nx s1\n",
        "init class:": REFUSED,
        "get class:": REFUSED, "get class: s": "runs:x 1\nx 1\n", "get given class:": "runs:x 7\nx 7\n",
        # R-RR
        "str struct: -": REFUSED, "int struct: -": "runs:x 0\nx 0\n", "str struct: s": "runs:x s1\nx s1\n",
        "maybe struct: -": "runs:x None\nx None\n", "opt struct: -": "runs:x None\nx None\n",
        "str given struct: -": "runs:x s7\nx s7\n",
        # R-RV
        "str data(takes): -": REFUSED,
    }  # fmt: skip


# ---- the guarantee -------------------------------------------------------------------------------
def test_no_accepted_program_reads_an_empty_field():
    """What R-RN and R-RO are for ("a T reference type is supposed to be non-null"): with all the rulings there is no hole."""
    assert Counter(bool(refused(s)) for s in ALL) == {False: 2328, True: 2832}
    assert holes() == []


def test_what_the_guarantee_rests_on():
    """Each of these rules is needed: without it an accepted program reads an empty field. Two are in no ruling, and one is how
    R-RN is read: "every field of the class" has the inherited ones too."""
    late = without("own-fields-are-ahead")
    assert len(holes(late)) == 16 and BY_KEY["str class(calls): ^ s"] in holes(late)
    self_ = without("self-waits-for-every-field")
    assert BY_KEY["str class: m s"] in holes(self_)
    ends = without("not-assigned-by-some-init")
    assert BY_KEY["str class:"] in holes(ends)
    # in no ruling: a struct's `__init__`, and the generated one of a `@dataclass`
    struct = without("self-of-a-struct-waits-too")
    assert len(holes(struct)) == 14 and {s.host for s in holes(struct)} == {"struct"}
    data = replace(without("generated-ahead-of-the-base"), claims=tuple(
        replace(c, stage="always") if c.id == "generated-after-the-base" else c
        for c in CLAIMS if c.id != "generated-ahead-of-the-base"))  # fmt: skip
    assert {s.key() for s in holes(data)} == {"str data(calls): -", "let data(calls): -"}

    # the reading: only the fields the class itself declares
    def own(s, f):
        return f.too_early and not f.host("value") and any(u.missing - {"n"} for u in f.early)

    narrow = without("self-waits-for-every-field", guard=own)
    assert len(holes(narrow)) == 56 and all(judge(s, "ruled", narrow).facts.empty == {"n"} for s in holes(narrow))
    assert BY_KEY["str class(takes): s ^h"] in holes(narrow) and BY_KEY["maybe class(sets): s:h ^"] in holes(narrow)


def test_one_rule_guards_nothing():
    """That only assignments stand ahead of the base's call is for C#, which has no other statement there: what such a
    statement may read, R-RN says."""
    assert holes(without("only-assignments-are-ahead")) == []


def test_what_the_rulings_cost():
    """The programs refused although no path of them reads an empty field, by the rules that refuse them. (A missing call is
    refused for what it hides.)"""
    safe = [s for s in ALL if refused(s) and "call" not in refused(s) and not judge(s, "ruled").facts.empty]
    assert Counter(refused(s) for s in safe) == {
        ("ends",): 323, ("order",): 142, ("early",): 132, ("ends", "early"): 92, ("order", "early"): 72}  # fmt: skip


# ---- the model against itself --------------------------------------------------------------------
def test_every_claim_is_needed():
    """Without it some shape has a question with no answer. With all of them there is none: test_no_clash_and_no_gap."""
    for claim in CLAIMS:
        model = replace(BASE, claims=tuple(c for c in CLAIMS if c is not claim))
        stage = "ruled" if claim.stage == "pending" else "today"
        assert any(judge(s, stage, model).status == "gap" for s in ALL), claim.id


def test_two_claims_that_disagree_are_a_clash():
    """The control: a sentence that takes the other answer clashes on each shape where both speak."""
    others = {"rests": ("no", "yes"), "call": ("skipped",), "builds": ("before",), "unset": ("default",),
              "ends": ("no", "yes"), "order": ("no", "yes"), "early": ("no",)}  # fmt: skip
    assert set(others) == set(QUESTIONS)
    for question, answers in others.items():
        use = "first" if question in ("rests", "call", "builds") else "then"
        for other in answers:
            rival = replace(CLAIMS[0], id="rival", uses=(use,), guard=lambda s, f: True, verdict=fields.says(question, other))
            model = replace(BASE, claims=(*CLAIMS, rival))
            apart = [s for s in ALL if question in judge(s).asked and settled(judge(s))[question] != other]
            assert apart and {judge(s, model=model).status for s in apart} == {"clash"}, question


def test_every_question_has_each_answer():
    def answers(stage):
        return {q: {settled(judge(s, stage))[q] for s in ALL if q in judge(s, stage).asked} for q in QUESTIONS}

    both = {"rests": {"yes", "no"}, "ends": {"yes", "no"}, "order": {"yes", "no"}, "unset": {"raises"}}
    assert answers("today") == {**both, "call": {"first", "refused"}, "builds": {"after"}, "early": {"yes"}}
    assert answers("ruled") == {**both, "call": {"first", "refused"}, "builds": {"before"}, "early": {"yes", "no"}}


def test_what_no_sentence_says():
    assert {c.id for c in CLAIMS if c.unwritten} == {
        "nothing-refuses-self", "self-of-a-struct-waits-too", "generated-ahead-of-the-base"}  # fmt: skip


def test_no_claim_names_a_row():
    codes = [(c.id, fn) for c in CLAIMS for fn in (c.guard, c.verdict)] + readers(Facts, "slot", "host", "base")
    assert {"found", "unassigned", "ahead", "late", "early", "slot", "host", "base"} <= {n for n, _ in codes}
    rows = set(SLOTS) | set(HOSTS) | set(BASES)
    assert [(who, x) for who, fn in codes for x in names_of(fn) if x in rows] == []
    assert "struct" in names_of(lambda s, f: s.host == "struct")  # the control


def test_every_cell_moves_a_shape():
    """Each cell of the three tables turned to some other value moves what the model says of a shape at one of the stages."""
    tables = {"slots": (SLOTS, "slot"), "hosts": (HOSTS, "host"), "bases": (BASES, "base")}
    still = set()
    for table, (rows, axis) in tables.items():
        values = {p: dict.fromkeys(row[p] for row in rows.values()) for p in next(iter(rows.values()))}
        for row, props in rows.items():
            about = [s for s in ALL if getattr(s, axis) == row]
            for prop, value in props.items():
                def moves(x):
                    model = with_cell(BASE, table, row, prop, x)
                    both = ((judge(s, stage, model), judge(s, stage)) for stage in ("today", "ruled") for s in about)
                    return any(j.status != "derived" or predict(j) != predict(was) for j, was in both)

                if not any(moves(x) for x in values[prop] if x != value):
                    still.add((row, prop))
    # a `str` has no default to rest on, whatever else it is; a field and a property have one rule, but for `property get`
    idle = {(x, p) for x, row in SLOTS.items() for p in ("again", "property", "init_only") if row["type"] == "text"}
    idle |= {(x, "property") for x, row in SLOTS.items() if row["again"] or row["init_only"]} | {("let", "init_only")}
    idle |= {(x, p) for x, row in BASES.items() for p in ("parameter", "calls") if not row["has_init"]}
    assert still == idle | {("data", "value")}


# ---- the model against the other languages -------------------------------------------------------
def pythons(s) -> str:
    """An annotation makes no attribute in Python: nothing rests on a default, and a read that finds none raises. It runs a base's
    `__init__` only where that is called, and it refuses nothing."""
    answers = {**settled(judge(s)), "call": "skipped", "unset": "raises", "rests": "no", "builds": "after"}
    return execute(s, BASE, answers)


def test_python_raises_where_a_field_has_no_value():
    assert [s.key() for s in ALL if SEEN[s.key()]["python"] != pythons(s)] == []
    # what the rulings accept does in Python the same, but for a field that rests on its default, and a base that a
    # `@dataclass` does not run there
    other = [s for s in ALL if not refused(s) and pythons(s) != predict(judge(s, "ruled"))]
    assert all(judge(s, "ruled").facts.found.rested or judge(s, "ruled").facts.generated_over for s in other)
    assert Counter(judge(s, "ruled").facts.generated_over for s in other) == {False: 768, True: 8}


def roslyns(s) -> str:
    """C# runs the base's constructor first, asks for nothing, and has the zero of the type in every field."""
    return execute(s, BASE, {**settled(judge(s)), "call": "first", "unset": "default"})


def test_roslyn_has_a_zero_there():
    twins = [s for s in ALL if no_csharp(s) is None]
    assert len(twins) == 3973
    assert [(s.key(), SEEN[s.key()]["csharp"]) for s in twins if SEEN[s.key()]["csharp"] != roslyns(s)] == []


# ---- the model against the compiler --------------------------------------------------------------
def test_the_compiler_is_the_model_with_its_defects():
    """With all of DEFECTS `today` is what `sharpyc run` did with each of the shapes, to the last line and code. With none of them
    it is the model: fields_today.py has no other difference (this is no check of the model itself)."""
    assert [(s.key(), today(s), DID[s]) for s in ALL if today(s) != DID[s]] == []
    for s in ALL:
        said, mine = predict(judge(s)), today(s, ())
        assert mine == said if not said.startswith("refused:") else not mine.startswith(("runs:", "raises:")), s.key()


def test_each_defect_is_needed():
    """The shapes each explains, which the others do not. A fix of the compiler takes its count to nought in a new
    measurement, and the row is deleted."""
    assert {d.id: sum(today(s, [x for x in DEFECTS if x is not d]) != DID[s] for s in ALL) for d in DEFECTS} == {
        "a-field-is-not-asked-for": 1125,
        "a-read-too-early-is-the-default": 905,
        "a-base-argument-names-self": 72,
        "a-missing-base-call-is-an-internal-error": 62,
        "a-chained-struct-init-is-refused": 26,
    }


def test_what_the_rulings_change():
    """What the compiler does now, and whether it does the same as ruled."""
    def kind(x):
        return "runs" if x.startswith("runs:") else "refused"

    ruled = {s: predict(judge(s, "ruled")) for s in ALL}
    now = Counter((kind(DID[s]), "same" if DID[s] == ruled[s] else kind(ruled[s])) for s in ALL)
    assert now == {("runs", "same"): 2196, ("runs", "refused"): 1503, ("runs", "runs"): 4, ("refused", "refused"): 1329,
                   ("refused", "runs"): 128}  # fmt: skip
    # the four that print something else: a `@dataclass` whose base reads its field
    moved = [s for s in ALL if kind(DID[s]) == kind(ruled[s]) == "runs" and DID[s] != ruled[s]]
    assert {(s.host, s.base) for s in moved} == {("data", "calls")}


def test_what_reads_an_empty_field_today():
    """Of the programs that run now: those that in their two calls read a field which has no value by the rulings, in the order
    things run today; and those that do not, and are refused as ruled all the same, by the rules that refuse them."""
    def finds_none(s):
        now, ruled = settled(judge(s)), settled(judge(s, "ruled"))
        return execute(s, BASE, {**now, "rests": ruled["rests"], "unset": "raises"}).startswith("raises:")

    runs = [s for s in ALL if DID[s].startswith("runs:") and settled(judge(s))["call"] != "refused"]
    assert len(runs) == sum(DID[s].startswith("runs:") for s in ALL) == 3703
    assert sum(map(finds_none, runs)) == 987
    safe = Counter("call" in refused(s) for s in runs if refused(s) and not finds_none(s))
    assert safe == {True: 208, False: 310}


def test_the_live_sample_has_every_row():
    sample = sorted(ALL, key=lambda s: s.key())[:: LIVE_EVERY["fields"]]
    for axis, rows in (("slot", SLOTS), ("host", HOSTS), ("base", BASES)):
        assert {getattr(s, axis) for s in sample} == set(rows)
    assert {d.id for d in DEFECTS for s in sample if today(s, [x for x in DEFECTS if x is not d]) != today(s)} == {
        d.id for d in DEFECTS}  # fmt: skip
