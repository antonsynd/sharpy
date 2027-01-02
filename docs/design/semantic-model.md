# A semantic model of Sharpy

> **Status:** proposal, with its first piece built and measured, its second in slices, and the first slices
> of pieces 4 (members), 5 (control flow) and 6 (types), whose sections name their own gates. Nothing
> here is ruled. The model is `build_tools/semantic_model/`; its gate is `pytest
> build_tools/tests/test_semantic_model.py build_tools/tests/test_semantic_model_variants.py
> build_tools/tests/test_semantic_model_ruletable.py build_tools/tests/test_semantic_model_review.py
> build_tools/tests/test_semantic_model_csharp.py` (279 tests). 270 read the cache and run in about
> 1.5 min (`-m "not semantic_live"`, CI's `test` job); the 9 marked `semantic_live` (build_tools/pytest.ini)
> take about 5 min and run in CI's `semantic-live` job: five re-measure programs with sharpyc and python
> (they skip without a built compiler), three re-measure C# twins (they skip without dotnet; the job
> fails on a skip), and the full sweep against its pruned form.
> The owner's review page is generated from the model, never written by hand: `python -m
> build_tools.semantic_model.review --out <dir>/index.html` (its decision cards carry the owner's
> questions below with every number computed at generation time). Measured
> @ 1ac62e77d against CPython 3.15.2; the block forms (@ 66150144), the reads (@ bf60791f,
> 29072df0 and 4f295370), the class members below their method (slice 5, @ f59d479a) and the
> declared reads (slice 6, @ 09e2042d), the nested binders (slice 7, @ fdb5a69b) and ruling 2's
> shapes (@ 8d14a736) were measured later with the same compiler source (`git diff 1ac62e77d
> 8d14a736 -- src/` is empty), so the cache keeps the sha 1ac62e77d.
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
| **D. Definitions** (`SCOPE_KINDS`, `BINDING_KINDS`, `FRAME_GRAMMAR`, `facts()`) | The properties a rule may refer to: is this scope a *function* for stores, is it *closed* to the bodies inside it, can a declaration be written in it; is this binding a *variable*, can it be *rebound*, can another function write it after a *declaration*, can a nested scope *reach* it | One row per scope kind and per binding kind; a value may differ by stage | A flipped cell that moves a shape turns the gate red: 82 of the 205 boolean cells do; the 123 that move none are listed with their reasons (`test_every_cell_moves_a_shape_or_says_why`: 99 no judgement of a shape reads, 24 another claim masks); no claim names a kind. The 205 are the boolean cells of the tables `Model` holds, which `experiment.flips` flips; three things the claims read act as booleans outside `Model` and are not in them, so no flip reaches them and this guard does not cover them: membership in `BLOCK_FORMS` (a region is a block's declaration) and in `WALRUS_HEADERS` (a region is a walrus header), and each cell of the `WALRUS_SITES` table (definite assignment at a walrus header's site, as measured) |
| **C. Claims** (`CLAIMS`) | One record per sentence of the specification: a guard over the facts, a verdict, the sentence it encodes | The spec and the rulings | Every claim decides at least one program |
| **M. Measurement** (`measure.py`) | What the compiler and python did with each program | `sharpyc run`, CPython | Cached with its sha |

A claim does not know the other claims exist. `judge()` applies all of them to a program shape:

- **one verdict**: the answer is *derived*, and the claims that fired are its derivation;
- **no verdict**: the specification is silent (a *gap*);
- **a run against a refusal, or two runs that write different bindings**: two sentences disagree
  about a program that can be written (a *clash*).

Two refusals never clash. A program can be wrong twice, and the compiler reports the one it reaches
first.

Two claims answer by judging another program: a read under a declaration reads what the declaration
names (the same program with the `global x` / `nonlocal x` as the use), and a walrus does what its
store does. Where that judgement is a clash or a gap, the claim passes it on (`unsettled`): the outer
program is a clash or a gap too, never a derived refusal that agrees with any code. No variant leaves
one unsettled (`test_no_answer_rests_on_an_unsettled_one`).

### The three ways a clash is settled

Each is recorded as data, and no other way exists in the model.

1. **The shape cannot be written.** Layer S proves it (no expression contains a statement, so a
   lambda cannot hold a `global`), or the compiler refuses the nesting and the refusal is measured
   (`EXCLUDED`: a class in a def is SPY0708, so a method's `nonlocal` reaching past its class into a
   function needs no rule).
2. **One sentence gains a condition.** A `Resolution` names the claim that yields, the claims it
   yields to, and whether another sentence already states the condition (`text`) or only the
   compiler does (`compiler`). The gate removes each resolution in turn and requires a clash, so an
   unnecessary one cannot stay. A winner yields its loser wherever its guard holds, even where
   another resolution removes the winner itself: the claims that fired are read once, before any
   removal, so the order of the resolutions changes nothing. The rule is not transitive: `crossing`
   yields to `bare-store-writes-module`, which yields to `member-not-bare`, so a member's bare store
   is refused SPY0606 alone. Re-reading the winners after each removal would add the first loser's
   code as a second refusal code on 144 shape-stages (111 such stores at ruled; 33 a module `let`'s
   `global`, SPY0340, today) and change no other verdict. The compiler reports one code, so it cannot
   tell the readings apart; the model keeps the simultaneous one, which needs no order
   (`test_the_resolution_order_changes_nothing`).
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
**History, 2026-12-11:** the owner ruled "keep params reassignable", so the parameter half of these
counts no longer moves at any stage; at `ruled` only the `let` half does (975 of the store shapes
in all; see the experiment bed, finding 1).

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

## Piece 2: a read of a bare name

Piece 2 asks which binding a bare `x` reads, and when. It reuses piece 1's frames, facts and
judgement; a read is one more use, `read`, and the reads and the stores share one `facts()` and the
same tables. It is built in slices, each measured before the next: (1) reads of the function's own
binding, an enclosing function's and the module's, with order and capture; (2) regions;
(3) class-body names, module names and builtins; (4) the rule table as a second oracle.

### The vocabulary

Every new word is a table property, not a condition inside a claim.

| Table | Property | Meaning | Source |
|---|---|---|---|
| `ORDERS` (new) | `precedes` | The binding is written before the use (`above`) or after it (`below`): below the read in its own function, below the nested def (or lambda, comprehension, block) that holds it in an enclosing one, below the functions at module level | N5, N1 |
| `SCOPE_KINDS` | `ordered` | A local is visible from its declaration on (N5); a class body's and the module's names throughout (N1). With `precedes`, it defines `Facts.visible_at` | N5, N1 |
| `SCOPE_KINDS` | `late` | A function made here reads an enclosing binding when it runs (by reference, "as in a C# closure"), not when it is made | variable_scoping.md |
| `SCOPE_KINDS` | `hides` (slice 2) | A binding that belongs to it is not visible after it ends: "block hides its locals" is `block.hides` | N5; variable_scoping.md, Block Scoping |
| `REGIONS` (new, slice 2) | `holder`, `certain`, `target`, `unbinds`, `python_local`, `rebindable`, `fixed_code`, `slot` | A construct before the read binds `x` inside it: a declaration in a block body of each of the nine forms, a `for`, `except ... as`, `with ... as` or `case` binder, a comprehension's target or walrus. Its scope kind, whether every completed run binds it, whether S2 names it, whether python deletes it, whether python makes it a local of the whole function, whether a store in its body writes it and the code it is refused with where not, and its Layer S slot | N5, S2, R-QS, the interim refusal |

Piece 1's `var_after` kind is now a `var` placed `below`, and `reachable` is no longer a column of
`BINDING_KINDS`: it was a property of the place, not of the kind. Shape keys are unchanged
(`def:var_after`), and every one of piece 1's 8,454 judgements is identical, raw and resolved, at
both stages, as are its rendered programs and predictions.

### Shapes and bound

A read is `print("r", x)` in a def or an `if` body, `g: () -> int = lambda: x` then `g()`, or
`[x for _k in [0]]`. Each binding prints its own value (the module 10, frame *i* 20 + *i*, a
rebound frame 40 + *i*), so the output says which binding was read, and when. The bound: up to three
frames of def, `if` body, lambda and comprehension below a def or a class body (slice 3), up to
**three** bindings (own, enclosing and module together is innermost-wins), the module binding none,
a `var` above or below the functions, or a `const`; a def binding none, a `var`, a `let`, a
parameter, or a `var` below. A frame that binds a `var` and makes a def or a lambda may store `x`
again after making it and before running it (`+rebound`): late binding. That is **1,168 read
shapes**, all measured.

### Claims

| Claim | Stage | Says | Source |
|---|---|---|---|
| `read-own` | always | the read sees its own function's visible binding | N5 (a parameter: unwritten, measured) |
| `read-enclosing` | always | it sees an enclosing function's visible binding, when it runs (`late`) | variable_scoping.md: "Reads need no declaration"; the capture is by reference |
| `read-module` | always | it sees the module's binding, above or below; once ruling 2 lands, a module variable only under `global x` in the function or a def around it (BINDING_KINDS `bare`) | N1; ruling 2 (owner, 2026-12-11) |
| `read-unbound` | always | no visible binding: SPY0200 | variable_scoping.md; N5 |
| `read-above-own-binding` | pending (#2425) | above its own function's binding, with an outer one visible: refused | R-KX |
| `interim-no-module-below` | now (#2425) | the function (or one enclosing it) binds `x` where the read does not see it: a module variable below the function is never bound in its place (SPY0200) | variable_scoping.md, "Interim refusal, until N5" |
| `read-region-unready` (slice 2) | always | a region's binding is seen after its construct but may be unbound: SPY0200 | variable_scoping.md and N5 on a comprehension's walrus |
| `binder-reuses-local` (binders ruling; removed 2026-12-13) | pending (owner, 2026-12-11) until design B | a bare binder target reuses a visible local or parameter (or an enclosing binder's target), read after the construct: refused; it replaced S2's `target-reused-read-after`. Design B (2026-12-13) makes every binder target fresh, so the claim lives only in the counter-variants `binders-no-reuse` and `binders-ignore-module` | the binders ruling |
| `read-past-later-enclosing-binding` | pending (#2425; owner, 2026-12-10) | a nested function's read past a binding its enclosing function makes below the nested def: refused | R-KX, extended by option (a) |
| `binding-under-declaration` (ruling 2) | always | the name a function declares `global` is a binder's target or a block's annotated declaration in it: SPY0623 | R-MI; R-RK; measured |

No sentence is both a store's and a read's. `member-not-bare` ("methods cannot read or write
class-body names") was expected to become the first two-use claim in slice 3; it did not, because
the read half needs no claim (slice 3, finding 1).

### Results (slice 1)

| | Count |
|---|---|
| Read shapes | 1,168 (all measured: 1,098 run, 70 are refused) |
| Claims | 6 for reads (25 in all); one reads a cell no sentence states (a parameter is visible from the top of the body) |
| Clashes before any resolution | 847 shapes today, 914 as ruled, in 5 and 7 classes |
| Resolutions | 5 for reads (9 in all), each with a sentence; the gate requires a clash without each, at either stage |
| Read shapes with exactly one answer, today and as ruled | 1,168 |
| Model equals compiler | 1,168 of 1,168 |
| Running reads that print something other than python | 204, in two named classes |
| Reads the pending rulings change | 176 (#2425) |

The raw clashes are all one sentence, N1's "the innermost scope wins", missing from the claims that
see farther: own against enclosing (141), own against module (144), enclosing against module (327),
all three (207); and the interim refusal against the module read (28). As ruled, R-KX against the
enclosing or module read adds 164. Each is settled by a `text` resolution: the innermost-wins
sentence, the interim refusal's own condition, and R-KX's.

### What slice 1 found

1. **A read above the function's own binding reads the outer one today.** With an outer binding
   visible, `print(x)` above `x: int = 20` in the same function runs and prints the outer value
   (148 shapes); python raises UnboundLocalError. R-KX (#2425, ruled, not landed) refuses it; the
   model counts the 164 reads it changes. Class `R-KX pending (#2425)` in the gate.
2. **A nested function reads past a binding its enclosing function makes below it.** `def inner():
   print(x)`, then `x: int = 7` in the enclosing function, then `inner()`: Sharpy reads the module's
   (or a farther function's) `x`; python reads 7 (52 shapes), or raises NameError where the nested
   function runs first (4). This is #2425's comment 7462820377 (lane:silent-wrong), R-KX's sibling.
   The text derives what the compiler does (N5: not visible from above its declaration; N1: the
   module's is), so the model equals the compiler and the gate names the class.
3. **The interim refusal hides 12 of those.** Where the module's variable is declared below the
   functions, the interim rule refuses the same nested read (SPY0200). It is a `now` claim: once
   #2425 lands R-KX and retires it, the model derives a read of the module for these 12, which
   python reads as the enclosing binding. As written, R-KX covers a read in the same scope only, so
   the ruled text turns 12 refusals into silently different values. Owner question 3, decided
   (a) on 2026-12-10: R-KX reaches the nested read ("R-KX reaches a nested read" below).
4. **Late binding agrees.** A frame that stores `x` again after making a nested def or a lambda,
   and before running it, is read at its new value, as in python and C#: all 220 rebound shapes
   equal the compiler. Capturing by value instead (`capture-by-value`) changes 106 outputs, none to
   python's.
5. **Order is one property, not a kind.** `var_after` was a kind with `reachable` false; it is a
   `var` placed `below`. `SCOPE_KINDS.def.ordered=False` and `ORDERS.below.precedes=True` now move
   the same 520 of slice 1's shapes, as they should: the definition of "visible" is their
   conjunction. (Over all shapes they differ, 737 against 690, on regions only: 60 reads after a region
   move with `def.ordered` alone, since a region is placed by its construct, not by `ORDERS`; 13
   with the module's variable below move with `precedes` alone, since the module is not `def`.)

### Slice 2: regions

A region is written in the first function, and the read follows it there (to the rest of the
function), or in a def or a lambda made after it (to nested functions); the function binds a
`var` above the region or nothing, and the module binds nothing or a `var` above or below. A
walrus region over a visible binding is piece 1's store and is left out. **255 shapes**, all
measured (171 run, 84 refused). The region's binding prints 50 + *i*.

| | Count |
|---|---|
| Clashes before any resolution | 126 today, 111 as ruled: the slice-1 classes again, and S2 against each farther read |
| New resolutions | 3 (S2 over the own, enclosing and module read) |
| Model equals compiler | 255 of 255 |
| Running reads that print something other than python | 156, in three named classes |
| Reads the pending rulings change | 75 |

**Findings.**

1. **A comprehension's target is not one of the interim rule's "block-scoped positions".** The
   first measurement found one divergence: a read after `[x for x in ...]`, with the module's
   variable below the function, runs and reads the module's. The interim sentence lists the block
   statements only, and python too keeps a comprehension's target out of the function's locals.
   The rule rests on a property of python's, so it is a column (`python_local`), false for the
   comprehension's target only, and the model then equals the compiler everywhere.
2. **Every block hides, every hidden binding reads outward.** Each of the nine block forms and the
   four binders hide their binding; with an outer binding visible, the read after prints the outer
   value: 108 shapes held by the `block-scoping-*` rows of `deviations.yaml`, 36 by
   `construct-target-reuses-outer-name` (S2, which refuses them once #2425 lands: 45 shapes move at
   `ruled`), and 12 by no row (finding 3).
3. **A `case x:` capture is a target S2 does not name.** It reuses an outer name and leaves it
   unchanged, where python rebinds it (12 shapes). #2425's comment 6664438945 lists match-capture
   cells, but S2's sentence names `for`, `except` and `with`, so the ruled model still runs them.
   The sweep shows the change: `REGIONS.match-capture.target=True` refuses 15 at `ruled`. Owner
   question 4.
4. **The interim rule's retirement reads 30 module variables in a block local's place.** With the
   module's variable below the functions, a read after a block's declaration is refused today and
   reads the module's value once #2425 lands; the `block-scoping-*` rows already state that
   outcome ("prints the OUTER value"), so this is the rows' text, not a new class.

### Slice 3: class-body names, the module, builtins

A class body binds `x` as a field, a static member or a `const` (or nothing), and the read is in a
method, or in a def, block, lambda or comprehension below it; the module binds as in slice 1. A
read in the class body's own positions (a field initializer, a property or enum default) runs at
load and is piece 3's, so a chain with no function in it is skipped. **636 shapes**, all measured
(563 run, 73 refused: 48 by `read-unbound`, 25 by the interim rule). The total is 10,513.

| | Count |
|---|---|
| New claims, resolutions or properties | 0 |
| Clashes before any resolution | 370 today, 412 as ruled: the slice-1 classes again |
| Model equals compiler | 636 of 636 |
| Running reads that print something other than python | 78, in the two slice-1 classes (62 R-KX, 16 a later enclosing binding) |
| Reads the pending rulings change | 87 (79 R-KX, 8 the interim's retirement) |

**Findings.**

1. **"Methods cannot read class-body names" is already `closed`.** No claim was added: a closed
   frame's binding is never an enclosing binding, so a method's read of a member it does not
   qualify falls through to the module (it reads the module's value) or to `read-unbound`
   (SPY0200, with the steer "class-body names are not visible ..."), as the compiler does. The
   read half of `member-not-bare` is derived, and the claim stays a store's.
2. **Opening the class changes 135 reads, none to python's value.** The bed's `class-is-not-closed`
   now also answers "class-body names bare in methods, for reads": 54 refusals run and 81 module
   reads read the member instead; python reads the module (or raises NameError) in every one.
3. **`class.ordered` and `class.late` decide nothing within the bound.** Their flips change no
   shape: a member was never placed below (slice 5 places one, and `ordered` still decides nothing
   alone), and a class body makes no function that runs later. Only a read in the class body's own
   positions (piece 3) can test `late`.
4. **Builtins are not needed for a bare name's read.** The chain ends at `read-unbound` (SPY0200)
   for every shape; a builtin's name is a different spelling (a qualified or aliased name), left to
   the rule-table slice.

### Slice 4: the rule table as a second oracle

The rule table (`src/Sharpy.Compiler.Tests/Conformance/name-resolution-rules.txt`) gives each
generated cell of the C# name-resolution pools a tag and a rule. `ruletable.py` reads the table's
own cell dump (the C# test `RuleTable_EveryCellHasOneRow_AndEveryRowACell` with
`NAME_RES_RULE_TABLE_DUMP=FILE`), re-checks that each of the Read section's 6,271 cells matches
exactly one row with that row's tag and rule, and maps each cell to a model shape where the model
writes its program. The generator's meaning of each axis (`Read.cs`, `Generator.cs`) decides the
map: `target` is the binding the read is about and `outer` a second binding of the name (a module
binding above the class, or a local of the reading function: a parameter, or an enclosing
function's local bound above the nested def); `order` places the **target's** declaration against
the reader, never the outer's. A lambda called where it is made maps to the stored lambda's chain:
no mapped shape rebinds, so when it runs is unobservable.

`measured/ruletable.json` holds one entry per row; `test_semantic_model_ruletable.py` holds it to
the table (an unmapped row, or an entry whose row is gone or edited, is red), to the model at the
row's stage and to the cached measurements. A row speaks for `today`; a cell the differential
allowlist holds as a known red would speak for `ruled`, and no mapped cell is one.

| | Rows | Cells |
|---|---|---|
| Derived: the model's verdict, and the compiler's, is the row's | 10 (8 before slice 5) | 104, on 78 shapes (72 on 54 before slice 5) |
| Outside the bound | 123: 55 load-time positions (piece 3), 35 spellings, 13 routes, 10 binding kinds, 9 member relations, 1 host | 6,167 |
| Disagree | 0 | 0 |

The derived rows: N1's three rows for a function body, a nested function, a lambda and a
comprehension element over a module variable or constant above or below (lines 31, 32, 35);
N1-innermost's two rows for a parameter or an enclosing local over a module or class-body binding
(54, 55); N1-methods, a method's bare read of a member with nothing outside (58, SPY0200, which
`closed` derives: slice 3, finding 1); and R-Y's two rows, the same read with a module binding
outside, which reads it (122, 131). An outside row's reason is the one most of its cells have;
each entry also tallies every cell's reason.

**Findings.**

1. **N1-innermost's `order!=Earlier` row is not R-KX.** Its 48 cells are `ClassLocalOuterCell`s
   with the class member declared after the method (`placed.Members.Concat(MemberDecl)`), read
   through a parameter, an enclosing local bound above the nested def or lambda, or a comprehension
   or lambda variable: the read is never above its own function's binding. None is on the
   differential allowlist, so today's compiler reads the local in all 48; the model derives the
   same for the 12 shapes of its `order=Earlier` sibling (line 55), and `class.closed` makes the
   member's place irrelevant. R-KX's cells are in the Local section: `MustRefuse
   N5-declared-later ... outer!=@TypeLevel,None ... mark=above`, 165 cells, 153 of them allowlisted
   `SilentWrong # #2425 missing-refusal`, which is the model's pending `read-above-own-binding`. No
   table-against-ruling disagreement.
2. **The Read header miscounts its rows.** Line 20 reads `# --- Read: 134 rows, 6271 cells ---`;
   the section (lines 21 to 160) has 133 data rows (lines that are neither blank nor `#`), and has
   had since the file's first commit (cc420923). The cell count is right: the dump carries 6,271
   Read cells of the `NameResolutionDifferentialTests` pool. No test reads the header.
3. **Cheap extensions, by rows gained per shape.** (a) A class member below its method
   (`static` and `const` placed `below`): about 288 shapes, brings lines 52 and 126 (20 cells) in,
   and would measure finding 1 directly. Done in slice 5. (b) A module `let` above: about 411 shapes, lines 153 and
   154 (`MayRefuse kind:SPY0340`, 17 cells). (c) A module constant below: about 411 shapes, no new
   row (its cells are in lines 32 and 35). The rest is other pieces: load-time positions (piece 3),
   member relations and kinds of a call or constructor form (piece 4).

### Slice 5: a class member declared below its method

The first of slice 4's extensions. A class body's `static` or `const` member may now be placed
`below` the method that reads it (`static_after`, `const_after` in READ_FRAME_BINDINGS; render
writes the member after the method). An instance field below is left out: the rule table places
none. **288 shapes**, one twin per shape with a `static` or `const` member above; every existing
key is unchanged. The total is 10,801.

| | Count |
|---|---|
| New claims, resolutions or properties | 0 |
| Model equals compiler | 288 of 288 (252 run, 36 refused SPY0200) |
| Same observation as the twin with the member above | 288 of 288 |
| Running reads that print something other than python | 32, in the two slice-1 classes (24 R-KX, 8 a later enclosing binding) |
| Reads the pending rulings change | 36 (32 R-KX, 4 the interim's retirement) |
| Rule-table rows newly derived | lines 52 (N1-innermost) and 126 (R-Y), 20 cells; line 58 (N1-methods) maps 12 more |

**Findings.**

1. **Where a member sits does not change what a method reads, today.** The compiler reads the
   module's binding (or refuses SPY0200 with nothing outside) whether the member is above or below
   the method, so N1-innermost's `order!=Earlier` row (slice 4, finding 1) is now measured, not
   argued. The model derives it from `class.closed` alone: a closed frame's binding is never an
   enclosing binding, so its place is never read.
2. **`class.ordered` still decides nothing alone.** Its flip changes no shape at either stage:
   while the class is closed, a method never sees the member, above or below. Together with an open
   class (`class-is-not-closed` plus `ordered=True`) it decides 90 reads, every one with the member
   below: an ordered class body hides the member from the method, which then reads the module as
   python does; an unordered one shows it. So the owner's "allowed to bind, or we enforce ordering
   even here" is a question only once methods see class-body names by bare name.
3. **A member reached through `self.` or `C.` is outside the bound.** The model reads bare names
   only; a qualified read of a member below its method is a spelling (slice 4's `spelling` reason)
   and is piece 4's, with the circular-initializer question that comes with it.

### Slice 6: a read under `global x` / `nonlocal x`

A read whose function, or a def enclosing it, opens with `global x` or `nonlocal x`
(`Frame.declared`; the key gains `+global` / `+nonlocal` after the frame's binding, so every
existing key is unchanged). The bound is the reads' bound with the declaration on a def of the
read's path and only the bindings the declaration is about kept (the module's, and for `nonlocal`
the def that directly encloses the declaring one): **320 shapes**, 11,121 in all.

| | Count |
|---|---|
| New claims | 1, `declaration-reads` (R-RK) |
| New resolutions | 2, `read-enclosing < declaration-reads` and `read-module < declaration-reads` |
| Model equals compiler | 320 of 320 (108 run, 212 refused: SPY0623 158, SPY0225 54) |
| Running reads that print python's output | 108 of 108 |
| Reads in a lambda, comprehension or def nested in the declaring def | 176, of which 56 run |
| Reads the pending rulings change | 7 (`nonlocal` over a binding below the nested def: SPY0200 and SPY0623 today, SPY0623 alone once the interim retires) |

**Findings.**

1. **A declaration gives a read the meaning of the declaration.** The claim does not restate the
   declaration rules: it judges piece 1's shape with the declaration as the use and reads the
   binding it names, or refuses with the declaration's own code. So a read under `nonlocal x` over
   a `let` is refused SPY0225 because the declaration is; the read adds no code of its own.
2. **A declaration reaches the scopes nested in its def.** A lambda, comprehension or def inside the
   declaring def reads what the declaration names (56 run, as python does). The variants
   `outer-reads-need-a-declaration*` below rest on this.
3. **The parameter what-if gains 28 reads.** Under `parameters-let-like-now` a `nonlocal` over a
   parameter is refused, and so is each read under it: 1,403 shapes (1,080 run -> refuse).

### Slice 7: a binder nested in a binder

The owner's ruling of 2026-12-11 counts a binder target in scope as a local that a nested binder
may not reuse (`[[x for x in row] for x in rows]`, a `for x` inside a `for x`). No shape had two
binders, so this slice adds them: a binder of `x` written in another binder's body
(`Frame.inner`; the key's region gains `(inner)`, `def<for-target(with-as)>`, every existing key
unchanged), in a def before the read, with `x` bound above them by the def or not and by the
module or not. Five binders (BINDERS: `for`, `except ... as`, `with ... as`, `case`, a
comprehension's `for`); a comprehension holds only a comprehension. **84 shapes**, 11,205 in all.

| | Count |
|---|---|
| New claims, resolutions or properties | 0 (the inner binder is hidden after the outer construct, as every binder is) |
| Model equals compiler | 84 of 84 (63 run, 21 refused SPY0200) |
| Running reads that print python's output | 3 of 63 |
| Running mismatches | 60, in the outer binder's class: 45 a reused construct target, 15 a match capture |

**Finding.** Nesting a binder changes nothing today: the read after the outer construct sees what
it would see with the outer binder alone, and the compiler agrees on all 84 (no CS0136 from
nested C# loop variables: the lowering names them apart). Python prints the inner binder's value
in 60 of them.

### Slice 8: the rulings no shape decided (open item 21, 2026-12-13)

The goal is that every answer about behaviour is derivable from the model and checked against
measurement. Item 21 listed rulings the model stated but no shape exercised. This slice adds
`binding.reach_configs()`. The shapes are appended last, so no earlier key changes, and they are
measured like every shape: sharpyc today, CPython 3.15.2, and the C# twin where one exists. **72
shapes**, 13,366 in all.

| Family | Shapes | What it decides |
|---|---|---|
| A binder in a def nested in one that binds `x` (or not), under a module `var` (or not); the read after it in the nested def | 20 | a binder is fresh in a nested function too |
| A binder over its own function's `let`; over a module `const`; over a module `let` | 15 | a binder shadows a `let`; a module `let` is its `const` twin |
| A store or walrus to a binder's own target in its body, the function binding `x` above (or not) | 14 | binder targets var-like (`with-as.rebindable`); B's exception dropped (`comp-target.rebindable`) |
| A walrus header's name read at each site of `WALRUS_SITES`: an `if`, `elif`, `and`, `or` or `while` test (arms, earlier arm, after), a plain statement | 17 | the construct scope (`holder`), definite assignment, the `elif` start (the earlier arm) |
| A second store to a walrus-made name (in an `if` / `while` body, after them, after a plain statement) | 6 | `(let x := e)` immutable, `(var x := e)` writable (`rebindable`) |

**The machinery.** `Frame.at` holds the use's place against the region's construct. The key appends
`~at` only when it is set. REGIONS gains seven walrus headers (`if-walrus`, `elif-walrus`,
`and-walrus`, `or-walrus`, `while-walrus`, `stmt-walrus`, `stmt-walrus-var`). Each has a per-stage
`holder`: the function today, and as ruled the construct (the enclosing block for a plain statement).
Each also has a per-stage `rebindable`: true today, false as ruled for `(let x := e)` and true for
`(var x := e)`. `WALRUS_SITES` gives definite assignment at each site, as measured. The shapes spell
today's bare `(x := e)`; as ruled their verdicts are the keyword spelling's (as the `var` row's
are).

Three claims are added:

- `binder-body-store`: a store in a binder's body writes the target, or is refused where the cell
  says read-only, with the row's `fixed_code` (SPY0908 for `with`, SPY0704 for a comprehension's target).
- `walrus-name-unassigned`: SPY0600.
- `walrus-name-store`: writes the walrus's name, or its row's `fixed_code` as ruled (SPY0225: `(let x := e)`
  is a `let`).

**Model against the compiler: 70 of 72.** The two others are a store to a `with` target in its
body, which crashes the compiler (`crashes:SPY0908`, Roslyn's CS1656 on the lowered `using` variable;
Python runs it). The model says the refusal it would be. Filed as #2858 (it reproduces only for an
IDisposable manager, a C# `using` variable; a dunder `__enter__`/`__exit__` manager runs).

**Each ruling now decides shapes.** Its counter-variant, judged as ruled over every shape, moves only
this family's:

- `comp-target-exception-kept`: 2 (refused SPY0704 today and in the variant; as ruled `w [1]`).
- `binders-not-landed`: 2 (the `with` body stores).
- `walrus-scope-enclosing-block`: 7:
  - two reads after an `if` and a `while` that would run (r 50);
  - three after an `elif`, `and` and `or` that would be SPY0600;
  - two stores after the `if` and the `while` that would be SPY0225.

The two reads after an `if` and a `while` run today (the class of the 2 fixtures). Disabling the
added claims moves only family shapes:

| Claim | Shapes moved, today | Shapes moved, as ruled |
|---|---|---|
| `binder-body-store` | 9 | 13 |
| `walrus-name-unassigned` | 5 | 2 |
| `walrus-name-store` | 0 | 4 |

There is no clash and no gap at either stage. `stage2-not-landed` keeps a walrus header today's bare
walrus: the function's `var`, with no codemod to `(let x := e)` without Stage 2.

**Against python and C#.** Today, 25 running shapes print something other than Python:

- 12 reads after a binder in a nested def, and 4 after one over its own `let`, and 4 over a module
  `const`, each in its binder's class (`construct-target-reuses-outer-name`, the match-capture
  cells). Python's target is the nested function's local, or the function's variable; an `except`
  target is deleted (UnboundLocalError).
- 5 stores in a binder's body over the function's `var`: the store writes the fresh target, so the
  function's `x` is unchanged (f0 20; Python f0 1). This is a new named class, the same deviation row.

As ruled the residue is 32:

- the 24 reads;
- the 6 body stores;
- the 2 walruses onto a comprehension's target, which run where Python refuses (SyntaxError).

Moving today -> ruled: 19 (9 refused that run, 7 that run refused, 3 to another refusal). C# twins:
35, the reads (a walrus header and a bare store have none). Of the 30 outside a module `let`:

- 5 agree;
- 21 are Sharpy's and C#'s where Python differs;
- 4 differ all three ways: a statement binder over its own `let`, which C# refuses (CS0136) where
  Sharpy shadows and Python rebinds.

**Left out, and why:**

- A binder in a lambda or a comprehension host: an expression holds only a comprehension's target,
  which slice 7 has.
- A walrus header under a visible binding of the name. Today a bare walrus there is a store: over a
  module `var` it is SPY0621, measured, and the 5 shapes were dropped. A keyword walrus over an outer
  name is spelled by no program today, so the `elif` start's "hides nothing" decides no measurable
  shape. The earlier arm is in the bed only over nothing (SPY0200).
- A closure over a loop target or a `while` test's name per pass (item 4 of the brief). The bed has
  no call-later axis. Both stay measured probes (`CLOSURES`, `WALRUS_WHILE_CLOSURE`), and the review
  page's tie says so.
- The class-body rulings: no member axis decides a verdict.

The literal counts of the earlier slices are kept over the shapes before this one: `CORE` in
`test_semantic_model.py`, and `ALL` in the variants and C# gates. Each count keeps the meaning its
docstring gives it, and `test_open_item_21_*` pin this family's.

### The binders ruling (owner, 2026-12-11)

"`for var x` only, var-like by default": (1) a binder target (`for`, `with ... as`, `except ...
as`, a `case` capture) is var-like; (2) a bare binder target that reuses a name visible as a local
variable or parameter of its function or an enclosing one is a compile error that steers to the
keyworded form, comprehension targets included, and (the same day) a binder's target in scope counts
too, so `[[x for x in row] for x in rows]` is refused; the module's names and class members do not
count; (3) `for var x` (and `with ... as var x`, `except ... as var x`, `case var x`, `[... for var
x in ...]`) introduces a new binding that may shadow, with no `for let x`; (4) it replaces S2.

Modelled as the pending claim `binder-reuses-local` (Facts.binder_reuses_local) in place of S2's
`target-reused-read-after`, with REGIONS `target` now true for all five binders and a new REGIONS
column `rebindable` for point 1 (measured by hand; until slice 8, 2026-12-13, no shape stored in a
binder's body, so no claim read it; `binder-body-store` reads it now). Point 3 has no shape: the parser has no such form (Limits). Its three resolutions
replace S2's. A fourth, `read-module < binder-reuses-local`, was needed by 21 nested binders under a
module variable until ruling 2 (below) made the module variable unseen there; it was removed then,
came back with no-global (2026-12-12), and went again the same day with binders write; design B
(2026-12-13) removed `binder-reuses-local` itself from the model as ruled. The counter-variants that
put the no-reuse rule back carry it.

> **Superseded 2026-12-12 for statement binders** (owner: "i would go for consistency"): a bare
> `for`, `with ... as`, `except ... as` or `case` target behaves like a walrus (section "Binders
> write"); **and that superseded 2026-12-13 by design B** (owner: "B"; section "Declare or write"):
> every binder target, a comprehension's included, is a fresh binding of its construct that shadows,
> and `for var x` is gone. Point 2 (no reuse) holds nowhere as ruled. The 2026-12-11 rule, with the
> morning's module half, is the counter-variant `binders-no-reuse`; without the module half,
> `binders-ignore-module`. The table and findings below are the record of 2026-12-11.

| | Count |
|---|---|
| Shapes that change at `today` | 0 (every prediction of the 11,205 equal before and after) |
| Reads after a binder (single or nested) | 174 |
| Refused at `ruled` by the ruling | 129: 45 after one binder (9 of each kind), all 84 nested |
| ... of which run today | 108; 12 printing python's output (a comprehension's target) |
| Options over the 174 (refused / runs as python / runs otherwise) | (1) today 48 / 18 / 108; (2) S2 extended to `case` 156 / 18 / 0 (163 / 11 / 0 with ruling 2); (3) the ruling 144 / 6 / 24 as decided, 174 / 0 / 0 with ruling 2; (3m) with the module 174 / 0 / 0 |
| Python-mismatch classes at `ruled` | a reused construct target 81 -> 12 and a match capture 27 -> 6 (6 more where python raises NameError); every one left reuses a module name, and ruling 2 refuses them all (SPY0200) |

**Findings.**

1. **The ruling leaves 24 reads that S2 refused.** A binder that reuses a *module* variable's name
   is not counted, so `x: int = 10` at module level with `for x in [50]: pass` then `print(x)` in a
   def prints 10 at `ruled`, where python prints 50 and S2 refused it. The what-if
   `binders-reuse-module-too` refuses all 24 (and 6 that print python's value). **Ruling 2 closes
   it:** with no `global x` in the def, the module's `x` is not seen, so all 30 are unbound reads
   (SPY0200); with `global x`, the binder is R-MI's SPY0623 (5 shapes, measured).
2. **A comprehension's target is refused where python agrees.** 12 running reads after a
   comprehension that reuses the def's own variable print python's output today (python keeps a
   comprehension's target out of the function too); point 2 refuses them by its letter.
3. **The comprehension walrus is unaffected.** It is no binder: `binder-reuses-local` fires on no
   shape whose region is `comp-walrus`, and its `rebindable` cell changes only at `ruled`, by R-QS.
4. **Nested binders are closed.** The open question (does a binder target count as a local for a
   binder nested in it) is ruled yes; slice 7's 84 shapes are all refused at `ruled`.
5. **A `with` target cannot be rebound today: the compiler crashes** (SPY0908, C#'s CS1656 on a
   `using` variable). Point 1 makes the store legal, so the crash is a compiler bug under either
   reading; `rebindable` is false today and true as ruled.
6. **The parser has room for `var`.** `var` is no keyword today (`for var in [1, 2]: print(var)`
   runs); `for var x in`, `with ... as var fh`, `except E as var e`, `case var v` and `[x for var x
   in ...]` are each SPY0104 today, so reading `var` as a keyword only before an identifier changes
   no program that parses.

### R-KX reaches a nested read (owner, 2026-12-10)

Option (a) of question 3: a read in a nested function past a binding its enclosing function makes
below the nested def is refused once #2425 lands, as #2425's comment 7462820377 proposes. Modelled
as the pending claim `read-past-later-enclosing-binding` (`Facts.past_later_enclosing`: no region or
declaration on the way, no own binding, and an enclosing binding after the nearest visible one that
is bound but does not precede the read). `read-module` and `read-enclosing` lose to it; both
resolutions are needed. `rkx-same-scope-only` keeps the rejected option (c) as a what-if.

| | Count |
|---|---|
| Shapes that change at `today` | 0 |
| Reads that change at `ruled` | 128 (48 below a class body): 80 run today (76 print other than python, 4 where python raises NameError) -> refused; 24 refused by the interim rule -> refused by R-KX; 24 SPY0200 with nothing outside -> SPY0200 and R-KX's code |
| Pending reads in all (before ruling 2) | 578 (275 R-KX, 128 this, 129 binders, 39 interim retired, 7 declared) |
| The later-enclosing class at `ruled` | 80 running mismatches -> 0 |

**What still differs from python once every ruling lands** (R-KX, the binders ruling and ruling 2,
with the interim refusal retired; `test_what_still_differs_from_python_once_the_rulings_land`): of
today's 530 running reads that print something other than python, 449 are refused at `ruled` and
**81** remain; no read refused today joins them. All 81 are `block-scoping-*`: a declaration in a
block body that shadows a local of the enclosing function, read after the block, which ruling 1
decides is right. Before ruling 2 there were 159 (135 block-scoping, 18 construct targets and 6
captures reusing a module name); ruling 2 makes the 54 block declarations under a module variable
and the 24 binders unbound reads.

| Class | Of the 530 | At `ruled` before ruling 2 | At `ruled` |
|---|---|---|---|
| R-KX (both halves) | 234 | 0 | 0 |
| a later enclosing binding (R-KX's nested half) | 80 | 0 | 0 |
| `block-scoping-*`: a block declaration shadows an enclosing local (ruling 1) | 81 | 81 | 81 |
| `block-scoping-*` under a module variable | 27 | 54 (27 refused today by the interim rule join) | 0 |
| a reused construct target | 81 | 18 (a module name) | 0 |
| a match capture | 27 | 6 (a module name) | 0 |

### Ruling 2: `global x` for reads too (owner, 2026-12-11; superseded 2026-12-12)

> **Superseded by no-global (owner, 2026-12-12; section "No-global").** This section is the record
> of ruling 2 as it was modelled. Its `ruled` model is now the counter-variant `global-kept` (0
> verdicts differ from `ruled` before no-global); `module-reads-bare` is now the counter-variant
> `module-writes-need-global` (the same model, 0 verdicts differ); `global-each-def-declares-its-own`
> and `binders-reuse-module-too` were removed with the ruling.

"yes for `global x` for both reads and writes of module variables, binders counting only module
variables the function has declared". A mutable module variable is seen in a function only after
`global x`; without it a bare `x` never names the module's variable (with nothing else visible, the
read is a plain unbound-name error, SPY0200). Module functions, classes, constants and imports stay
bare. A binder that reuses a module variable the function declared is refused; an undeclared one
does not count. On a nested def, the owner's lean (same day): "if an outer function declaring
`global x` makes `x` in its body refer to the global one, then a nested def sees the global by
default. this kind of extends from a def being an open scope that its bindings are read as such
from the nested ones". That is the baseline: a nested def, lambda or comprehension reads the
module's variable through the ordinary open-scope rule, with no special case (`Facts.module_seen`:
`declaring` is R-RK's nearest declaration, and the frame grammar puts no closed frame between a def
and a function nested in it). "Each def declares its own" is the what-if
`global-each-def-declares-its-own`. `mod.x` as a qualifier was considered and deferred: new syntax,
a collision with an imported module of the same name, and no Python twin.

Modelled as one per-stage cell, BINDING_KINDS `bare` (true for every kind; `var`: true today,
false as ruled; UNWRITTEN at `ruled`, no spec sentence states it), read by `Facts.module_seen`,
which `outer` and the claims `read-module` and `interim-no-module-below` read. Three generators add
154 shapes (11,359 in all), all measured: 5 binders under `global x` (R-MI), 145 workarounds (a
refused read with `global x` added to the innermost def around it) and 4 writes from a def nested
in a declaring one. The binders under a declaration were today's SPY0623, which no claim gave, so
one claim is added, `binding-under-declaration` (R-MI, and R-RK's annotated block declaration under
`global x`, measured), with two resolutions (`declaration-reads` and `read-module` lose to it).

| | Count |
|---|---|
| Shapes that change at `today` | 0 (every prediction of the 11,205 older shapes equal before and after) |
| Shapes it moves at `ruled` (against `module-reads-bare`, the same model with the module read bare) | 683 |
| Running, refused by it | 170: 131 run today, 92 of them printing python's output |
| Refused, running by it | 75 (130 before ruling A): a walrus that crossed into the module (SPY0621) is a new local, each python's output; a bare store there needs `let` with Stage 2 |
| Refusals that change code | 438 (383 before ruling A) |
| Reads refused, by kind | 60 in a method and 26 more plain reads from a def (all 86 run today and print python's output); 54 after a block declaration of `x` (block scoping under a module variable: 27 run today, 27 the interim rule refuses); 30 after a binder reusing the module name (the binders ruling's 24, and 6 printing python's value) |
| R-KX | 82 reads above their own declaration with a module variable outside are plain unbound reads; R-KX fires on 193 shapes as ruled, its module half only for module constants (41) |
| The rule table | 28 mapped shapes in 6 MustRun rows (lines 31, 32, 35, 122, 126, 131; 42 cells) say a function reads the module variable bare (`test_every_row_speaks_for_today`) |
| C# | 409 twins move; 120 agreed with C# and no longer do; none move toward it (C# reads a static field by bare name) |

**Findings.**

1. **The workaround keeps Python's output where today's compiler allows it.** Adding `global x` to
   the innermost def at or around each of the 131 refused reads that run today: 101 run today and
   print python's output (the model agrees on all 131). The other 30 are refused today under the
   declaration: 18 declare `x` in a block (SPY0623; python: SyntaxError, "annotated name can't be
   global") and 12 reuse it as a binder's target (R-MI, SPY0623; python runs them). So the workaround
   class is "add `global x`", except where the function also declares or binds `x` in a block or a
   binder: there the program must rename.
2. **The residue is only block scoping.** With ruling 2, the 24 module-name binder reads and the 54
   block declarations under a module variable become unbound reads, leaving 81 (ruling 1 below).
3. **R-KX is now simply use-before-declaration** for a module variable: the read above the own
   declaration has nothing outside it to read. R-KX's module half survives for a module constant.
4. **Class bodies and methods.** A method reads a module variable only under `global x`, like any
   def: 60 method reads that run today (all printing python's output) are refused. A class body's
   own reads are outside the bound (piece 3), as is a read at module level.
5. **C# moves away.** Of the 3,194 twins, ruling 2 takes 120 out of C#'s answer and brings none
   in; 42 of them are now "Sharpy alone": Python and C# both read the module's value.
6. **No longer needed:** the resolution `read-module < binder-reuses-local`. Nothing else: the
   claims that decide nothing at `ruled` are the same five as before (`walrus-follows-store`,
   `cannot-declare-crossing`, `declaration-over-fixed`, `nonlocal-not-nested`,
   `read-region-unready`).
7. **The what-ifs** (against `ruled`): `module-reads-bare` 683 (above); `global-each-def-declares-
   its-own` 24, 16 running refused, each printing python's output today; the write options below
   (ruling B chose (c)).

**Outside the model, what ruling 2 contradicts** (the model does not edit them):

- The spec: variable_scoping.md:16 (N1, module-level names visible throughout), :21 (N5's interim
  refusal presumes a bare module read), :22 (N6, `global x` for writing), :32 ("To write a module
  variable from a function, declare `global x`"), :269 ("A module variable declared above the
  function is unaffected: the read binds it, as N1 describes"), :305 ("Reads need no declaration"),
  :353 ("A function reads a module variable declared below it", and its example), :369 ("A *store*
  from a function to a module variable ... needs `global`"); module_system.md:288 (a method reads a
  module variable its own field shadows).
- The rule table: the 6 rows above.
- **Real code (estimated by a regex scan of the `.spy` sources, not compiled; @ 8d14a736):** the
  spy-sourced stdlib, 5 of 61 files, 21 functions, 51 read sites: `math` (`pi`), `re`
  (`IGNORECASE`, `MULTILINE`, `DOTALL`), `random` and `socket` (`_lock`, `_random`,
  `_default_timeout`), `subprocess` (`PIPE`); 2 of its 16 such variables are written somewhere under
  `global` (corrected: the first scan's regex spanned lines and said 3; ruling C's section). The integration fixtures, 93 of 4,122 files, 108 functions, 289 sites: 67 run
  (`.expected`), 25 `.error`; 35 under `scoping/`, 11 `classes/`, 10 `basics/`; for example
  `builtins/iterable_tuple_bridge.spy` (`calls.append(1)` on a module list, a mutation that never
  rebinds), `functions/fibonacci_recursive.spy` (`print(result)`). 19 of their 172 such variables
  are written under `global` (corrected from 25, the same regex). Each needs `global x` in the
  function, or the binding made a `const` where nothing writes it: ruling C makes the stdlib's
  never-written ones `const`.

### Ruling 1: a block declaration shadows (owner, 2026-12-11)

"yes this should run, and it prints 10, because the x inside the block scope is declared and
shadows and then dies at the end of the scope, like Rust". It is today's behaviour, so no verdict
changes, and the spec already says it (statements.md:122, "annotated `x: T = e` declares a new
variable (shadowing any existing one)"; variable_scoping.md:144 and its Block Scoping section,
:147): no cell is unwritten. The model gives it with SCOPE_KINDS `block.hides` and `ordered`; no
claim names it. It stays a stated deviation from Python (`block-scoping-*` in
`docs/deviations.yaml`). Of the 135 block-scoping reads that printed other than python before
ruling 2, 54 shadowed a module variable and are unbound reads under ruling 2; the 81 left each
shadow a local of the enclosing function, and all 81 differ from C# too (CS0136: C# refuses a
local that reuses an enclosing local's name).

### Ruling B: a nested def writes its enclosing def's `global x` (owner, 2026-12-11; subsumed 2026-12-12)

> **Subsumed by no-global** (2026-12-12): any function writes a module variable bare once Stage 2
> lands, so ruling B's case is one of its cells; its undo `nested-write-needs-own-global` was removed.

"bare store writes. it's consistent": option (c). A bare store in a def nested in one that declares
`global x` writes the module's variable; `global x` is the one marker. In the model it is ruling A's
claim (`bare-store-writes-through`, next section): the nearest visible binding is the module's, seen
through the enclosing declaration (`Facts.write_through` returns the module only under
`global_declared`). Measured today and derived as ruled (`def f0(): global x; def f1(): <write>`):

| f1's write | sharpyc today | as ruled | python |
|---|---|---|---|
| `x = 1` | SPY0621 | runs, the module becomes 1 | runs, a new local (the module keeps 10) |
| `x += 1` | SPY0621 | runs, the module becomes 11 | UnboundLocalError |
| `global x; x = 1` | runs, the module becomes 1 | the same | the same |
| `nonlocal x; x = 1` | SPY0623 | SPY0623 | SyntaxError (no binding for nonlocal) |

A redundant `global x` in the nested def is allowed and means the same (row 3 prints what row 1
prints as ruled). `nonlocal x` over it stays SPY0623, as python refuses it; during its deprecation
`nonlocal` keeps today's meaning (ruling A). The rejected options are what-ifs against `ruled`:
(a) `nested-write-needs-own-global` (python's rule): 2 shapes refused, the two above; (b)
`nonlocal-reaches-declared-global`: 1 shape refused -> runs, where python refuses. Neither moves a
C# twin. Both shapes it lets run are refused today, so no running program changes meaning.

### Ruling A: `nonlocal` is retired with Stage 2 (owner, 2026-12-11)

"retire". Once Stage 2 (#1974) requires `let` (or an annotated declaration) for a new name, a bare
store never declares: in a nested def, a lambda (a walrus) or a comprehension it writes the nearest
visible binding of an enclosing function, with no marker; a bare store to a name no visible binding
holds is refused. That is #1974's own design ("bare `=` writes through to the nearest existing
binding", its §5 "keep them out"), which the 2026-11-01 name-resolution principle reversed. The
Stage 2 experiment of the previous hand-back is now the baseline at `ruled`, with ruling B; `today`
is unchanged (0 shapes; `test_what_still_differs_from_python_once_the_rulings_land` checks no
pending claim fires today). (The counts in this section were taken before the module `let` of
the same day; each gains its twins under a module `let`: 658 bare stores through, not 558.)

In the model: two pending claims and four resolutions, no new property. `bare-store-writes-through`
(`Facts.write_through`: the function has no binding of its own, the nearest enclosing binding is
visible with no nearer one passed, and it is writable by a declaration; the module's only under
`global_declared`) wins over `crossing`, `cannot-declare-crossing` and `member-not-bare`;
`bare-store-needs-let` (a store with no visible binding, no code named) wins over `new-local`.

| | As ruled |
|---|---|
| `bare-store-writes-through` fires | 558 (310 store and `x += 1`, 248 walrus), every one refused today (SPY0621), none python's output: python makes a new local, or raises (155 `x += 1`) |
| `bare-store-needs-let` fires | 180 bare stores (92 with no module variable, new locals today; 88 over a module variable ruling 2 hides) |
| `nonlocal-required` (the old rule, rejected) | 556 refused that run as ruled; C#: 96 twins away from C#'s answer (a C# local function writes its capture: `mental:closure-write` prints 1 and 1) |
| `stage2-not-landed` (neither Stage 2 nor A and B) | 738: 558 refused that run, 111 new locals (python's output) refused as ruled, 69 codes |

**How a program that still writes `nonlocal x` is judged at `ruled`:** accepted during the
deprecation with the same meaning, and refused where today refuses it. So its claims stay as they
are, and verdicts with and without it coincide: in all 210 shapes where it runs (154 writes, 56
reads) the program without it does the same; the 1,527 pairs that differ are programs whose
`nonlocal` is itself refused. `nonlocal x` over a declared global stays SPY0623. **`global x` still
decides 88** writes, each reaching the module's variable past an enclosing function's or a class's
binding of the name; since no-global (2026-12-12) it decides no read (under ruling 2 it decided 276:
130 writes and 146 reads). Deprecated with Stage 2, it keeps that meaning until it is removed.

**Left deciding little as ruled:** `crossing` (SPY0621) keeps 49 shapes (6 under ruling 2; no-global
adds the stores to a module variable past a later enclosing binding, and with them
`cannot-declare-crossing` fires again), a bare store from a nested def past a binding an enclosing
function makes below it (R-KX's store half: `def f0: x; def f1: <nested>; x = ...`; python makes a
new local or raises). `nonlocal`'s own three claims (`nonlocal-names-a-local`,
`nonlocal-not-nested`, `nonlocal-bound-below`) retire only when the deprecation ends. The
deprecation path, like `auto`'s, is a compiler work item; its diagnostics are not designed here.
**Not modelled** of Stage 2: its refusal code; tuple and star targets; a type that changes on
write-through (types are outside the model).

### Ruling C: the stdlib's never-written module variables become `const` (owner, 2026-12-11)

"const". No stdlib source is edited by this branch; what follows is measured with sharpyc @
1ac62e77d (src/ unchanged since).

**(i) `const` takes a computed initializer today.** statements.md:303-304: "Constants are declared
with `const` and are assign-once. The initializer may be any expression: a compile-time constant
lowers to C# `const`, anything else to `static readonly`" (its example, :313, is `const ANSWER: int
= compute()`). Probes (`review.CONST_PROBES`, re-measured by
`test_the_glossary_examples_are_measured`): a literal (`math.pi`) runs, `6.283185307179586`; an enum
cast (`AddressFamily.InterNetwork as! int`) runs, `2`; a `Lock()` call used by `with` runs; a
`list` const mutated by `append` from a function prints `[1, 1]`; a `dict` const mutated by a
subscript store prints `{'a': 1}`; rebinding a const under `global` or bare is SPY0225.

**(ii) The 16 stdlib variables a function reads by bare name** (ruling 2's scope):

| File | Name | Initializer | Written under `global` | `const` compiles today |
|---|---|---|---|---|
| math_module.spy | `pi` | `3.141592653589793` | no | yes (literal) |
| re_module.spy | `IGNORECASE`, `MULTILINE`, `DOTALL`, `VERBOSE` | `2`, `8`, `16`, `64` | no | yes (literal) |
| subprocess_module.spy | `PIPE` | `-1` | no | yes (literal) |
| socket_module.spy | `AF_INET`, `SOCK_STREAM`, `IPPROTO_IP`, `IPPROTO_TCP`, `IPPROTO_UDP`, `SOL_SOCKET` | `X.Y as! int` | no | yes (enum cast) |
| socket_module.spy, random_module.spy | `_lock` (each) | `Lock()` | no | yes (a call: `static readonly`) |
| socket_module.spy | `_default_timeout` | `None` | yes, line 581 (`setdefaulttimeout`) | not a candidate |
| random_module.spy | `_random` | `SysRandom()` | yes, line 16 (`seed`) | not a candidate |

14 never written, each compiles as `const` today; 2 written, whose readers need `global x` (13
functions: `random`'s 10 and `socket`'s 3). **All of the stdlib:** 114 module variables in 17 of 61
files, 112 never written. Made `const` together in a scratch copy, with `global x` added to every
reader of the 2 written ones, `sharpyc project stdlib.spyproj` compiles the whole stdlib: 0 errors,
the same 21 warnings. In the emitted C#, 78 are a C# `const` and 34 a guarded `ref readonly` static
property.

**(iii) Where `const` is not possible:** a `const` bound to a mutable object is allowed and
mutation through it works (measured above), so only a rebinding variable is not a candidate. Its
options: `global x` in each reader (the ruling 2 workaround, compiles today), or a redesign that
never rebinds (a `const` object reseeded through a method). What `const` changes outside Sharpy:
the generated C# (regenerated by `regenerate_spy_stdlib.sh`): a literal becomes a C# `const`,
inlined into a consumer assembly; a computed one changes from `ref` to `ref readonly`; and the name
follows the constant convention (`_lock` is emitted as a public `Lock`, the variable was `_Lock`).
A user can no longer rebind `math.pi`, which python allows.

**(iv) The fixtures** (counts only; the same scan): of the 172 module variables some function reads
by bare name, in 93 files: 146 never written (66 a literal, 57 a call, 21 another expression, 2 a
collection literal), 5 never rebound but mutated in place (collections), 19 written under `global
x` (14 literals, 5 collections), 2 not annotated declarations (two `.error` fixtures). The earlier
figures (3 of the stdlib's 16 and 25 of the fixtures' 172 written under `global`) came from a
regex that spanned lines; the right ones are 2 and 19.

**The model needs no change:** a module `const` is read bare at every stage
(`BINDING_KINDS.const.bare`), so no shape moves.

### `const` its usual meaning, and a module `let` (owner, 2026-12-11)

"give const its usual meaning". As put to the owner (option 3): `const` is a compile-time constant
(immutable value and binding); `let` is an assign-once binding at any level, the module's included,
whose object may be mutable; every existing `const` with a computed initializer becomes `let`; a
module-level `let` is read bare like a `const` (neither can be rebound). It refines ruling C: of the
stdlib's 112 never-written module variables, the 78 with a compile-time-constant initializer become
`const`, the 34 others `let` (`_lock = Lock()`). Only option 3's wording was relayed; the page
reads the alternatives as (1) `const` as it is, all 112 `const`, and (2) `const` constant-only with
the 34 left variables behind `global x`.

**In the model.** `MODULE_BINDINGS` and `READ_MODULE_BINDINGS` gain `let` (last, so no existing key
moves): 1,935 shapes, the same read and store shapes a module `const` has (13,294 in all; with slice 8's
five binders over a module `let`, 1,940 of 13,366). Its row
is BINDING_KINDS `module_let` (`MODULE_ROWS` maps the keyword to it; a function's `let` keeps its
row), with a new property `module`: the module may bind it. Today `module_let` is a variable that is
rebindable and declarable with `module` false: the claim `module-let-refused` (SPY0340,
statements.md:154) refuses the program and wins over the five claims that would run it
(`MODULE_LET_LOSERS`, basis "compiler"). Measured: all 1,935 refused; 1,085 report SPY0340 first,
850 a checker code first (SPY0621 396, SPY0623 383, SPY0225 71), because today's checker reads a
module `let` as a module variable before the validator refuses it (a bare store from a function gets
SPY0621 and the steer "declare 'global x'", wrong for a `let`); the model gives each its first code,
so today still equals the compiler. As ruled every property of `module_let` equals `const`'s, and
each of the 1,935 gives what its `const` twin gives (791 run), under the baseline and every variant
(`test_a_module_let_is_a_module_const_as_ruled`); `module-let-not-landed` undoes the ruling.
**Limit:** the model has no property that tells `const` from a module `let`; the difference is the
initializer (a compile-time constant or not), and every shape's module initializer is the literal 10.
C# twin: `static readonly int x` (673 twins measured, Roslyn 5.12.0).

**(i) What a compile-time constant is today.** function_default_parameters.md:35: "A `const`
declaration is a compile-time constant only when its declared type is C#-const-eligible (a numeric
primitive, `char`, `str`, `bool`, or an enum) and its initializer folds to a constant expression
without runtime calls"; the compiler's one seam is `ConstEligibility` (ConstEligibility.cs:55-61:
an eligible type, an initializer `ConstantDefaultClassifier` admits, and for integers a fold; the
causes at :13-38). statements.md:303-304 lets a `const` take any initializer: a constant one lowers
to C# `const`, anything else to `static readonly` (example :313, `const ANSWER: int = compute()`).

**(ii) The existing `const`s with a computed initializer** (what becomes `let`): the spy-sourced
stdlib declares no `const`. The fixtures and conformance seeds declare 225 (a scan; the constant /
computed split is sharpyc's emitted C# for the fixtures that compile, the initializer by hand for
the refused ones): module 109 (77 constant, 26 computed, 6 in SPY0278 cycle fixtures); class body
105 (74, 20, 11 a cycle or unknown); function body 11 (10, 1).

**(iii) A class body: decided 2026-12-12, (b).** "class-body should be instance, because we have
`@static` and that would mean `let` is implicitly static in class bodies. at module level it makes
sense because the way we model modules is a class with only static readonly or const members or
nested def/classes." A class-body `let` is an assign-once instance member (C# `readonly`). The choice
as put: (a) a static member, as at module level; (b) an instance member (chosen); (c) another
spelling (a `@static` field, losing assign-once, or a read-only static property); (d) the class-body
`const` keeps any initializer. Today a class-body `const` is implicitly static and takes any
initializer (`const K: int = seven()` runs, a `static readonly` member); a class-body `let` is
refused (SPY0340, statements.md:165). Measured with sharpyc @ 1ac62e77d (`review.CLASS_PROBES`,
re-measured by `test_the_glossary_examples_are_measured`):

- *Derived, not ruled: a computed class constant is `@static let`.* `@static` is accepted on a field
  (`@static x: int = seven()` runs) and refused on a `let` and on a `const` (SPY0105), so `@static
  let` needs both the decorator and the class-body `let` accepted. A spelling exists today: `@final`
  on a field is the assign-once instance field (feature_roadmap.md 1.3, C# `readonly`, SPY0440
  outside `__init__`), and `@static @final x: int = seven()` runs (a guarded `ref readonly` static
  property).
- *The owner's four answers (2026-12-12)* (`review.CLASS_ANSWERS`):
  1. "keep let only": a class-body `let` replaces `@final` on a field, which is deprecated (the path
     of `auto` and `nonlocal`); `@final` on a class or a method is untouched.
  2. "i would do strict once-only": an instance `let` is assigned in its initializer or in
     `__init__`, exactly once; a second assignment is a compile error. A stated departure from the
     CLR default: a C# `readonly` field, and today's `@final`, may be set any number of times in a
     constructor. The defect it names: a member declared assign-once that a constructor sets twice
     is not what its declaration says.
  3. "`@static let` yep": a computed class constant is `@static let`; `@static @final` keeps working
     during the deprecation.
  4. "sure. make sure it's tracked": the 8 computed interface `const`s stay computed `const`s until
     #2383 is fixed, and the non-constant-`const` diagnostic waits on the same fix for an interface.
- *In the model: nothing changes, nothing is added.* A method never reads a class member bare (the
  class body is closed, `member-not-bare`), and no shape stores through `self.x` or `C.x` or has an
  `__init__`. Of the 933 groups of shapes that differ only in the class body's member (a field, a
  `@static` field or a `const`, above or below the method), none differs in verdict or output at
  either stage (`review.class_member_groups`, `test_the_class_body_ruling_is_the_models`): the
  member's kind decides no shape, so a class-body `let` would decide none either.
- *(1) Where an instance `let` may be assigned (decided: its initializer or `__init__`, exactly
  once).* Today a plain field is writable anywhere (in `__init__`, twice, in a method, from outside:
  all run). A `@final` field is assignable in its initializer and in `__init__`, any number of times
  there (set twice prints 3, as C# `readonly` allows in a constructor), refused in a method
  (SPY0440), and a store from outside its class crashes the compiler (CS0191 behind SPY0908).
  What "exactly once" means on the paths through `__init__` (`review.CLASS_ONCE`, today's `@final`
  measured). **Ruled 2026-12-12** (owner: "accept"), every row as proposed, the `try` and its
  handler refused included. The rule: "On every path through `__init__`, the member is assigned
  exactly once, by a plain `self.x = …` written directly in `__init__`'s own body, and it is not
  read before that. An initializer at the declaration counts as the one assignment." Structs follow
  the same rule. **Its basis**, as accepted: the instance `let` lowers to C# `readonly`, but
  `readonly` backstops only "never written after construction"; "assigned on every path" and
  "assigned at most once" are enforced by Sharpy's own analysis alone, which is conservative: when
  it cannot prove exactly once it refuses, so the failure mode is refusing a correct program, not
  admitting a wrong one.

  | Case | `@final` today | Ruled | Why |
  |---|---|---|---|
  | `if`/`else`, each branch assigns once | runs, 2 | accept | once on every path |
  | `if` without `else` | runs, 0 | refuse | a path leaves it unassigned; today the CLR default, a silently wrong value |
  | a loop assigns in its body | runs, 2 | refuse | the back edge reaches the store again (and the loop may not run) |
  | an early `return` before the assignment | runs, 0 | refuse | the return leaves it unassigned |
  | an early `return` after the assignment | runs, 1 | accept | once before every exit |
  | a helper method called from `__init__` assigns | SPY0440 | refuse | only `__init__`'s own body (today's rule) |
  | the initializer and an `__init__` assignment | runs, 2 | refuse | the initializer is the first assignment |
  | two assignments in `__init__` | runs, 3 | refuse | the ruling's own case |
  | an augmented assignment after the first | runs, 3 | refuse | a second assignment |
  | an augmented assignment in a method | SPY0440 | refuse | today's rule |
  | a subclass's `__init__` assigns the base's member | SPY0440 | refuse | only the declaring type (today's rule) |
  | a subclass's `__init__` leaves it to the base | runs, 1 | accept | the base assigns it once |
  | a def nested in `__init__` assigns | crash (CS0191) | refuse | not `__init__`'s body |
  | no initializer, never assigned | runs, 0 | refuse | no path assigns it (a struct's field is SPY0252) |
  | read in `__init__` before the assignment | runs, 0 then 1 | refuse | the read sees the CLR default (as SPY0600 for a local) |
  | `try` assigns, its handler assigns | runs, 0 | refuse (conservative) | an exception edge may leave the `try` after its store; C# accepts it |
  | `__init__` assigns another instance's member | crash (CS0191) | refuse | only `self.x` |
  | a struct's `__init__` assigns twice | runs, 3 | refuse | the same rule, once in each `__init__` |

  What the compiler has: `FinalFieldValidator` (SPY0440) is a statement walk with no flow (any
  method but the declaring type's `__init__`, and a subclass's `__init__`; it does not enter a
  nested def and checks only `self.x`). The CFG engine (#1042, `MustAssignDataflow`) has two
  must-assign analyses: `DefiniteAssignmentAnalysis` (SPY0600, a bare local read where a path has
  not assigned it) and `DefiniteFieldAssignmentAnalysis` (a struct's `__init__` assigns each field
  on every path, SPY0252). "At least once on every path" is the second, run for a class too; "at
  most once" has no analysis: it is the may-assign (union) twin over the same CFG. A local `let`
  offers nothing to reuse: it must have an initializer (`let k: int` is SPY0104).
  **The diagnostics** (owner: "sure", 2026-12-12; `review.CLASS_CODES`): SPY0440 stays for
  "assigned outside `__init__`"; SPY0252 is reused for "not assigned on every path" (the analysis
  a struct's `__init__` already runs); one new code for "assigned more than once", in the semantic
  range, its number allocated by the implementation. Then "fold it into SPY0252, and leave
  deprecation to the implementation plan": a read in `__init__` before the assignment is SPY0252
  too (the same fact, seen from the read), and the deprecation warnings (for `@final` on a field and
  for `nonlocal`), their code and timeline, are the implementation plan's, not an owner question.
  Migration of `@final` on a field: 9 uses in 6 fixture files (`review.FINAL_FIELDS`, a scan the
  test repeats), none in the spy-sourced stdlib (its three `@final`s are on classes); the C# tests'
  inline sources are not counted.
- *(2) A class-body `const` stays static* under the compile-time-constant meaning: one value for
  every instance, no instance `const` in C#, statements.md:321 ("implicitly `@static`"), and `@static
  const` is SPY0105. Reading one through an instance crashes (CS0176 behind SPY0908, #2147, where
  statements.md:345 says it works); a store through `self` or the class crashes (#2435).
- *(3) The 20 computed class-body `const`s* (`review.CLASS_COMPUTED`, checked against the fixtures'
  lines): 11 in a class and 1 in a struct become `@static let`; the 8 in an interface stay computed
  `const`s until #2383 is fixed (answer 4). An interface's `@static` field crashes today (CS0120,
  #2383) and a `let` in an interface is SPY0340; a computed interface `const` runs today.

**(iv) A function body.** A local `const` is allowed today (variable_declaration.md:10) with any
initializer (measured: `const k: int = len([1, 2])` runs; rebinding it is SPY0225). A computed one
becomes `let`, which is assign-once only once #1974 B1 lands.

**(v) The generated C#.** The 78 become a C# `public const`, inlined into a consumer assembly and
named by the constant convention (`math.pi` is `public const double Pi`, where the variable was a
writable `public static ref double Pi`). The 34 become a module `let`, which has no lowering yet; the
`const` experiment emitted them as a guarded `ref readonly` static property and renamed `_lock` to
a public `Lock` (the variable was `_Lock`): a `let` is not a constant, so it can keep the variable's
name (a compiler decision).

### R-QS amended (owner, 2026-12-11)

"yeah the proposed values in the examples make sense, so that amounts to amending R-QS as your
last message". Row by row, with what carries each as ruled:

| # | R-QS today | As amended | In the model, as ruled |
|---|---|---|---|
| 1 | a walrus on a new name declares a `let` in the block of its statement | unchanged | `new-local` runs it as a new binding. Restated under design B (a bare walrus never declares; `(let x := e)`, in its construct); since slice 8 (2026-12-13) exercised: the walrus headers' `rebindable` (false as ruled) is read by `walrus-name-store`, their `holder` decides a read after the construct, and a binder's `rebindable` is read by `binder-body-store` |
| 2 | on an existing `var` it writes | unchanged | `own-rebindable` |
| 3 | on a `let` or a parameter it is a compile error | on a `let` an error, on a parameter it writes | `own-fixed`, `walrus-on-fixed`; `param.rebindable` true |
| 4 | across a function boundary it follows N6 | writes the nearest visible binding as a plain `=` does once Stage 2 lands, a module variable visible only under `global x` | `bare-store-writes-through`; `var.bare` false |
| 5 | a name in a statement header is always a new `let` for that body | a new var-like binding, except a comprehension's `for` target, which is not reassignable (a walrus onto it stays a compile error; 2026-12-12); a bare one may not reuse a visible local or declared global; `var` makes an explicit new binding that may shadow | `binder-reuses-local`, `binding-under-declaration`; var-like recorded in REGIONS `rebindable`, read since slice 8 by `binder-body-store`; `comp-target.rebindable` false today and true as ruled since 2026-12-13 (the exception dropped); `for var x` is gone with design B |
| 6 | "where either would print something other than Python does, the program is a compile error" | removed | no claim compares with Python |

The header row by example (`review.RQS_PROBES`, measured today for the five binders; the other
columns derived): reassigning the target in its body runs today as in Python for `for`, `except` and
`case`, crashes for `with` (SPY0908), and is SPY0704 for a comprehension's target (Python's
SyntaxError); R-QS as written refuses each (a `let` rebound); as amended each runs as Python, the
comprehension's target staying refused (the owner, 2026-12-12: "keep the exception, comprehension
target stays a compile error"; dropped 2026-12-13, below: REGIONS `comp-target.rebindable` is now
false today and true as ruled). A
target reusing a visible local, read after: today every bare binder shadows, so `for`, `with`,
`except` and `case` print the outer local where Python prints the binder's value (or raises, for
`except`), the comprehension prints `0` as Python does; R-QS as written refuses the four that differ;
as amended (2026-12-11) all five were refused (`binder-reuses-local`). `var` over a visible local is
SPY0104 today for all five; R-QS as written has no `var` binder.

**Restated 2026-12-13 under design B** (owner: "B"; rows 1 and 5 move, the rest stand). The whole
table as it now reads (`review.RQS_ROWS`; `test_the_rqs_amendment_is_the_models` holds each tie):

| # | R-QS today | Under design B | In the model, as ruled |
|---|---|---|---|
| 1 | a walrus on a new name declares a `let` in the block of its statement | a bare walrus never declares: on a name nothing visible binds it is a compile error (Stage 2); `(let x := e)` and `(var x := e)` make a fresh binding in an expression (2026-12-13: "var x := e yes"), whose name lives in its construct, read only where definitely assigned and refused after it; an `elif`'s from its own test downward, a `while`'s fresh per pass (2026-12-13, "i agree to all"; section "Keyword walrus forms") | `bare-store-needs-let` (a walrus too), `comp-walrus-needs-let`; slice 8's walrus headers: `holder` and `rebindable` per stage, `walrus-name-store`, `walrus-name-unassigned` |
| 2 | on an existing `var` it writes | unchanged | `own-rebindable` |
| 3 | on a `let` or a parameter it is a compile error | on a `let` an error, on a parameter it writes | `own-fixed`, `walrus-on-fixed`; `param.rebindable` true |
| 4 | across a function boundary it follows N6 | writes the nearest visible binding as `=` does once Stage 2 lands, a module variable included (no-global); with design B the silent hazard is gone: a module variable added later turns a refusal into a write | `bare-store-writes-through`, `bare-store-writes-module` |
| 5 | a name in a statement header is always a new `let` for that body | a fresh var-like binding of its construct that shadows any visible name, every binder alike, a comprehension's target included, which a walrus writes (2026-12-13, superseding 2026-12-12's compile error); fresh per pass (2026-12-13); no keyword in a binder slot | `block.hides`, `comp.hides`, `binding-under-declaration`; REGIONS `rebindable` (true as ruled for every binder) |
| 6 | "where either would print something other than Python does, the program is a compile error" | removed | no claim compares with Python |

**Restated again 2026-12-13** (owner: "i agree to all", to four questions as put): row 1's keyword
walrus name lives in the construct whose header or test it sits in (an `if` with its `elif` and
`else` arms, a `while` with its `else`, a comprehension, a lambda body; in an ordinary statement,
the enclosing block, as the option was put), a read is allowed only where it is definitely assigned
(SPY0600 covers the short-circuits) and a read after the construct is refused, superseding "ends
with its (enclosing) block" for a walrus-made name; an `elif` test's name starts at that test and runs
downward (C#'s `else if`); a `while` test's is fresh per pass, like a `for` target; and row 5's
exception is dropped, superseding 2026-12-12's "keep the exception": a walrus writes a comprehension's
target like any binder (Python refuses it, a SyntaxError; C# runs its twin, a lambda parameter
reassigned: `review.RQS_WRITES`).

Superseded, each with its date: row 1's "a walrus on a new name declares" (R-QS 2026-11-24, kept
2026-12-11) and the 2026-12-12 accepted hazard ("iii": a walrus whose name is new turns silently
into a write when a variable of that name is added; 58 module pairs and 24 enclosing pairs then, 0
now, `ng.pairs.silent.b`); row 5's "a bare one may not reuse a visible local or declared global" and
"`var` makes an explicit new binding" (2026-12-11), and its 2026-12-12 replacement, a bare binder
over a visible `var` writes it. The header probes as restated: a target reusing a visible local,
read after, prints what today's compiler prints for all five binders (the read sees the visible
local: `RQS_FRESH`), where Python's statement binder wrote it; `var` in a binder slot is not a form.

### Layer S for reads

`test_every_read_position_is_modelled_or_left_out` classifies all 82 expression slots of the AST.
A read can stand in each of them; a store only in the 6 binder slots (assignment, `for`, `with`
and comprehension targets, two pattern binders). 18 statement slots run where their statement does
(the modelled `print("r", x)` argument stands for them), 46 more are parts of an expression and run
where it does, the lambda body and the comprehension element (with its conditions) are frames, and
9 are left out with a reason: a later comprehension iterable, a generator element (lazy), three
other comprehension kinds, a parameter default (SPY0401), a property default and an enum value
(class positions: piece 3). `test_every_nesting_the_syntax_allows_is_a_frame_pair_or_left_out`
checks the frame grammar against the AST's reachability: 13 nestings the syntax allows are not
modelled, each with its reason (a class in a def is refused; module- and class-level code runs at
load, piece 3; a lambda or comprehension inside another is left out to bound the shapes).

## Piece 3: a body that runs later

Slice 1 (`later.py`, built 2027-01-02): a nested function, a lambda or a generator is written in one place and runs in another,
and a `defer` runs where its block is left. Which value of a variable does such a body read, and is there one? Its gate is
`pytest build_tools/tests/test_semantic_model_later.py build_tools/tests/test_semantic_model_pieces.py`, which read the cache
`measured/later.json` and, marked `semantic_live`, re-measure 122 shapes. Measured @ a961ee29 with
`python3 -m build_tools.semantic_model.measure_pieces later`.

(N3 itself, the order in which modules and classes get their values, is not asked again: `InitializerDependencyDifferentialTests`
holds it. The fields of an object while its `__init__` runs are slice 2, below.)

- **`BODIES`**, 11 rows, by what makes each run: a call (`def`, lambda), an iteration (a generator function; the element, the
  condition and the second iterable of a generator expression), the end of its block (`defer`), or nothing, as it runs where it
  stands (a list comprehension, and the first iterable of a generator expression). Two of them store to the variable.
- **`HOMES`**, 5 rows: has the variable a value from the start, is there one for each pass of a loop, and is it the loop's target.
- **19 claims that hold today**, and two pending (R-RT). Each answers one of seven questions: what runs the body, whether it sees
  the variable or a copy, whether a pass of the loop has a variable of its own, what a second iteration does, which of two
  `defer`s is first, whether the program is accepted, and what a read does that finds no value.

A shape is a body, a home, and what the function around them does, in order: 5,728 shapes of up to four stores or ways to leave
(`return`, `raise`, `break`, `continue`, a call that raises), some in an `if`. "On every path" is asked by running every path,
so the analysis and the run are one piece of code. All 5,728 have one answer at both stages.

| Against | Shapes | Agree |
|---|---|---|
| CPython, with its own three rules: one variable for the whole loop, a generator function's object is iterated once, and no refusal | 5,728 | 5,728 |
| Roslyn, for what has a C# twin | 5,036 | 5,036: 3,339 print the same, and 1,697 are CS0165, by C#'s rule |
| `sharpyc` | 5,728 | 4,828 |

C#'s rule proves less. It asks a lambda, a generator and a `finally` where they are written, and a local function at each call. So
it refuses 452 programs that never read without a value, as `g = lambda: x` above `x = 10`.

The 900 differences are five defects, in `later_today.py`. **With all five it predicts what `sharpyc` does with each of the 5,728,
to the last line; with none it does what the model says.** The C# that the compiler writes is right everywhere: a closure is a
closure, a pass has its own variable, and a `defer` is a `finally` of its own block. What is wrong is the analysis that says
whether the variable has a value.

| Defect | What the compiler does | Shapes | Tracker |
|---|---|---|---|
| `a-read-too-early-is-the-default` | a read that the analysis lets through and that finds no value gives 0 | 590 | #2788 |
| `a-generator-is-asked-where-it-stands` | `(x + j for j in xs)` is refused where `x` gets its value before the generator is iterated | 198 | #2144 |
| `a-defer-is-asked-at-the-end-of-the-function` | each `defer` is asked where the last statement of the function ends, whatever its block and however that is left, and not at all where the function ends in a `return` | 156 | #3059 |
| `a-clause-is-not-asked` | a read in an iterable or a condition of a comprehension or a generator expression is never refused, where that is not itself in a nested function | 79 | #2144 |
| `the-store-of-a-body-is-not-seen` | after `b()`, where `b` has `nonlocal x` and stores to it, `x` still has no value | 40 | #2144 |

(The counts are the shapes left unexplained without the defect; many shapes need two.)

What it found:

1. **590 programs print a value that nobody wrote.** 16 more are accepted though a path of their text has no value, which the two
   calls do not take, or cannot: a path may take one `if k == 1:` and not the next. The most usual is a helper that is called
   above the store:

   ```python
   def report() -> None:
       total: int
       def show() -> None:
           print(total)
       show()        # prints 0; Python raises NameError, C# refuses the call
       total = 10
   ```
2. **A `for` or an `if` of a comprehension is not asked at all**: `[j for j in [x]]` prints `[0]` where `x` has no value, and
   `[x for j in [0]]` is refused. (`CollectReadsFromExpr` in `DefiniteAssignmentAnalysis.cs` follows the children of an expression
   that are expressions themselves, and a clause is none.)
3. **294 right programs are refused**, or ones that should raise: a generator expression above the store, a `nonlocal` store in a
   nested function, and a `defer` in a loop whose variable gets its value in the same pass.
4. **R-RT answers all of it.** Under that ruling a `var` local reads its type's default and any other local has an initializer, so
   no local is without a value. With `var x: int`, which these programs do not say yet, the 606 print what is right and the 294
   run; left as `x: int` they are refused. So the analysis needs no repair that R-RT does not make needless (item 35).
5. **Two pages said what is not so**, and are corrected: lambdas.md on the variable of a loop (item 36), and
   variable_declaration.md on `defer` (item 37).
6. **The page asks less of a `defer` than of a `finally`.** What a `try` body assigns is not assigned in its `finally`, since any
   statement may raise; what is assigned below a `defer` is, unless a `return`, `raise`, `break` or `continue` leaves the block
   first. So a `defer` after which a call raises reads a variable without a value, and that is an error at run time (17 shapes, 12 of them in the two calls).
   R-RT ends this too.
7. **Three rules have no sentence** (`unwritten` claims). The page says for a lambda and a nested `def` that a local assigned
   nowhere is refused and one assigned later is not; the model takes the same for a generator expression (67 and 160 shapes). And
   it does not say what holds for a local that is assigned only *above* the closure and not on every path, which the compiler
   accepts (98 shapes). With R-RT none of them is asked any more, so no sentence is proposed.

Left out, with reasons, in `later.LEFT_OUT`; among them a narrowing that a later body relies on, for which there is no sentence.
Outside the listed shapes, 1,300 random longer programs were measured. CPython did what was predicted for each, and the compiler
for all but one, two `defer`s in an inner block, which are among the shapes since.

### Slice 2: the fields of an object while its `__init__` runs

Slice 2 (`fields.py`, built 2027-01-02) asks of an object what slice 1 asks of a variable: has each field a value by the time
something reads it, and at the end? The owner has ruled on this (R-RM to R-RV, 2026-11), and none of it is built. So the stage
`today` is what the pages say, `ruled` adds the rulings, and the compiler is compared with the first. Its gate is
`pytest build_tools/tests/test_semantic_model_fields.py build_tools/tests/test_semantic_model_pieces.py`, which read the cache
`measured/fields.json` and, marked `semantic_live`, re-measure 129 shapes. Measured @ 434923887 with
`python3 -m build_tools.semantic_model.measure_pieces fields`.

- **`SLOTS`**, 9 rows, what the field is: `str`, `int`, `str | None`, `str?`, `@final`, and the four kinds of auto-property.
- **`HOSTS`**, 3 rows: a class, a struct, a `@dataclass`. **`BASES`**, 5 rows: none, or a base without an `__init__`, with one that
  sets its own field, with one that calls a method this class overrides, and with one that has a parameter.
- **What `__init__` does**, in order: store to the field (plainly, under an `if`, in a `try` that swallows, with the value of a method),
  read it, or use `self` in one of seven other ways; call `super().__init__(...)` or `self.__init__(...)`; and a second `__init__`.
- **18 claims that hold today**, and ten pending. Each answers one of seven questions: may the field rest on the default of its type,
  does the base's `__init__` run where nothing calls it, does a generated `__init__` assign before the base runs or after, has
  every field a value at the end, does the base's call stand at the right place, may `self` be used yet, and what does a read give that
  finds no value.

That makes 5,160 shapes. "On every path" is asked by running every path, as in slice 1. All have one answer at both stages.

| Against | Shapes | Agree |
|---|---|---|
| CPython, where an annotation makes no attribute, a base's `__init__` runs only if it is called, and nothing is refused | 5,160 | 5,160 |
| Roslyn, for what has a C# twin: the base's constructor first, and the zero of the type in every field | 3,973 | 3,973 |
| `sharpyc`, with the pages | 5,160 | 3,774 |

The 1,386 differences are five defects, in `fields_today.py`. **With all five it predicts what `sharpyc` does with each of the 5,160,
to the last line; with none it does what the pages say.**

| Defect | What the compiler does | Shapes | Tracker |
|---|---|---|---|
| `a-field-is-not-asked-for` | a class whose `__init__` leaves a field without a value is accepted; only `property init` is asked for | 1,125 | #2788 |
| `a-read-too-early-is-the-default` | a read that finds no value gives the zero of the type: `None` for a `str` | 905 | #2788 |
| `a-base-argument-names-self` | `super().__init__(self.x)` ends in the C# compiler (CS0027, SPY0908) | 72 | #2789 |
| `a-missing-base-call-is-an-internal-error` | so does an `__init__` that does not call a base that needs an argument (CS7036, SPY0908) | 62 | #2789 |
| `a-chained-struct-init-is-refused` | a struct's `self.__init__(...)` counts as assigning nothing (SPY0252) | 26 | #2788 |

(The counts are the shapes left unexplained without the defect; many shapes need two.)

What it found:

1. **The rulings do what they are for, if three things are added.** R-RN's reason is that "a T reference type is supposed to be
   non-null". Under the rulings as the model has them, none of the 2,328 accepted programs reads a field without a value, on any path
   (`test_no_accepted_program_reads_an_empty_field`). Three parts of that are not in the text of a ruling, and without each of them there
   are accepted programs that do (`test_what_the_guarantee_rests_on`):

   | Left out | Programs that read `None` from a `str` | Item |
   |---|---|---|
   | R-RN holds for a struct too; it says "class" | 14, as `self.show()` above `self.x = "a"` | 38 |
   | "every field of the class" has the inherited fields too | 56, as `super().__init__(self.hello())`, where `hello` is the base's and reads its field | 39 |
   | a generated `__init__` of a `@dataclass` assigns before the base's runs, as R-RO has it for a written one | 2, where the base's `__init__` calls a method that the `@dataclass` overrides | 40 |

2. **987 of these programs run today and read a field that, by the rulings, has no value.** The smallest is a class that never sets its field:

   ```python
   class P:
       x: str
   def main() -> None:
       print(P().x)      # prints None; Python raises AttributeError
   ```
3. **What the rulings cost**: of the 3,703 programs that run today, 1,503 are refused as ruled. 518 of them never read an empty field. 208 of
   the 518 leave out the base's call (R-RS). The others use `self` before the last assignment, have the order of Python, base first, or
   leave a field without a value that nothing reads.
   128 programs that are refused today will run, 90 of them with R-RO's order.
4. **One part of R-RO is not needed for that guarantee**: that only assignments may stand ahead of the base's call. A `print` or a read of an
   assigned field there is harmless (`test_one_rule_guards_nothing`). It is a rule about what C# can express, as R-ML was.
5. **Two cells are new**: `super().__init__(self.x)`, which R-RN allows once `x` is assigned, and the chained `__init__` of a struct.

Left out, with reasons, in `fields.LEFT_OUT`; among them a property of a struct and a base that is a .NET class, which are not ruled.
Outside the listed shapes, 750 random longer programs were measured. CPython did what was predicted for each, and the compiler for all
but the eight of them whose program was not right, all with a `str?` (two forms, left out since).

## Piece 4: a member through a receiver

Slice 1: the class body (`members.py`; R-TO, 2026-12-21: "members, its class-body slice first"). Its
gate is `pytest build_tools/tests/test_semantic_model_members.py` (19 tests; 18 read the cache
`measured/members.json`, 1 marked `semantic_live` re-measures an eighth of it). For a shape that does
not run the cache holds every error code the compile reports, and behind a crash the C# compiler's. Measured @ 57cd28082
against CPython 3.15.2 with `python3 -m build_tools.semantic_model.measure_members`.

Pieces 1 and 2 are about a bare name, and a method never names a member bare (`member-not-bare`), so
they decide nothing about a member: of piece 2's 933 groups of shapes that differ only in the class
body's member, none differs in verdict. The class-body rulings of 2026-12-12 are about the qualified
use `r.x`. This slice is that use.

### The vocabulary

A shape is one type that declares one member `x`, and one use of `x`:

| Axis | Values |
|---|---|
| host | a class, a struct |
| kind | a field, a `@static` field, a `const`, a `let`, a `@static let`, a `@final` field, a `@static @final` field |
| first | where the member gets its first value: its initializer (`decl`), one `self.x = 10` in `__init__` (`ctor`), nowhere (`none`); a static kind has `decl` only |
| use | a read, a store, an augmented store |
| receiver | `self`, the type's name, another instance |
| site | the declaring type's `__init__`, a method of it, a def nested in its `__init__`, a subclass's `__init__`, a subclass's method, a module-level function |
| path | for a store through `self` directly in `__init__`: plain, twice, `if`/`else`, `if` alone, a loop, an early `return` before or after, `try`/`except`, a read first |

798 shapes (438 on a class, 360 on a struct, which has no subclass). The definitions are one row per
value, and a claim reads a property of a row, never a row's name
(`test_no_claim_names_a_row`):

- a **member kind** `exists` (per stage), is `shared` (one slot for the type), `once` (assign-once),
  `constant` (no slot a store could write), `strict` (exactly once on every path);
- a **receiver** is an `instance`, and is `this` (the object the method runs on);
- a **site** is in a `constructor`, in the `declaring` type, and `direct` (not in a nested def);
- a **path** makes `least` and `most` stores, `exits` between two of them on an exception edge, and
  `reads` the member first;
- a **host** `checks_init` (its `__init__` must assign every field) and `copies` (an argument is a
  copy).

The tables hold 85 boolean cells. Flipping one moves a shape's verdict or output for 67; the 18
that move none are listed with their reasons (`test_every_cell_moves_a_shape_or_says_why`: 4 a
static member's `strict`, 10 masked by another cell of the same site, 2 a path that is already
refused with the same code, 1 the other instance's `this`, which no verdict reads since a store to
a `@static` field is judged alike through `self` and through another instance, 1 a `@static let`'s
`constant`, since as ruled a store to it gets the code a store to a `const` gets, R-UG).

A `ruled` verdict of a field or a `@static` field is about the `var` spelling (`members.SPELLING`,
`render(s, spelling="var")`): the keywordless declaration is retired as ruled (2026-12-12), in a
class body too, so the keywordless program itself is refused as ruled before any claim applies, as
in piece 2.

### Claims

22 claims, each one sentence with its source (5 marked unwritten: measured or derived, no sentence
states them); 4 resolutions, each needed (without it a shape clashes).

| Claim | Sentence | Stage |
|---|---|---|
| `absent` | a class-body `let` is refused (SPY0340), `@static` on one is SPY0105; `@final` on a field is removed (R-TQ) with the one code every removed spelling shares (R-UH; `*removed` in the model) | always, over `exists` |
| `absent-member-unknown` | a use of a class-body `let`'s name is SPY0203 beside SPY0340; a read through the type's name is SPY0340 alone (measured, unwritten) | now |
| `let-needs-initializer` | a `let` has an initializer (SPY0104) | now |
| `instance-member-through-type` | an instance field reached through the type name is SPY0290 | always |
| `read-instance-member`, `read-static-member` | a field is reached through `self.name`, a `const` or `@static` member through `ClassName.name` | always |
| `read-static-through-instance` | a `const` through an instance "works but discouraged"; a `@static` field likewise (measured, unwritten; the compiler warns SPY0459) | now |
| `static-read-through-instance-refused` | R-UJ (2026-12-22): a `const` or a `@static` field read through an instance is a compile error steering to the type's name; no code is named (whether it reuses SPY0459 is the implementation's) | pending |
| `store-instance-member`, `store-static-member` | `self.age += 1`; `Registry.total += 1` | always |
| `store-static-through-self` | a store through `self` to a `@static` field writes the type's slot (measured, unwritten; the compiler warns SPY0459) | now |
| `store-static-through-another-instance` | the same store through another instance runs (measured, unwritten) | now |
| `static-store-through-instance-refused` | R-KU: a store to a static field through an instance is a compile error (its words name `self` and a derived type; the conformance gate reads it for every receiver but the type's name; R-UI, 2026-12-22, amends the words to any instance) | pending |
| `constant-not-stored` | a constant cannot be assigned through any spelling (SPY0225) | always |
| `once-outside-init` | an assign-once instance member is assigned only in `__init__`'s own body (SPY0440) | always |
| `static-once-not-stored` | a static assign-once member is never assigned in an `__init__`, so every store to it is outside one (SPY0440 today, derived, unwritten: the roadmap's `@final` rule "applies to instance fields only"; as ruled SPY0225 for a `@static let`, R-UG) | always |
| `once-in-init-any-number` | `@final` mirrors C# `readonly`: a constructor may set it any number of times | always, over `strict` |
| `strict-assigned-once`, `-twice`, `-not-on-every-path`, `-read-before-assignment` | the 2026-12-12 rule: exactly once on every path, not read before; SPY0252 for a path that does not assign and for a read first, a new code for a second assignment | always, over `strict` |
| `struct-init-assigns-every-field` | when a struct defines a constructor it must initialize all fields (the code, SPY0252, is measured) | always |

What a run prints is not a claim: `output()` follows the one slot statement by statement (10 from the
initializer or `__init__`, 0 where nothing assigns it, a store writes 1, an augmented store adds 5).
A refusal predicts every code the compile reports: a parse error ends the compile, and the semantic
analysis and the validators report together (`members.reported`).

### Results

| | today | ruled |
|---|---|---|
| derived | 798 | 798 |
| clash, gap | 0 | 0 |
| the model runs | 296 | 192 |
| the model refuses | 502 | 606 |
| the compiler agrees | 675 | — |

**Today the model is the compiler on 675 of 798**: where it runs, the same output; where it refuses,
exactly the codes the compiler reports (70 refusals report two). 121 of the other 123 are crashes of the
compiler (SPY0908: the generated C# does not compile), in five classes, each a guard over the facts,
each naming the C# errors behind it and each under an open tracker (`DIVERGENCES`). Every shape a
class holds crashes with an error the class names. The C# compiler reports one error, so a shape two
classes hold shows the first's:

| Class | Shapes | C# | The model | Tracker |
|---|---|---|---|---|
| `self` in a def nested in a struct's `__init__` (a field, a `const`, a `@final` field) | 15 | CS1673 | runs, SPY0225 or SPY0440 | #2434 |
| a `const` read through an instance | 11 | CS0176 | runs (refused as ruled, R-UJ) | #2147 |
| a store to a `const`, any spelling | 34 | CS0131, CS0176 | SPY0225 | #2435 |
| a store to a `@final` field that is not `self.x` in a method or subclass (another instance, a def nested in `__init__`, any store to a `@static @final`) | 58 | CS0117, CS0176, CS0191 | SPY0440 | #2435 |
| a plain store through `self` to a `@static` field directly in an `__init__` | 3 | CS0176 | runs (refused as ruled, R-KU) | #2435 |

2 more shapes of the `@final` class do not crash: a store from a def nested in a struct's `__init__`
that leaves the field unassigned is refused SPY0252, and the SPY0440 the model also gives is not
reported (the same unchecked store).

7 of #2434's 15 hold another class's defect too (1 a `const` read, 2 a `const` store, 4 a `@final`
store): fixing #2147 or #2435 leaves them crashing until #2434 is fixed, and the reverse. No shape
runs where the model refuses, and none is refused where the model runs: every disagreement is a
crash or that missing code. The slice found no defect without a tracker.

**What the rulings change** (`test_what_the_rulings_change`), today to ruled, in the model's verdicts
(of the model's runs today the compiler crashes on 2 of the `@final` field's 74, 3 of the `@static`
field's stores through `self`, and all 12 of the `const`'s reads through an instance: 11 CS0176, 1
CS1673):

| Kind | Shapes | Change |
|---|---|---|
| a class-body `let` | 194 | all refused today; 30 run, 164 are refused for another reason |
| a `@static let` | 54 | all refused today (SPY0105); 6 run (the reads through the type's name), 48 are refused (every store, SPY0225, R-UG; the 12 reads through an instance, R-UJ) |
| a `@final` field | 194 | 74 run today in the model; all refused (removed, R-TQ) |
| a `@static @final` field | 54 | 18 run today; all refused |
| a `@static` field | 54 | 24 stores through an instance (16 `self`, 8 another) run today in the model and are refused (R-KU, R-UI); so are the 12 reads through an instance (8 `self`, 4 another; R-UJ) |
| a `const` | 54 | the 12 reads through an instance (8 `self`, 4 another) run today in the model and are refused (R-UJ) |
| a field | 194 | none |

**The "exactly once" table is derived.** The claims give each of the 18 rows the owner accepted on
2026-12-12 its verdict for a `let` (3 accepted, 15 refused). 16 rows are shapes, and what each
measured for today's `@final` is what the cache holds for the same shape of a `@final` field. Two
rows' programs are not shapes and the nearest shape stands in for the verdict only: the `try` row
(its `try` stores `int(s)`, which raises; a shape stores literals) and "`__init__` assigns another
instance's member" (the `init` site has `self` only; the shape stores from a method)
(`test_the_exactly_once_table_is_derived`). A class-body `let` as ruled is today's `@final` made
strict: where `@final` is refused today the `let` is refused, and of the shapes where `@final` runs,
44 are refused for a `let` (28 a second assignment, 16 a path that does not assign or a read first)
and the rest print the same (`test_a_class_body_let_is_a_strict_final`). A `@static let` as ruled is
today's `@static @final` with the checker's gap closed, a store refused with SPY0225 (R-UG) where
the `@final` one has SPY0440, and its 12 reads through an instance refused (R-UJ).

**Python.** 149 shapes have a python twin (a field through an instance, a `@static` field through
the type); the other 649 have none ("No twin, no vote": python has no assign-once member, its class
attribute and instance attribute are two bindings, and it has no value type). Every twin that completes
in both prints the same. 21 differ at run time: a field with no initializer is read before anything
assigns it, which reads 0 in Sharpy (R-RQ) and raises AttributeError in python. 3 differ at compile
time: a struct's `__init__` that leaves the field unassigned is SPY0252, where python's class runs
(`test_a_twin_the_compiler_refuses_is_a_struct_init_that_leaves_the_field`). `docs/deviations.yaml` had no row for it; it has one now
(`field-without-initializer-reads-default`).

### What it found

1. **R-KU's words are narrower than its reading.** R-KU refuses a store to a static field "through
   self or a derived type". `o.x = 1` with `o` another instance runs today (8 shapes) and is not in
   those words; the name-resolution conformance gate already expects a refusal for every receiver but
   the type's name (its allowlist row is a missing refusal under #2435), which is N7. The model
   follows the gate. The record's text wants the receiver stated. **Answered 2026-12-22 by R-UI**
   (owner: "sure the amendment makes sense"): any instance or a derived type.
2. **A store to a `@static let` gets SPY0440 by derivation, not by a ruling.** The 2026-12-12 answer
   keeps SPY0440 for "assigned outside `__init__`"; a static member is never assigned in an
   `__init__`, so every store to it is outside one (36 shapes). The code's message speaks of a
   constructor, which a static member does not have. **Answered 2026-12-22 by R-UG** (owner: "B"):
   a store to a `@static let` is SPY0225, the code a store to a `const` gets; today's `@static @final`
   stays as measured.
3. **338 refusals as ruled have no code** (a code that starts with `*` in the model; 302 before
   R-UJ, whose 36 reads through an instance name none): 248 a removed `@final` (R-TQ says the
   error names the replacement, not which code), 30 a second assignment (the new code, to be
   allocated), 24 R-KU's (no code allocated on #2435). The `try` row is counted with the second
   assignments: the ruling refuses it and names no code. **Answered 2026-12-22 by R-UH** (owner:
   "sure, one shared code") for the 248: every removed spelling shares one code, its number the
   implementation's. The model spells it `*removed` on all 248 and on nothing else
   (`test_every_removed_spelling_shares_one_code_and_nothing_else_has_it`); the other 90 carry `*`
   (30 a second assignment, 24 R-KU's, 36 R-UJ's) and are allocations, not decisions.
4. **statements.md says both things about a `const` through an instance.** Its example's comment
   reads "Cannot access via instance" and the next line "Works but discouraged; prefer `Math.PI`".
   The model takes the second today (it was #2147's expected result). **Answered 2026-12-22 by R-UJ**
   (owner: "feels like too much machinery, B is my choice"; "yes, both const and @static"): a static
   `const` or a `@static` field read through an instance is a compile error steering to the type's
   name, as in C#. The second sentence is now the stale one; the crash #2147 reports stands until
   the refusal lands. A static method or property through an instance (R-UK, "2) refuse") and
   `self.N()` on a nested type (R-UL, "1) refuse", superseding R-LQ) were refused the same day; the
   slice holds neither member kind. The `@static` field's read and store through an instance
   warn today (SPY0459); whether the error reuses that code is the implementation's.
5. **Behaviours no sentence states** (`unwritten`): a class-body `let`'s use is SPY0203 beside
   SPY0340; a `@static` field read through an instance runs; a store through `self` or another
   instance to a `@static` field writes the type's slot; and no sentence gives a struct's unassigned
   field its code (SPY0252 is measured).

### Limits

Left out, each with its reason (`members.LEFT_OUT`): an interface host (#2383); a property, an event
or a method as the member (a static method or property through an instance is refused as ruled,
R-UK); inheritance beyond one subclass; a derived type's name as the receiver
(R-KU's other half); a generic host; a nested type (`self.N()` is refused as ruled, R-UL); a second constructor; a `@static` method as the
site. Every initializer is the literal 10, so a `const` and a `@static let` differ only in
`constant`. R-RN (inside `__init__`, `self` is used only to assign until every field is assigned) is
not modelled: no shape uses `self` as a value before a field is assigned, except the nested def,
whose member already has its value or is refused. The C# twins are not measured for this slice.

## Piece 5: control flow inside a function

Slice 1 (`flow.py`, built 2027-01-01 at the owner's request, in R-TO's order after piece 4). Its gate is
`pytest build_tools/tests/test_semantic_model_flow.py build_tools/tests/test_semantic_model_pieces.py`, which read the cache
`measured/flow.json` in about 10 s; the second file holds the gates pieces 5 and 6 share, and its tests marked
`semantic_live` re-measure a sample (106 shapes of this piece) with a plain `sharpyc run`.
Measured @ c24da1c8 against CPython 3.15.3 and Roslyn with `python3 -m
build_tools.semantic_model.measure_pieces flow` (about 5 min from nothing).

Three rules ask the same question, "does this hold on every path that reaches here?": a bare local is
assigned before it is read, a narrowing still holds at a read, a function that returns a value returns
one on every path. Each is written in its own document with its own list of constructs, and the compiler
answers them with two analyses over one graph. This slice states the paths once and asks all three of them.

### The vocabulary

- **`CONSTRUCTS`**, 15 rows: each form of `if`, `match`, `while`, `for`, `try` and `with`. A row is its arms, the edges
  between them (`a>b`), where an exception goes (`a~b`), where a `break`, `continue` and `raise` of an
  arm go, and which ways out run its `finally`. `while True:` has no way past its test; a manager whose
  `__exit__` takes the exception may swallow it, and one with the bare `__exit__(self)` may not
  ("Exit Shapes", context_managers.md).
- **`FACTS`**, 8 rows: what may hold on a path. `x` is assigned; `x` is narrowed by a guard above, by a
  store above, by a store in the construct, or by the construct's own test (for `int | None`, and for `int?`
  too where no store of a payload narrows one); the end of the function is reached. A row says what the entry gives, what a store does
  to the fact, and what an exception edge keeps of it.

A shape is a fact, a construct, what each arm does (nothing, a store, a `return`, a `raise`, a `break`,
a `continue`, either of these under `if k == 1:`, and pairs of them), and the place of the read: after
the construct or at the start of an arm. One construct also stands in an arm of another, so that an exit
crosses it. 4,432 shapes. The program of a shape calls the function for k = 0, 1 and 2, so what it prints
shows which paths read what (inside a `for` over `range(k)`, `k == 1` takes the first arm: 0 would never enter the loop).

Two statements of the constructs are held to each other. `graph()` is built from the tables; `execute()`
says what each run does and never sees the graph. Where the graph says a fact holds, no run reads without
it (`test_the_graph_is_sound`).

### Claims

10 claims, no resolution (none was needed: no shape clashes at either stage).

| Claim | Sentence | Stage |
|---|---|---|
| `read-assigned`, `read-unassigned` | the variable must be assigned on all control-flow paths before it is read; else SPY0600 | always; now |
| `read-checked-at-run-time` | where only a swallowed exception could have skipped the assignment, the read is checked at run time (`UnboundLocalError`) | now |
| `read-default` | R-RT: a `var x: int` with no initializer reads as the default | pending |
| `read-narrowed` | narrowing describes what a read sees | always |
| `read-not-narrowed-strict` | a `T?` is refused until narrowed (SPY0220) | always |
| `read-not-narrowed-loose`, `read-loose` | a `T \| None` read as a `T`: SPY0220 today for a value type; as ruled (R-OP) it is stored with a warning, and raises `TypeError` on `None` | now; pending |
| `returns-on-every-path`, `end-reached` | a function that returns a value does so on every path; else SPY0266 | always |

Of the 153 cells of the two tables, changing one moves a shape for 137; the 16 that move none are listed
with their reasons (`test_every_cell_moves_a_shape_or_says_why`).

### Results

| Against | Shapes | Agree |
|---|---|---|
| CPython, output and all | 4,432 | 4,432 as `execute()` says (329 raise `UnboundLocalError`); the 2,265 the model runs print the same |
| Roslyn, for what has a C# twin (assignment and return) | 756 | 756: 362 run alike, 294 are CS0165, 100 are CS0161 |
| `sharpyc` | 4,432 | 2,930 |

Axiom 1 and the specification say the same thing here, and the compiler differs from both. **Every one of its
1,502 differences is explained by eight classes, and no class is a list of programs.** Six are cells: the compiler is this model with that cell
changed. Two are lowering defects behind a right analysis. With the eight, the model predicts what
`sharpyc` does for all 4,432 shapes, and where it draws the unreachable-code warning. 75 of the shapes were added
after the classes were written, and were predicted before they were measured. For 294 shapes, a read
no path reaches of a value a guard above the construct narrowed, the prediction allows two answers, refused or not: which
one depends on the compiler's blocks, which the model does not have. 190 of the 1,502 are predicted only so loosely.
A run does reach 12 of these reads, with a `None`: 8 are refused and 4 throw, which the gate pins by name.

| Class | What the compiler does | Shapes | Tracker |
|---|---|---|---|
| `a-store-is-not-on-the-path` | a store's narrowing belongs to the block it stands in, not to the paths | 753 | #2488 |
| `an-unreachable-read` | a narrowed read no path reaches is refused; where a guard above the construct narrowed it, only if no edge enters its block; where a store above it did, it is accepted | 382 | #2488 |
| `endless-loop-ends` | `while True:` has a way past its test | 117 | #2956, #3052 |
| `an-exception-drops-every-test` | no narrowing by a test is left where an exception may arrive | 114 | #3060 |
| `only-the-end-runs-finally` | the analysis lets a `return`, `raise`, `break` or `continue` pass the `finally` by, which runs it | 34 | #3059 |
| `a-swallowed-exception-is-no-path` | narrowing does not see the path a swallowing manager adds | 28 | #3060 |
| `else-that-leaves-is-cs0161` | a loop's or a `try`'s `else` that always leaves: CS0161 behind SPY0908 | 18 | #3061 |
| `else-return-throws` | a `try` whose `else` holds a `return` ends in `throw` | 5 | #3061 |

(The counts are the shapes left unexplained without the class. They do not add up to 1,502: 159 differences are
explained by more than one class, so none is needed for them, and 108 of the shapes counted are ones where compiler
and model agree and the other classes alone would say otherwise.)

### What it found

1. **Wrong programs that compile: 494 shapes.** 402 throw `InvalidOperationException` ("Nullable object
   must have a value") and 92 run. Most are one cell: a store in an arm does not end the narrowing a
   store above made.

   ```python
   count: int | None = None
   count = 3
   if reset:
       count = None
   return count          # returns an int: compiles, and throws when reset is True
   ```

   The other cause is a `finally` or a swallowed exception that the paths do not see.
2. **A value nobody wrote: 10 of the 92.** A `finally` reads a local the `try` had not assigned yet. Python raises
   `UnboundLocalError`, C# refuses the program (CS0165), and Sharpy prints `0`.

   ```python
   size: int
   try:
       if path == "":
           raise ValueError("empty")
       size = len(path)
   finally:
       print("size", size)   # prints 0
   ```
3. **`try ... else` with a `return` throws on a right program.** The lowering appends `throw new
   InvalidOperationException("unreachable")` after the statement whenever the `else` holds a `return`
   anywhere, so it runs when a handler falls through, and when a conditional `return` is not taken:

   ```python
   try:
       n = int(text)
   except ValueError:
       n = -1
   else:
       if n > 100:
           return 100
   return n              # never reached: throws for "7" and for "x"
   ```
4. **Right programs refused: 985 shapes**, and 18 more crash the compiler. `if x is None: return` above
   a `try` is forgotten after the `try`; a value stored in every arm is not known after the `if`.
5. **The join of a store has no sentence.** "After a store, reads narrow to the stored value's type" is
   written for the next statement. The model reads it as every other fact is read, on every path, and the
   owner decided so (item 23).

As ruled, 1,768 shapes change: 418 reads of an unassigned local give the default (R-RT), 553 reads of a
`T | None` run and 797 raise `TypeError` (R-OP). Findings 1 and 2 change with them: `count` above would raise `TypeError` with a
warning, and `size` would print `0` by rule if it is written `var size: int`.

### Limits

One function, one variable, one level of nesting. What is left out is in `flow.LEFT_OUT` with its
reason: `isinstance` and union cases (one test, `is None`, stands for all), narrowing of a member or an
element (an alias question), the edges inside an expression, closures and `defer` (piece 3's), `yield`,
and a `match` that covers its type without a wildcard.

## Piece 6: types

Slice 1 (`typemodel.py`, built 2027-01-01 at the owner's request, ahead of piece 3): may a value of type S
stand where a T is expected, and what type do two values have in common. Its gate is `pytest
build_tools/tests/test_semantic_model_types.py build_tools/tests/test_semantic_model_pieces.py`, which read the cache
`measured/types.json` in about 4 s and, marked `semantic_live`, re-measure 125 shapes. Measured @ c24da1c8 with `python3 -m
build_tools.semantic_model.measure_pieces types`. Python has no twin: it checks no declared type ("No twin, no
vote"), so Roslyn is the second oracle.

The specification answers the first question once per document: overload_resolution.md for numbers,
integer_literals.md and float_literals.md for constants, type_hierarchy.md for `object`, nullable_types.md for the two
forms of absence, generic_variance.md for type arguments. The model states one relation, `accepts(S, T)`, asks it at every
position, and uses the same relation for a common type (R-W).

### The vocabulary

- **`NUMERIC`**, 8 rows: a family, a width, a sign. Which numbers convert is computed from what each type
  can hold, so the conversion table is a result and not a definition.
- **`HEADS`**, 14 more type constructors (`object`, a class, a base, an interface, a struct, an enum, `T | None`, `T?`, `list`, `tuple`,
  `IEnumerable`, ...): is it the top, a value type, a loose or a strict wrapper, may it hold a bare `None`, what its
  bases are, and what its type arguments allow.
- **`SLOTS`**, 7 positions: a declaration, a store, a field, an argument, a `return`, a list element, an arm
  of a conditional. A position may change the code of a refusal and nothing else.
- **`JOINS`**, 2 places with no slot: a conditional and a list display.

A shape is a source (a variable of one of 37 types, or one of 10 literals), a target type and a position,
or two sources and a join: 6,611 shapes. 27 claims, 3 of them unwritten (below); no clash and no gap at either stage. Of
104 cells changed, 99 move a shape.

### Results

| Against | Shapes | Agree |
|---|---|---|
| `sharpyc` | 6,611 | 6,440, with the code of a refusal and the printed value. Of the 246 common-type programs that run, 226 get the type the model names; to the other 20 it gives none (`a-common-type-wraps`) |
| Roslyn, at a declaration and a conditional | 1,569 | 1,532; the 37 others are four rules Sharpy writes of its own: no `None` in a reference type (16), none in a conditional (18), a float literal takes its slot's type (2), an unsuffixed `int64` literal goes into a `uint32` it fits (1). Where both run, the conditional has the same type (104) |

Two laws that no claim states follow from them and hold at both stages (`test_the_relation_is_an_order`): a type converts
to itself, and two conversions in a row are one. And the compiler keeps the one the model is built on:
**of the 651 pairs asked at all seven positions, each is accepted at all or at none** (the 1,088 others are asked
at a declaration only).

The 171 differences are four cells, and one defect of the lowering that follows from two of them:

| Class | What the compiler does | Shapes | Tracker |
|---|---|---|---|
| `a-common-type-wraps` | a `T?` is the common type of itself and any other value but a bare `None`: `s if c else n` with a `str` and an `int?` crashes (CS0173), a display too (CS1950); an `int` beside an `int?` runs, though no slot takes it | 156 | #2961 |
| `two-that-accept-each-other` | two types that accept each other have no common type: `Derived` and `Derived \| None`; and `object` and `int?`, where the `int?` accepts the `object` by the class above | 16 | #2674; #2961 for `object` |
| `an-optional-varies` | a `T?` is accepted for a `U?` where a `T` is for a `U`: CS0029 behind SPY0908 | 8 | #2961 |
| `none-is-an-object` | `o: object = None` runs; type_hierarchy.md: "`None` is assignable to `object?` but not to `object`" | 7 | #2674 |
| `csharp-makes-no-such-optional` | a program the first or the third cell accepts where `Optional<T>` has no conversion from the value: the CS0173, CS1950, CS0029 and CS1503 above, behind SPY0908 | 132 | #2961 |

(The counts are the shapes left unexplained without the class, and add up to more than 171: the 8 shapes of `object` beside a
`T?` need both join classes, and so do 4 of `int?` beside `int64?`, where compiler and model both refuse.)

### What it found

1. **R-OP leaves R-W with two answers.** As ruled, an `int` and an `int | None` accept each other, and R-W
   says the common type is the one that accepts the other. The compiler's present rule for such a pair is to refuse. If
   R-OP lands over it, 8 shapes that run today stop compiling (`test_r_op_needs_a_rule_for_two_types_that_accept_each_other`): every
   `a if c else b` and `[a, b]` with an `int` and an `int | None`. The model takes the type whose slot needs no check, `T | None`,
   and the owner decided so (item 24).
2. **A sentence contradicts a ruling.** overload_resolution.md says "a non-null `T` is assignable to `T?`
   (both the interop ..." where nullable_types.md and R-G refuse it (SPY0604), and the compiler refuses it at every position.
   The sentence is stale.
3. **Three rules no sentence states**, measured and marked `unwritten`: a `T | None` converts to a `U | None` where its
   payload does; a tuple converts where each element does (`tuple[int, int]` into `tuple[int64, int64]`), though
   generic_variance.md calls a tuple invariant; `None()` outside a `T?` slot is SPY0244.
4. **A steer that cannot work.** SPY0604 tells the author of `t: int? = d`, with `d` a class instance, to
   "construct it with Some(...)", which is refused as well.

As ruled, 91 refused shapes run (R-OP), none that runs is refused, and a printed `T?` shows its
constructor (R-QY).

### Limits

No overload is picked: the next slice ranks the conversions this one decides. Left out, with reasons, in
`typemodel.LEFT_OUT`: function types, `T !E`, generic parameters, a user's `__implicit__`, a CLR parameter.
A value is asked about with one value of its type, so a check that fails on `None` at run time is not exercised here
(piece 5's `guarded` shapes do).

## Piece 7: calls

Slice 1 (`calls.py`, built 2027-01-01 at the owner's request, ahead of piece 3): which argument of a call fills which
parameter. Its gate is `pytest build_tools/tests/test_semantic_model_calls.py build_tools/tests/test_semantic_model_pieces.py`,
which read the cache `measured/calls.json` in about 2 s and, marked `semantic_live`, re-measure 124 shapes. Measured @
439fdf18 with `python3 -m build_tools.semantic_model.measure_pieces calls`.

Four documents answer: function_parameters.md (named arguments), flexible_arguments.md (`/` and `*`),
function_variadic_arguments.md (`*rest`), spread_operator.md (`f(*xs)`); overload_resolution.md gives the codes. There is
one callee and one type, `int`. Which overload is called is slice 2, below; what a type parameter stands for is slice 3.

### The vocabulary

- **`KINDS`**, 4 rows: a parameter before `/`, a plain one, `*rest`, one after `*`. May a position fill it, may its
  name, does it take many.
- **`GIVES`**, 3 rows: a value, a spread of a tuple (its length is known), a spread of a list (it is not).
- **`ROUTES`**, 12 callees: a function, a nested one, a method through six receivers, a constructor, `super().__init__`,
  `__call__`. A route has one property: a struct may be made of nothing where its `__init__` needs something (`Vector()`). Otherwise the claim is that the
  route changes nothing.

A shape is a route, a parameter list and an argument list: 8,996 shapes. The facts are one walk over the arguments. 10
claims, 2 of them unwritten (a repeated keyword, a spread list), and three resolutions, all from one sentence: the
count is checked before a keyword is bound. Two refusals never clash, as a call can be wrong twice and the compiler
reports the one it meets first. Each of the 33 cells moves a shape.

### Results

| Against | Shapes | Agree |
|---|---|---|
| CPython | 8,996 | 8,687, output and all where both run. The 309 others are three rules Sharpy writes of its own: a list's length is not known, so `f(*xs)` into fixed parameters is refused (219, of which 142 have a `*rest` too, item 27); `*rest` can be filled by its name, as in C# (79); a struct made of nothing (11) |
| Roslyn, for what has a C# twin | 364 | 364: 102 run alike, 262 are refused by both |
| `sharpyc` | 8,996 | 6,886, where each error code it reports is one the model allows |

The 2,110 differences are twelve defects, in `calls_today.py`. It follows the compiler's two steps, the checks and the
lowering to a C# call, whose signature has another order than the Sharpy one. What the compiler does on the way is a table, `STEPS`, in which the
model has every cell right on every route, and a defect is the cells the compiler has instead. **With all twelve it predicts what `sharpyc`
does for each of the 8,996 shapes: the printed values, and every error code, the C# compiler's behind a crash too. With
none it does what the model allows.**

| Defect | What the compiler does | Shapes | Tracker |
|---|---|---|---|
| `missing-is-only-counted` | a call with enough arguments is not asked whether each required parameter got one | 792 | #2969 |
| `a-keyword-before-the-count` | a call through a member reports the keyword before the count (another code, still a refusal) | 378 | #2969 |
| `a-position-fills-a-keyword-only` | so it does, in a call through a member | 224 | #2969 |
| `keywords-are-not-looked-at` | a static method and `super().m` check no keyword | 90 | #2969 |
| `a-list-counts-as-one` | a spread of a list is counted as one argument, and stands for one parameter | 1,261 | #2944 |
| `a-spread-is-not-its-items` | a spread beside another argument: a crash where there is no `*rest`, and for a tuple beside a value in `*rest` (a list is right there); written as it stands where a fixed parameter takes from it | 466 | #2944 |
| `the-rest-fills-a-default` | the first values meant for `*rest` fill a parameter left to its default | 127 | #2944 |
| `super-names-no-argument` | the arguments of a `super()` call are not put into the C# order, and a spread beside another one crashes | 158 | #2944 |
| `a-base-call-loses-its-tuple` | `super().__init__(*t)` with a tuple is CS0103: the C# `: base(...)` cannot see the variable | 17 | #2944 |
| `a-base-call-forgets-its-spread` | `super().__init__(*t, a=1)`, where a position fills `a` already, is not SPY0235: a crash, or the count alone | 60 | #2944 |
| `a-struct-wants-its-arguments` | `Vector()` is refused beside a written `__init__` | 11 | #2023 |
| `a-struct-skips-its-defaults` | `Scale()` runs no `__init__`, though each of its parameters has a default | 6 | #2023 |

(The counts are the shapes left unexplained without the defect, a missing second code included; some shapes need two.)

### What it found

1. **Right calls that print another value: 82 shapes.** 76 have a `*rest` and a parameter left to its default
   (finding 5 is the other 6):

   ```python
   def log(*parts: int, level: int = 0) -> None:
       print(parts, level)

   log(7)                # prints [] 7, and should print [7] 0
   ```
2. **Wrong calls that run: 179 shapes.** 135 of them lack a required keyword-only parameter, and a positional value
   goes there without a word. After a `*rest` (70) that happens on every route, a plain function too:

   ```python
   def send(*to: int, retries: int) -> None:
       print(to, retries)

   send(7)               # prints [] 7, and should be refused: `retries` is not given
   ```

   In the other 44, a position fills a defaulted keyword-only parameter of a method, or a keyword nobody checked is
   accepted: with `@static def m(a: int, b: int, *rest: int)`, `C.m(*t, a=11)` drops the `11` and runs.
3. **Calls that crash the compiler: 1,105 shapes.** 335 are right calls, each with a spread, a
   `super()` or a default left out before a `*rest`; the other 770 should be refused with a code.
4. **`f(rest=88)` is accepted** and gives `rest` a list of one item, as C#'s `params` does. Python has no such
   keyword. No sentence says which; the owner decided for C# (item 25).
5. **A struct's `C()` runs no `__init__`**, also where each of its parameters has a default: a field whose default is
   `3.0` is `0.0`. C# does the same; the owner decided that the `__init__` runs (item 26).
6. **A list spread over a fixed parameter and a `*rest`** (`f(*xs)` into `a, *rest`) has no sentence. The compiler
   crashes or gives the code of another mistake; Python runs it where the list is long enough. The owner decided to refuse it (item 27).

### Limits

One callee. The values are `int`s, so a wrong type is piece 6's question. Left out, with reasons, in `calls.LEFT_OUT`:
`self.__init__` (always a set of constructors, so the overload slice's), function values, CLR members, a pipe,
the order arguments are evaluated in. The compiler side is measured within the bound and no further: two spreads of a kind, and
three fixed parameters beside a `*rest`, are outside it. The first sets of shapes asked most routes for no lone spread, and then
for no spread with a keyword, then for a spread with a keyword in front of a second parameter or written twice, and the
prediction was wrong at each (the reviews of #3064).

### Slice 2: which overload is called

`overloads.py`, built 2027-01-01. Its gate is `pytest build_tools/tests/test_semantic_model_overloads.py
build_tools/tests/test_semantic_model_pieces.py`, which read the cache `measured/overloads.json` in about 45 s and, marked
`semantic_live`, re-measure 145 shapes. Measured @ f10c971b with `python3 -m build_tools.semantic_model.measure_pieces overloads`.

overload_resolution.md gives the two steps, which candidates could take the call and which of them is best;
method_overloading.md says which may stand beside each other. The slice adds only the ranking: which argument fills which
parameter is slice 1, and whether it converts is piece 6. Python has no overloads, and the page says "where Sharpy and C#
could disagree, match C#", so Roslyn is the oracle.

- **`CRITERIA`**, 9 rows, in order: three compare the two parameters one argument fills, and six the candidates as a whole.
  Each is needed, and a test turns each two neighbours, each "only where the types are equal", and each "only where both have
  as many parameters for this call".
- **`ROUTES`**, 15 callees. The claim is that they change nothing but this: a function's body allows one `def` of a name; an
  operator reports SPY0222; and where the overloads stand in a class and its base, the derived class's are asked first (item 28).
- **8 claims**: three about the declarations (SPY0204, SPY0355, SPY0701), the best candidate, no best one (SPY0353), and three
  about a call nobody takes (the keyword's own code, the argument's own code, SPY0354).

A shape is a route, the candidates as they are declared, and the arguments: 8,786 shapes, of two candidates each. What is said
of the compiler below holds for these shapes, and not for every call.

| Against | Shapes | Agree |
|---|---|---|
| Roslyn, for what has a C# twin | 5,890 | 5,890: 4,639 run the same candidate, 1,251 are refused by both, as ambiguous and as one signature where the model says so |
| `sharpyc` | 8,786 | 7,519, where each error code it reports is one the model allows |

The 1,267 differences are nineteen defects, in `overloads_today.py`. It has the compiler's four steps: the declarations, the
checker's pick, the C# call, and **C#, which picks again**. With all nineteen it predicts what `sharpyc` does for each of the
8,786 shapes, to the last error code; with none it does what the model allows. What runs is C#'s pick, so the checker's is
asked separately, for the 5,064 calls that run and whose count fits two candidates: each candidate returns a class of its own,
the call stands where neither fits, and the refusal names the one the checker took. `today` predicts each of them. An
`__init__` is not asked, since its call has one type whichever it is, nor an interface, where the checker picks none.

| Defect | What the compiler does | Shapes | Tracker |
|---|---|---|---|
| `a-rest-is-no-part-of-a-signature` | `f(a: int)` and `f(*rest: int)` are refused as one signature | 456 | #2145 |
| `a-repeat-has-three-codes` | a signature written twice is SPY0204 for a function, SPY0701 for an `__init__` or a `__call__` | 404 | #2145 |
| `a-refused-declaration-cascades` | the call is asked against what is left of two refused overloads, and its errors are reported too | 330 | #2075 |
| `only-first-complaints-are-compared` | SPY0354 and a keyword's or an argument's own code stand for each other | 156 | #2969 |
| `csharp-wraps-a-bare-value` | the checker gives a bare `int` to no `int?` overload, and C# does: another overload runs, or CS0121 | 117 | #2961 |
| `an-interface-reads-no-types` | a call through an interface is ambiguous where two overloads take as many arguments | 92 | #2974 |
| `missing-is-only-counted` | an overload is picked though a required parameter got nothing, where the count fits: CS7036 | 77 | #2969 |
| `none-is-an-object` | `None` is taken for an `object` overload, and C# passes the `null` to the more specific one | 62 | #2674 |
| `a-position-fills-a-keyword-only` | an overload is picked with a position in its keyword-only parameter | 62 | #2969 |
| `the-base-class-is-not-asked` | the overloads of a base class are not found where the derived class has one of the name (item 28) | 43 | #2974, the nearest |
| `a-rest-counts-as-one` | the checker counts a `*rest` as one parameter, and has no rule for two of them | 42 | #2806 |
| `an-interface-has-one-size` | a class does not implement an interface with overloads of different lengths (SPY0282) | 38 | #2974 |
| `csharp-knows-no-keyword-only` | C# lets a position fill a keyword-only parameter, so a right pick would not be enough | 38 | #2944 |
| `a-literal-takes-an-overloads-type` | `1.5` is taken for a `decimal` or a `float32` overload, and the C# literal is a `double`: CS1503 | 30 | #3011 |
| `a-call-names-the-first-overload` | the C# call has the parameter names of the overload declared first, if that has a `*rest` or a `*` | 25 | #2944 |
| `signatures-are-compared-as-written` | two overloads that are one signature once C# has the required parameters first are both written: CS0111 | 22 | #2145 |
| `unsigned-ties-with-nullable` | a signed `T \| None` does not beat an unsigned type | 20 | #2806 |
| `one-indexer-for-two` | two `__getitem__` whose parameters differ only inside, or by `\| None` or `?`, are one indexer, the last | 6 | #2941 |
| `a-shape-is-compared-first` | the checker compares the declared shapes at each argument, before it asks for a default | 10 | #2806 |

(Counted as in slice 1, the checker's pick included. Each tracker has the cells.)

What it found:

1. **Another overload runs: 56 shapes, and 98 wrong calls run.** The checker picks one, the call is written without saying
   which, and C# picks again by its own conversions:

   ```python
   def show(x: int?) -> None:
       print("maybe an int")
   def show(x: object) -> None:
       print("an object")

   show(7)               # prints "maybe an int"; an `int` does not go into an `int?` by itself
   ```

   `total(7, 8)`, with `total(*xs: int)` beside `total(x: int, *, scale: int)`, runs the second: `8` fills `scale`.
2. **`None` gets into a type that is not nullable.** 61 of the 98: 25 run the `object` overload, 24 a `str` one, and 12 one of
   another reference type. `None` is an `object` to the checker (piece 6), so beside one it is no error:

   ```python
   def show(x: str) -> None:
       print(x.upper())
   def show(x: object) -> None:
       print("an object")

   show(None)            # the first runs, with a null: NullReferenceException. Alone it is refused, SPY0229
   ```
3. **Right calls that crash the compiler: 101 shapes.** With an `int64` and an `int?` overload, `f(7)` is ambiguous to C#. And
   the order of two declarations decides whether a program compiles:

   ```python
   def log(code: int, *rest: int) -> None: ...
   def log(text: str) -> None: ...

   log("x")              # written F(code: "x"): SPY0908. With `log(text)` declared first it runs
   ```
4. **Right programs that are refused: 420 shapes**, 282 of them for a `*rest` beside parameters of the same types:
   `area(r: int)` and `area(*sides: int)` cannot stand together, which C# allows.
5. **The checker picks the wrong overload for 52 right calls.** For 34 of them C# then picks the right one, so the right body
   runs, and the call has the type of the other: with `f[T](x: T) -> str` beside `f(x: int, y: int = 0) -> int`,
   `r: int = f(7)` passes the checker and crashes in C#.
6. **overload_resolution.md was not C# in three places**, though it says it matches it. It compared the declared shapes (`T`
   against `int`) at each argument, before it asked which candidate needs no default, and C# after; it counted a
   `*rest` as one parameter, and C# as the values it takes; and it had no rule for two `*rest` candidates, where C# takes the one
   that declares more parameters, if the types are equal at each argument and both have as many parameters for the call. The
   owner decided that the page follows C# (item 29), and it is corrected.
7. **An interface's overloads share one slot.** `CheckInterface` (`TypeChecker.Definitions.cs`) writes each of them into the
   first of its name, and `InterfaceImplementationValidator` looks a method up by its name. (Read, not proved by a fix.)
8. **Two pages disagree about a base class's overloads**; the owner decided that they are candidates (item 28).
9. **Two more rules of overload_resolution.md were not C#'s**, for what the slice leaves out: between two generic candidates,
   and for a user-defined conversion. They are corrected (item 30).

Left out, with reasons, in `overloads.LEFT_OUT`: a lambda argument, a type parameter of the class, two type parameters, one
type parameter in two parameters or in a `*rest`, two `*rest` of different types that take nothing, CLR members and builtins
(criterion 4 ranks only those), three candidates. Outside the listed shapes, about 27,000 random ones, also with three
candidates, were compared with Roslyn: the model differed for the two left out with `*rest`, and for a `None` in a `*rest`,
which a C# twin cannot ask.

### Slice 3: what a type parameter stands for

`inference.py`, built 2027-01-01. Its gate is `pytest build_tools/tests/test_semantic_model_inference.py
build_tools/tests/test_semantic_model_pieces.py`, which read the cache `measured/inference.json` and, marked `semantic_live`,
re-measure 129 shapes. Measured @ 1b7c8c9a with `python3 -m build_tools.semantic_model.measure_pieces inference`.

generics.md gives the inference by example, overload_resolution.md says when it fails, type_parameter_defaults.md what stands in
where nothing is said. The slice adds only what the arguments say together: which argument fills which parameter is slice 1, and
whether it converts to the closed type is piece 6 ("every argument is checked against the closed slot exactly as at a
non-generic callee"). Python infers nothing at run time, and the page cites C# §12.6.3, so Roslyn is the oracle.

- **What one argument says.** In an invariant place it is the type itself: a `list[int64]` for a `list[T]` says `T` is
  `int64`, and so does a `list[int64]` for an `IEnumerable[T]`, since only reference types vary. As a whole value, or as a
  reference type in a place that varies, it is a type that has to convert to `T`. `None`, `None()` and `[]` say nothing.
- **What they say together.** An exact type decides. Otherwise `T` is the one type among them that each of the others
  converts to. There is no first argument in this, so the order changes nothing.
- **`ROUTES`**, 9 callees, and the claim is that they change nothing. **`CONSTRAINTS`**, 5 rows.
- **7 claims**: a wrong number of type arguments (SPY0224), nothing said and no default (SPY0237), no one type, a constraint that is
  not met, an argument its closed slot refuses, the call that runs, and another overload called where this one does not apply.

A shape is a route, the type parameters with their constraints and defaults, the parameters, the type arguments the call writes,
and the arguments: 5,795 shapes.

| Against | Shapes | Agree |
|---|---|---|
| Roslyn, for what has a C# twin | 2,902 | 2,893: the same type for each type parameter, or refused by both. The other nine are `f(a_list_of_uint8, 7)` for `(list[T], T)` and its like, which generics.md accepts by its example `F<sbyte>(xs, 7)` and C# does not (CS0411) |
| `sharpyc` | 5,795 | 4,826, where each error code it reports is one the model allows |

The 969 differences are nineteen defects, in `inference_today.py`, which has the compiler's steps: it types the arguments, infers
from them, asks the constraints, checks the closed slots, and writes the C# call. With all nineteen it predicts what `sharpyc` does for each of
the 5,795 shapes, to the last error code; with none it does what the model allows. What a call prints does not show what `T` is, so
that is asked separately for the 1,473 calls that run: the callee returns an `R[T]`, the call stands where no result fits, and the
refusal names its type. `today` predicts each of them.

| Defect | What the compiler does | Shapes | Tracker |
|---|---|---|---|
| `the-first-argument-decides` | the first type an argument gives `T` stays | 2,601 | #3070 |
| `an-untyped-argument-does-not-wait` | `[]` and `None()` are typed before `T` is closed, and refused, or are CS0246 | 476 | #3070 |
| `type-arguments-are-an-index` | `C.m[int](7)` for a static method, and `f[int \| None](7)`, are read as an index, so it cannot be written: SPY0320 | 94 | #2959 |
| `a-rest-says-one-thing` | of the arguments of a `*rest` only the first is asked | 81 | #3070 |
| `a-member-goes-on` | a failed inference at a method is not reported: SPY0220 against an open `T`, or CS0411; a default is not used | 52 | #2950 |
| `a-generic-call-dunder-is-open` | nothing is inferred for `__call__`: the result is of type `R[T]` | 44 | #2950 |
| `a-constraint-is-half-asked` | any number and `str` passes an interface constraint, any type `new()`, and `int \| None` is a `struct`: CS0315 and others | 32 | #2212 |
| `a-member-call-is-written-bare` | the C# call of a method has no type arguments, and C# infers again | 32 | #2950 |
| `a-keyword-is-not-asked` | a keyword argument says nothing of `T`, and at a method it is not checked | 24 | #2976 |
| `csharp-wraps-a-bare-value` | the checker gives a bare `int` to no `T?`, and C# does: the generic overload runs, or CS0121 | 26 | #2961 |
| `an-optional-varies` | a `T?` is accepted for a `U?` where a `T` is for a `U`: CS1503 | 18 | #2961 |
| `none-is-an-object` | a bare `None` is stored in an `object` | 18 | #2674 |
| `a-closed-slot-ties` | `(list[T], T)` with `T` an `object` ties with `(object, object)`: SPY0353 | 10 | #2806 |
| `an-interface-method-is-two` | a method called through its interface with type arguments is ambiguous (SPY0353) | 6 | #2974 |
| `a-list-of-nullables-is-a-list` | a `list[Base]` is taken for a `list[Base \| None]` | 3 | #2674 |
| `an-iterable-is-no-slot` | `[]` is refused for an `IEnumerable[int]`, generic or not | 3 | #2146 |
| `an-item-has-no-slot` | `None()` in a `*rest: T?` is refused, generic or not | 2 | #2146 |
| `a-constructor-without-arguments` | a constructor called with nothing does not use the default of its type parameter | 2 | #2950 |
| `a-lone-none-is-the-array` | a `None` that is all of a `*rest` is C#'s array itself: NullReferenceException | 2 | #1985 |

(Counted as in slice 1, the checker's type included. A shape of the first row may also be refused by both, with another code.
Each tracker has the cells.)

What it found:

1. **The order of two arguments decides whether a program compiles.** 732 shapes give `T` two types, one of which takes the other.
   Today 348 of them run. Another 305 would, with the arguments in another order, and 79 in none:

   ```python
   def both[T](a: T, b: T) -> list[T]:
       return [a, b]

   both(a_shape, a_circle)     # runs, T is Shape
   both(a_circle, a_shape)     # SPY0220: cannot pass a Shape to a Circle. C# takes Shape for both
   ```

   So too `(an_int64, an_int)` and `(1.5, 7)` run, and turned round they are refused. `(an_int, an_int_or_none)` is refused in
   both orders, and it is `int | None` by item 24. The owner decided for C#'s rule (item 31).
2. **`T` is a narrower type than C#'s, without a word: 8 shapes.** `f(a_uint8, 7)` takes `T` for `uint8`, and C# for `int`; what
   the callee makes of `T` is then too small for the next value. At a method, 8 more: C# infers again and has the right type
   there, and the checker goes on with the narrower one.
3. **An overload is called that the checker did not choose.** Beside `f(a: object, b: object)`, `f[T](a: T, b: T)` is not
   considered for `(an_int, an_int64)`, so the checker takes the `object` one; C# infers, and runs the generic one. That mends the six shapes of this kind.
   For `f[T](a: T?, b: T)` it is the wrong way round: `f(7, 7)` should run the `object` one, and C# wraps the bare `7` and runs the
   generic one, in 18 shapes.
4. **A constraint that is not met crashes the compiler** for an interface, `new()` and `struct` (the row above); `class` is asked.
5. **Right calls that crash: 29 shapes.** A method's default is not used, `o.m(a_list_of_uint8, 7)` is written without the type
   arguments generics.md says are written out, and `f([], an_object)` names a `T` that C# does not know. Ten stand beside an `object` overload, eight of them CS0121 for a bare
   value at a `T?`.
6. **Wrong calls that run: 27 shapes**: 16 for a `None` in an `object`, 3 for a `list[Base]` at a `list[Base | None]`, 2 at a
   `__call__`, where C# takes what the checker should refuse, and 6 for a `T?` beside an `object`: with `f[T](a: T, b: T?)`,
   `f(an_object, an_optional_int)` takes `T` for `object`, and `b` holds the optional itself as its value.

Left out, with reasons, in `inference.LEFT_OUT`: a lambda or a function value, a display with items, a type parameter of an
enclosing scope, CLR members and builtins, a spread, two generic overloads. Outside the listed shapes, about 5,900 random ones with a C#
twin, of up to four parameters, were compared with Roslyn, and one differed, as the nine do. Of 400 random ones `today` was wrong
for 4, each a call with several errors at once.

### Slice 4: the order a call evaluates its arguments in

`order.py`, built 2027-01-02. Its gate is `pytest build_tools/tests/test_semantic_model_order.py
build_tools/tests/test_semantic_model_pieces.py`, which read the cache `measured/order.json` and, marked `semantic_live`,
re-measure 152 shapes. Measured @ 1e2ec710 with `python3 -m build_tools.semantic_model.measure_pieces order`.

expressions.md has the rules: left to right, the arguments before the call, a default after the arguments. So a claim
here is no answer but an order of two things: a sentence says that one is **before** the other. A call has one answer where the
sentences leave one order. Where they leave two it is a gap, and where they leave none a clash.

- **`ARGS`**, 11 rows: what an argument does when it is evaluated (print its label, read `x`, give `x` a value, raise, append
  to a list) and what taking the items of a spread does. `step` is `say` written as a comprehension, which C# needs statements
  for; the claim is that this changes nothing.
- **`ROUTES`**, 14 callees. Three properties: the callee is an expression with an effect (`o().m(...)`), it is there
  (`o()?.m(...)` where `o()` is None), and the program defines it (`print` is not its own).
- **6 claims**, each with a sentence. Two of the sentences were missing, and the owner decided them: when the items of a
  spread are taken (item 32), and when a default runs that is evaluated at each call (item 33).

A shape is a route, a parameter list and the arguments as written: 8,307 shapes, each a right call of slice 1, with up to three
arguments. Pairs of arguments that cannot show each other's order are not asked.

| Against | Shapes | Agree |
|---|---|---|
| CPython, constant defaults | 7,151 | 7,121. The 30 others are one rule of CPython's (item 32) |
| CPython, a default evaluated at each call, which its twin does by hand in the body | 1,156 | 1,138; the 18 others the same |
| Roslyn, for what has a C# twin | 1,111 | 1,111 |
| `sharpyc` | 8,307 | 3,759 |

The 4,548 differences are thirteen defects, in `order_today.py`. The emitter writes one C# expression, which C# evaluates from left
to right, so there are two ways to go wrong: an argument that needs statements runs them ahead of the whole expression, and a
signature with a `*rest` or a keyword-only parameter has its arguments written in the order of the parameters. **With all thirteen
it predicts what `sharpyc` does with each of the 8,307, to the last line and error code; with none it does what the model says.**

| Defect | What the compiler does | Shapes | Tracker |
|---|---|---|---|
| `nothing-is-kept-by-name` | with a `*rest` or a keyword-only parameter, the statements of an argument run before the arguments left of it | 1,761 | #2694 |
| `the-order-of-the-parameters` | there, the arguments are evaluated in the order of the parameters, the required ones first | 1,280 | #2694 |
| `the-callee-is-not-kept` | `o().m(a, [... for ...])` evaluates `o()` after the arguments | 719 | #2694 |
| `an-argument-fills-another-parameter` | slice 1's defects | 718 | #2944, #2969 |
| `a-keyword-is-generated-apart` | with any other signature, the statements of a keyword argument run before every argument left of it | 376 | #2694 |
| `the-statements-before-the-test` | `o()?.m(...)` runs the statements of an argument where `o()` is None | 178 | #2939 |
| `a-base-call-has-no-place` | `super().__init__([... for ...])` crashes: CS0103 | 116 | #2939 |
| `a-default-at-the-call-is-not-declared` | `=>` at a parameter of an `__init__` or a nested function crashes: CS0103 | 85 | #2793 |
| `a-pipe-loses-its-value` | `x \|> f()` drops `x` where the first parameter is a `*rest` | 42 | #2944 |
| `a-keyword-finds-no-such-default` | a keyword for such a parameter of a nested function or a base `__init__` crashes: CS1739 | 30 | #2793 |
| `print-takes-a-list-whole` | `print(*xs)` prints `[1, 2]`, and beside another argument crashes | 21 | #2944 |
| `items-are-taken-late` | the items of a spread list or generator are taken after all the arguments | 4 | #2694 |
| `an-argument-runs-twice` | `f([... for ...], *pair)`, where a fixed parameter takes from the spread, runs the first argument twice | 7 | #2694 |

(The counts are the shapes left unexplained without the defect; many shapes need two.)

What it found:

1. **More than half of the calls go wrong, most of them without a word.** 1,990 print the same lines in another order, 1,274
   pass another value (236 of them by slice 1's defects), 618 run something that should not run, or miss something; 659 crash
   (111 of them where a default is evaluated at each call), and 7 are refused.
2. **A keyword argument is enough**, with nothing that needs statements, where the signature has a `*rest` or a keyword-only
   parameter. 268 calls of plain values run in another order so, 23 of them with one keyword:

   ```python
   def save(name: str, retries: int = 3, *, path: str) -> None: ...

   save(ask_name(), ask_retries(), path=ask_path())   # asks the name, the path, the retries
   ```
3. **A comprehension in an argument moves the callee**: `connect().send(1, [x for x in xs][0])` runs the comprehension and then
   `connect()`. And `o()?.m([x for x in next_batch()][0])` takes the batch though `o()` is None.
4. **A value read before it is changed is read after**: with `x = 50`, `f(x, b=keep((x := 12), [*[1]]))` passes 12 twice.
5. **A spread list is read after the arguments behind it**: `f(*xs, grow(xs))` passes the item that `grow` appends.
6. **CPython has two rules for the items of a spread**, by whether another value stands beside it: `f(*gen(), a=x())` runs `x()`
   and then the generator, `f(*gen(), x())` the generator first. The specification had no sentence; it has one rule now (item 32).

Left out, with reasons, in `order.LEFT_OUT`: operators and displays, an argument that may not be evaluated at all, `out` and `ref`,
a spread in a piped call, a pipe into a method of an expression with an effect (item 34), a default evaluated at each call in
`super().m(...)`. Outside the listed shapes, random calls with up to seven arguments were measured three times. `today` was
wrong for 8 of 420, all pipes, and the pipes into a `*rest` are among the shapes since; then for none of 500, and for 1 of 500,
a call with two crashes at once. The model differed from CPython for 9 of those 1,000, each item 32's.

## Where the rulings leave the language

Every ruling to 2026-12-13 landed together (`ruled`): R-KX with its nested half; the parameters
ruling; ruling 1; rulings A and C with #1974's Stage 2; no-global with Stage 2 (2026-12-12: it
supersedes ruling 2 and N6's `global` half and subsumes ruling B); C refined (`const` a compile-time
constant, a module `let`); R-QS as amended and restated under design B (row 5's comprehension
exception kept 2026-12-12 and dropped 2026-12-13; row 1's keyword walrus in its construct); a class-body `let` an instance member (outside the model's shapes); the keywordless
declaration retired with `var` a hard keyword (a spelling, which moves no verdict); and **design B**
(2026-12-13, owner: "B"): "declaring positions make new names; stores write existing ones". It
supersedes, each recorded with its date, the binders ruling's no-reuse rule and `for var x`
(2026-12-11), the morning's module half (2026-12-12), binders write (2026-12-12), and the accepted
silent-walrus hazard (2026-12-12). With it the owner decided a loop target fresh per pass ("fresh per
pass yes") and `(var x := e)` beside `(let x := e)` ("var x := e yes"), and then ("i agree to all")
a keyword walrus's name in its construct, an `elif`'s from its own test downward, a `while` test's
fresh per pass, and B's one exception dropped. The review page's card "Where
the rulings leave the language" (in "Start here") is generated from the same tables;
`test_each_rule_in_force_is_carried_by_the_model` holds each line's tie.

**Thirteen rules and no exception** (`review.RULES`, `review.RULE_EXCEPTIONS`, empty; fourteen rules
before B, and one exception until 2026-12-13):

1. Declaring positions make new names; stores write existing ones. A new name is made only by a
   declaring position: `let` (immutable) or `var` (mutable; #1974 B1; a hard keyword, B11, backticks
   escape it), at any level, `const`, a parameter, a binder target, and in an expression `(let x :=
   e)` or `(var x := e)`. A store position (`=`, `+=`, a bare walrus) never makes one: on a name
   nothing visible binds it is a compile error with Stage 2 (`bare-store-needs-let`, a walrus
   included; `comp-walrus-needs-let`; `module_let.module`). The keywordless `x: int = 1` is retired
   everywhere with Stage 2, a compile error with a fix-it to `let` or `var`. The shapes spell the
   `var` row keywordless; as ruled the verdicts are the `var` spelling's (`binding.SPELLING`), and
   a walrus header's are `(let x := e)`'s (`walrus-name-store`, `if-walrus.rebindable` false) or
   `(var x := e)`'s (`stmt-walrus-var.rebindable` true; slice 8).
2. `const` is a compile-time constant; `let` is an assign-once binding whose object may be mutable,
   and a computed initializer takes `let`; neither is rebound (`const.rebindable`,
   `module_let.rebindable` and `.declarable` false; the initializer is outside the model).
3. A class-body `let` is an instance member assigned exactly once, in its initializer or in
   `__init__`; it replaces `@final` on a field, which is deprecated. A class-body `const` is static,
   and a computed class constant is `@static let` (2026-12-12). Outside the model.
4. A declaration is fresh: it shadows any visible name and ends with its block (ruling 1) or, for a
   binder target, with its construct, a comprehension's included (design B); a loop's target is
   fresh per pass (2026-12-13). No keyword goes in a binder slot (`block.hides`, `comp.hides`,
   `binding-under-declaration`; one binding per pass is not a shape). A keyword walrus's name lives in
   the construct whose header or test it sits in (an `if` with its arms, a `while` with its `else`, a
   comprehension, a lambda body; in an ordinary statement, the enclosing block), read only where
   definitely assigned and refused after it; an `elif`'s from its own test downward; a `while`
   test's fresh per pass (2026-12-13; the headers' `holder` cells and `walrus-name-unassigned`,
   slice 8). Two parts remain outside the model. One binding per pass is not a shape: no shape
   calls a closure after its pass. The `elif` start's "hides nothing" has no program today: a
   keyword walrus over a visible name.
5. A read finds the innermost visible binding, outward: own, enclosing, module (`read-own`,
   `read-enclosing`, `read-module`).
6. A module variable is the outermost scope: a function reads it bare, and with Stage 2 writes it
   bare (no-global; `var.bare` true, `read-module`, `bare-store-writes-module`).
7. Module functions, classes, imports, `const`s and `let`s are read bare (`def.bare`, `class.bare`,
   `const.bare`, `module_let.bare`; an import is outside the model).
8. A class member is never bare in a method (`class.closed`, `member-not-bare`).
9. A store position writes the nearest visible binding, from a nested def, lambda or comprehension
   too, a module variable included (rulings A, B, no-global; `own-rebindable`,
   `bare-store-writes-through`, `bare-store-writes-module`).
10. `nonlocal` and `global` are deprecated with Stage 2: accepted with today's meaning until removed;
    until Stage 2, `global x` is still how a function writes a module variable (`declaration-writes`,
    `global-names-a-variable`, `nonlocal-names-a-local`).
11. Parameters and binder targets are reassignable (`param.rebindable`, the binder regions'
    `rebindable`), a comprehension's `for` target included (`comp-target.rebindable` true as ruled,
    2026-12-13; `binder-body-store` reads the cells, slice 8).
12. A `let` is immutable (#1974; `let.rebindable` false as ruled, `own-fixed`, `walrus-on-fixed`,
    `never-written-from-another-function`).
13. R-KX: no read above its declaration while an outer binding exists, including from a nested
    function past a binding its enclosing function makes later; a bare store past one is refused too
    (`read-above-own-binding`, `read-past-later-enclosing-binding`, `crossing`).

*No exception* (2026-12-13). B had one: a comprehension's `for` target was not reassignable, a walrus
onto it a compile error (kept 2026-12-12; Python's SyntaxError), where rule 9 would write it. The
owner dropped it ("i agree to all"), superseding "keep the exception": as ruled the walrus writes the
target like any var-like binder. C# runs the twin (`x => x = x + 1`, the cached hand program
`rebind:comp-target`, prints `[2, 3]`), so the change moves Sharpy toward C# and away from Python's
SyntaxError. Since slice 8 it decides 2 shapes, the walrus onto a comprehension's target in its
element (`binder-body-store` reads `comp-target.rebindable`): refused today (SPY0704), `w [1]` as
ruled. SPY0704 on the target is retired (a work item).

**What still stands under B**, checked against the model: binder targets var-like (rule 11; the
REGIONS cells, a comprehension's target included since 2026-12-13); block
declarations shadow and end with the block (rule 4, `block.hides`); R-KX, both halves (rule 13:
`rkx-not-landed` moves 503, `rkx-same-scope-only` 160, as before); `let` immutable (rule 12);
parameters reassignable (rule 11); no-global (rules 6 and 9); the keywordless declaration retired
and `var` a hard keyword (rule 1); the class-body rulings (rule 3, outside the shapes; the
module-const card's twins unchanged). The 2026-12-12 accepted hazard is gone: adding a module
variable now changes 0 pairs silently (58 under binders write) and turns 58 refused walruses into
writes, which is loud.

**Counts** (13,366 shapes with slice 8's 72, derived). Today's equal the compiler's, except the two
`with`-target body stores, which crash it (SPY0908, #2858). Today 5,730 run and 7,636 are refused; as ruled
5,854 and 7,512 (none raise). 4,447 move:

- 1,428 run -> refuse;
- 1,552 refuse -> run;
- 1,467 change code only;
- none runs with another output.

**Still not python:** 555 shapes today; as ruled 1,087:

- 135 reads after a block declaration that shadows an enclosing local or a module variable (ruling 1);
- 658 bare stores that write an enclosing binding where python makes a new local (ruling A);
- 142 that write a module variable from a function (no-global);
- 144 reads after a binder whose fresh target shadows a visible name (design B;
  `construct-target-reuses-outer-name`). Of these, 120 are 30 per statement binder (python's statement
  binder writes the function's variable); 24 are slice 8's, in a nested def or over a `let` or
  `const`;
- 8 more from slice 8: 6 stores in a binder's body that write its fresh target, and 2 walruses onto a
  comprehension's target, which python refuses.

**C#** (twins; today -> ruled):

- all three agree: 1,947 -> 2,380;
- Sharpy = C# != python: 609 -> 1,132;
- Sharpy = python != C#: 75 -> 100;
- Sharpy alone: 433 -> 0;
- all three differ: 838 -> 290, 96 of them binder reads, where C# refuses the reuse of a local
  (CS0136).

**Each ruling's share**, with every other ruling landed (its counter variant against `ruled`, read
in the ruling's direction; C# twins toward / away):

| Ruling | Counter variant | Moves | runs, now refused | refused, now runs | code only | other output | C# toward / away |
|---|---|---|---|---|---|---|---|
| A: bare store writes through, `nonlocal` retired | `nonlocal-required` | 656 | 0 | 656 | 0 | 0 | 124 / 0 |
| Stage 2 with A, no-global and B's walrus | `stage2-not-landed` | 1,137 | 139 | 800 | 198 | 0 | 166 / 0 |
| #1974 B1: `let` immutable | `let-stays-mutable` | 1,113 | 1,113 | 0 | 0 | 0 | 0 / 0 |
| R-KX, both halves | `rkx-not-landed` | 503 | 479 | 0 | 24 | 0 | 479 / 0 |
| R-KX's nested half | `rkx-same-scope-only` | 160 | 136 | 0 | 24 | 0 | 136 / 0 |
| Design B (against binders write, C) | `binders-write` | 311 | 76 | 121 | 56 | 58 | 72 / 64 |
| No-global (against ruling 2) | `global-kept-b` | 688 | 0 | 338 | 350 | 0 | 172 / 16 |
| No-global's writes: N6's `global` half reversed | `module-writes-need-global-b` | 253 | 0 | 142 | 111 | 0 | 42 / 0 |
| `const` its usual meaning: a module `let` | `module-let-not-landed` | 1,940 | 0 | 796 | 1,144 | 0 | 465 / 0 |
| Binder targets var-like: a store to a `with` target (slice 8) | `binders-not-landed` | 2 | 0 | 2 | 0 | 0 | 0 / 0 |
| B's exception dropped: a walrus onto a comprehension's target (slice 8) | `comp-target-exception-kept` | 2 | 0 | 2 | 0 | 0 | 0 / 0 |
| A keyword walrus's name in its construct (slice 8) | `walrus-scope-enclosing-block` | 7 | 2 | 0 | 5 | 0 | 0 / 0 |

Rulings 1 and C and the parameters ruling move no shape; R-QS's amendment is carried by the rulings
above. The no-global rows use the isolating counter-variants `global-kept-b` and
`module-writes-need-global-b` (only the global ruling undone, B kept); `global-kept` and
`module-writes-need-global` stay the record of 2026-12-12 (the global-reads card). **Dead as
ruled**: the claims `new-local` (B: no walrus declares), `interim-no-module-below` and
`module-let-refused`; 9 resolutions (`new-local < member-not-bare`, `read-module <
interim-no-module-below`, the five `... < module-let-refused`, and slice 8's `new-local <
binder-body-store` and `new-local < walrus-name-store`); 19 cells. 14 of the cells are the REGIONS
`python_local` column, which only the counter-variant `binders-write` reads (which binder writes).
5 are the walrus headers' `unbinds`: flipped, it hides the name after an `if`, `elif`, `and`, `or` or
`while` today, which the construct scope already does as ruled.
`crossing` keeps 49 shapes (R-KX's store half).

**The work outside the model** (69 items can land now, 32 only with Stage 2; the page lists each
with its reference, and `test_the_work_list_cites_what_is_there` checks each spec line still says
what it quotes). New on 2026-12-13 (design B): the spec's walrus scoping (variable_scoping.md:202, a
bare walrus introduces no name; the keyword forms do), the comprehension walrus refused at the walrus
(walrus_operator.md:113), and N5's S2 sentence gone (variable_scoping.md:21: a binder target is
fresh, "fresh per iteration" stands); rulings.yaml: R-QS restated and a design B row recording what
it supersedes; deviations.yaml: `construct-target-reuses-outer-name` confirmed, a new row "a loop
target is fresh per pass" (silent: Python's one binding per loop), and the module-write row with no
silent hazard; #2425 (S2 replaced by B) and #1974 (B4: binder targets fresh, as §2 had it; B5: a bare
walrus on no binding is a compile error); the compiler's walrus fix-it to `(let x := e)` or `(var x
:= e)`, `var` taken in `(var x := e)` and never in a binder slot, and the keyword walrus forms
(their scope first); the migration respells the fixtures' 56 new-name walruses (none in the stdlib).
Gone with B: the binders-write compiler item (a binder's write form), its lint, and the codemod's
`for var x` respelling (a binder keeps today's meaning). New with the scope rulings (2026-12-13): the
spec's walrus lifetime (walrus_operator.md:181, "readable ... after the loop") and the
iteration-variable rebinding refusal in both chapters (comprehensions.md:196, walrus_operator.md:383);
rulings.yaml's R-QS row 1 (construct scope) and row 5 (the exception dropped) and the new rows;
deviations.yaml: "a `while` test's keyword-walrus name is fresh per pass" beside the `for` row (a
change from today's one hoisted local); the compiler's scope-end check, the `if` lowering wrapped in a
block, the `elif` scope start, a `while` test per pass, and SPY0704 on the comprehension target
retired; the SPY0600 lambda capture below, filed as a cell on #2144; the migration's two running
fixtures read after their construct (`walrus_sibling_rebind_1560`,
`walrus_while_else_declaring_read_1724`) and the `.error` fixture `walrus_rebinding_iter_var_1724`,
which runs. From 2026-12-12 and still on the list: the
spec's N6 `global` half (variable_scoping.md:22, :32, :369; keywords.md:58) and its keywordless
forms (variable_scoping.md:1367) with Stage 2, and `var` in the keyword table (keywords.md:34) now;
R-KD reversed (#2424) and R-RK's "global, nonlocal or neither"; #1974 (B9 restated, B11, the
keywordless retirement) and #2424; the compiler's write-through to a module variable, `global`'s
deprecation, the keywordless refusal with its fix-it; the migration's keywordless codemod.

**In what order:**

| Step | Needs first | Why |
|---|---|---|
| 1. A module `let` accepted (#1974 B9); a class-body `let` (exactly once) and `@static let`, then `@final` on a field deprecated | nothing | the stdlib's 34 and the fixtures' 12 computed class and struct constants need them; refused today (SPY0340, SPY0105) |
| 2. Ruling C in the stdlib (78 `const`, 34 `let`) | 1 | the 78 compile as `const` today; it must precede 4 |
| 3. The fixtures' computed `const`s to `let` | 1; the 8 in an interface wait on #2383 | each by what the fixture tests |
| 4. A non-constant `const` initializer refused, steering to `let` | 2, 3; #2383 for an interface's | it refuses every computed `const` today |
| 5. `var` a hard keyword (B11); `(let x := e)` and `(var x := e)` parsed, with their construct scope (the scope-end check, the `if` lowering in a block, the `elif` start, a `while` test per pass); SPY0704 on a comprehension's target retired; R-KX, `let` immutable, the `with` crash, #2844 | nothing | each stands alone; `var` as a name stops parsing; the keyword walrus forms parse nowhere today, so adding them changes no program |
| 6. Stage 2: a new name needs `let` or `var`; the keywordless form refused with a fix-it; a bare walrus on a new name refused (design B) | 5; the corpus migrated by #1974's codemod, the 56 fixture walruses on a new name respelled with a keyword | every bare first binding, keywordless declaration and new-name walrus is refused |
| 7. Ruling A and no-global (R-QS row 4): write-through to an enclosing and a module variable; N6's `global` half reversed (#2424) | 6 | it lands with Stage 2 (decided); the store shapes are refused today. Design B moves no binder: a binder is fresh today, so nothing waits on the codemod for it |
| 8. `nonlocal` and `global` deprecated, then removed | 7 | until 7 they are the only way to write an enclosing local or a module variable |

### #1974's October rulings, audited (2026-12-12; decided)

The owner, on the mental model's "Only `let`, an annotated declaration": "don't we also have var?"
#1974's October table (comment 6159692382, the B-table; 6159729921, B9 amended; 6160760816, B12)
has `var`. An audit, each row against what came after it (N6 and R-RK of #2424, R-KX, R-QS, and
the rulings of 2026-12-09 to 2026-12-12) and against the model as ruled. The full table, with each
row's wording, is `review.AUDIT_1974` (the "Start here" card "#1974's October rulings"). The two rows
left open, B11 and 2026-09-21 A, were decided on 2026-12-12 with no-global.

| Row | Later (when) | The model as ruled | Verdict |
|---|---|---|---|
| B1 `let` immutable, `var` mutable | N5 (2026-11-01), R-GV (2026-11-21), R-QS (2026-11-24); "give const its usual meaning" (2026-12-11); `var` a hard keyword (2026-12-12) | `let.rebindable` false; the `var` row, spelled `var` as ruled | restated |
| B2 unrestricted shadowing | ruling 1 (2026-12-11); R-KX; the binders rulings (2026-12-11, 2026-12-12), both superseded by design B (2026-12-13: a binder is fresh and shadows); R-LD (module scope) | declarations shadow (`block.hides`, `comp.hides`); no binder claim | restated, tightened |
| B3 parameters `let`-like | "keep params reassignable" (2026-12-11) | `param.rebindable` true | superseded |
| B4 a construct's binding is its `let` | the binders ruling (2026-12-11); a bare statement binder writes (2026-12-12); comprehension target kept (dropped 2026-12-13); restated 2026-12-13 by design B: the binding is the construct's, fresh (#1974 §2's "binders are fresh"), var-like rather than a `let` | REGIONS `rebindable` | restated, superseded |
| B5 the walrus | R-QS (2026-11-24, amended 2026-12-11); no-global's walrus writes a module variable, the new-name hazard accepted (2026-12-12); design B (2026-12-13): a bare walrus never declares, `(let x := e)` and `(var x := e)` do, their name in its construct, a `while`'s fresh per pass ("rebound each pass" restated) | `walrus-follows-store`, `walrus-on-fixed`, `bare-store-needs-let` | agrees, superseded |
| B6 members need `let` / `var` / `const` | class-body rulings (2026-12-12) | outside; a `field` spelled `var` | restated |
| B7 a `let` field assigned in every `__init__` | B12; R-RM, R-RQ; "exactly once" (2026-12-12) | outside | tightened |
| B8 `let` field vs `prop get` | not re-asked | outside | outside |
| B9 module `let`, `const`; amended: `var`, written with bare `=`, no `global` | N6 (2026-11-01), ruling 2 (2026-12-11), both superseded by no-global (2026-12-12), with `global` deprecated rather than absent | a module `var` read bare and (with Stage 2) written bare | restated |
| B10 lints | not re-asked | `own-fixed`; the warning outside | agrees |
| B11 `var` a hard keyword | confirmed 2026-12-12 ("yes"); the binders card's contextual reading yields | a spelling: no verdict reads it | agrees |
| B12 structs | R-RR (2026-11-25); exactly once (2026-12-12) | outside | outside |
| Codemod: each declaration becomes `let` or `var` | ruling C, "const its usual meaning" | outside | restated |
| 2026-09-21 A: "bare `x: int = 5` stops being a declaration" | the keywordless form retired everywhere with Stage 2 (2026-12-12, "no") | refused as ruled, a fix-it to `let` or `var` | restated |

**Restates:** B6 by the class-body rulings ("retired" softened to "deprecated"); B2 by ruling 1;
B9's `const` and `let` by "give const its usual meaning"; B9 as amended by no-global; 2026-09-21 A
by the retirement of the keywordless form; B11 confirmed. **Tightens:** B7 becomes exactly once; B2's
shadowing, by R-KX. **Contradicts:** B3, by "keep params reassignable". B2 read with B4 (a
construct's binding is its own, so it shadows) was contradicted by the binders rulings (a bare
statement binder writes a visible `var`, 2026-12-12; a comprehension's may not reuse one,
2026-12-11) until design B (2026-12-13) restated it: #1974 §2's "binders are fresh" stands, the
binding var-like rather than a `let`. B5's walrus that declares on a new name is superseded by B. N6 and ruling 2,
which contradicted B9 as amended, are superseded. **Stale spec:** statements.md:279-281 and
variable_declaration.md:15 against B1; variable_declaration.md:52-53 against B9 as amended.

**The keywordless form, as ruled (2026-12-12, "no"; the model's choice, asked "tell me what you
chose and why").** The `var` row's verdicts at `ruled` are tied to the `var` spelling:
`binding.SPELLING` maps `today` to the keywordless spelling and `ruled` to `var`, and
`render(c, spelling="var")` prints the program as ruled; the keywordless program itself is refused as
ruled (`binding.KEYWORDLESS_AS_RULED`: a compile error with a fix-it to `let` or `var`). The
respelling covers 7,722 shapes: 7,179 with a keywordless variable (5,013 in a function or a block,
2,852 at the module, 748 a class-body field) and 543 whose only keywordless line is a `@static`
field (B6's `@static var`). 0 verdicts move, since one row cannot tell two spellings apart. The
alternative, reading the keywordless form as a typed store, was not chosen: it would turn the 3,090
shapes that re-declare a name bound outside the declaration (1,924 run as ruled; 1,890 before design
B) into writes of the
outer binding, silently, which the owner's "no" and the fix-it rule out (`review.keywordless`;
`test_the_1974_audit_is_the_models`).

## Experiment bed

The model doubles as a bed for trying a behaviour before ruling on it. A *variant* changes the
model, the bed judges every shape under it, and the report says what moved against the model as
written. Because no claim names a scope kind or a binding kind (a test holds that), a change to one
property reaches every sentence that rests on it.

### Running it

```bash
python3 -m build_tools.semantic_model.experiment --list
python3 -m build_tools.semantic_model.experiment --variant class-is-not-closed --examples 2
python3 -m build_tools.semantic_model.experiment --variant parameters-let-like-now
python3 -m build_tools.semantic_model.experiment --sweep --top 15
```

`--stage` is the stage the baseline is judged at, and the variant too unless it names its own.
The whole sweep takes about a minute.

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

`--sweep` flips each boolean cell of the four tables once (124 flips, about a minute: a value that differs by stage is
one cell per stage) and ranks the flips by the shapes they change at either stage.

### What the bed found

Rows marked "against `ruled`" were measured against `ruled` as it stood when the row was added; the
rows dated 2026-12-12 against `ruled` with no-global and binders writing; the rows dated 2026-12-13
against design B (`ruled` since then).

| Variant | Shapes changed (today, of the 11,359 not under a module `let`) | What moved |
|---|---|---|
| `baseline` | 0 | the control |
| `lambda-can-declare` | 0 | 72 derivations only: see 2 below |
| `comprehension-is-a-function` | 281 | 81 walruses that run (as in python) are refused SPY0621 or SPY0225; 200 reads in a comprehension change their derivation, 8 of them their output, none to python's |
| `class-is-not-closed` | 1,338 | 100 new clashes; 10 nonlocals run that python refuses; 225 reads read the member (slice 3, finding 2; 90 of them with the member below, slice 5), none as python does; the rest drop SPY0606 or change code |
| `let-immutable-now` | 975 | run->refuse: #1974's cell, all 975 pending stores |
| `parameters-let-like-now` | 1,403 (at both stages) | the rejected option of the 2026-12-11 ruling (R-GV's B3 as the 2026-12-09 ruling read it): 1,080 run->refuse (28 of them reads under `nonlocal`, slice 6); 323 change code (281 SPY0621 -> SPY0225, 42 SPY0623 gain SPY0225) |
| `pending-rulings-landed` | 2,641 | the baseline judged at `ruled`; the 975 `let` stores, 558 bare stores rulings A and B write through, 180 bare stores Stage 2 refuses (a new name needs `let`; 88 of them ruling 2's too), 208 more ruling 2 moves (75 walruses become new locals, as in python), and 720 reads the gate counts (`test_what_the_pending_rulings_change_is_counted`): 234 above their own binding, 128 past a later enclosing binding, 129 the binders ruling, 98 under a declaration, 45 after a region and 86 plain reads that ruling 2 leaves unbound |
| `rkx-same-scope-only` | 1,887 (128 against `ruled`) | the rejected option (c) of 2026-12-10: R-KX stays same-scope; against `ruled`, 56 of the 128 nested reads run again and 72 change code |
| `method-store-is-local` | 84 | SPY0606 -> a new local; all 84 print what python prints |
| `capture-by-value` | 772 | a nested function reads the enclosing binding as it was when made; 163 outputs change, 0 to python's |
| `blocks-leak` (slice 2) | 191 | `block.hides=False`: 135 new clashes, a binding seen after its block but maybe unbound against the outer read the text gives; 34 refusals run (the `finally` and `with` bodies, the `with` and `case` binders, which always bind; 10 after a nested binder), 19 of 34 as python does |
| `comprehensions-leak` (slice 2) | 18 | `comp.hides=False`: 18 new clashes of the same kind (the target is unbound for an empty iterable) |
| `s2-extended-to-case` (against `ruled`) | 77 | the binders ruling's option (2): 11 comprehension targets refuse -> run (S2 never named them), 4 run -> refuse, 58 change code (before ruling 2: 57, with 24 module-name reuses run -> refuse) |
| `global-kept` (against `ruled`, 2026-12-12) | 732 | ruling 2's model, no-global's counter-variant: 266 that run as ruled are refused, 23 refused run, 62 print another output, 381 change code |
| `module-writes-need-global` (against `ruled`, 2026-12-12) | 393 | N6 kept through Stage 2 (formerly `module-reads-bare`): 172 refused, 24 run, 16 another output, 181 codes |
| `binders-no-reuse` (against `ruled`, 2026-12-12) | 140 | the binders' no-reuse rule (2026-12-11, with the morning's module half): the 46 binders that write are refused, 94 change code |
| `binders-ignore-module` (against `ruled`, 2026-12-12) | 140 | the no-reuse rule without its module half: 30 refused, 24 run, 16 another output, 70 codes |
| `comp-target-writes` (against `ruled`, 2026-12-12; removed 2026-12-13) | 37 | a comprehension's target writes too: 26 refused now run (none as Python), 11 codes |
| `positions` (against `ruled`, 2026-12-12; `ruled` itself since 2026-12-13, the variant removed) | 280 | design (B): 76 refused (the new-name walrus), 102 refused now run, 46 another output, 56 codes |
| `keyword-only` (against `ruled`, 2026-12-12) | 190 | design (A): 76 refused, 26 run, 88 codes |
| `binders-write` (against `ruled`, 2026-12-13) | 280 | design (C), binders write as ruled 2026-12-12: 102 refused, 76 refused run (the new-name walruses), 46 another output, 56 codes |
| `keyword-only` (against `ruled`, 2026-12-13) | 184 | design (A) against (B): 76 refused, 72 another output, 36 codes |
| `global-kept-b` (against `ruled`, 2026-12-13) | 683 | ruling 2 alone undone under B: 333 refused, 350 codes |
| `module-writes-need-global-b` (against `ruled`, 2026-12-13) | 253 | N6's `global` half alone undone under B: 142 refused, 111 codes |
| `nonlocal-reaches-declared-global` (against `ruled`) | 1 | ruling B's rejected (b): refused -> runs, where python refuses |
| `nonlocal-required` (against `ruled`) | 556 | ruling A's rejected form, the old rule: 556 refused (SPY0621) that run as ruled, none printing python's output |
| `stage2-not-landed` (against `ruled`) | 738 | Stage 2 with A and B undone: 558 refused that run, 111 new locals (python's output) that run, 69 codes |
| `let-stays-mutable` (against `ruled`) | 975 | #1974 B1 undone: the 975 `let` stores run |
| `rkx-not-landed` (against `ruled`) | 321 | R-KX undone (both halves): 249 run, 72 change code |
| `binders-not-landed` (against `ruled`) | 129 | the binders ruling undone: 87 run, 42 change code |
| `use-before-definition-raises` | 392 | a read above the own binding raises UnboundLocalError: 322 raise as python does; the 63 the interim rule refuses run and read the module, none as python does; 7 declared reads drop SPY0200 |

The sweep's largest flips are the expected ones (a `def` that is not a function changes 8,396
shapes, 6,814 left with no answer; a block that is a function changes 3,389; a closed `def` changes
2,647).
The findings are smaller:

1. **History: R-TB's "`let`-like" was two properties.** Ruled, a parameter could not be rebound
   (`nonlocal` over it SPY0225) yet stayed declarable (a bare store to it from a nested function
   SPY0621); the owner ruled on 2026-12-09 "SPY0225 like a let", which made it neither. **The owner
   then ruled on 2026-12-11: "keep params reassignable".** That supersedes R-GV's B3 ("parameters
   are `let`-like", #1974 comment 6159692382, 2026-10-14, which records no reason beyond the
   escape `let s = s.strip()`) and makes the 2026-12-09 ruling and the R-TI drafts moot.
   `param.rebindable` and `param.declarable` are now true at both stages: 0 shapes change at
   `today`, and the 1,375 that moved at `ruled` before slice 6 (1,052 run -> refuse, 323 another code) are back
   at their `today` verdicts. `parameters-let-like-now` keeps the rejected option as a what-if.
   `rebindable` and `declarable` still differ for a `let` (rebound by its own function today,
   never written from another), so both properties stay.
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
5. **The pending rulings are exactly their table cells.** `let.rebindable` at `ruled` accounts
   for all 975 pending stores; no parameter cell is pending since the 2026-12-11 ruling.

### The owner's footgun variants (2026-12-10)

Two families answer "a local declared above by accident changes what a name means". Both are
derived, not measured; `test_outer_reads_need_a_declaration` and `test_no_shadowing` pin them. Of
the 530 running reads that print something other than python, by class: R-KX 234, block-scoping
108, a reused construct target 81, a later enclosing binding 80, a match capture 27 (60 of the
target and capture reads after a nested binder, slice 7).

**An outer variable is read only under a declaration.** A bare read of a variable another function
may write (`var` or a parameter; a `let` or `const` is read bare) is refused without `global x` /
`nonlocal x`. A declaration opens a def's body and covers the lambdas and comprehensions inside it
(they cannot declare); the sub-variant `-per-def` makes each nested def declare its own.

| Variant | Changed | Run -> refuse | Mismatches removed (of 530) | Refused that printed python's output | Of those, impossible |
|---|---|---|---|---|---|
| `outer-reads-need-a-declaration` (module + enclosing) | 918 | 814 | 339 (R-KX 154, block 81, later 48, target 42, capture 14) | 475 | 167 lambda reads |
| `outer-reads-need-a-declaration-per-def` | 960 | 838 | 339 | 499 | 167 lambda reads |
| `module-reads-need-a-declaration` (module only) | 321 | 217 | 124 (R-KX 41, block 27, later 24, target 24, capture 8) | 93 | 0 |
| `module-reads-need-a-declaration-per-def` | 355 | 233 | 124 | 109 | 0 |

The rest of each "changed" are refusals today that change code. No variant adds a clash or a run.
**Impossible, said plainly:** a lambda cannot read a `var` or parameter of the function it is
written in. The lambda cannot declare, and the def cannot name its own local with `nonlocal`, so
`def f(): n = 1; g = lambda: n + 1` has no spelling at all (167 shapes, every one printing python's
output today). A comprehension is not a function in the model, so it reads its def's locals as
its own and loses nothing; it reads the module or an enclosing def only under the def's
declaration. Every other refused read that printed python's output has a declaration that keeps
its output (308 in the primary form, 332 per-def). Made redundant: the resolutions
`read-module < interim-no-module-below` and `read-module < target-reused-read-after` (and, with
enclosing functions, `read-enclosing < target-reused-read-after`): the variant's refusal folds
with theirs.

**No shadowing.** A declaration (a `var`, `let`, parameter, binder target or block declaration)
may not reuse the name of a variable visible from an enclosing open scope, C#'s CS0136. A class
member is never shadowed: the class body is closed, and a C# local may hide a field.

| Variant | Changed | Run -> refuse | Mismatches removed | Refused that printed python's output |
|---|---|---|---|---|
| `no-shadowing` (enclosing functions) | 2,065 | 1,629 | 359 (R-KX 166, block 81, later 36, target 57, capture 19) | 1,270 |
| `no-shadowing-with-module` | 5,008 | 3,367 | 530, all | 2,837 |

It refuses stores, walruses and `nonlocal`s too (a store's own binding shadows). Redundant under it:
`read-own < target-reused-read-after`, `read-enclosing < read-own`, `read-enclosing <
read-above-own-binding`, `read-enclosing < target-reused-read-after`; with the module, the claims
`read-above-own-binding` and `target-reused-read-after` decide nothing and nine resolutions are
not needed. No new clash.

**The binders workaround** (`binders-never-reuse`, and the 2026-12-11 ruling below): a bare `for`
target that reuses a visible local is refused; the program is rewritten by renaming the target, or
by assigning to the outer variable inside the body. Measured with sharpyc @ 09e2042d and CPython
3.15.2:

| Program | sharpyc | python |
|---|---|---|
| `x: int = 10` / `for x in [1, 2, 3]: pass` / `print(x)` (refused once ruled) | 10 | 3 |
| rename: `for item in [1, 2, 3]: pass` / `print(x)` | 10 | 10 |
| assign: `for item in [1, 2, 3]: x = item` / `print(x)` | 3 | 3 |
| `match 6: case v: x = v` / `print(x)` | 6 | 6 |
| `except ValueError as e: x = str(e)` / `print(x)` | b | b |
| `with open("/dev/null") as fh: x = "b"` / `print(x)` | b | b |

### What `global` and `nonlocal` are for today

A function reads an outer name with no declaration: `read @ module:var/def` prints the module's 10
and `read @ module:none/def:var/def` the enclosing function's 20, as python does. A bare store to an
outer name is refused SPY0621 (`store @ module:var/def`); python runs it as a new local and the
module's value stays 10, so in neither language does a bare store write through. The declaration is
how a function writes the outer binding: `global x` (`global @ module:var/def`, the module's value
becomes 1) and `nonlocal x` (`nonlocal @ module:none/def:var/def`, the enclosing function's value
becomes 1), both as python does. The model derives each: `read-module`, `read-enclosing`,
`crossing` and `declaration-writes`, and a read under the declaration
(`declaration-reads`, slice 6) reads the binding it names. Ruling 2 (2026-12-11) makes `global x`
mark a module variable's reads too: as ruled, `read @ module:var/def` is SPY0200 and
`read @ module:var/def+global` prints 10.
Rulings A and B (2026-12-11) retire `nonlocal` with Stage 2: as ruled, `store @ module:none/def:var/def`
writes the enclosing function's binding with no declaration. No-global (2026-12-12) withdraws ruling
2's read half and deprecates `global` too: as ruled, `read @ module:var/def` prints 10 again and
`store @ module:var/def` writes the module's variable.

### No-global (owner, 2026-12-12: "yes"; the model's `ruled`)

Asked from the owner's review as an experiment, ruled the same day: module variables are just the
outermost scope. Landing with Stage 2:

- a function reads a module variable by bare name (`var.bare` true at every stage; ruling 2's read
  half withdrawn);
- with Stage 2, a bare store, augmented store or walrus writes it with no `global x` (the pending
  claim `bare-store-writes-module`; it wins over `crossing` and `cannot-declare-crossing` and loses
  to `member-not-bare`), as ruling A writes an enclosing function's variable; a store past a later
  enclosing binding stays refused (SPY0621); ruling B is subsumed;
- `global x` is deprecated with Stage 2 like `nonlocal`: accepted with today's meaning, so no shape
  moves for it, and until Stage 2 still how a function writes a module variable;
- a bare binder over a module variable: "maybe compile error" that morning, superseded the same day
  by binders write (next section), and that on 2026-12-13 by design B (the binder is fresh and
  shadows).

It supersedes ruling 2 and N6's `global` half (#2424, P79/P79b, shipped 2026-12-07) and restates
B9 as amended on 2026-10-13 ("A function writes a module `var` with bare `=`. There is no `global`
keyword"), with `global` deprecated rather than absent. The counter-variants: `global-kept` (ruling
2's model, 0 verdicts differ from `ruled` before no-global) and `module-writes-need-global` (N6 kept
through Stage 2, today's language; formerly `module-reads-bare`, 0 verdicts differ). The no-global
card ("Start here") compares no-global as decided that morning (`binders-no-reuse`) with
`global-kept`:

| Against ruling 2 (`global-kept`) | no-global, that morning | binders ignore module |
|---|---|---|
| shapes moved | 656 | 638 |
| runs, now refused | 27 (17 walruses past a later enclosing binding, 10 reads after a binder that reuses the module's name) | 17 |
| refused, now runs | 224 (140 reads, 42 stores, 42 `x += 1`) | 254 |
| runs, writes another binding | 58 (walruses) | 58 |
| refused, another code | 347 | 309 |
| run and print other than Python (739 under ruling 2) | 935: +58 walrus, +42 store, +42 `x += 1`, +54 reads after a block declaration shadowing a module variable | 959 |
| C# twins (409 move): toward / away | 132 / 0 (90 reads, 42 `x += 1`) | 162 / 0 |

**Adding a module variable** (`review.added_module_variable`: 2,698 pairs, each shape with no
module binding beside the same shape with a module variable). Under ruling 2: 0 change silently;
182 refused programs run (130 `global x` declarations and 52 reads under one). Under no-global: **58
change silently, one class**: a walrus on a name nothing else binds, in a function, declared a new
local (R-QS; Python's answer) and now writes the module's variable, which outlives the call. Loud: 17
walruses past a later enclosing binding are refused (SPY0621); 84 stores refused as ruled (a new name
needs `let`) write the module; 192 reads that ran into nothing read it. One scope in, the same class
exists under ruling A (`review.added_enclosing_variable`). B9's amendment argued "After Stage 2 a bare
`=` never declares, so this is unambiguous"; R-QS kept the walrus declaring on a new name, so the
walrus is the store form the argument does not cover. The options were (i) a walrus never declares
once Stage 2 lands; (ii) a walrus on a module variable's name is refused; (iii) accept it.
**Decided: (iii)** (owner, 2026-12-12: "iii"), a stated hazard. **Superseded 2026-12-13 by design
B**, which is (i): a bare walrus never declares, so as ruled 0 pairs change silently and adding the
module variable turns the 58 refused walruses into writes of it, which is loud (`ng.pairs.silent.b`,
`ng.pairs.walrus.b`).

**Real code.** No-global removes ruling 2's cost: 51 read sites (21 functions, 5 stdlib files) and
289 (108 functions, 93 fixture files) need no `global x`. The 2 stdlib `global` lines
(socket_module.spy:581, random_module.spy:16) and 46 fixture lines in 37 files (28 with `.expected`,
9 with `.error`) become deprecated with Stage 2 and keep working. `test_the_no_global_card_is_the_models`
(review) and `test_the_no_global_counter_variants` (variants) pin the numbers.

### Binders write (owner, 2026-12-12; superseded 2026-12-13)

> **Superseded 2026-12-13 by design B** (owner: "B"; section "Declare or write"): a binder target is
> always a fresh binding and never writes. This section is the record of the 2026-12-12 ruling, now
> the counter-variant `binders-write` (design C); its claim `binder-writes`, the resolutions it won
> and `binder-reuses-local`/`-module` left the model as ruled, and its numbers below compare the
> counter-variant with the morning's binders. Its lint and its codemod respelling went with it.

"me personally, i would go for consistency. simpler language and mental model. linters can steer
away from using them, but if someone wants to, they can." As ruled, a bare `for`, `with ... as`,
`except ... as` or `case` target behaves like a walrus: on a name nothing visible binds it declares
(a binding of its construct); on a visible `var` (its function's, bound above it; an enclosing
function's; the module's) it writes that binding, and the value's type must fit the variable's; on a
visible `let` or `const` it is a compile error; `for var x` shadows. It reverses the 2026-12-11
no-reuse rule for statement binders (locals included) and the morning's "maybe compile error" over a
module variable (counter-variants `binders-no-reuse`, `binders-ignore-module`). Under `global x` or
`nonlocal x` R-MI's refusal stays. A lint steering away from a bare binder that writes an existing
variable goes on the work list (not designed here).

In the model (as it was ruled; now `variants.DESIGN_OPTIONS["binders-write"]`): the pending claim `binder-writes` (`Facts.binder_written`; verdict `_binder_writes`,
a `("binder", where, value, seen)` run that render predicts), which beats the read claims and
`declaration-reads`; `binder-reuses-local` and `binder-reuses-module` now hold only where a
comprehension's target is involved (the module's half not under a declaration, which is R-MI's
`binding-under-declaration`). Which binder writes is read from REGIONS, not from a kind's name: a
binder (`target`) that Python binds in its function (`python_local`) writes; a comprehension's target
is the one that Python does not, so flipping either cell reaches the claim (`STATEMENT_BINDERS` is
derived from them).

| Against the morning's binders (`binders-no-reuse`) | Count |
|---|---|
| shapes moved | 140 |
| refused, now run | 46: 26 write the function's own variable (all print Python's output), 20 the module's (none do: Python's binder makes a local) |
| refused, another code | 94: 70 an `except ... as` or `with ... as` over the bed's `int` variable, the assignment's type error (SPY0220, measured for `x = ValueError("v")` and `x = open(...)`), the rest R-MI's code alone |
| run and print other than Python | 955 (935 that morning) |
| C# twins (124 move): toward / away | 0 / 30 (C# refuses a binder over a local, CS0136) |
| adding a module variable: silent pairs / binder reads refused that now run | 58 (the walrus class, unchanged) / 16 more |
| adding an enclosing local: binder pairs that change silently | 8 (the binder's write moves from the module's variable to the new local) |
| against today: shapes `binder-writes` decides | 116: 38 run today and run with another output (26 now Python's, 12 module writes), 62 run today and are refused (the type error), 16 refused either way or refused today |

The 38 are the migration hazard: today's bare binder shadows, so a program that runs today keeps
running and means something else; the codemod can respell each bare binder over a visible variable
`for var x`, which keeps today's meaning. **Per binder:** `except ... as` written into an outer
variable outlives the handler (Python unbinds it; a later read raises UnboundLocalError, measured),
and the variable's type must hold the exception; `with ... as` keeps the disposed resource (as
Python keeps the closed file; today's lowering is `using var`, and a rebind crashes, SPY0908); a
`case` capture in a pattern that fails after it needs a rule (write on a successful match only); a
`for` target over an empty iterable leaves the variable as it was. A type mismatch between the
element and the variable is SPY0220, where Python rebinds to any type.

**A comprehension's `for` target** (open under binders write) is answered by B: fresh, as every
binder, as Python 3's and C#'s lambda parameter are. The variant `comp-target-writes` that made it
write (37 shapes, none Python's output) went with the question.

### Keyword walrus forms (decided 2026-12-13, their scope too)

**Decided 2026-12-13** (owner: "B"; "var x := e yes"): under design B a bare walrus is a store
position, so it never declares; a fresh binding in an expression is `(let x := e)` (immutable) or
`(var x := e)` (a later store may write it). Each shadows any visible name, as a `let` or `var`
statement does. Measured today (sharpyc on this branch; CPython 3.15.2 for the bare twins,
`review.KW_WALRUS`): a bare walrus runs in an `if` test, a `while` test, a comprehension's condition,
a call argument, a lambda's body, a statement of its own and after the `if` whose test made it, each
with Python's output; `(let x := 5)` is SPY0100 and `(var x := 5)` SPY0104 everywhere (`var` is not
a keyword yet). The 2026-12-12 silent class a lint to `(let x := e)` would have closed is gone.

**Where a keyword walrus's name lives: the construct** (decided 2026-12-13, "i agree to all", after
the lean "i feel the construct block is better and safer/analogous to rust and swift"). The options
as put, for a walrus in a statement's header (an `if`, `elif` or `while` test, a `case` guard): (1) **the enclosing block**, R-QS row 1 as
written and today's bare walrus (today's lowering hoists one C# local, `int m = default!;`, into the
enclosing block); (2) **the construct**, Rust's `if let`/`while let` and Swift's `if let`: the name
lives in the test and the arms and ends with the statement. A walrus in an ordinary statement has no
construct and lives in the enclosing block under both; a comprehension's is the comprehension's
under both. As ruled: the name lives in the construct whose header or test it sits in (an `if` with
its `elif` and `else` arms, a `while` with its `else`, a comprehension, a lambda body; in an ordinary
statement, the enclosing block); a read is allowed only where it is definitely assigned, and a read
after the construct is refused; an `elif`'s name runs from its own test downward (earlier arms do not
see it, and it hides nothing there); a `while` test's is fresh per pass. It supersedes R-QS row 1's
"ends with its (enclosing) block" for a walrus-made name, and costs two running fixtures (below).

What today's compiler does with a bare walrus on a new name, read in each place (sharpyc · Python ·
C#, the C# twin `f() is var m`; `review.WALRUS_SCOPE_SEEN`, re-measured by
`test_the_walrus_scope_probes_are_measured` and `test_the_walrus_scope_twins_are_what_roslyn_does`):

| Test | an earlier arm | the body / its own arm | a later arm | the `else` | after the statement |
|---|---|---|---|---|---|
| `if (m := f()) > 0:` | | runs · runs · runs | | runs · runs · runs | runs · runs · runs |
| `if a or (m := f()) > 0:` | | SPY0600 · UnboundLocalError · CS0165 | | runs · runs · runs | SPY0600 · UnboundLocalError · CS0165 |
| `if a and (m := f()) > 0:` | | runs · runs · runs | | SPY0600 · runs · CS0165 | SPY0600 · runs · CS0165 |
| `if not (m := f()) > 9:` | | runs · runs · runs | | runs · runs · runs | runs · runs · runs |
| `elif (m := f()) > 9:` | SPY0200 · runs · CS0103 | runs · runs · runs | runs · runs · runs | runs · runs · runs | SPY0600 · runs · CS0103 |
| `y = 1 if c else (m := f())` | | | | | SPY0600 · UnboundLocalError · CS0165 |
| `while (m := f()) > 0:` | | runs · runs · runs | | | runs · runs · CS0103 |
| `while n < 1 or (m := f()) > 9:` | | SPY0600 · UnboundLocalError · CS0165 | | | runs · runs · CS0103 |
| a comprehension's condition | | | | | SPY0200 · runs · CS0103 |
| a call argument | | | | | runs · runs · runs |

Today's scope is the enclosing block, and a read is allowed only where the name is definitely
assigned (SPY0600, `DefiniteAssignmentAnalysis`, #1559): after a short-circuit operand, a conditional
expression's branch, an `elif` test (the `if` arm skipped it), in a `while ... or` body. `not` does
not short-circuit. C# agrees on every definite-assignment cell (CS0165 where Sharpy has SPY0600)
and differs in scope only: an `if` test's pattern variable lives in the enclosing block, a `while`
test's only in the loop (CS0103 after it, where today's compiler runs), and `else if` nests, so its
name lives from that test downward.

**One statement covers the short-circuit and `elif` cases**: "a keyword walrus's name lives in its
construct, and a read is allowed only where it is definitely assigned". The existing analysis gives
every cell inside the construct. Missing, each ruled 2026-12-13 and a work item: (a) the scope's end, a check that refuses a read after the
construct (today it runs after an `if` and a `while`); (b) where an `elif`'s name starts, the whole
`if` statement (an earlier arm's read is in scope but unassigned, SPY0600, and hides an outer binding
there) or from that test downward (C#'s nesting, and the owner's note "an elif-declared name lives
only from that test downward": an earlier arm reads the outer binding), ruled from that test
downward; (c) per pass for a `while`
test: today's lowering hoists one local, so closures made in the body all see the last value (prints
-1 -1 -1, as Python), where C#'s `while (pop() is var k ...)` is fresh per pass (0 1 2); the
construct makes `(let k := pop())` naturally per pass (2026-12-13's "fresh per pass" reaches it), the
enclosing block does not; ruled per pass, a change from today and a deviation from Python (a
`deviations.yaml` row beside the `for` one). **Lowering:** the enclosing block is today's hoisted local (a second `(let
m := ...)` in the block shadows, so it needs a second, renamed C# local); the construct is a C#
pattern variable, whose own scope is the construct's for a `while` and an `else if` but the
enclosing block for an `if`, so the emitter wraps an `if` in a block and the semantic check, not
C#, refuses the read after it. A finding, filed as a cell on the class tracker #2144
([comment](https://github.com/antonsynd/sharpy/issues/2144#issuecomment-7665799163)): a lambda in a
`while` body capturing a walrus name made under `and` in the test is refused SPY0600 though the name
is definitely assigned there (Python runs it); it needs a walrus on the right of `and` and a closure
read (a lambda or a nested def), and reproduces in an `if` test too.

**Real code** (`corpus_scan.walrus_positions`, a textual scan at `CORPUS_AT`): the stdlib has 0 walruses on a new
name; the fixtures 56, each `(let ...)` or `(var ...)` under B. 30 sit in a statement's header (9
`if`, 1 `elif`, 19 `while`, 1 `case`): 3 are read after the statement (1 of them in an `.error`
fixture that expects that read refused), 26 only inside it, 1 never; 2 are read in a later arm (an
`else`, a later `elif` test, a `while ... else`), 0 in an earlier one. Under a short-circuit
operator: 3 `and`, 0 `or`; under `not` 1; in a conditional expression's branch 2. Outside a header:
3 in a comprehension (2 read after it, both `.error` fixtures), 2 in a lambda, 21 in an ordinary
statement (9 read in a later statement, which neither option changes). So the construct option
refuses only the header names read after their statement: 2 outside `.error` fixtures
(`walrus_sibling_rebind_1560`, `walrus_while_else_declaring_read_1724`), the ruling's cost. The ruling
as relayed also said "the statement itself otherwise"; read literally, an ordinary statement's name
would end with that statement, refusing the 9 read in a later statement too (none in an `.error`
fixture). As put and recorded it is the enclosing block, confirmed 2026-12-13 ("yes enclosing
block"; item 22).

### Declare or write: three designs (decided 2026-12-13: (B))

The owner, after ruling binders write, questioned the declare-or-write hybrid itself, and on
2026-12-13 ruled (B) ("B"): it is the model's `ruled`; (C), the hybrid ruled 2026-12-12, and (A) are
its counter-variants (`variants.DESIGN_OPTIONS`):

- **(B)** as ruled (`positions`): declaring positions (`let`, `var`, a parameter, every binder
  target, a comprehension's included) always make a fresh binding that shadows; store positions
  (`=`, augmented `=`, the bare walrus) always write the nearest visible binding and are a compile
  error on an unbound name (`bare-store-needs-let`, `comp-walrus-needs-let`); `(let x := e)` and
  `(var x := e)` declare in an expression (not spelled by the bed). #1974 section 2's October
  position for binders ("binders are fresh"), and today's compiler for them.
- **(C)** `binders-write`: a bare walrus or bare binder target declares on a new name and writes a
  visible `var` (2026-12-12; section "Binders write").
- **(A)** `keyword-only`: as (B), but a binder declares only with the keyword (`for var x in`); a
  bare binder target is a store (`binder-stores`), a compile error on an unbound name
  (`bare-binder-needs-var`).

| | (B) as ruled | (C) binders write | (A) keyword-only |
|---|---|---|---|
| shapes moved against today / against (B) | 6,004 / 0 | 6,014 / 280 | 6,172 / 184 |
| add a module variable: silent pairs, a new name turned into a write | 0 | 58 | 0 |
| add an enclosing local: the same | 0 | 24 | 0 |
| add an enclosing local: a write / a read that moves to it (any write-through design) | 60 / 184 | 68 / 164 | 72 / 164 |
| run and print other than Python | 1,055 | 955 | 981 |
| ... a store reaching an outer binding / a read after a binder / after a block declaration | 800 / 120 / 135 | 800 / 20 / 135 | 800 / 46 / 135 |
| C# twins: all agree / = C# only / = Python only / alone or all differ | 2,374 / 1,107 / 100 / 286 | 2,356 / 1,141 / 126 / 244 | 2,356 / 1,137 / 126 / 248 |
| refused where Python runs | 3,712 | 3,699 | 3,749 |
| ... a bare walrus on a new name / a comprehension's / a bare binder on a new name | 124 / 3 / 0 | 0 / 0 / 0 | 124 / 3 / 21 |
| ... refused here, not in (B) / refused in (B), not here | 0 / 0 | 63 / 76 | 37 / 0 |
| exceptions the rule needs | 0 (its one, a walrus onto a comprehension's target a compile error, dropped 2026-12-13) | 4 (that; a comprehension's target may not reuse a visible name; `except ... as` outlives its handler; a failed `case` capture) | 3 (the first and the last two, for the bare form) |

Adding a module variable moves no write or read in any design (the module is the outermost scope).
(B) and (A) refuse the new-name walrus, so adding a variable turns a refusal into a run, which is
loud. (B) leaves more reads unlike Python: a binder target is fresh, so the read after a loop sees
the outer variable where Python's loop wrote it. (A) refuses every bare binder on a new name;
spelled `for var x`, those mean what (B)'s do.

**Real code** (`build_tools/semantic_model/corpus_scan.py`, a textual scan: indentation scopes, no
parser; the stdlib's 61 files and the fixtures' 4,290, Integration and Conformance, read from git at
`corpus_scan.CORPUS_AT`, a commit of `dev`, so the counts are a dated record no later fixture moves; the
page's other scans of the fixtures and the stdlib, and the tests that pin them, read the same commit): bare walruses on
a name nothing visible binds, each `(let ...)` under (B) and (A): stdlib 0, fixtures 56 of 88 (9 in
`.error` fixtures). Binder targets that reuse a visible name: `for` stdlib 0 of 74, fixtures 19 of
608 (10 `.error`); `with`/`except ... as` stdlib 0 of 39, fixtures 11 of 200; a comprehension's
fixtures 7 of 245. Under (C) and (A) each writes the outer variable; under (B) each keeps today's
meaning. Reads of a binder target after its block: 13 in the fixtures where the name is visible
otherwise (today the outer binding; under (C) and (A) the loop's last value), 1 where it is not.
Under (A), bare binders on a new name to respell: stdlib 113, fixtures 1,016.

**One binding per loop, or one per pass?** Observable only through closures; measured (sharpyc on
this branch, CPython 3.15.2, the C# twin with Roslyn; `review.CLOSURES`):

| Program | sharpyc | Python | C# |
|---|---|---|---|
| (1) lambdas made in a `for` body, called after the loop | 0 1 2 | 2 2 2 | 0 1 2 |
| (2) the same with a nested def | 0 1 2 | 2 2 2 | 0 1 2 |
| (3) a comprehension of lambdas capturing its target | 0 1 2 | 2 2 2 | 0 1 2 |
| (4) a `while` body's `let k`, captured on each pass | 0 1 2 | 2 2 2 | 0 1 2 |
| (5) the target reassigned in the body before the capture | 0 10 20 | 20 20 20 | CS1656 |

C#'s own `for (int i = 0; i < 3; i++)` shares one variable (3 3 3). The model's `late` (a def or a
lambda reads an enclosing binding when it runs, by reference) is silent on how many bindings a loop
makes, and no shape covers it: every binder shape iterates over a one-item list and makes its closure
after the construct. **Decided 2026-12-13** ("fresh per pass yes"; the lean of 2026-12-12: "maybe
it's better to match C#/Rust, as it is fresh per pass as mentioned above"): a `for` target is a
fresh binding per pass, as C#'s `foreach` and Rust's `for`; today's compiler already does it in all
five cases. Python's one binding per loop makes it a silent deviation (a `deviations.yaml` row on
the work list, "a loop target is fresh per pass"), with no shape in the bed. For a comprehension's target it means
fresh per element (3), and for a `while` body's declaration fresh per pass (4), both today's. Under
(C) and (A)'s bare form a binder over a visible `var` writes that one variable on every pass, so
closures in the body see its last value (Python's), while over a new name each pass is fresh: the
rule held there only for a new name or `for var x`; (B), as ruled, is fresh always.

### Adding a property or a variant

- **A property**: add it to every row of its table (a test requires one property set per table),
  read it in `facts()` or in a claim through `f.has(kind, prop)`, and mutation-test the claim that
  reads it. A value that a pending ruling changes is a dict with one value per stage, not a pair of
  `now`/`pending` claims. A cell no sentence states goes in `UNWRITTEN`.
- **A claim**: read properties, never a kind's name, directly or through a module-level value keyed
  by kind (a per-row value is a column: the refusal code of a store in a binder's body is REGIONS'
  `fixed_code`). The test follows the values a claim names; the few that say which rows a table has or
  how a key is spelled (`WALRUS_HEADERS`, `BLOCK_FORMS`, ...) are listed in `STRUCTURE` with the reason.
  A claim whose cited sentence names one construct and nothing else may be exempted in `NAMES_A_KIND`,
  with the reason; none is today.
- **A variant**: add a `Variant` to `VARIANTS` in `variants.py` (property values, a value for one
  stage, claims disabled or added, resolutions dropped or added, a stage). The tests run every
  registered variant. Pin a result only after reading its examples.

### Limits of the bed

- **The shapes are fixed.** A variant is judged on the baseline's 13,366 shapes (the bed's tables count
  the 11,359 before slice 8 not under a module `let`; those 1,935 are their `const` twins as ruled under every variant). A lambda that holds
  statements, or a declaration in a comprehension, is not among them.
- **Derived, not measured.** A variant's verdict is what the claims say under it. Where it runs,
  the python twin is the only observation.
- **One flip at a time in the sweep.** Combinations are named variants.
- **"A block hides its locals" is now a property** (`SCOPE_KINDS.block.hides`, slice 2); its
  flip is `blocks-leak`. The 120 clashes it makes are the finding: a leaking block needs a
  sentence for a binding that may be unbound, which python answers at run time
  (UnboundLocalError) and the T2 tie-break would answer at compile time.

## The C# third oracle

Python is evidence only where it runs the same program with the same meaning; C# is the other
language the axioms name. `csharp.py` writes each shape's **C# twin**, `render(c, cs=True)`: the
same program as a C# programmer writes it, with the same names and values (a module variable is a
static field of `Program`, a module function a static method, a nested function a local function,
a block a block, and each binder C#'s own: `foreach (var x ...)`, `catch (ArgumentException x)`,
`using (var x = ...)`, `case var x:`, a lambda parameter for a comprehension's target; `print(tag,
value)` is a helper with python's text for an int, a list and an exception). It is not what the
lowering emits (which renames `x_1` to keep Sharpy's meaning), so C#'s own rules show up as
observations. `measure --csharp` compiles every twin with Roslyn 5.12.0 (`LanguageVersion.Latest`)
in one process and runs those that compile, through the serialized dotnet wrapper
(`csharp/CsOracle.csproj`, not in `sharpy.sln`); 3,194 twins take about 12 seconds. The cache holds a
`csharp` observation beside `sharpy` and `python` for exactly the shapes with a twin, and
`csharp_hand` holds eight programs written by hand (a store in a binder's body, and the mental
model's rows whose shape has no twin).

**No twin, no vote.** 8,011 shapes have none, each for a recorded reason (`csharp.NO_TWIN`):

| Reason | Shapes |
|---|---|
| `global x` / `nonlocal x`: C# has no declaration that names an outer variable | 3,514 |
| a walrus: C# has no expression that declares a local | 2,119 |
| a bare store: Python's rule makes it a declaration or an assignment, which C# spells apart; which one a C# programmer writes is the question under study | 1,572 |
| `x += 1` on a `let`: C# has no immutable local | 406 |
| the module's `x` is a function or a class: printing a method group or a type means nothing shared | 400 |

**The agreement classes** (`check.py` prints them with `--stage`; a refusal agrees with a refusal
whatever its code, a refusal never agrees with a raise):

| Which agree | Sharpy today | Sharpy as ruled |
|---|---|---|
| all three | 1,942 | 1,942 |
| Sharpy = C# != Python | 422 | 913 |
| Sharpy = Python != C# | 75 | 75 |
| Sharpy alone (Python = C#) | 0 | 0 |
| all three differ | 755 | 264 |

(Under binders write, 2026-12-12 to 2026-12-13, as ruled it was 1,924 / 947 / 101 / 18 / 204. Under
ruling 2, before no-global and binders write (2026-12-12), it was 1,888 / 881 / 25 / 54 / 346;
before rulings A and B 1,888 / 785 / 25 / 54 / 442: their 96 augmented stores in a nested def move
from "all three differ" to "Sharpy = C#". Before ruling 2 it was 1,930 / 863 / 75 / 12 / 314.)

**Where a ruling is a C# rule.** The Sharpy = C# class grows from 422 to 913 as ruled
(`pending-rulings-landed`: 491 twins toward C#, none away). Explicitly (and rulings A and B with
no-global: a C# local function writes the local it captures and a method a static field, so all 138
augmented-store twins they let run print what C# prints):

1. **The binders ruling was CS0136; design B is not.** Before binders write (2026-12-12),
   `binder-reuses-local` refused 129 twin reads and C# refused 108 of them with CS0136 (a `foreach`,
   `catch`, `using` or pattern variable may not reuse an enclosing local's name). Design B
   (2026-12-13) makes every binder target fresh, so it shadows where C# refuses: 92 twin reads after
   a binder reusing a visible local are "all three differ" (C#: CS0136), and 28 reusing a module
   variable print what C# prints (a static field is shadowed). No claim as ruled is that C# rule;
   against binders write (C), B moves 143 twins, 46 toward C# and 62 away.
2. **R-KX is CS0841.** All 275 reads above the function's own binding that R-KX refuses as ruled
   (193 under ruling 2, which made 82 plain unbound reads; no-global gives them back) are refused by
   C# as a local used before its declaration (CS0841; CS0844 where the local hides a field).
3. **R-KX's nested extension is CS0841 too.** All 128 nested reads option (a) refuses are refused by
   C# the same way: a local function may not read a local its enclosing method declares below it.
   The owner's option (a) is C#'s rule.
4. **A `with` target is read-only in C# (CS1656)**, which is today's SPY0908 crash: the binders
   ruling's point 1 makes it rebindable. A `foreach` variable is read-only in C# too (CS1656), where
   Sharpy and python rebind it; a `catch` variable and a `case var` capture may be rebound in both.

**Where Sharpy is not C#.**

1. **A method reads a class member's name**: 75 reads in a method of a class with a member `x`
   read the module's variable or constant `x` in Sharpy and python and the member in C# (C# methods
   see members unqualified), today and as ruled (ruling 2 refused the 50 over a module variable;
   no-global reads them again). `class-is-not-closed` brings 100 twins to C#'s answer. These 75 are
   the whole "Sharpy = Python" class as ruled (binders write's 26 binder reads went with B).
2. **Ruling 2 moved Sharpy away from C#; no-global moves it back.** C# reads a static field by bare
   name: ruling 2 took 120 twins away from C#'s answer. As ruled, against the same model with the
   module variable hidden (`global-kept-b`), 167 come to C#'s answer and 16 leave it. "Sharpy alone"
   is 0: no comprehension target is refused for a reuse under B.
3. **The residue of the rulings.** 255 twin reads still print other than python once every ruling
   lands: 81 block declarations that reuse an enclosing local (Sharpy reads the outer local, python
   the block's, C# refuses it, CS0136; ruling 1 decides Sharpy's answer is right), 54 block
   declarations under a module variable, which C# prints as Sharpy does (a block local hides a static
   field), and 120 reads after a binder whose fresh target reuses a visible name (design B; 30 per
   statement binder), where C# refuses the reuse of a local (92, CS0136) or shadows a static field as
   Sharpy does (28). Under ruling 2 only the 81 were left; under binders write 16 binder reads. The 138 twin writes that print other than python as ruled (rulings A and B, 96; no-global,
   42) print what C# prints.
4. **An augmented store to a name C# can see**: 204 `x += 1` refused by Sharpy and raising in
   python run in C#, which writes the enclosing local a nested function captures (132, SPY0621) or
   the class member a method sees (72, SPY0606 and a companion code). Sharpy and python both reject
   it; only the time differs.

**The variants against C#** (twin shapes the variant changes; of them, brought into C#'s agreement
and taken out of it; the what-ifs of a ruling against `ruled`, the rest against `today`):

| Variant | Against | Changed | Toward C# | Away from C# |
|---|---|---|---|---|
| `pending-rulings-landed` | today | 613 | 491 | 0 |
| `class-is-not-closed` | today | 333 | 100 | 65 |
| `use-before-definition-raises` | today | 385 | 39 | 112 |
| `outer-reads-need-a-declaration` | today | 918 | 296 | 468 |
| `module-reads-need-a-declaration` | today | 321 | 81 | 86 |
| `no-shadowing` | today | 1,203 | 359 | 811 |
| `no-shadowing-with-module` | today | 2,290 | 487 | 1,593 |
| `parameters-let-like-now` | today | 249 | 0 | 200 |
| `blocks-leak` | today | 247 | 0 | 61 |
| `capture-by-value` | today | 163 | 0 | 120 |
| `comprehensions-leak` | today | 18 | 0 | 18 |
| `comprehension-is-a-function` | today | 8 | 0 | 4 |
| `rkx-same-scope-only` (option (c)) | ruled | 128 | 0 | 104 |
| `let-stays-mutable` | ruled | 0 | 0 | 0 |
| `global-kept` (ruling 2 as of 2026-12-12, a record) | ruled | 517 | 92 | 178 |
| `module-writes-need-global` (as of 2026-12-12, a record) | ruled | 204 | 92 | 58 |
| `global-kept-b` (ruling 2, with design B) | ruled | 409 | 16 | 167 |
| `module-writes-need-global-b` (N6's `global` half, with design B) | ruled | 75 | 0 | 42 |
| `binders-no-reuse` (2026-12-12 morning) | ruled | 159 | 92 | 46 |
| `binders-ignore-module` (2026-12-11) | ruled | 129 | 92 | 16 |
| `binders-write` (design (C), ruled 2026-12-12, superseded) | ruled | 143 | 62 | 46 |
| `keyword-only` (design (A)) | ruled | 174 | 58 | 46 |
| `s2-extended-to-case` | ruled | 120 | 92 | 28 |
| `nonlocal-required` (ruling A's rejected form) | ruled | 96 | 0 | 96 |
| `stage2-not-landed` | ruled | 171 | 0 | 138 |
| `rkx-not-landed` | ruled | 403 | 0 | 379 |
| `binders-not-landed` (only `with ... as` rebindable left) | ruled | 0 | 0 | 0 |

The rejected options of R-KX, the parameters and the capture all move away from C#: option (c) of
R-KX takes 104 reads out of C#'s answer as ruled (56 under ruling 2), the let-like parameters 200,
and capturing by value 120 (C# captures the variable). Ruling 2 was the one decided ruling that moved
away from C# (120; superseded); rulings A and B with no-global move only toward it (138). Design B
moves away from C# where a binder reuses a local (CS0136 refuses it; the no-reuse rules of 2026-12-11
and 12 bring 92 twins to C#'s answer) and toward it where a binder reuses a module variable (C#
shadows a static field).

`class-is-not-closed` gives a member read the member's value (`render.member_value`, 30 + i): the
prediction read 20 + i before the C# twin measured it, a renderer error that changed no pinned count
(python never reads a member).

**Limits.** The twin is one C# programmer's spelling: a different but equally idiomatic one (`is
var x` for a capture, another exception type for `ValueError`) could move a cell. `print`
of an object other than an int, a list or an exception compares as `<object>` in all three. The
stores, walruses and declarations have no twin, so the C# oracle says nothing about the write half
except through the eight hand programs.

## How it relates to what exists

- **Axioms and laws** stay the reason for a claim. A claim cites its law.
- **A ruling** becomes a change to the model: a new claim, a new condition, or a new row in the
  definitions. The model then says which programs the ruling changes, before it lands.
- **The rule table** for reads is a second oracle (piece 2, slices 4 and 5): 10 of its 133 Read
  rows are derived, 123 are outside the bound with a named reason, and none disagrees.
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
| 2. Reads and visibility (slices 1 to 7 done) | What a bare, qualified or aliased name means at a position | order, ordered, late (slice 1); hides, region (slice 2); spelling | N1, N2, N4, N5, N7; the 134-row table |
| 3. Readiness (slices 1 and 2 done: a body that runs later, the fields of an object) | Whether a value is initialized when read, and in what order initializers run | body, home, event (slice 1); slot, host, base (slice 2) | variable_declaration, generators, lambdas; R-RM to R-RV, constructors, structs, properties |
| 4. Members (slice 1 done: the class body) | Static, instance and `const` members; inheritance; nested types; generic statics | member kind, receiver, site, path, host (slice 1); host identity | classes, inheritance, static_methods, R-KG, R-KU; the class-body rulings of 2026-12-12 |
| 5. Control flow (slice 1 done: statements) | Reachability, definite assignment, narrowing | construct, fact (slice 1); expression edges | walrus, type_narrowing, match |
| 6. Types (slice 1 done: conversion, common type) | Assignability, nullability, common type | number, head, slot, join (slice 1) | nullable_types, generics, overload_resolution |
| 7. Calls (done: which argument fills which parameter, which overload, what a type parameter stands for, the order of evaluation) | What a call binds, which overload it calls, what a type parameter stands for | parameter kind, argument, route (slice 1); criterion (slice 2); bound, constraint (slice 3); event, before (slice 4) | expressions, function_parameters, flexible_arguments, spread_operator, overload_resolution, generics, type_parameter_defaults |

Pieces 2 and 3 reuse piece 1's frames and add facts. R-TO's order is 4, 5, 3, 6; piece 6's slice 1 and piece 7
were built ahead of piece 3 at the owner's request (2027-01-01). Piece 3's slice 1 has the closures and `defer` that piece 5 leaves
out, and its slice 2 the fields of an object while its `__init__` runs. Next: a narrowing that a later body relies on.

**Built: C# as a third oracle** (deliverable D): see "The C# third oracle" above.

## Limits

- **It is bounded.** Three frames and two bindings for a store, three for a read. A clash that
  needs four frames is not seen: a read four functions deep, or a lambda in a comprehension.
- **A read's bound is narrower than a store's.** No read in a class body's own positions (piece
  3), a block is an `if` body only, the module binds no def or class, and only a `var` frame is rebound. A read stands in one
  statement slot; Layer S's test says why the other 17 are the same position.
- **A block's form varies only where it holds the store.** A block with a frame below it is an `if`
  body; the full product of forms over every block would be 12,180 more shapes. Five statement
  bodies are left out (`elif`, the `else` of a `while`, a `for` and a `try`, and `defer`, which has
  no python twin and runs at scope exit); `BLOCK_SLOTS_LEFT_OUT` gives each reason, and a test
  checks the forms and the omissions against Layer S. Of the expression positions in a header,
  only the `if` and `while` tests are modelled; a `for` iterable, a `match` subject, a case guard,
  an `elif` test and a `with` item are not.
- **A claim is a reading of a sentence.** The guard is written by hand, and a reviewer checks it
  against the sentence it cites. The model catches a wrong reading only when the compiler disagrees.
- **Stage 2's syntax is not modelled.** The `ruled` stage applies pending rulings to today's shapes;
  Stage 2's bare-store semantics (rulings A and B) is two pending claims, not a stage of its own.
  A program spelled with `let` is the same shape as its annotated twin.
  So the keyworded binder (`for var x`, the binders ruling's point 3) had no shape, and is gone with
  design B (2026-12-13): a binder always declares. The keyword walrus (`(let x := e)`,
  `(var x := e)`) has no program today (SPY0100, SPY0104): slice 8's walrus-header shapes spell
  today's bare walrus, and as ruled their verdicts are the keyword forms' (one row per spelling).
  Slice 8 also stores in a binder's body (14 shapes), so REGIONS `rebindable` is measured.
- **Pieces 1 to 6 compare only the first error code**, as `ruling_evidence.py` reports it; piece 7 compares each.
- **It is not a proof.** "Derivable" means derived for every shape within the bounds.

## Open for the owner

**Decided (owner):** "The specification states the compiler's current behaviour; where a change is
planned, or the behaviour is a bug or gap, the spec states the aim alongside. So the model's `today`
stage is what the spec's present tense must match, and `pending` claims are aims." This answers
finding 1: the present tense describes `today`, and a stage value or a `pending` claim is an aim the
spec states beside it.

**Decided (owner, 2026-12-11): "keep params reassignable".** A parameter may be reassigned at every
stage, as in C# and Python; a bare store from a nested function to an enclosing parameter is a
crossing (SPY0621), and `nonlocal` over it writes it. It supersedes R-GV's B3 and the 2026-12-09
"SPY0225 like a let" ruling; the R-TI drafts are withdrawn (experiment bed, finding 1). Outside the
model, the records that still say otherwise are listed for a follow-up; the model does not edit them.

**Decided (owner, 2026-12-11): "`for var x` only, var-like by default"**, with "the nested
comprehension needs `for var x` too". Modelled in "The binders ruling" below; it replaces S2 and
answers question 4. **Superseded 2026-12-12 for statement binders** (binders write, like a walrus),
and all of it 2026-12-13 by design B (every binder fresh; `for var x` gone). Counter-variants
`binders-no-reuse`, `binders-ignore-module`.

**Decided (owner, 2026-12-11), ruling 1: a block declaration shadows** and ends with the block
("like Rust"). Today's behaviour; the 81 residue reads are its deviation from python (section
"Ruling 1").

**Decided (owner, 2026-12-11), ruling 2: `global x` for reads as well as writes** of a module
variable; a nested def sees its enclosing def's declaration (the owner's lean). Pending in the
model (section "Ruling 2"); `mod.x` deferred. **Superseded 2026-12-12 by no-global**; its model is
the counter-variant `global-kept`.

**Decided (owner, 2026-12-11), rulings A, B and C: "1) retire. 2) bare store writes. it's
consistent. 3) const".** `nonlocal` is retired with Stage 2 (a bare store writes the nearest visible
binding; `nonlocal` deprecated like `auto`); a def nested in one that declares `global x` writes it
with a bare store (option (c)); the stdlib's never-written module variables become `const`. Sections
"Ruling A", "Ruling B", "Ruling C" and "Where the rulings leave the language".

**Decided (owner, 2026-12-11): "give const its usual meaning"** (ruling C refined: `const` a
compile-time constant, `let` assign-once at any level, a module `let` read bare), and **R-QS
amended** ("yeah the proposed values in the examples make sense"). Sections "`const` its usual
meaning, and a module `let`" and "R-QS amended".

**Decided (owner, 2026-12-12):** a class-body `let` is an instance member ("class-body should be
instance, because we have `@static` ..."; section "`const` its usual meaning", (iii)); write-through
(rulings A and B) lands with Stage 2; R-QS row 5 keeps its exception ("keep the exception,
comprehension target stays a compile error"). Items 7, 10 and 11 below. The same day, the four
questions item 10 left: "keep let only" (`@final` on a field deprecated), "i would do strict
once-only" (exactly once, in the initializer or `__init__`), "`@static let` yep", and "sure. make
sure it's tracked" (the 8 interface `const`s wait on #2383). Then "accept" (the 18 "exactly once"
verdicts as proposed, with the rule and its basis) and "sure" (SPY0440 stays, SPY0252 reused, one
new code for "assigned more than once"), and "fold it into SPY0252, and leave deprecation to the
implementation plan" (a read before the assignment is SPY0252; the deprecation warnings are the
implementation plan's).

**Decided (owner, 2026-12-12), five answers from the review.** (1) No-global ("yes"), landing with
Stage 2: a module variable is the outermost scope, read bare (ruling 2's read half withdrawn) and,
with Stage 2, written bare by a store, augmented store or walrus; `global x` deprecated like
`nonlocal` and still required to write until then. It supersedes ruling 2 and N6's `global` half
(#2424), restates #1974 B9 as amended 2026-10-13 and subsumes ruling B. (2) The silent walrus class:
"iii", accepted, a stated hazard. (3) A bare binder over a visible module variable a compile error
("maybe compile error"), superseded the same day by (6). (4) The keywordless `x: int = 1` does not
survive Stage 2 ("no"): retired everywhere, a compile error with a fix-it to `let` or `var`.
(5) `var` a hard keyword ("yes"): B11 stands, backticks escape it. (6) **Binders write**, ruled the
same day: "me personally, i would go for consistency. simpler language and mental model. linters can
steer away from using them, but if someone wants to, they can." A bare statement binder behaves like
a walrus (section "Binders write"). Items 12 and 13 below.

**Decided (owner, 2026-12-13): design B** ("B"): "declaring positions make new names; stores write
existing ones" (section "Declare or write"; the model's `ruled`). It supersedes binders write
(2026-12-12), the 2026-12-11 no-reuse rule and `for var x` ("that means `for var` is gone because
there's no need, it always declares a fresh binding"), the comprehension target's reuse refusal,
R-QS rows 1 and 5 as amended (restated, section "R-QS amended"), and the accepted silent-walrus
hazard (0 pairs now). The same day: "fresh per pass yes" (a loop target fresh per pass) and "var x
:= e yes" (`(var x := e)` beside `(let x := e)`). Items 14 to 17 below.

**Decided (owner, 2026-12-13): "i agree to all"**, to four questions as put: a keyword walrus's
name lives in its construct, reads after it refused (R-QS row 1 restated); an `elif`'s from its own
test downward; a `while` test's fresh per pass; and B's one exception dropped (superseding item 11).
Items 18 and 20 below.

**Decided (owner, 2026-12-13): "yes enclosing block"**: a keyword walrus in a plain statement (no
construct header around it) lives in the enclosing block. Item 22 below.

**Open:** item 19 (item 21 closed by slice 8, 2026-12-13; items 23 and 24 decided 2027-01-01).

1. **Decided: yes** ("yes they should"). Should the model's gate join the commit gate? It runs in
   the Python job without a compiler; the cache goes stale when the compiler changes, and
   `test_the_cache_is_what_this_compiler_does` re-measures a live sample where a compiler is built.
2. **Decided: its own class.** Is the walrus defect (finding 4) a cell of #2425 or a class of its
   own? Filed as #2844 for the block positions; the comprehension cell is a comment on #2425.
3. **Decided 2026-12-10: (a).** When #2425 lands, does R-KX reach a nested function's read? (Piece 2, findings 2 and 3.)
   A read in a nested function past a binding its enclosing function makes below the nested def:
   72 such shapes run today and read the module's (or a farther function's) value, where python
   reads the enclosing one (68) or raises NameError (4); 20 more, with the module's variable below
   the functions, are refused by the interim rule (slice 3 adds 16 and 8 below a class body).
   Options: (a) R-KX covers it, as #2425's comment 7462820377 proposes: all 92 refused at `ruled`;
   (b) R-KX stays same-scope and the interim rule's nested half stays in force: the 20 stay
   refused, the 72 keep running; (c) R-KX stays same-scope and the interim retires as planned: all
   92 run, 86 printing a value python does not and 6 where python raises NameError.
4. **Decided 2026-12-11, superseded by the binders ruling below.** Does S2 name a `case x:` capture? (Piece 2, slice 2, finding 3.) Options: (a) yes, a capture
   is a construct's target: the 12 running shapes that print other than python, and 3 more, are
   refused at `ruled` (15); (b) no, and a `deviations.yaml` row states it (12 shapes keep running,
   printing the outer value).
5. **Decided 2026-12-11, ruling B: (c).** A write from a def nested in one that declares `global x`:
   a bare store writes it; `global x` is the one marker (section "Ruling B"). Subsumed 2026-12-12 by
   no-global, which writes a module variable bare from any function.
6. **Decided 2026-12-11, ruling A: retire.** `nonlocal` is retired with Stage 2: a bare store writes
   the nearest visible binding (section "Ruling A"). Ruling C (the stdlib's never-written module
   variables become `const`) is a migration the model needs no change for (section "Ruling C").
7. **Decided 2026-12-12: (a), with Stage 2.** When does write-through land? (a) with Stage 2, as
   ruled; (b) before it: each of its 658 shapes is refused today (SPY0621), so landing it in Stage 1
   would change no running program, and `nonlocal`'s deprecation could start then.
8. **Decided 2026-12-11: yes** ("give const its usual meaning"): a module `let` is read bare like a
   `const`, and is in the model (section "`const` its usual meaning").
9. **Decided 2026-12-11: R-QS amended** (section "R-QS amended"); its last sentence is removed.
10. **Decided 2026-12-12: (b).** A computed class-body constant: (a) a class-body `let` as an
    assign-once static member; (b) as an assign-once instance member; (c) another spelling (a
    `@static` field or a read-only static property); (d) the class-body `const` keeps any
    initializer. Its four follow-ups, decided the same day: `let` only, `@final` on a field
    deprecated; exactly once, in the initializer or `__init__`; a computed class constant is
    `@static let`; the 8 interface `const`s wait on #2383 (section "`const` its usual meaning",
    (iii)). The 18 "exactly once" verdicts were ruled the same day as proposed ("accept"), and the
    diagnostics ("sure": SPY0440, SPY0252 reused, one new code).
11. **Decided 2026-12-12: keep it refused; superseded 2026-12-13 (item 20): dropped.** R-QS row 5's "var-like" and a comprehension's target:
    the model keeps a comprehension's `for` target not rebindable (a walrus onto it is SPY0704 today,
    Python's SyntaxError); row 5 now states the exception.
12. **Decided 2026-12-12: retired** ("no"). The keywordless `x: int = 1` is a compile error with a
    fix-it to `let` or `var` everywhere once Stage 2 lands. In the model the `ruled` verdicts are tied
    to the `var` spelling (`binding.SPELLING`, `render(..., spelling="var")`), and the keywordless
    program is refused as ruled (`binding.KEYWORDLESS_AS_RULED`). B11 decided too: `var` a hard
    keyword (section "#1974's October rulings, audited").
13. **Decided 2026-12-12: yes** (no-global), with the silent walrus class accepted ("iii");
    the hazard is gone with design B (2026-12-13), which is option (i).
14. **Decided 2026-12-13: (B)** ("B"). Declare or write, three designs (section "Declare or
    write"): (B) is the model's `ruled`; (C) `binders-write` and (A) `keyword-only` its
    counter-variants. With it, "fresh per pass yes": a loop target is a fresh binding per pass,
    today's compiler's behaviour, a silent deviation from Python (a `deviations.yaml` row on the
    work list).
15. **Answered by B (2026-12-13):** a comprehension's `for` target is fresh like every binder; the
    variant `comp-target-writes` went with the question.
16. **Gone with B (2026-12-13):** when binders write lands, and its lint: a binder never writes, and
    keeps today's meaning, so nothing waits on the codemod for it.
17. **Decided 2026-12-13: both** ("var x := e yes"): `(let x := e)` and `(var x := e)` exist (section
    "Keyword walrus forms").
18. **Decided 2026-12-13: (2) the construct** ("i agree to all"; section "Keyword walrus forms"),
    with a read only where definitely assigned and reads after the construct refused (2 fixtures
    outside `.error` read one); an `elif`'s name from its own test downward (C#'s `else if`); a
    `while` test's fresh per pass (a change from today's one hoisted local).
19. **Open: `for let x`** (an immutable binder target): lukewarm, additive later; not offered by B.
20. **Decided 2026-12-13: drop it** ("i agree to all"; superseding item 11): a walrus onto a
    comprehension's `for` target writes it like any var-like binder (Python's SyntaxError, SPY0704
    today; C# runs the twin). B has no exception. Since slice 8 it decides 2 shapes
    (`comp-target.rebindable`, false today and true as ruled, read by `binder-body-store`).
21. **Closed 2026-12-13 by slice 8** (72 shapes, measured; section "Slice 8"). The following are
    shapes now, each ruling deciding a non-zero number of them, the model equal to sharpyc on 70 of
    72, and no clash or gap at `ruled`:
    - a walrus-made name stored to later, and read at each site of its header;
    - a binder in a nested def over an enclosing variable;
    - a binder over a `let`, a module `const` or `let`;
    - a store to a binder's target in its body.

    Outside, with the reason recorded:
    - a binder hosted by a lambda or comprehension;
    - a walrus header under a visible binding (so the `elif` start's "hides nothing");
    - closures per pass (measured probes);
    - the class-body rulings.
22. **Decided 2026-12-13: the enclosing block** ("yes enclosing block"): a keyword walrus in a plain
    statement, with no construct header around it, lives in the enclosing block, as put and recorded.
    The relayed "the statement itself otherwise", read literally, would have refused the 9 fixture
    walruses read in a later statement (none in an `.error` fixture); they keep running.
23. **Decided 2027-01-01: (a), a store's narrowing follows the paths** ("yeah i think so"). (Piece 5, finding 5.)
    After `if x is None: x = 1`, `x` is an `int`: as for an assignment and for a test, a narrowing holds after a
    construct where every path into it brings one, and ends where any path ends it. It is the model's reading;
    the compiler (#2488) and a sentence in type_narrowing.md are still to follow. The option not taken: (b) a store
    narrows to the end of its block, and a store in an inner block always ends the outer one's narrowing. Both remove
    the programs that compile and throw; only (a) lets the lazy-init shape of #2488 run.
24. **Decided 2027-01-01: (a), the common type of `T` and `T | None` is `T | None`** ("yes", to that question as put).
    (Piece 6, finding 1.) R-OP is ruled (owner, 2026-11-12: "`T | None` is loose", docs/design/nullability.md) and not
    yet implemented for value types (#2674). It lets an `int | None` into an `int` slot, with a warning and a
    `TypeError` on `None`; an `int` goes into an `int | None` slot already. R-W gives `a if c else b` the type of the
    operand that accepts the other, and then both do. `T | None` is the one whose slot needs no check, so no value is
    lost and nothing throws at the join. It is the model's reading, for value and reference types alike; the compiler
    (which refuses `str` beside `str | None` today) and a sentence beside R-W are still to follow. The option not
    taken: (b) neither, the compiler's rule today for two types that accept each other: refuse and ask for an
    annotation, which would stop 8 shapes that run.
25. **Decided 2027-01-01: (a), `*rest` may be filled by its name** ("if C# allows it, yeah"). (Piece 7, finding 4.)
    `f(rest=88)` runs today and makes `rest` a list of one item. C# fills a `params` parameter by name too (measured);
    Python refuses the keyword. A sentence in function_variadic_arguments.md is still to follow. The option not taken:
    (b) refuse it (SPY0234).
    **A whole list by name** (`f(rest=xs)`), which C# allows for an array, was considered ("worth considering assuming
    there's no pitfalls") and is left out, as it has three. For `*rest: object`, or `*rest: T`, a list is itself one
    value, and the call runs so today: it would change meaning without a word, and C# gives an `int[]` as one value and a
    `string[]` as two (measured). C# hands over the caller's own array, so a store in the function reaches the caller. And `f(*xs, k=5)`
    says it already, without either doubt (as specified; for `*rest: object` a `list[int]` is one value there today, #2944).
26. **Decided 2027-01-01: (b), `C()` on a struct runs an `__init__` whose parameters all have defaults** ("i imagine
    it shouldn't skip it"). (Piece 7, finding 5.) With `__init__(self, factor: float = 3.0)`, `Scale().factor` is `0.0`
    today, silently; `Scale(factor=3.0)`, a class, and python give `3.0`. C# gives 0 too, so this departs from C#, for
    N3's reason: no silent default. The empty constructor remains where a parameter is required (`Vector()`, #2023).
    It is the model's reading; the compiler and a sentence in structs.md, which states the same for a
    struct with no written `__init__` (`H()`), are still to follow. What C# makes without a call, such as the elements of
    a new array, stays zero. The option not taken: (a) the empty constructor always, as C#.
27. **Decided 2027-01-01: (a), a list spread over a fixed parameter and a `*rest` is refused** ("refuse"). (Piece 7,
    finding 6.) `def f(a: int, *rest: int)` and `f(*xs)`: whether `a` gets a value depends on the length of `xs`, which is
    known only at run time. So it is refused (SPY0357), as where there is no `*rest`: a compile error over a run-time one. Today
    it crashes the compiler (SPY0908, #2944). A list that only `*rest` takes runs. The compiler and a sentence in
    spread_operator.md are still to follow. The option not taken: (b) run it as Python does, with a `TypeError` where
    `xs` is too short.
28. **Decided 2027-01-01: (a), a base class's overloads are candidates, and the derived class's are asked first** ("yes", to
    that question as put). (Piece 7, finding 8 of slice 2.) `class Writer` has `put(x: int)`, `class Loud(Writer)` adds
    `put(x: str)`, and `Loud().put(7)` runs the base class's, as in C#: a base overload is called only where none of the
    derived class takes the call, so a derived `put(float)` takes `7`. An override in the derived class counts as the base
    class's, as in C#. overload_resolution.md says "method resolution walks the base-class chain to gather candidates", without
    the order; method_overloading.md's "overloads must be in the same class" is to give way. The compiler (which refuses the
    call, SPY0220) and both sentences are still to follow. The option not taken: (b) a `put` in the derived class hides the
    base's, as in Python.
29. **Decided 2027-01-01: (a), overload_resolution.md follows C#** ("yes, correct the page to match C#"). (Piece 7, finding 6 of
    slice 2.) The page is corrected at the three places: a declared shape is compared last (criterion 10), a `*args` counts as
    the values it takes (criterion 6), and of two variadics the one that declares more parameters is better (criterion 9).
    The checker is still to follow (#2806): it picks as the page did, and where C# then runs another overload, the call has the
    wrong type. The option not taken: (b) the page stands, and the C# call is written so that C# picks what the page says.
30. **Decided 2027-01-01: (a), two more rules of overload_resolution.md follow C#** ("yes to both, correct the page").
    (Piece 7, finding 9 of slice 2; measured with Roslyn.) Criterion 7 preferred fewer type parameters: of `f[T](x: T, y: T)`
    and `f[T, U](x: T, y: U)` it took the first for `f(1, 2)`. C# prefers only a candidate without type parameters to a generic
    one, and that call is ambiguous. The checker does as the page did (#1043), and writes the type arguments it found, so the
    call runs today; once the checker follows, it is refused (#2806). And the cost table had a user-defined conversion below
    each widening: with a struct `X` that an `int` converts to and that converts to `long` (and no `long` to `X`), it took `f(x: long)` for `f(7)`,
    where C# takes `f(x: X)`. The checker applies no conversion a struct declares, to an argument or anywhere else: `x: X = 7`
    is refused, and where an `f(x: long)` stands beside it, what runs is C#'s pick. The option not taken: (b) the page stands.
31. **Decided 2027-01-01: (a), C#'s rule says what `T` is where two arguments give it different types** ("use C#'s rule").
    (Piece 7, finding 1 of slice 3.) For `both[T](a: T, b: T)`, `T` is the type each of the others converts to, whatever the
    order, and the call is refused where there is none (`both(1, "a")`). So a `Circle` and a `Shape` run as `Shape`, and
    `both(a_uint8, 7)` is of `int`, where today it is of `uint8`. overload_resolution.md is corrected: it cites C#'s rule, and said "a conflict
    between two arguments binding different concrete types". The checker is still to follow (#3070): the first argument decides there. The nine calls
    of slice 3's table that C# refuses stay accepted. The options not taken: (b) two different
    types are refused, and the call writes `both[Shape](...)`, which would stop 348 modelled calls that run today; (c) as
    today.

32. **Decided 2027-01-02: (a), the items of a spread are taken where the spread stands** ("agree"). (Piece 7, finding 6 of
    slice 4.) In `f(*gen(), a=x())` the generator runs before `x()`, as in `f(*gen(), x())`: "left to right" holds without an
    exception. expressions.md has the sentence. The compiler takes the items after all the other arguments (#2694),
    in the first call as CPython does, so the row in deviations.yaml comes with the fix. The option not taken: (b) CPython's,
    after the keyword arguments where the spread is all there is by position, and where it stands otherwise.
33. **Decided 2027-01-02: a default that is evaluated at each call runs after all the arguments, several in the order of the
    parameters** ("agree"). (Piece 7, slice 4; R-RG.) So a default may read the parameters before it. The compiler does that
    for `=>` at a function or a method (at an `__init__` or a nested function `=>` crashes, #2793), and R-RG gives the rule to `=`, which takes its place. Python has no twin, as it evaluates a default once.
    expressions.md has the sentence, as no page of the specification has such a default yet (#2793).
34. **Decided 2027-01-02: (a), in `x |> o().m(y)` the piped value runs first** ("x first"). (Piece 7, slice 4; not modelled.)
    The order is `x`, `o()`, `y`: "left to right" holds without an exception. pipe_operator.md has the sentence. The compiler
    writes `o().m(x, y)`, which has `o()` first (#2694). The option not taken: (b) the order of that lowering.
35. **Decided 2027-01-02: (a), the analysis of locals is not repaired before R-RT** ("agree"). (Piece 3, finding 4 of slice 1.) The
    cells are on #2144, #3059 and #2788, and R-RT makes each of them right, for a `var` local. Until it is built a helper that is called too early
    prints 0. The options not taken: (b) the clauses of a comprehension and the `defer` are repaired now, as small changes;
    (c) all five are repaired, and a read that is too early raises `UnboundLocalError`, as it does below a `with` that
    swallows an error.
36. **Decided 2027-01-02: (a), lambdas.md follows R-LG** ("agree"). (Piece 3, finding 5 of slice 1.) Its section "Closure Semantics" said
    that the lambdas of a loop print `[2, 2, 2]`. By R-LG, deviations.yaml and the compiler it is `[0, 1, 2]`. The way out that
    the page gave, `lambda captured=i: captured`, is refused (SPY0220 in the page's own program), and is gone.
37. **Decided 2027-01-02: (a), variable_declaration.md says that a `defer` body runs however its block is left** ("agree"). (Piece 3,
    finding 5 of slice 1.) It said "after every statement of the enclosing scope", so that what the body reads is assigned. That is
    not so where a `return` or a `raise` leaves the block before the store. The option not taken: (b) the sentence goes with
    R-RT, as the whole section does.
38. **Open: does R-RN hold for a struct?** (Piece 3, finding 1 of slice 2.) Its text says "until every field of the class has been
    assigned". (a) Yes, one rule for every host, which is #2788's contract; the model's `ruled` has it. (b) No: `self.show()` above
    `self.x = "a"` stays accepted in a struct, and reads `None` from a `str`.
39. **Open: are the inherited fields among "every field of the class"?** (Piece 3, finding 1 of slice 2.) They get their values in the base's
    `__init__`, so this says that `self` is used for nothing but the class's own fields until `super().__init__(...)` has run. (a) Yes, as
    in Swift; the model's `ruled` has it. (b) No: `super().__init__(self.hello())` stays accepted, where `hello` is the base's and reads
    its field too early.
40. **Open: when does the generated `__init__` of a `@dataclass` assign its fields, where the base has an `__init__`?** (Piece 3, finding 1 of
    slice 2; R-RO's record lists it as not ruled.) (a) Before the base's runs, as R-RO has it for a written one; the model's `ruled` has it.
    (b) After, as today and as dataclass.md's C# shows: a base that calls a method the `@dataclass` overrides finds `None` there.
