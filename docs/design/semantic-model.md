# A semantic model of Sharpy

> **Status:** proposal, with its first piece built and measured. Nothing here is ruled. The model is
> `build_tools/semantic_model/`; its gate is `pytest build_tools/tests/test_semantic_model.py
> build_tools/tests/test_semantic_model_variants.py` (42 tests, about 35 s; one of them re-measures a
> sample and skips without a built compiler). Measured @ 1ac62e77d against CPython 3.15.2; the
> block forms were measured @ 66150144 with the same compiler source (`git diff 1ac62e77d 66150144
> -- src/` is empty), so the cache keeps the sha 1ac62e77d.
> **Companions:** [name-resolution.md](name-resolution.md), [verification-contract.md](verification-contract.md),
> [the ruling records](../process/rulings/README.md).

## Why axioms, rules and axes were not enough

The axioms give a direction, N1–N7 give seven sentences, the ruling records give about 500 decisions,
and the rule table (`name-resolution-rules.txt`) gives 134 hand-split rows for reads alone. Each
instrument checks that a decision was *recorded consistently*. None of them can answer two
questions:

1. **What does this sentence apply to?** A rule is written in words like "function", "local",
   "body" and "store", and each rule fixes their meaning for itself. A comprehension is "not a
   function" for a store (R-QS), "a body" for class names (N1) and "runs later" for ambiguity (N2).
   All three may be right, but nothing states them side by side, so nothing can show that they are.
2. **Can these two sentences meet?** The collision check in `check_rulings.py` fires only when two
   rulings recorded the same family and coordinates. The axes are listed by hand, so two rulings
   that overlap on a program nobody listed never collide.

A model answers both by construction: it states the vocabulary once, writes each sentence against
that vocabulary, and produces the programs from the grammar rather than from a list.

## The model

Four layers. Each is data, and each has a check of its own.

| Layer | What it holds | Where it comes from | Its check |
|---|---|---|---|
| **S. Syntax** (`syntax.py`) | Every node type, its slots, and what each slot can hold | Read off the AST records in `Parser/Ast/`; nothing by hand | Reachability by graph search |
| **D. Definitions** (`SCOPE_KINDS`, `BINDING_KINDS`, `FRAME_GRAMMAR`, `facts()`) | The properties a rule may refer to: is this scope a *function* for stores, is it *closed* to the bodies inside it, can a declaration be written in it; is this binding a *variable*, can it be *rebound*, can another function write it after a *declaration*, can a nested scope *reach* it | One row per scope kind and per binding kind; a value may differ by stage | A mutated row turns the gate red; no claim names a kind |
| **C. Claims** (`CLAIMS`) | One record per sentence of the specification: a guard over the facts, a verdict, the sentence it encodes | The spec and the rulings | Every claim decides at least one program |
| **M. Measurement** (`measure.py`) | What the compiler and python did with each program | `sharpyc run`, CPython | Cached with its sha |

A claim does not know the other claims exist. `judge()` applies all of them to a program shape:

- **one verdict**: the answer is *derived*, and the claims that fired are its derivation;
- **no verdict**: the specification is silent (a *gap*);
- **a run against a refusal, or two runs that write different bindings**: two sentences disagree
  about a program that can be written (a *clash*).

Two refusals never clash. A program can be wrong twice, and the compiler reports the one it reaches
first.

### The three ways a clash is settled

Each is recorded as data, and no other way exists in the model.

1. **The shape cannot be written.** Layer S proves it (no expression contains a statement, so a
   lambda cannot hold a `global`), or the compiler refuses the nesting and the refusal is measured
   (`EXCLUDED`: a class in a def is SPY0708, so a method's `nonlocal` reaching past its class into a
   function needs no rule).
2. **One sentence gains a condition.** A `Resolution` names the claim that yields, the claims it
   yields to, and whether another sentence already states the condition (`text`) or only the
   compiler does (`compiler`). The gate removes each resolution in turn and requires a clash, so an
   unnecessary one cannot stay.
