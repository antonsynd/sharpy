<!-- DRAFT, not verified: revised by /create-plan on 2026-12-04 @ 3c845ceb2 after pass 1; no /verify-plan pass has stamped this text. -->

# P79b — N6 residue: every consumer reads the declared binding

## Context

P79 (plan-074752, PRs #2822 #2823) made `global x` / `nonlocal x` name one outer binding, and taught the identifier read (`LookupBySpelling` → `DeclarationGoverning`) and the bare-store seam (`TryRefuseStore`) to ask it. Every other consumer still resolves the spelling by name, so a nearer binding answers for the declared one. #2424 (tracker, FIRST) carries those cells; #2151 the type-body initializer stores (R-SY); #2674 lends one narrowing cell (R-TA). Charter row 6c⁶⁶, §3.20m′, call 48.

## Current State

Measured with `sharpyc run` @ 25462ae26 against python3.15 (CPython 3.15.2):

- **Callee (#2424 c1):** `def f` nested in the holder, `global f` in `g`, `f(1)` → `101`; python `2` (`x(lambda: 1)` too; a class outer `x(1).v` → SPY0203).
- **Definite assignment (c2–c3):** a sibling read past an unassigned nearer local → `0` (python: NameError); a declared read over an unassigned nearer local → SPY0600 (python `1`).
- **Store validation (c4–c6):** `x ??= 2` under `global x` over an `int | None` nearer → SPY0908 CS0037; a nearer `const x` makes `global x; x += 2` SPY0225 (python `3`/`5`); a module property under `global` then `out` → SPY0908 CS0117 `Level__out`.
- **Escaped identity (c7–c10):** `` `sum`: int = 4 `` with an undeclared `print(sum)` in `f` → SPY0908 CS8917 (expected SPY0336; control `` print(`sum`) `` prints `4`); under `global sum`, `sum += 1` → SPY0222, `` `foo` `` → SPY0200.
- **R-SZ (c11):** a nearer function binding `x` after the nested def: `2`/`3` (python `3`/`1`).
- **R-TA (#2674 cell):** `if x is not None: reset(); print(x)` with `reset` storing `None` via `global` / `nonlocal` → `InvalidOperationException` (python `None`, both).
- **R-SY (#2151):** a walrus to a module variable from an instance or `@static` field initializer, or a comprehension there → SPY0908 CS0103 `Total__set`; from a property default → SPY0909; `y: int = setit(out total)` prints `3 9`.
- **Steer:** an intermediate function's `global x` still steers to `nonlocal x` (SPY0621).
- **Order:** `ComputeNarrowingFlow` runs at a function's entry (`TypeChecker.Definitions.cs:337`) before its `DeclareN6Names` (`:349`); the store arm asks `HasRemoveNoneFact(targetId.Name)` (`TypeChecker.Statements.cs:234`).
- **Store target:** its identifier records the new rebinding symbol (`TypeChecker.Statements.cs:291`), after `TryRefuseStore` / `StatementStorePredecessor` run; a walrus target is a string.
- **Emitter:** `ModuleMemberContainerSegments` (`CodeGen/RoslynEmitter.Expressions.cs:554`) and `RuntimeAssignedFlagFor` (`RoslynEmitter.Statements.Assignments.cs:1190`) read `GetBindingChain(symbol)[0]`, a lowering decision (Rule 2).
- **DA host:** `DefiniteAssignmentValidator` starts from `VisitFunctionDef` only (`:17`), never an accessor body.

## Scope

- **Group:** P79b (chores: none)
- **Tier:** full (b, c, d) — from charter §3.20m′: b consumer × declaration × outer binding, each past three values; c the seam is under `Semantic/`; d P79 passed its verify round and these cells escaped
- **Alone:** no — refusals and run-time values move; emitted layout does not (D5 keeps the qualified spelling R-SS ruled)
- **Gates:** 1
- **Filing:** out-of-contract cells to the findings ledger; the lead files by class (§10). Prober budget: the generator's matrix + at most two axis changes; verify cost: one uncached sweep (~16 min) and the gate
- **Override (scope):** none

## Defect Class

- **Violated contract:** in a function that declares `global x` / `nonlocal x`, every use of `x` asks one recorded fact — the declared outer binding — and a nearer binding of the spelling never answers (plan-074752 D2's predicate); a store that no function hosts has one verdict (R-SY); a declared binding is never narrowed (R-TA).
- **Meta-class:** a fact decided once, re-derived per consumer → **standard cure:** one materialized fact, a seam every consumer reads, a generated product over consumer × declaration × outer × nearer × host.
- **Known member cells:** #2424 (c1–c13, c16–c17, two review cells), #2151 (four initializer cells), #2674 (one cell).
- **Sibling cells this plan must also cover:** none beyond the generator and Testing Strategy's hand axes.
- **Lane / reach:** silent-wrong + ice + false-refusal · probe; program for the narrowing and later-binding cells. **Fidelity-scope row:** COMPARED (which programs run vs. are refused; the value of an expression).
- **Standing harness that should have caught it:** `NameResolutionDifferentialTests` — no consumer axis, no initializer store body (0 rows cited #2424 / #2151 @ cd1fb593).
- **Generator:** stage 0 `NameResolutionDifferentialTests.N6Consumers.cs` + `.N6LookupCensus.cs`: 43cb2aef2, 5a05422e4 (Q3), 3c845ceb2 (F1 closed, F2 re-cited). Each axis is the image of a source, total both ways (`N6ConsumerAxes_AreTheImagesOfTheirSources`): **consumer** ← the by-spelling census (`N6LookupCensus_*`: 303 sites, 275 `Lookup…`/`ResolveName` calls and 28 name-keyed flow keys, each mapped to an `N6Consumer` or one of 11 out reasons, pinned per row; a synthetic source is the positive control): 11 generated (+ Walrus, RefArgument, LambdaArgumentCall, PartialCall); out `??=`, `|>` (no `TwinRenderer` row), the steer, escaped identity, LSP. **Outer** ← `BindingKind` (all 35): module variable / property / def / class / struct / import, enclosing local / parameter / def; the rest out with measured reasons. **Nearer** ← `LocalKinds` × `ParameterModifier` × `LocalTarget` + none + R-SZ's later binding: 17 values. **Narrowing** ← `NarrowingActionKind` × {then, else, early exit} + the store arm, × the declaring function before / after the reader, + 14 undeclared controls. **Type-body form** ← `StoreForm` ∪ `OutSpellings` ∪ argument modifiers: walrus, `out`, `ref`. **Declaration position (D8)** ← use form (5) × position (3) × keyword, CPython 3.15.2 the twin. Core values keep all 11 holders of `N6ScopeChainHolders`; a value the closure added runs at `N6ClosureHolders` = {FunctionBody, MethodBody} (axis 12's `DeclarationBodies`). Pool 15048 → 16048 (`CellBudget` 16048; python agreed 16048/16048; uncached wall 944.9 s against the 1000 s budget, Q6). Known-red rows 507 → 901: #2424 831 (319 ice, 187 false-refusal, 138 runtime-throw, 127 missing-refusal, 60 silent-wrong), #2151 40 (18 ice, 22 missing-refusal), #2025 30 (16 ice, 14 false-refusal: F2's SiblingRead rows). Allowlist 1414 → 1808; `allowlist_rows_seed` 1414 → 1808 (owed, Q7). Rows turned green: D1–D2 (the consumer rows), D3 (R-TA), D4 (the #2151 rows); the 30 #2025 rows stay.
- **Owner rulings:** R-SN…R-SW (P79's flow), R-SY, R-SZ, R-TA (call 48, owner 2026-12-04 "all your recs"), R-RK, R-KD, R-PM; #2424 comment 7421509157 (2026-12-04): Q1 "SPY0621 (Recommended)", Q2 "Refuse (Recommended)", Q3 "Widen to every body", Q4 "Approve both (Recommended)"; comment 7422935752: Q5 "Approve (Recommended)" (seed 1414), Q6 "Raise to 1000 s (Recommended)"; comment 7424075320 (antonsynd, 2026-12-04): F1 "Close all six (Recommended)" ("a further baseline raise and the sweep time come back to the owner as their own numbers"), F2 "Re-cite to #2025 (Recommended)", the escaped-identity cell "Fold into P79b (Recommended)"; #2424 comments 7346027657, 7348898643, 7350088330, 7355081315, 7357121231, 7359112885, 7360624467, 7361993746, 7363261522, 7388070048. Authoritative; not re-asked.

## Adversarial Review (pre-mortem)

- **Alternative root cause:** a bug per consumer. Probe: c1 and c3 both pass once their consumer reads the recorded fact; one still wrong after D2 is its own cell.
- **Alternative layer:** no `.spy` or Core rung carries name binding; the fact is the checker's.
- **How the fix could be inert:** a consumer left on a by-spelling lookup: the census (T6) maps every such site, flow-key sets included; one left behind keeps its rows red.
- **Before/after by direction:** c2 `0` → refusal (N5); c3 SPY0600 → `1`; c1 `101` → `2`; R-SY cells ICE → D4's refusal; `setit(out total)` `3 9` → refused (Q2, worked → refused); c11 `2`/`3` → refused; an adjacent `global x; global x` keeps running.
- **Blast radius:** Compiler.Tests, Lsp.Tests, the differential and metamorphic suites.
- **Generated artifacts touched:** none expected; regenerated right after T2 (spy-stdlib C#, spy-test C#, stdlib docs), `git diff` empty.

## Design Decisions

- **D1 — one recorded fact, two readers.** The producer is module-wide: before any body is checked, one pass over the module's function bodies resolves every `global` / `nonlocal` declaration (`ResolveN6Declaration`, moved ahead of `ComputeNarrowingFlow`) and records, per declaring function × spelling, the declared outer binding (symbol-keyed on the function symbol's `CodeGenInfo`, frozen at `MaterializeCodeGenInfo`; no new dictionary). A **read** consumer reads it through the identifier's symbol (`SemanticInfo.SetIdentifierSymbol`, in `MergeFrom`). A **store** consumer, which runs before its target has a fact and whose target records the new rebinding symbol (`:291`), reads the chain root: `TargetBinding.Writes` for the identifier target, and the same declaration record for a walrus target (a string). Neither re-derives from names. Rung: checker fact.
- **D2 — every consumer reads it.** Each census site mapped to a consumer (T6) reads D1's fact: the callee resolver and its lambda-argument inference and partial target (`TypeChecker.CalleeResolution.cs`, `…Lambdas.cs`, `…Calls.cs`), store validation (type, `const`/`let` mutability, `??=`, walrus, `out`/`ref` arguments), definite assignment (`DefiniteAssignmentAnalysis`, `MustAssignDataflow`), and the rebinding symbol of a declared store. A sibling function with no declaration reads its own innermost binding (N1-innermost); an unassigned nearer local there is N5.
- **D3 — R-TA.** D1's module-wide record also yields the set of declared symbols, complete before the first `ComputeNarrowingFlow`. `NarrowingFlowAnalysis`, `TypeNarrowingContext` and `HasRemoveNoneFact` never narrow a symbol in it (the store arm included); the narrower never re-derives it from names. A read keeps the declared type; the R-TA cells print `None` whether the declaring function is spelled before or after the reader; a binding no function declares still narrows (the 14 controls).
- **D4 — R-SY.** A store to a module binding from a type-body initializer — a walrus, a comprehension walrus, a property default, and an `out` / `ref` argument naming it (Q2, worked → refused) — is refused at the checker with **SPY0621** (Q1) and a type-body steer ("no function hosts this store; move it into a method that declares `global`"). `AdmittedRefusals["R-SY"]` gains SPY0621 in T7. A lambda in an initializer hosts its own scope: an undeclared store there is N6's crossing store (SPY0621). A property as the argument stays `kind:SPY0389`.
- **D5 — emitter.** `ModuleMemberContainerSegments` and `RuntimeAssignedFlagFor` stop calling `GetBindingChain(symbol)[0]`: the checker records the chain root (and its container) on the symbol's `CodeGenInfo`; the emitter reads it. Layout is unchanged (R-SS).
- **D6 — R-SZ.** `FindNonlocalBinding` refuses (SPY0623) a binding made after the nested def, and a nearer enclosing function that binds the name later than the def stops the search with a refusal; `docs/language_specification/variable_scoping.md` gains the sentence R-SZ directs (the one spec edit).
- **D7 — steer.** SPY0621's choice of `global` / `nonlocal` reads the governing declaration of the intermediate function: a function that declares `global x` makes the steer `global x`.
- **D8 — declaration position (#2424 c12–c13).** CPython 3.15.2's table (stage 0 generates it): a read, store, augmented store, subscript store or `for x[0]` target above the declaration, or between two declarations of the name, is SyntaxError → SPY0623; after an adjacent repeat each runs and keeps running. A nested def's default naming the spelling is SPY0401 wherever it sits (a default is constant).

## Implementation

### Phase 1: the fact and its consumers (Semantic)

**Goal:** every consumer reads the declared binding.

**Acceptance (class-level, measurable):**
- Matrix that goes green: the 720 rows citing #2424 that are not R-SZ's or D8's (those drain in Phase 2); the 30 citing #2025 stay red.
- Guard mutation: M1 — revert the callee resolver to its lookup → 364 rows red, at least the 24 `Call/…/LocalDef/…/global` silent-wrongs, the undeclared `Call` half green; restore → green.
- Allowlist entries that drain: the #2424 rows of Phase 1.
- Execution evidence: c1–c6, c11 by `sharpyc run`.

#### Tasks

- **T1. The module-wide producer** — `TypeChecker.N6Declarations.cs`, `TypeChecker.Definitions.cs` (the pass ahead of the first body), `SemanticInfo` (identifier symbol). D1.
- **T2. Callee resolution and the rebinding symbol** — `TypeChecker.CalleeResolution.cs`, `…Lambdas.cs`, `…Calls.cs` (`CheckFunctoolsPartialCall`), `TypeChecker.N6Stores.cs`. D2; c1, c6. Then regenerate spy-stdlib C#, spy-test C# and stdlib docs; `git diff` empty.
- **T3. Store validation** — `TypeChecker.N6Stores.cs`, `TypeChecker.Statements.cs` (`CheckAssignment`, `CheckWalrusExpression`, `CheckNullCoalesceAssignment`), the `const`/`let` checks. D2; c4, c5. Deletes SPY0390 from `AdmittedRefusals["kind:SPY0389"]`: it masks 7 cells (`ArgumentAfterStore/outer=ModuleProperty/InParameter/<7 holders>/global`); their 35 sibling Store / Augmented / ArgumentAfterStore × InParameter rows keep the arm guarded, and `AdmittedCodeFailures` is red once no cell is refused with it. The `??=` hand axis: StoreTargetMatrixTests gains a nearer axis over `N6Nearer`.
- **T4. Definite assignment** — `Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs`, `MustAssignDataflow.cs`, and `Semantic/Validation/DefiniteAssignmentValidator.cs`, which gains the accessor bodies (property get/set, module accessor). D2; c2, c3; of the first 21 accessor-body rows, the 12 that N5 refuses (Read/no-decl 6, SiblingRead 6, CS0165) need the validator; the 6 Call and 3 ArgumentAfterStore rows drain by T2 / T3. Deletes SPY0600 from `AdmittedRefusals["kind:SPY0389"]` (stage 0 admits it for `r0(ref x)` over a nearer unassigned local: 2 cells, `RefArgument/outer=ModuleProperty/UnassignedLocal/*/global`).
- **T5. R-TA narrowing** — `NarrowingFlowAnalysis.cs`, `TypeNarrowingContext.cs`, `TypeChecker.Statements.cs:234`. D3; the 138 R-TA rows.
- **T6. Consumer guard** — the census is stage 0's (`N6LookupCensus_EverySiteIsAConsumerOrOutWithItsReason`): T1–T5 move each consumer's sites onto D1's fact and re-pin its row (a site left on a lookup keeps its rows red; a new site is red until mapped). Mutation M2: append a `Lookup` site to `TypeChecker.CalleeResolution.cs` → the census red (unmapped count); restore → green.

### Phase 2: refusals and the steer

**Goal:** R-SY, R-SZ, D7, D8.

**Acceptance:** the 40 #2151 rows, the 87 R-SZ rows and the 24 D8 rows drain; R-SZ and D8 refuse with SPY0623 by direction (`run`); positive controls: a `nonlocal` over a binding above the def, and an adjacent repeat, keep running.

#### Tasks

- **T7. R-SY refusal** — `TypeChecker.N6Stores.cs` (type-body host); SPY0621's `DiagnosticExplanations` entry gains the type-body steer; `AdmittedRefusals["R-SY"]` gains SPY0621. D4.
- **T8. R-SZ and the spec** — `TypeChecker.N6Declarations.cs` (`FindNonlocalBinding`), `variable_scoping.md`. D6.
- **T9. Steer, declaration position and escaped identity** — SPY0621 text (D7, fixture with `@line:col` and the message); D8 in `ResolveN6Declaration`; the escaped-identity hand matrix (declaration × use × module spelling, each {bare, escaped}: 8 cells by `run`, the folded cell among them → SPY0336), with `TypeChecker.Expressions.Access.Calls.cs:298`'s escape check reading the record. Fixtures under `Integration/TestFixtures/scoping/`.

### Phase 3: emitter and LSP

#### Tasks

- **T10. D5** — `CodeGen/RoslynEmitter.Expressions.cs:554`, `RoslynEmitter.Statements.Assignments.cs:1190`, `CodeGenInfo`; snapshots unchanged.
- **T11. LSP** — c16: `Sharpy.Lsp/Handlers/DeclarationCursorResolver.cs` walks the chain to the declared binding (rename / references); c17: `CompletionHandler` offers `global` / `nonlocal` only at statement start. `Lsp.Tests` cells over `N6Nearer` for both.

## Testing Strategy

- The sweep: stage 0's cells; the rows citing #2424 / #2151 drain by D1–D4, D6, D8.
- Hand axes the generator cannot carry: `??=` and `|>` over `N6Nearer` (no `TwinRenderer` row; T3); the escaped identity (T9); the steer (T9 fixture); LSP (T11).
- Positive controls: a `nonlocal` over a binding above the def; a walrus, and an `out` argument, in a method under `global`; a lambda in an initializer; the narrowing controls; an adjacent repeat.
- Mutations: M1 (T2, 364 rows), M2 (T6, the census), M3 (T5: narrow declared symbols again → the 138 R-TA rows red, the 14 controls stay green), M4 (T7: drop the type-body host check → the 40 #2151 rows red; the 20 refused by the position's SPY0401 / SPY0704 stay green).
- Sweeps named: `ScopeMeaningDifferentialTests`, `Sharpy.Stdlib.Tests`, `Sharpy.Cli.Tests`, `FrontEndParityTests`, `InteropConformance`, `MetamorphicCorpus`, `DifferentialExecution`.
- Gate: `/ci-gate` at the pushed tip; fallback `.claude/scripts/dotnet-serialized test --filter "Category!=Benchmark" --logger "console;verbosity=normal"`.

## Owner questions

Q1–Q6 and F1–F2 are ruled (Defect Class › Owner rulings). Owed:

- **Q7 — baseline raise** of `allowlist_rows_seed` 1414 → 1808 (+394: the closed axes' known-red rows; 94 of them new silent-wrong rows, covered by 26 new `# owner-ruling` lines — R-SZ 16 (`…/LaterLocal/*`), R-RK 9 (the nearer-answering calls, `declaration-position/*`), R-SY 1 (`type-body-store/*`) — each also the owner's to confirm). Recommended: approve; `build_tools/scorecard-baseline.json` holds 1808 @ 3c845ceb2.
- **Q8 — sweep time.** Uncached wall 944.9 s @ 3c845ceb2 (0.059 s/cell): inside the 1000 s budget. Not taken, the owner's option: every added value at all 11 holders, ≈ +4,100 cells, ≈ 1,190 s (inferred at 0.059 s/cell), a raise to ~1,200 s. Recommended: keep two holders; totality is asserted either way.

## Issues to Close

- #2424 — N6 consumers — closed by T1–T11; **close criterion:** 0 allowlist rows cite #2424, c1–c17 (bar c14–c15, #2826's) measured by `run` @ the gate sha. The #2025 rows are that tracker's.
- #2151 — type-body stores — closed by T7; **close criterion:** 0 rows cite #2151; the four initializer cells refuse by direction.

## Class trackers this plan may post cells to

- #2424 — N6 consumers; #2151 — type-body stores; #2674 — the narrowing cell's status (P94's tracker); #2826 — REPL (P110); #2153 — B3 / emitter half (P108); #1974 — `let` / module initializers (P21b); #2427 — steer text (R-TC lane); #2025 — by-ref parameter host cells (P17d, R-TD): an undeclared reader capturing an `in` parameter. Out-of-contract cells go here as comments (§10); the lead files a NEW tracker only for a class none covers; no implementer runs `gh issue create`.

## Revision log

- @ 3b123fb0e — revised before the first pass, on the owner's Q1–Q4 (#2424 comment 7421509157): D4 takes SPY0621 and the `out`/`ref` argument; stage 0 widened to every holder (5a05422e4); the CS1628 undeclared rows cite #2025; T3 removes the SPY0390 admission; Q5–Q6 owed.
- @ 6ed76eef8 — revised after the 1st pass (NEEDS REVISION, Dimension 6, with 3, 4, 7): F1 six axes closed by stage 0 3c845ceb2; F2 the cite routes on the reader's declaration, 14 rows → #2025; F3 D1/D3 a module-wide producer before the first body, `HasRemoveNoneFact` in D3; F4 store consumers read the chain root; F5 T4 adds the validator; F7 T9's closed 2×2×2 matrix with the folded cell; F9 D5 names both reads; F10 T11 takes c16 and c17; F11 the `??=` reason is `TwinRenderer`, T3 builds its nearer axis; M1–M4 counts named, M2/T6 is the census; Missing Steps taken; D8 drops the nested-def default (SPY0401); Q7–Q8 owed.
