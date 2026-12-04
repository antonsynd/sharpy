<!-- DRAFT, not verified: written by /create-plan on 2026-12-04 @ e899d04f9; revised by /create-plan on 2026-12-04 @ 90a3be170 before the first pass; no /verify-plan pass has stamped this text. -->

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
- **Filing:** cells outside the contract go to the findings ledger; the lead files by class (contract §10); trackers below
- **Override (scope):** none

## Defect Class

- **Violated contract:** in a function that declares `global x` / `nonlocal x`, every use of `x` asks one recorded fact — the declared outer binding as the identifier's symbol — and a nearer binding of the spelling never answers (plan-074752 D2's predicate); a store that no function hosts has one verdict (R-SY); a declared binding is never narrowed (R-TA).
- **Meta-class:** a fact decided once, re-derived per consumer → **standard cure:** one materialized fact, a seam every consumer reads, a generated product over consumer × declaration × outer × nearer × host.
- **Known member cells:** #2424 (c1–c13, c16–c17, two review cells), #2151 (four initializer cells), #2674 (one cell).
- **Sibling cells this plan must also cover:** none beyond the generator; see Generator and the hand axes in Testing Strategy.
- **Lane / reach:** silent-wrong + ice + false-refusal · probe; program for the narrowing and later-binding cells. **Fidelity-scope row:** COMPARED (which programs run vs. are refused; the value of an expression).
- **Standing harness that should have caught it:** `NameResolutionDifferentialTests` — no consumer axis, no initializer store body (0 rows cited #2424 / #2151 @ cd1fb593).
- **Generator:** stage 0 `src/Sharpy.Compiler.Tests/Conformance/NameResolutionDifferentialTests.N6Consumers.cs`, e899d04f9 then 90a3be170 (Q3's widening): 1463 new cells (pool 13585 → 15048, `CellBudget` 15048; python agreed 15048/15048; uncached wall 944.0 s against the 840 s budget, Q5), 507 known-red rows: 475 cite #2424 (175 ice, 119 false-refusal, 71 missing-refusal, 44 silent-wrong, 66 runtime-throw), 18 cite #2151 (ice), 14 cite #2025 (ice: the undeclared read of the holder's `in` parameter, CS1628; its comment 7421452489, routed there because its fix, not this plan's, turns them green); allowlist 907 → 1414 rows; `allowlist_rows_seed` 907 → 1023 (Q4, approved) → 1414 (Q5). Axes: consumer {Read, Call, Store, Augmented, ArgumentAfterStore, SiblingRead, Narrowing} × outer {module variable, module property, enclosing local} × nearer {None, Local, OtherTypedLocal, UnassignedLocal, LocalDef, LocalConst, LocalLet, InParameter, LaterLocal} × holder (every body of `N6ScopeChainHolders`: the 11 statement bodies; `InParameter` where `N6EnclosingKindHolders` takes a modified parameter, 7) × declaration {`global`/`nonlocal`, none}; type-body store hosts: the 11 initializer read positions (two with four nestings) × target {module variable, module property}. Excluded with reasons, each a roster `NotAKind`: `??=` (no python twin: StoreTargetMatrixTests, T3), the steer (message text: fixture, T9), the escaped identity (python has no escape: hand matrix, T9), LSP (Lsp.Tests, T11); the lambdas (no statement holds the def); module and module-property initializers (#1974, P21b), type positions (TypeAliasTarget, BaseList); the `out`/`ref` argument from an initializer (no twin: python's `x = f0()` is a statement, not an initializer expression; hand cells, T7). Rows turned green: D1–D2 (the consumer rows, 409, of which D6's 55 R-SZ rows), D3 (the 66 R-TA rows), D4 (the 18 #2151 rows); the 14 #2025 rows stay.
- **Owner rulings:** R-SN…R-SW (P79's flow), R-SY, R-SZ, R-TA (call 48, owner 2026-12-04 "all your recs"), R-RK, R-KD, R-PM; the draft's Q1–Q4, owner 2026-12-04, #2424 comment 7421509157: Q1 "SPY0621 (Recommended)", Q2 "Refuse (Recommended)", Q3 "Widen to every body", Q4 "Approve both (Recommended)"; #2424 comments 7346027657, 7348898643, 7350088330, 7355081315, 7357121231, 7359112885, 7360624467, 7361993746, 7363261522, 7388070048. Authoritative; not re-asked.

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
- **D8 — declaration position (#2424 c12–c13).** A use of the name above the declaration, or a repeated declaration, is SPY0623 (python: SyntaxError). Hand cells; the generator has no declaration-position axis.

## Implementation

### Phase 1: the fact and its consumers (Semantic)

**Goal:** every consumer reads the declared binding.

**Acceptance (class-level, measurable):**
- Matrix that goes green: the 475 rows of `name-resolution-differential-allowlist.txt` citing #2424, from all 11 holders; the 14 citing #2025 stay red.
- Guard mutation: M1 — revert one consumer (callee) to `Lookup` → its rows red; restore → green.
- Allowlist entries that drain: the #2424 rows.
- Execution evidence: c1–c6, c11 by `sharpyc run`.

#### Tasks

- **T1. Record the declared symbol once** — `Semantic/TypeChecker.Utilities.cs` (`LookupBySpelling`), `SemanticInfo` (identifier symbol). D1.
- **T2. Callee resolution and the rebinding symbol** — `TypeChecker.CalleeResolution.cs`, `TypeChecker.N6Stores.cs`. D2; c1, c6.
- **T3. Store validation** — `TypeChecker.N6Stores.cs`, `AugmentedCollectionAssignment.cs`, the `const`/`let` checks. D2; c4, c5. Deletes SPY0390 from `AdmittedRefusals["kind:SPY0389"]` (stage 0 admits it for the declared `x = 3` checked against a nearer `in` parameter before `out x` of a property; its catcher is `AdmittedCodeFailures`, red once no cell is refused with it).
- **T4. Definite assignment** — `Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs`, `MustAssignDataflow.cs`. D2; c2, c3, and the 21 accessor-body rows (an unassigned nearer read by the nested def of a property accessor: CS0165, the undeclared read included, which N5 refuses).
- **T5. R-TA narrowing** — `NarrowingFlowAnalysis.cs`, `TypeNarrowingContext.cs`. D3; the 12 R-TA rows.
- **T6. Consumer guard** — a fact in `NameResolutionDifferentialTests.Checks.cs` that every `Lookup(name)` call under `Semantic/` and `Analysis/ControlFlow/` named in D2 goes through `LookupBySpelling`; mutation M2.

### Phase 2: refusals and the steer

**Goal:** R-SY, R-SZ, D7, D8.

**Acceptance:** the #2151 rows drain; R-SZ and D8 hand cells refuse with SPY0623 by direction (`run`); positive control: a `nonlocal` over a binding above the def keeps running.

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

Q1–Q4 are ruled (#2424 comment 7421509157; Defect Class › Owner rulings, D4, Generator). Q3's widening owes two numbers back, as that answer says:

- **Q5 — baseline raise** of `allowlist_rows_seed` 1023 → 1414 (+391: the widened consumer rows; the 11 R-SZ / R-RK ruling lines already cover the 93 new silent-wrong rows, so none is added): (a) approve (recommended: measured rows, none worsened); (b) narrow the holders.
- **Q6 — sweep budget.** Uncached wall 944.0 s at 90a3be170 (0.063 s/cell) against 840 s; no test enforces it. (a) Raise to 1000 s (recommended: the owner's widening is the cost); (b) split the consumer cells into their own fact, run in parallel; (c) prune the declared halves of the nine new holders to `Read`/`Store` (a sample, which Q3 declined).

## Issues to Close

- #2424 — N6 consumers — closed by T1–T11; **close criterion:** 0 allowlist rows cite #2424, c1–c17 (bar c14–c15, #2826's) measured by `run` @ the gate sha. The 14 #2025 rows are that tracker's, not a close criterion here.
- #2151 — type-body stores — closed by T7; **close criterion:** 0 rows cite #2151; the four initializer cells refuse by direction.

## Class trackers this plan may post cells to

- #2424 — N6 consumers; #2151 — type-body stores; #2674 — the narrowing cell's status (P94's tracker); #2826 — REPL (P110); #2153 — B3 / emitter half (P108); #1974 — `let` / module initializers (P21b); #2427 — steer text (R-TC lane); #2025 — by-ref parameter host cells (P17d, R-TD): a nested def capturing an `in` parameter (CS1628). Cells found outside the contract go here as comments (contract §10); the lead files a NEW tracker only for a class none covers. No implementer runs `gh issue create`.

## Revision log

- @ 842baed88 — revised before the first pass, on the owner's Q1–Q4 (#2424 comment 7421509157): D4 takes SPY0621 and the `out`/`ref` argument; stage 0 widened to every holder (90a3be170); the CS1628 undeclared rows cite #2025; T3 removes the SPY0390 admission; Q5–Q6 owed.