3. **The two sentences are never in force together.** A claim has a stage: `always`, `now` (in
   force until a ruling lands) or `pending` (ruled, not landed). Where a ruling changes a property
   of a kind rather than a sentence (a `let` becomes immutable), the property has one value per
   stage in the table instead, and the claims reading it stay `always`. The model is judged at
   `today` and at `ruled`, and each must be free of clashes on its own.

## Piece 1: a store to a bare name

The first piece covers N6 and its neighbours: `x = 1`, `x += 1`, a walrus, and a store under
`global x` or `nonlocal x`, from inside up to three nested scopes (def, class, block, lambda,
comprehension), with `x` bound at up to two of the levels. A block that holds the store takes one
of nine forms, each a statement body of Layer S: the body of an `if`, an `else`, a `while`, a
`for`, a `try`, an `except`, a `finally`, a `match` arm or a `with`. A walrus may also stand in the
test of an `if` or a `while`. The forms share the `block` row of `SCOPE_KINDS`. That is **8,454
program shapes**, all generated, all measured.

| | Count |
|---|---|
| Shapes | 8,454 (3,127 run, 5,327 are refused) |
| Claims | 19, of which 1 has no sentence; 1 table cell has no sentence |
| Clashes before any resolution | 657 shapes, 3 causes |
| Resolutions | 4, all with a sentence that states the condition |
| Shapes with exactly one answer, today and as ruled | 8,454 |
| Model equals compiler | 8,240; the other 214 are one defect class |
| Running shapes that print something other than python | 0 of 3,127 |

### What it found

**1. The specification states two stages of #1974 in the present tense.** `statements.md` and
`variable_declaration.md` say a `let` is "fresh, mutable". `name-resolution.md` lists SPY0225 for "a
store over a `const` or a `let`", R-QS's record says "the let binding is immutable and an attempt to
rebind it is an error", and R-TB says parameters are `let`-like. Today a plain store to the
function's own `let` or parameter runs. The model separates the two by stage, and the difference is
then countable: **2,027 of the 8,454 shapes run today and are refused once the pending rulings
land** (596 stores to an own `let`, 596 to an own parameter, 758 walruses, 77 `nonlocal`s over an
enclosing parameter). Another 323 are refused at both stages with another code once they land: 281
of them by the owner's ruling of 2026-12-09 (experiment bed, finding 1). No document says which
sentences describe which stage. The owner has since ruled on it (see "Open for the owner").

**2. Two sentences claim more than they mean.**

- "Methods cannot read or write class-body names by bare name (SPY0606)" also covers, as written,
  a method that has its own local or parameter of that name, and a method that declares the name
  `global` or `nonlocal`. Those 363 shapes run. The sentence holds only where nothing else binds
  the name. It also wins over "a bare store to an unbound name declares a local" (84 shapes), which
  the spec's example shows and no rule says.
- "To write a module binding, declare `global x`" gives a run where the same function already
  bound `x` or takes it as a parameter (210 shapes, with `nonlocal`). Another sentence refuses those.

**3. Three behaviours have no sentence.** A store to the function's own parameter runs (596 shapes).
`nonlocal` over an enclosing function's plain parameter runs (77 shapes); the text speaks only of
`ref`, `out` and `in`. An augmented store to an unbound name is SPY0200 (56 shapes). They are in the
model as the claim `augmented-reads-first`, marked `unwritten`, and the table cell
`param.rebindable` at `today`, listed in `UNWRITTEN`.

