<!-- Verified by /verify-plan on 2026-12-04 @ 6ed76eef8 -->
<!-- Verification result: NEEDS REVISION -->
<!-- Adequacy: CELL -->
<!-- Scope: ONE-GROUP · Generator: existing -->

# P79b — N6 residue: every consumer reads the declared binding

## Context

P79 (plan-074752, PRs #2822 #2823) made `global x` / `nonlocal x` name one outer binding, and taught the identifier read (`LookupBySpelling` → `DeclarationGoverning`) and the bare-store seam (`TryRefuseStore`) to ask it. Every other consumer of the spelling still asks `_symbolTable.Lookup`, so a nearer binding of the same spelling answers for the declared one. #2424 (tracker, FIRST) carries those cells; #2151 the type-body initializer stores (R-SY); #2674 lends one narrowing cell (R-TA). Charter row 6c⁶⁶, §3.20m′, call 48.

## Current State

Measured with `sharpyc run` @ 25462ae26 against python3.15 (CPython 3.15.2):

- **Callee (#2424 c1):** `def f` nested in the holder, `global f` in `g`, `f(1)` → `101`; python `2`.
- **Definite assignment (c2–c3):** a sibling read past an unassigned nearer local → `0` (python: NameError); a declared read over an unassigned nearer local → SPY0600 (python `1`).
- **Store validation (c4–c6):** `x ??= 2` under `global x` over an `int | None` nearer → SPY0908 CS0037; a nearer `const x` makes `global x; x += 2` SPY0225 (python `3`/`5`); a module property under `global` then `out` → SPY0908 CS0117 `Level__out`.
- **Escaped identity (c7–c10):** a backtick-escaped module `` `sum` `` under `global sum` → SPY0908 CS8917, `sum += 1` → SPY0222, `` `foo` `` → SPY0200.
- **R-SZ (c11):** a nearer function binding `x` after the nested def: `2`/`3` (python `3`/`1`).
- **R-TA (#2674 cell):** `if x is not None: reset(); print(x)` with `reset` storing `None` via `global` / `nonlocal` → `InvalidOperationException` (python `None`, both).
- **R-SY (#2151):** a walrus to a module variable from an instance or `@static` field initializer, or a comprehension there → SPY0908 CS0103 `Total__set`; from a property default → SPY0909.
- **Steer:** an undeclared crossing store whose intermediate function declares `global x` is steered to `nonlocal x` (SPY0621 text).
- **Further @ the stage-0 sha:** an `out` argument of a declared module variable → SPY0908 CS0117 at every nearer; a declared call over a nearer typed local → CS0149; over a nearer `in` parameter → CS1628 or SPY0390. In a property accessor an unassigned nearer read undeclared by the nested def → SPY0908 CS0165 (N5 expects a refusal).
- **Emitter:** `ModuleMemberContainerSegments` (`CodeGen/RoslynEmitter.Expressions.cs:554`) reads `GetBindingChain(symbol)[0]`, a lowering decision in the emitter (Rule 2).

## Scope

- **Group:** P79b (chores: none)
- **Tier:** full (b, c, d) — from charter §3.20m′: b consumer × declaration × outer binding, each past three values; c the seam is under `Semantic/`; d P79 passed its verify round and these cells escaped
- **Alone:** no — refusals and run-time values move; emitted layout does not (D5 keeps the qualified spelling R-SS ruled)
- **Gates:** 1
- **Filing:** cells outside the contract go to the findings ledger; the lead files by class (contract §10); trackers below. Prober budget: the generator's matrix + at most two axis changes; verify cost: one uncached sweep (~16 min) and the gate
- **Override (scope):** none

## Defect Class

- **Violated contract:** in a function that declares `global x` / `nonlocal x`, every use of `x` asks one recorded fact — the declared outer binding as the identifier's symbol — and a nearer binding of the spelling never answers (plan-074752 D2's predicate); a store that no function hosts has one verdict (R-SY); a declared binding is never narrowed (R-TA).
- **Meta-class:** a fact decided once, re-derived per consumer → **standard cure:** one materialized fact, a seam every consumer reads, a generated product over consumer × declaration × outer × nearer × host.
- **Known member cells:** #2424 (c1–c13, c16–c17, two review cells), #2151 (four initializer cells), #2674 (one cell).
- **Sibling cells this plan must also cover:** none beyond the generator; see Generator and the hand axes in Testing Strategy.
- **Lane / reach:** silent-wrong + ice + false-refusal · probe; program for the narrowing and later-binding cells. **Fidelity-scope row:** COMPARED (which programs run vs. are refused; the value of an expression).
- **Standing harness that should have caught it:** `NameResolutionDifferentialTests` — no consumer axis, no initializer store body (0 rows cited #2424 / #2151 @ cd1fb593).
- **Generator:** stage 0 `src/Sharpy.Compiler.Tests/Conformance/NameResolutionDifferentialTests.N6Consumers.cs`, 43cb2aef2 then 5a05422e4 (Q3's widening): 1463 new cells (pool 13585 → 15048, `CellBudget` 15048; python agreed 15048/15048; uncached wall 944.0 s against the 1000 s budget, Q6), 507 known-red rows: 475 cite #2424 (175 ice, 119 false-refusal, 71 missing-refusal, 44 silent-wrong, 66 runtime-throw), 18 cite #2151 (ice), 14 cite #2025 (ice: the undeclared read of the holder's `in` parameter, CS1628; its comment 7421452489, routed there because its fix, not this plan's, turns them green); allowlist 907 → 1414 rows; `allowlist_rows_seed` 907 → 1023 (Q4, approved) → 1414 (Q5). Axes: consumer {Read, Call, Store, Augmented, ArgumentAfterStore, SiblingRead, Narrowing} × outer {module variable, module property, enclosing local} × nearer {None, Local, OtherTypedLocal, UnassignedLocal, LocalDef, LocalConst, LocalLet, InParameter, LaterLocal} × holder (every body of `N6ScopeChainHolders`: the 11 statement bodies; `InParameter` where `N6EnclosingKindHolders` takes a modified parameter, 7) × declaration {`global`/`nonlocal`, none}; type-body store hosts: the 11 initializer read positions (two with four nestings) × target {module variable, module property}. Excluded with reasons, each a roster `NotAKind`: `??=` (no python twin: StoreTargetMatrixTests, T3), the steer (message text: fixture, T9), the escaped identity (python has no escape: hand matrix, T9), LSP (Lsp.Tests, T11); the lambdas (no statement holds the def); module and module-property initializers (#1974, P21b), type positions (TypeAliasTarget, BaseList); the `out`/`ref` argument from an initializer (no twin: python's `x = f0()` is a statement, not an initializer expression; hand cells, T7). Rows turned green: D1–D2 (the consumer rows, 409, of which D6's 55 R-SZ rows), D3 (the 66 R-TA rows), D4 (the 18 #2151 rows); the 14 #2025 rows stay.
- **Owner rulings:** R-SN…R-SW (P79's flow), R-SY, R-SZ, R-TA (call 48, owner 2026-12-04 "all your recs"), R-RK, R-KD, R-PM; the draft's Q1–Q4, owner 2026-12-04, #2424 comment 7421509157: Q1 "SPY0621 (Recommended)", Q2 "Refuse (Recommended)", Q3 "Widen to every body", Q4 "Approve both (Recommended)"; Q5–Q6, #2424 comment 7422935752: Q5 "Approve (Recommended)" (seed 1414), Q6 "Raise to 1000 s (Recommended)"; #2424 comments 7346027657, 7348898643, 7350088330, 7355081315, 7357121231, 7359112885, 7360624467, 7361993746, 7363261522, 7388070048. Authoritative; not re-asked.

## Adversarial Review (pre-mortem)

- **Alternative root cause:** each consumer could have its own bug. Discriminating probe: c1 (`def f` nearer) and c3 (unassigned nearer) both pass once their consumer reads `GetIdentifierSymbol(id)` instead of `Lookup`; a consumer still wrong after D1 is its own cell.
- **Alternative layer:** no `.spy` or Core rung carries name binding; the fact is the checker's.
- **How the fix could be inert:** DA and the narrower run in `Analysis/ControlFlow/` over symbols they look up by name; recording the fact but leaving a `Lookup` call there is inert. D1's guard (T6) greps for name lookups in the consumer files and pins their count.
- **Before/after by direction:** c2 moves `0` → refusal (N5); c3 SPY0600 → `1`; c1 `101` → `2`; R-SY cells ICE → D4's refusal (positive control: a walrus in a method under `global` runs); c11 `2`/`3` → refused.
- **Blast radius:** Compiler.Tests (sweep, fixtures, snapshots unchanged), Lsp.Tests (rename/references), differential and metamorphic suites.
- **Generated artifacts touched:** none expected; T10 regenerates the spy-stdlib C# and checks `git diff` is empty.

## Design Decisions

- **D1 — one recorded fact.** At the identifier's resolution the checker records the declared outer binding as the identifier's symbol (node-keyed: `SemanticInfo.SetIdentifierSymbol`, whose `_identifierSymbols` is already in `MergeFrom`; no new dictionary); `DeclarationGoverning` is consulted once, in `LookupBySpelling`, and nowhere re-derived. Rung: checker fact (no lower rung binds names). Axioms: type safety decides; python is evidence only where it runs the same program.
- **D2 — every consumer reads it.** The callee resolver (`TypeChecker.CalleeResolution.cs`), store validation (type, `const`/`let` mutability, `??=`, `out`/`ref` arguments), definite assignment (`DefiniteAssignmentAnalysis`) and the rebinding symbol of a declared store read the identifier's recorded symbol, never `_symbolTable.Lookup(name)`. A sibling function with no declaration reads its own innermost binding (N1-innermost); an unassigned nearer local there is N5.
- **D3 — R-TA.** `NarrowingFlowAnalysis` / `TypeNarrowingContext` never narrow a symbol that any function declares `global` / `nonlocal` (a symbol-keyed fact the checker records when it resolves a declaration, read by the narrower; the narrower never re-derives it from names). A read keeps the declared type; the R-TA cells print `None`.
- **D4 — R-SY.** A store to a module binding from a type-body initializer — a walrus, a comprehension walrus, a property default, and an `out` / `ref` argument naming the module variable (Q2, a worked → refused change: `y: int = setit(out total)` prints `3 9` today) — is refused at the checker with **SPY0621** (Q1) and a type-body steer ("no function hosts this store; move it into a method that declares `global`"). `AdmittedRefusals["R-SY"]` gains SPY0621 in T7. A lambda in an initializer hosts its own scope: an undeclared store there is N6's crossing store (SPY0621), as stage 0 measures today.
- **D5 — emitter.** `ModuleMemberContainerSegments` stops calling `GetBindingChain(symbol)[0]`: the checker records the chain root's container on the symbol's `CodeGenInfo` (frozen at `MaterializeCodeGenInfo`); the emitter reads it. Layout is unchanged (R-SS).
- **D6 — R-SZ.** `FindNonlocalBinding` refuses (SPY0623) a binding made after the nested def, and a nearer enclosing function that binds the name later than the def stops the search with a refusal; `docs/language_specification/variable_scoping.md` gains the sentence R-SZ directs (the one spec edit; the spec states the ruling, it does not move).
- **D7 — steer.** SPY0621's choice of `global` / `nonlocal` reads the governing declaration of the intermediate function: a function that declares `global x` makes the steer `global x`.
- **D8 — declaration position (#2424 c12–c13).** A use of the name above a declaration of it — a subscript or attribute store target (`for x[0] in …` before `global x`), a nested def's default, or a use between two declarations (`global x; x += 1; global x`) — is SPY0623 (CPython 3.15.2: SyntaxError "used / assigned prior to global declaration"); a plain read above is SPY0623 today. An adjacent repeat with no use between runs in CPython 3.15.2 and keeps running. Hand cells; the generator has no declaration-position axis.

## Implementation

### Phase 1: the fact and its consumers (Semantic)

**Goal:** every consumer reads the declared binding.

**Acceptance (class-level, measurable):**
- Matrix that goes green: the 420 rows of `name-resolution-differential-allowlist.txt` citing #2424 that are not R-SZ's, from all 11 holders (the 55 R-SZ rows drain in Phase 2, T8); the 14 citing #2025 stay red.
- Guard mutation: M1 — revert one consumer (callee) to `Lookup` → its rows red; restore → green.
- Allowlist entries that drain: the #2424 rows.
- Execution evidence: c1–c6, c11 by `sharpyc run`.

#### Tasks

- **T1. Record the declared symbol once** — `Semantic/TypeChecker.Utilities.cs` (`LookupBySpelling`), `SemanticInfo` (identifier symbol). D1.
- **T2. Callee resolution and the rebinding symbol** — `TypeChecker.CalleeResolution.cs`, `TypeChecker.N6Stores.cs`. D2; c1, c6.
- **T3. Store validation** — `TypeChecker.N6Stores.cs`, `AugmentedCollectionAssignment.cs`, the `const`/`let` checks. D2; c4, c5. Deletes SPY0390 from `AdmittedRefusals["kind:SPY0389"]` (stage 0 admits it for the declared `x = 3` checked against a nearer `in` parameter before `out x` of a property; its catcher is `AdmittedCodeFailures`, red once no cell is refused with it).
- **T4. Definite assignment** — `Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs`, `MustAssignDataflow.cs`. D2; c2, c3, and the 21 accessor-body rows (an unassigned nearer read by the nested def of a property accessor: CS0165, the undeclared read included, which N5 refuses).
- **T5. R-TA narrowing** — `NarrowingFlowAnalysis.cs`, `TypeNarrowingContext.cs`. D3; the 66 R-TA rows.
- **T6. Consumer guard** — a fact in `NameResolutionDifferentialTests.Checks.cs` that every `Lookup(name)` call under `Semantic/` and `Analysis/ControlFlow/` named in D2 goes through `LookupBySpelling`; mutation M2.

### Phase 2: refusals and the steer

**Goal:** R-SY, R-SZ, D7, D8.

**Acceptance:** the #2151 rows and the 55 R-SZ rows drain; R-SZ and D8 hand cells refuse with SPY0623 by direction (`run`); positive control: a `nonlocal` over a binding above the def keeps running.

#### Tasks

- **T7. R-SY refusal** — `TypeChecker.N6Stores.cs` (type-body host); SPY0621's `DiagnosticExplanations` entry gains the type-body steer; `AdmittedRefusals["R-SY"]` gains SPY0621. D4, Q2's `out`/`ref` argument included (hand cells over the 11 hosts × {`out`, `ref`}, by direction with `run`).
- **T8. R-SZ and the spec** — `TypeChecker.N6Declarations.cs` (`FindNonlocalBinding`), `variable_scoping.md`. D6.
- **T9. Steer and declaration position** — SPY0621 text; D7, D8; fixtures under `Integration/TestFixtures/scoping/`.

### Phase 3: emitter and LSP

#### Tasks

- **T10. D5** — `CodeGen/RoslynEmitter.Expressions.cs:554`, `CodeGenInfo`; regenerate spy-stdlib, `git diff` empty; snapshots unchanged.
- **T11. LSP rename / references** (#2424 c16) — `Sharpy.Lsp` reference reader reads the recorded symbol; `Lsp.Tests` cells; c17 (completion offers `global` outside statements) rides if the same reader covers it, else stays a cell.

## Testing Strategy

- The sweep: stage 0's cells; the rows citing #2424 / #2151 drain by D1–D4.
- Hand axes the generator cannot carry: `??=` over a nearer typed local (StoreTargetMatrixTests); the escaped identity (c7–c10 and e4: module `` `len` `` + `global len` runs `2` where SPY0623 is expected) as a hand matrix with `sharpyc run` controls; the steer (fixture with expected text); LSP (Lsp.Tests); the `out`/`ref` argument in an initializer (Q2, T7: no python twin for an argument store in an expression).
- Positive controls for every refusal: a `nonlocal` over a binding above the def; a walrus in a method under `global`; a lambda in an initializer; an `out` argument naming a module variable from a method under `global`.
- Mutations: M1 (T2), M2 (T6), M3 (T5: narrow declared symbols again → R-TA rows red), M4 (T7: drop the type-body host check → R-SY rows ICE).
- Blast radius: whole solution at the gate; regen at T10, early.

## Owner questions

Q1–Q6 are ruled (#2424 comments 7421509157 and 7422935752; Defect Class › Owner rulings, D4, Generator):

- **Q5 — baseline raise** of `allowlist_rows_seed` 1023 → 1414 (+391: the widened consumer rows; the 11 R-SZ / R-RK ruling lines already cover the 93 new silent-wrong rows): "Approve (Recommended)"; `build_tools/scorecard-baseline.json` holds 1414 @ 5a05422e4.
- **Q6 — sweep budget.** Uncached wall 944.0 s at 5a05422e4 (0.063 s/cell) against 840 s, enforced by no test: "Raise to 1000 s (Recommended)". The `CellBudget` doc comment in `NameResolutionDifferentialTests.cs` (line 161) still reads 840 s; a stage-0 commit updates it.

## Issues to Close

- #2424 — N6 consumers — closed by T1–T11; **close criterion:** 0 allowlist rows cite #2424, c1–c17 (bar c14–c15, #2826's) measured by `run` @ the gate sha. The 14 #2025 rows are that tracker's, not a close criterion here.
- #2151 — type-body stores — closed by T7; **close criterion:** 0 rows cite #2151; the four initializer cells refuse by direction.

## Class trackers this plan may post cells to

- #2424 — N6 consumers; #2151 — type-body stores; #2674 — the narrowing cell's status (P94's tracker); #2826 — REPL (P110); #2153 — B3 / emitter half (P108); #1974 — `let` / module initializers (P21b); #2427 — steer text (R-TC lane); #2025 — by-ref parameter host cells (P17d, R-TD): a nested def capturing an `in` parameter (CS1628). Cells found outside the contract go here as comments (contract §10); the lead files a NEW tracker only for a class none covers. No implementer runs `gh issue create`.

## Revision log

- @ 3b123fb0e — revised before the first pass, on the owner's Q1–Q4 (#2424 comment 7421509157): D4 takes SPY0621 and the `out`/`ref` argument; stage 0 widened to every holder (5a05422e4); the CS1628 undeclared rows cite #2025; T3 removes the SPY0390 admission; Q5–Q6 owed.

## Verification Summary

**Result:** NEEDS REVISION (Dimension 6, with Dimensions 3, 4 and 7)
**Adequacy:** CELL
**Verified on:** 2026-12-04 @ 6ed76eef8 (stage-0 tip 5a05422e4; base 25462ae26)
**Plan file:** `docs/process/plans/plan-4f7aad.md`

### Paraphrase
- **Changes:** Every consumer of a name that a function declares `global` / `nonlocal` reads one fact: the declared outer binding, recorded as the identifier's symbol in `LookupBySpelling` (D1). The consumers are the callee resolver, store validation, definite assignment and the declared store's rebinding symbol (D2). The narrower stops narrowing any binding that some function declares (D3, R-TA). A store from a type-body initializer, including an `out` / `ref` argument, is refused with SPY0621 and a type-body steer (D4, R-SY). The emitter reads the chain root's container from `CodeGenInfo` (D5). `nonlocal` over a binding made after the nested def is SPY0623, and so is a `nonlocal` past a function in between that binds the name later; the spec says so (D6, R-SZ). The SPY0621 steer follows the intermediate function's `global` (D7). A use above the declaration is SPY0623 (D8). LSP rename and references read the recorded symbol (T11). Stage 0 widens `NameResolutionDifferentialTests` by 1463 cells, with 507 known-red rows. Phases 1–2 drain the #2424 and #2151 rows; the 14 #2025 rows stay red.
- **Today:** Only the identifier read and the bare-store seam ask the declaration (P79). The other consumers call `_symbolTable.Lookup(name)`, so a nearer binding of the spelling answers. **Could not paraphrase:** none.

### Corrections Made
- Line 1: the DRAFT marker is replaced by this stamp.
- Stale shas from the lead's rebuild (#2424 comment 7422935752; the trees are identical): e899d04f9 → 43cb2aef2, 90a3be170 → 5a05422e4, 842baed88 → 3b123fb0e. They appear in the Generator row, Owner questions and the Revision log.
- Q5 and Q6 are ruled (#2424 comment 7422935752): Q5 "Approve (Recommended)", Q6 "Raise to 1000 s (Recommended)". Owner questions now reads as ruled, and Owner rulings cites both. The Generator row read "944.0 s against the 840 s budget, Q5"; it now reads "against the 1000 s budget, Q6".
- T5: "the 12 R-TA rows" → "the 66 R-TA rows". 12 was the count before widening; the allowlist holds 66 `consumer/Narrowing` rows, all RuntimeThrow.
- Phase 1 acceptance: "the 475 rows citing #2424" → 420 in Phase 1, plus the 55 R-SZ rows in Phase 2. The R-SZ rows are D6/T8's, which sit in Phase 2 (`grep -E 'BoundAfter|LaterLocal'` → 55). Finding F2 makes 420 another 14 too high; that is left for the revision.
- **D8, a correction that changed a decision's predicate.** It read "a use … above the declaration, or a repeated declaration, is SPY0623 (python: SyntaxError)". CPython 3.15.2 refutes it:
  - `global x; global x; x = 2` prints `2`.
  - `global x; print(x); global x` raises SyntaxError, and so does `def g(a=x): pass` above `global x`.
  - A plain `print(x)` above `global x` is already SPY0623 (probe `c12.spy`, built binary of 25462ae26's product tree).
  - #2424's c12 is a `for x[0] in …` target above the declaration; it runs and prints `[1]` (`c12b.spy`). c13 is `global x; x += 1; global x`; it runs and prints `2` (`c13b.spy`).

  D8 now names these cases and keeps an adjacent repeat running.
- Scope › Filing gains the prober budget and the verify cost (Dimension 9).

### Adequacy
- **Contract:** named (charter §3.20m′; plan-074752 D2's predicate).
- **Axes:** open. Stage 0's path rule holds: `git diff --name-only 25462ae26..5a05422e4 -- ':!docs/process/plans/'` lists ten test-code files and `build_tools/scorecard-baseline.json`, and `scorecard_metrics.py` is unchanged. The holder axis is roster-closed (`N6ScopeChainHolders`, `N6EnclosingKindHolders`). The type-body host positions are roster-closed too (`TypeBodyStoreHosts` ∪ `StoreBodies` partition `ReadPosition`). The axes below are hand lists, and the totality assertion owes only the literal product: adding a value to `N6Nearer`, or a `BindingKind` outer, leaves `N6Consumers_ThePoolHoldsTheWholeProduct` green (`N6ModuleNearers`, `N6ConsumerModuleOuters` and the three `(order, nearer)` pairs are arrays, `N6Consumers.cs:102–118, 415–418`).
  - **consumer ← the by-spelling lookup census.** `N6Consumer` is a test-local enum of the charter's consumers. Measured @ 6ed76eef8:
    - 128 `_symbolTable.Lookup(` sites in 26 `Semantic/` files;
    - 42 `LookupSymbol(` sites in `CodeGen/` and `Lowering/`;
    - the name-keyed string sets of `DefiniteAssignmentAnalysis`, `MustAssignDataflow` and `NarrowingFlowAnalysis`, plus `HasRemoveNoneFact(targetId.Name)` at `TypeChecker.Statements.cs:234`.

    The store arm also lacks `StoreForm.Walrus` and the `ref` spelling.
  - **outer ← `BindingKind`, mapped as `StoreOuter` is.** Generated: {ModuleVar, ModuleProperty} + EnclosingLocal. Three outers the charter's own matrix names are neither generated nor excluded: "a module name spelled like a builtin", "an enclosing `const`" and "an enclosing `in` parameter".
  - **nearer ← `LocalKinds` × `ParameterModifiers` × `LocalTarget`.** Missing: LocalComputedConst; an unmodified, `ref` or `out` parameter; and a `for` / `with … as` / `except … as` / `match` capture binding.
  - **narrowing ← `NarrowingActionKind` {RemoveNone, IsType}, the store-narrowing arm and branch polarity, and the declaring function's position against the reader.** Only {IsNotNone, Store} is generated, and `reset` always precedes the reader (`N6Consumers.cs:367, 378`).
  - **type-body store form ← `StoreForm` / `OutSpellings`.** Only the walrus is generated. The `out` / `ref` exclusion ("no twin") is refuted by stage 0 itself: `ArgumentAfterStore` renders `f0(out x)` with a twin (`OutLetHelper`), and R-SY's verdict is a ruling, not a twin vote.
  - **declaration position (D8) ← use form × position.** These are hand cells, but CPython 3.15.2 is a twin (SyntaxError).
- **Cure:** a seam. Meta-class: a fact decided once and re-derived per consumer. Its producer is under-specified (F3, F4).
- **Harness:** `NameResolutionDifferentialTests`. The allowlist gains 507 rows (475 cite #2424, 18 #2151, 14 #2025; measured).
- **Layer:** every decision is rung-justified (a checker fact).

### Scope & convergence
- **Group:** one (P79b) · **Alone:** no, and not required · **Gates:** 1
- **Generator:** stage 0 @ 43cb2aef2 + 5a05422e4. Path rule clean. Both §11 mutations were re-run. `FullyQualifiedName~NameResolutionDifferential`: 254/0/0 @ 6ed76eef8 (measured, log `.claude/tmp/dotnet-serialized-20261204-201230-31593.log`). Sweep wall 914.0 s against the 1000 s budget: 15048 cells run, 68 duplicate sources reused within the run and no cache read before it. Python agreed 15048/15048 (CPython 3.15.2). 0 stale, 0 moved, 0 non-allowlisted.
- **Trackers named:** #2424 #2151 #2674 #2826 #2153 #1974 #2427 #2025 · **Fidelity rows:** COMPARED (named)

### Falsifiability
- **Stage 0, totality:** add `&& e.Key != ReadPosition.GeneratorBody` to `N6ConsumerHolders()` → `N6Consumers_ThePoolHoldsTheWholeProduct` red (1 failed; 121 GeneratorBody ids "owed … not in the pool"). Restored by `cp`, `cmp` clean → green.
- **Stage 0, passing case listed known-red:** append `store/consumer/Read/outer=ModuleVar/None/FunctionBody/global SilentWrong # #2424 silent-wrong` → the sweep is red ("stale 1 … STALE: delete the row"; a cached Sharpy arm over this pass's uncached results, python re-run). Restored by `cp`, `cmp` clean → sweep + totality green (2/0/0, log `…-203817-26960.log`).
- **M1 (T2):** the mutation is named; the red count is not. Name the rows, at least the 7 `Call/…/LocalDef/…/global` silent-wrongs. The undeclared `Call` half is the positive control. By direction: c1 goes `101` → `2`.
- **M2 / T6:** the exemption IS the subject. The guard counts `Lookup(name)` calls only in "the files D2 names", so a by-spelling lookup elsewhere, or through `LookupSymbol`, `Scope.Lookup` or a name-keyed string set, escapes it. DA and the narrower use string sets (`DefiniteAssignmentAnalysis.cs:81, 473, 540`), so T6 cannot see T4 or T5. No mutation site is named. What I expect instead: a census of every by-spelling resolution site, each mapped to a consumer cell or excluded with a reason, red when a synthetic site is added.
- **M3 (T5):** the mutation is named. The positive control is MISSING: show that a binding no function declares still narrows.
- **M4 (T7):** 12 of the 30 R-SY cells are already green through the position's own refusal (8 SPY0401, 4 SPY0704; measured), so M4 cannot turn them red. M4's red count is the 18 #2151 rows; say so.
- **`AdmittedRefusals["kind:SPY0389"]` += SPY0390:** this masks 7 cells, not one (`ArgumentAfterStore/outer=ModuleProperty/InParameter/<7 holders>/global`, all Refused [SPY0390, SPY0389 …]). Their sibling rows (35 Store / Augmented / ArgumentAfterStore × InParameter rows) keep the arm guarded. T3's removal is right.
- **`AdmittedRefusals["R-SY"]` = SPY0401, SPY0704:** a genuine verdict; it hides no cell of this contract (but see M4).
- **By direction:** D4 Q2's `y: int = setit(out total)` prints `3` `9` today (`init_out.spy`). D8 must also list the adjacent repeat: worked → stays worked.

### Warnings
- **F1 (DECISION, Dimension 6): the open axes above.** Each is answered by a stage-0 commit that closes the axis against the named enumeration, never by adding cells. Options:
  - (a) close all six (recommended);
  - (b) close consumer, outer and nearer, and exclude the rest by roster with reasons;
  - (c) keep the hand axes on the owner's word.
- **F2 (DECISION, Dimensions 6–7; Codex 7, reproduced): 14 rows will not drain under this plan.** The rows are `SiblingRead/…/InParameter/<7 holders>/global`. All 14 are FalseRefusal today: SPY0390 fires on `g`'s declared store. Once T3 admits that store, the undeclared sibling `h` captures the holder's `in x`, which is SPY0908 CS1628 (`in_param.spy`), #2025's class. But the consumer route cites #2424 off the `global` mark, and `Cite_ConsumerRoute_*` covers only `Read`. As a result, Phase 1 overcounts and #2424's close criterion ("0 rows cite #2424") cannot be met. Options:
  - (a) route on the reading function's declaration, re-cite the 14 rows to #2025 in stage 0, and add SiblingRead to the theory (recommended);
  - (b) carve the 14 out of #2424's close criterion.
- **F3 (error, Dimensions 3–4; Codex 6, reproduced): D3 has no producer ahead of its first reader.** `ComputeNarrowingFlow` runs at each function's entry (`TypeChecker.Definitions.cs:337, 2278, 2426`), before that function's `DeclareN6Names` (`:349`). A fact recorded when a declaration resolves therefore misses any reader checked earlier. D3 must name a module-wide producer that runs before any body is checked (one fact, one producer). It must also cover `HasRemoveNoneFact(name)` at `TypeChecker.Statements.cs:234`.
- **F4 (error, Dimensions 3–4; Codex 1, reproduced): D1's fact contradicts the store side.** A store target's identifier records the new rebinding symbol (`TypeChecker.Statements.cs:291`). The walrus target is a string. `TryRefuseStore` and `StatementStorePredecessor` run before the target has a fact. D1 must name what store consumers read: the chain root, or `TargetBinding.Writes`.
- **F5 (error, Dimension 5; Codex 5, reproduced): T4 cannot reach accessor bodies.** `DefiniteAssignmentValidator` analyzes only from `VisitFunctionDef` (`DefiniteAssignmentValidator.cs:17–21`). Of the 21 accessor rows, 12 need N5 there: 6 are Read/no-decl and 6 are SiblingRead, all CS0165. Of the other 9, 6 are Call rows (CS0165) and 3 are ArgumentAfterStore rows (CS0117). T4 must add the validator to its files.
- **F7 (Dimension 4): c7 is not a declaration cell.** With `` `sum`: int = 4 `` and `def f(): print(sum)`, and no declaration, the program is SPY0908 CS8917 (`c7b.spy`). Without the module binding, `print(sum)` is SPY0336 (`bare_sum.spy`). D1 does not change the escape-shadow branch, yet the close criterion includes c7. Make the escaped-identity hand axis the closed set: declaration × use × module spelling, each {bare, escaped}. Codex 2, reproduced: `ResolveN6Declaration` resolves by name alone (`TypeChecker.N6Declarations.cs:167–186`), and call dispatch keeps its own escape check (`TypeChecker.Expressions.Access.Calls.cs:298`).
- **F9 (Dimension 3): D5 names one of two emitter chain-root reads.** `RuntimeAssignedFlagFor` (`RoslynEmitter.Statements.Assignments.cs:1190–1194`) reads `GetIdentifierSymbol(id) ?? _context.LookupSymbol(id.Name)` and then `GetBindingChain(symbol)[0]`. The site at `:554` is the import-only fallback (`:567–569`).
- **F10 (Dimension 5): T11.** Rename and references already read `DeclarationCursorResolver` → `GetBindingChain` (`DeclarationCursorResolver.cs:26`). c16 lies in the chain walk. c17 is `CompletionHandler`'s. The close criterion requires c17, while T11 lets it stay a cell.
- **F11: the `??=` exclusion.** "No twin" is inaccurate: `StoreTargetMatrixTests.N6.cs:28` renders a twin. The real reason is that `TwinRenderer` has no row. That matrix also has no nearer axis today, so the hand axis is unbuilt; build it over `N6Nearer`.

### Missing Steps Added
- Regenerate spy-stdlib C#, spy-test C# and stdlib docs right after T2, not at T10 (contract §7).
- Sweeps to name: `ScopeMeaningDifferentialTests`, `Sharpy.Stdlib.Tests`, `Sharpy.Cli.Tests`, `FrontEndParityTests`, `InteropConformance`, `MetamorphicCorpus`, `DifferentialExecution`.
- Gate: `/ci-gate` at the pushed tip, with fallback `.claude/scripts/dotnet-serialized test --filter "Category!=Benchmark" --logger "console;verbosity=normal"`.
- Owed stage-0 commit: the `CellBudget` doc comment (`NameResolutionDifferentialTests.cs:161`) still reads 840 s; Q6 ruled 1000 s.

### Unchecked Claims
- Which sites of the census reach a declared name. Only the totals were measured; the closure in F1 decides the rest.
- That the payload unwrap at `TypeChecker.Expressions.cs:825–864` is a third narrowing consumer (Codex 6; not read).
- That c16's whole cause is the first-successor walk (from #2424 comment 7398519089; not re-run).
- Codex ran (gpt-6.2-sol, high, read-only @ 6ed76eef8) and reported 13 findings. Reproduced and entered: 1, 2, 3/4 (as census totals), 5, 6 (order and `HasRemoveNoneFact`), 7, 8, 9, 10 (the D5 line), 11, 12 (M4, T6) and 13. Not reproduced: 10's import-context note and 12's M3 expression-only narrowing.