**4. One compiler defect class (#2844, #2425).** A walrus onto the function's own parameter runs
at the top of the function body and is refused as a use before assignment (SPY0600) wherever the
body of an `if`, `else`, `while`, `for`, `try` or `match` arm, or a comprehension, lies between the
function and the walrus: 214 shapes. A plain store in the same positions runs. An `except` body, a
`finally` body, a `with` body and the test of an `if` or a `while` add no refusal of their own:
there the walrus runs, unless one of the refusing bodies encloses it.

| Position of the walrus (the frame holding it) | Shapes | Run | Model equals compiler | Differ (the defect) |
|---|---|---|---|---|
| not in a block (def, lambda, comprehension) | 2,062 | 676 | 2,035 | 27, all in a comprehension |
| `if` body | 680 | 247 | 653 | 27 |
| `else` body | 680 | 247 | 653 | 27 |
| `while` body | 680 | 247 | 653 | 27 |
| `for` body | 680 | 247 | 653 | 27 |
| `try` body | 680 | 247 | 653 | 27 |
| `match` arm | 680 | 247 | 653 | 27 |
| `except` body | 680 | 269 | 675 | 5, inside an `if` body |
| `finally` body | 680 | 269 | 675 | 5, inside an `if` body |
| `with` body | 680 | 269 | 675 | 5, inside an `if` body |
| `if` test (walrus only) | 136 | 81 | 131 | 5, inside an `if` body |
| `while` test (walrus only) | 136 | 81 | 131 | 5, inside an `if` body |

Shape for shape, every form gives what the `if` body gives, for every use, except this walrus: no
other form differs from `if` in any measurement. Every running shape prints what python prints.
`walrus_operator.md` names the comprehension position under #2425; the block positions are named
nowhere.

**5. One exclusion carries a rule.** A class cannot be declared in a function (SPY0708). That is why
"does `nonlocal` look past a class body" has no answer in the spec and needs none.

**6. Refusal codes overlap without an order.** `global x` over a module `def` is, by the text, both
"a store to a name that is not a variable" (SPY0622) and "a declaration that names no variable"
(SPY0623); the compiler reports SPY0623. `nonlocal` over an enclosing `let` is SPY0225 when the
function also binds the name, and SPY0623 when it takes it as a parameter. The model treats these
as agreement. N7 ("a refusal gets the same diagnostic code") would need the order written down.

## Experiment bed

The model doubles as a bed for trying a behaviour before ruling on it. A *variant* changes the
model, the bed judges every shape under it, and the report says what moved against the model as
written. Because no claim names a scope kind or a binding kind (a test holds that), a change to one
property reaches every sentence that rests on it.

### Running it

```bash
python3 -m build_tools.semantic_model.experiment --list
python3 -m build_tools.semantic_model.experiment --variant class-is-not-closed --examples 2
python3 -m build_tools.semantic_model.experiment --variant parameters-stay-declarable --stage ruled
python3 -m build_tools.semantic_model.experiment --sweep --top 15
```

`--stage` is the stage the baseline is judged at, and the variant too unless it names its own.
The whole sweep takes about 5 seconds.

### Reading the report

The header gives the variant's question, its overlay, the stages, and two warnings: the variant's
verdicts are **derived, not measured** (no compiler implements it), and the shapes are the
baseline's (a variant that would make new shapes writable is not re-enumerated). Then each shape
whose status or verdict changed falls in one class:

| Class | Meaning |
|---|---|
| new clash | two claims now give the shape two answers; the class names them |
| new gap | no claim answers it any more; the class names what answered at baseline |
| run->refuse, refuse->run | the verdict turned |
| run->other | it still runs, and writes another binding |
| refuse->other | it is still refused, with other codes (often a second code dropped or added) |
| now derived | a clash or a gap at baseline has one answer |

Each class shows a rendered program, its baseline and variant verdicts, and what today's compiler
and python printed for it. Where the shape runs under the variant, the class says how often the
output the model predicts equals python's. "Same judgement, other claims" counts shapes whose
answer stayed and whose derivation moved.

`--sweep` flips each boolean cell of both tables once (58 flips: a value that differs by stage is
one cell per stage) and ranks the flips by the shapes they change at either stage.

### What the bed found

| Variant | Shapes changed (today) | What moved |
|---|---|---|
| `baseline` | 0 | the control |
| `lambda-can-declare` | 0 | 72 derivations only: see 2 below |
| `comprehension-is-a-function` | 81 | 81 walruses that run (as in python) are refused SPY0621 or SPY0225 |
| `class-is-not-closed` | 1,113 | 100 new clashes; 10 nonlocals run that python refuses; the rest drop SPY0606 or change code |
| `let-immutable-now` | 975 | run->refuse: #1974's part of the 2,350 |
| `parameters-let-like-now` | 1,375 | R-TB's part of the 2,350 (1,052 run->refuse; 323 change code) |
| `parameters-stay-declarable` | 0 (281 at ruled) | undoes the 2026-12-09 ruling: SPY0225 -> SPY0621 for a bare store to an enclosing parameter |
| `pending-rulings-landed` | 2,350 | the baseline judged at `ruled`; the same 2,350 the gate counts |
| `method-store-is-local` | 84 | SPY0606 -> a new local; all 84 print what python prints |

The sweep's largest flips are the expected ones (a `def` that is not a function leaves 5,124 shapes
with no answer; a block that is a function changes 3,201; a closed `def` changes 1,927).
The findings are smaller:

1. **R-TB's "`let`-like" was two properties, and the text used one of each.** Ruled, a parameter
   could not be rebound, so `nonlocal` over it was SPY0225 "because a `let` is never written from
   another function". A bare store to the same enclosing parameter was still SPY0621, where the same
   store to an enclosing `let` is SPY0225. The two sentences agreed by accident: both are refusals,
   and two refusals never clash, so only the code (N7) showed it. **Ruled by the owner on
   2026-12-09: "SPY0225 like a let".** `param.declarable` is now false at `ruled`, which moves 281
   shapes from SPY0621 to SPY0225 and none at `today`; `parameters-stay-declarable` is the undo.
   `rebindable` and `declarable` still differ for a `let` today (rebound by its own function,
   never written from another), so both properties stay. The claim `declaration-over-fixed` now
   always fires with `never-written-from-another-function` and the same code; it still decides
   alone under a variant in which a binding is declarable but not rebindable.
2. **`declares` decides nothing.** No shape puts a declaration in a scope that cannot hold one
   (Layer S), so no claim refuses one, and the one claim that reads `declares`
   (`cannot-declare-crossing`, the lambda's walrus) always fires with `crossing` and the same code.
   Every `declares` flip changes no verdict. The property is real, but only a statement form in a
   lambda would test it.
3. **"`nonlocal x` names a local of an enclosing function" means function, not scope.** With the
   class open, `nonlocal x` in a method over a field or a static member is both run (the nearest
   enclosing binding) and refused (the method is not nested in a function): 100 clashes. The model's
   `near` is the nearest enclosing open frame, which equals the nearest enclosing function only
   while no other open frame binds.
4. **A Python 3 comprehension is not a function for the walrus.** Making the comprehension a
   function refuses 81 walruses that python runs, because PEP 572 binds the walrus in the
   containing function. The model as written agrees with python.
5. **The pending rulings are exactly their table cells.** `let.rebindable`, and
   `param.rebindable` with `param.declarable`, at `ruled` account for all 2,350 shapes, with no
   overlap between #1974's and R-TB's.

### Adding a property or a variant

- **A property**: add it to every row of its table (a test requires one property set per table),
  read it in `facts()` or in a claim through `f.has(kind, prop)`, and mutation-test the claim that
  reads it. A value that a pending ruling changes is a dict with one value per stage, not a pair of
  `now`/`pending` claims. A cell no sentence states goes in `UNWRITTEN`.
- **A claim**: read properties, never a kind's name. A claim whose cited sentence names one
  construct and nothing else may be exempted in `NAMES_A_KIND`, with the reason; none is today.
- **A variant**: add a `Variant` to `VARIANTS` in `variants.py` (property values, a value for one
  stage, claims disabled or added, resolutions dropped or added, a stage). The tests run every
  registered variant. Pin a result only after reading its examples.

### Limits of the bed

- **The shapes are fixed.** A variant is judged on the baseline's 8,454 shapes. A lambda that holds
  statements, or a declaration in a comprehension, is not among them.
- **Derived, not measured.** A variant's verdict is what the claims say under it. Where it runs,
  the python twin is the only observation.
- **One flip at a time in the sweep.** Combinations are named variants.
- **Not expressible yet:** "a block is a scope that hides its locals from the rest of the
  function". It needs a *region* (where a binding made in a block can be read), which is piece 2's
  vocabulary; no shape in piece 1 binds in a block or reads after one.

## How it relates to what exists

- **Axioms and laws** stay the reason for a claim. A claim cites its law.
- **A ruling** becomes a change to the model: a new claim, a new condition, or a new row in the
  definitions. The model then says which programs the ruling changes, before it lands.
- **The rule table** for reads is the model's next target: its 134 rows should come out as derived
  answers, and the rows the model cannot derive are the special cases worth looking at.
- **The C# differential harnesses** stay the place where large pools of programs run. The model
  needs only one program per shape.
- **`check_rulings.py`'s collision check** compares recorded cases. The model compares sentences
  over generated shapes, which is the same question without the hand-listed coordinates.

## The pieces, in order

Each piece has the same shape: units from Layer S, a few rows of definitions, the claims, the
enumeration, a measurement, and a list of findings for the owner.

| Piece | Questions it answers | New definitions | Sources |
|---|---|---|---|
| 1. Stores (done) | Which binding does a store write, or why is it refused | function, closed, declares | N6, R-QS, R-RK, R-SZ |
| 2. Reads and visibility | What a bare, qualified or aliased name means at a position | region (whole scope or from the declaration), spelling | N1, N2, N4, N5, N7; the 134-row table |
| 3. Readiness | Whether a value is initialized when read, and in what order initializers run | phase of a slot (now, at call, at iteration, at load), host | N3 and its residue |
| 4. Members | Static, instance and `const` members; inheritance; nested types; generic statics | member kind, receiver, host identity | classes, inheritance, static_methods, R-KG |
| 5. Control flow | Reachability, definite assignment, narrowing | flow edges per statement | walrus, type_narrowing, match |
| 6. Types | Assignability, nullability, common type, overloads | the type lattice | nullable_types, generics, overload_resolution |

Pieces 2 and 3 reuse piece 1's frames and add facts. Piece 6 is the largest and is better started
after the others have settled the vocabulary.

## Limits

- **It is bounded.** Three frames and two bindings. A clash that needs four is not seen.
- **A block's form varies only where it holds the store.** A block with a frame below it is an `if`
  body; the full product of forms over every block would be 12,180 more shapes. Five statement
  bodies are left out (`elif`, the `else` of a `while`, a `for` and a `try`, and `defer`, which has
  no python twin and runs at scope exit); `BLOCK_SLOTS_LEFT_OUT` gives each reason, and a test
  checks the forms and the omissions against Layer S. Of the expression positions in a header,
  only the `if` and `while` tests are modelled; a `for` iterable, a `match` subject, a case guard,
  an `elif` test and a `with` item are not.
- **A claim is a reading of a sentence.** The guard is written by hand, and a reviewer checks it
  against the sentence it cites. The model catches a wrong reading only when the compiler disagrees.
- **Stage 2's syntax is not modelled.** The `ruled` stage applies pending rulings to today's shapes.
- **Only the first error code is measured**, as `ruling_evidence.py` reports it.
- **It is not a proof.** "Derivable" means derived for every shape within the bounds.

## Open for the owner

**Decided (owner):** "The specification states the compiler's current behaviour; where a change is
planned, or the behaviour is a bug or gap, the spec states the aim alongside. So the model's `today`
stage is what the spec's present tense must match, and `pending` claims are aims." This answers
finding 1: the present tense describes `today`, and a stage value or a `pending` claim is an aim the
spec states beside it.

1. Should the model's gate join the commit gate? It runs in the Python job in a few seconds without a compiler. The
   cache goes stale when the compiler changes, and re-measuring takes about 15 minutes.
2. Is the walrus defect (finding 4) a cell of #2425 or a class of its own? (#2844 now holds the block
   positions; #2425 keeps the comprehension.)
