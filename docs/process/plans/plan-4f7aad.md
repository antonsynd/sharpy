<!-- DRAFT, not verified: revised by /create-plan on 2026-12-05 @ 0617be83a after pass 2 and the stage-0 review; no /verify-plan pass has stamped this text. -->

# P79b — N6 residue: every consumer reads the declared binding

## Context

P79 (plan-074752, #2822 #2823) made `global x` / `nonlocal x` name one outer binding, and taught the identifier read and the bare-store seam (`TryRefuseStore`) to ask it. Every other consumer still resolves the spelling by name, so a nearer binding answers for the declared one. #2424 (tracker) carries those cells; #2151 the type-body initializer stores (R-SY); #2674 lends one narrowing cell (R-TA). Charter row 6c⁶⁶, §3.20m′, call 48.

## Current State

`sharpyc run` @ 25462ae26 (last two @ 323e23569, same product), CPython 3.15.2:

- **Callee (#2424 c1):** `def f` nested in the holder, `global f` in `g`, `f(1)` → `101`; python `2`.
- **Definite assignment (c2–c3):** a sibling read past an unassigned nearer local → `0` (python: NameError); a declared read over an unassigned nearer local → SPY0600 (python `1`).
- **Store validation (c4–c6):** `x ??= 2` under `global x` over an `int | None` nearer → SPY0908 CS0037; a nearer `const x` makes `global x; x += 2` SPY0225 (python `3`/`5`); a module property under `global` then `out` → SPY0908 CS0117 `Level__out`.
- **Escaped identity (c7–c10):** `` `sum`: int = 4 `` with `print(sum)` in `f` → SPY0908 CS8917 (expected SPY0336); under `global sum`, `sum += 1` → SPY0222.
- **R-SZ (c11):** a nearer function binding `x` after the nested def: `2`/`3` (python `3`/`1`).
- **R-TA (#2674 cell):** `if x is not None: reset(); print(x)` with `reset` storing `None` via `global` / `nonlocal` → `InvalidOperationException` (python `None`, both), as do the `and`/`or`/ternary routes (F-C).
- **D8:** `global x; print((x := [15])); global x` prints `[15]` (python SyntaxError).
- **R-SY (#2151):** a walrus to a module variable from an instance or `@static` field initializer, or a comprehension there → SPY0908 CS0103 `Total__set`; from a property default → SPY0909; `y: int = setit(out total)` prints `3 9`.
- **Steer:** an intermediate `global x` steers to `nonlocal x` (SPY0621).
- **Order:** `ComputeNarrowingFlow` (`TypeChecker.Definitions.cs:337`) runs before `DeclareN6Names` (`:349`); a nested `FunctionSymbol` exists once the checker reaches the def (`:197–222`); `FindNonlocalBinding` reads live scopes (`TypeChecker.N6Declarations.cs:245–267`).
- **Store target:** `SetTargetBinding` (`TypeChecker.Statements.cs:289`) runs after validation returns (`:74` / `:251`); `StoreTargetBinding` copies `declaration.Target` (`TypeChecker.N6Stores.cs:281–286`).
- **Emitter:** `ModuleMemberContainerSegments` (`CodeGen/RoslynEmitter.Expressions.cs:554`) and `RuntimeAssignedFlagFor` (`RoslynEmitter.Statements.Assignments.cs:1190`) read `GetBindingChain(symbol)[0]`, a lowering decision (Rule 2).
- **DA host:** `DefiniteAssignmentValidator` starts at `VisitFunctionDef` (`:17`), never an accessor.

## Scope

- **Group:** P79b (chores: none)
- **Tier:** full (b, c, d) — charter §3.20m′: b consumer × declaration × outer, each past three values; c the seam is in `Semantic/`; d these cells escaped P79's verify
- **Alone:** no — refusals and run-time values move; emitted layout does not (D5 keeps R-SS's qualified spelling)
- **Gates:** 1
- **Filing:** out-of-contract cells to the ledger; the lead files by class (§10). Verify cost: one uncached sweep (~16 min) and the gate
- **Override (scope):** none
- **Stands:** revised after pass 2, unstamped, no third pass (owner 2026-12-05, "Revise, no third pass (Recommended)", #2424 comment 7428301084): `/implement-plan` needs the owner's override; Deferred findings are its first task

## Defect Class

- **Violated contract:** in a function that declares `global x` / `nonlocal x`, every use of `x` asks one recorded fact — the declared outer binding — and a nearer binding of the spelling never answers (plan-074752 D2's predicate); a store that no function hosts has one verdict (R-SY); a declared binding is never narrowed (R-TA).
- **Meta-class:** a fact decided once, re-derived per consumer → **standard cure:** one materialized fact, a seam every consumer reads, a generated product over consumer × declaration × outer × nearer × host.
- **Known member cells:** #2424 (c1–c13, c16–c17, two review cells, comment 7428301084's two), #2151 (four initializer cells), #2674 (one cell).
- **Sibling cells this plan must also cover:** none beyond the generator and the hand axes.
- **Lane / reach:** silent-wrong + ice + false-refusal · probe; program for the narrowing and later-binding cells. **Fidelity-scope row:** COMPARED.
- **Standing harness that should have caught it:** `NameResolutionDifferentialTests` — no consumer axis, no initializer store body (0 rows cited #2424 / #2151 @ cd1fb593).
- **Generator:** stage 0 `NameResolutionDifferentialTests.N6Consumers.cs` + `.N6LookupCensus.cs`: 43cb2aef2, 5a05422e4, 3c845ceb2, 323e23569, 0617be83a. Each axis is its source's image, total both ways: **consumer** ← the by-spelling census (324 sites pinned, walrus targets, `?.` and unqualified calls included, an unbound site red; a synthetic control); out `??=`, `|>`, the steer, escaped identity, LSP. **Outer** ← `BindingKind` (34). **Nearer** ← `LocalKinds` × `ParameterModifier` × `LocalTarget` + none + R-SZ's later binding (17). **Narrowing** ← `NarrowingActionKind` × {then, else, early exit} + the store arm, and the expression route ← the 4 `ApplyNarrowings` call sites (`ApplyNarrowingsSites`). **Type-body form** ← `StoreForm` ∪ `OutSpellings` ∪ modifiers. **D8 use form** ← the 14 `Use` sections of `CheckN6DeclaredNameUses` (`N6UseSites`) and the `for x[0]` receiver no section reads: 6 forms, each source→form pair parsed (`N6UseFormPairProblem`), binders out to axis 12. Closure values run at `N6ClosureHolders`. Pool 16108 (`CellBudget`; python agreed 16108/16108; uncached wall 942.0 s against 1000 s, Q6). Off-route reds are UNROUTED; P79b's wrong-reason refusals FalseRefusal. Known-red rows 952: #2424 882 (247 ice, 238 false-refusal, 178 runtime-throw, 175 missing-refusal, 44 silent-wrong), #2151 40 (18 ice, 22 missing-refusal), #2025 30 (16 ice, 14 false-refusal). `allowlist_rows_seed` 1859. Rows turned green: D1–D4, D6, D8; #2025's stay.
- **Owner rulings:** comment 7430743614 (2026-12-05): "Refuse, as the spec says (Recommended)" (`global` over a module class, struct or def → SPY0623); comment 7429217065: "Approve 1852 (Recommended)", "Approve 90 (Recommended)"; comment 7428301084: F-A/F-B "Verifier's design (Recommended)", F-C "Add to the generator (Recommended)", F-D "Close the axis (Recommended)", "Revise, no third pass (Recommended)"; R-SN…R-SW (P79's flow), R-SY, R-SZ, R-TA (call 48, owner 2026-12-04 "all your recs"), R-RK, R-KD, R-PM; #2424 comment 7421509157 (2026-12-04): Q1 "SPY0621 (Recommended)", Q2 "Refuse (Recommended)", Q3 "Widen to every body", Q4 "Approve both (Recommended)"; comment 7422935752: Q5 "Approve (Recommended)", Q6 "Raise to 1000 s (Recommended)"; comment 7424075320: F1 "Close all six (Recommended)", F2 "Re-cite to #2025 (Recommended)", the escaped-identity cell "Fold into P79b (Recommended)"; comment 7426242310: Q7 "Approve both (Recommended)", Q8 "Keep two holders (Recommended)"; P79's #2424 rulings (plan-074752). Authoritative; not re-asked.

## Adversarial Review (pre-mortem)

- **Alternative root cause:** a bug per consumer. Probe: c1 and c3 both pass once their consumer reads the recorded fact; one still wrong after D2 is its own cell.
- **Alternative layer:** no `.spy` or Core rung carries name binding; the fact is the checker's.
- **How the fix could be inert:** a consumer left on a by-spelling lookup: the census (T6) maps every such site, flow-key sets included; one left behind keeps its rows red.
- **Before/after by direction:** c2 `0` → refusal (N5); c3 SPY0600 → `1`; c1 `101` → SPY0623 (7430743614); R-SY cells ICE → D4's refusal; `setit(out total)` `3 9` → refused (Q2, worked → refused); c11 `2`/`3` → refused; the walrus between declarations runs → SPY0623; an adjacent repeat keeps running.
- **Blast radius:** Compiler.Tests, Lsp.Tests, the differential and metamorphic suites.
- **Generated artifacts touched:** none expected; regenerated after T2 (spy-stdlib, spy-test C#, stdlib docs), `git diff` empty.

## Design Decisions

- **D1 — one recorded fact, two readers** (F-A/F-B, comment 7428301084). A syntactic pre-pass, before any body is checked, walks every function and accessor body for `global` / `nonlocal` and records, node-keyed in a new `SemanticInfo` dictionary on the declaring `FunctionDef` / accessor node (joined to `MergeFrom`, Rule 2; `SemanticInfoMergeConformanceTests`' pin 89 → 90), the declared spellings and, for `global`, the module symbol (module bindings exist after `NameResolver`, by reading `NameResolver.cs:120`). `nonlocal` resolves at the declaring body's entry, as today (`DeclareN6Names`). A **read** consumer reads the fact through the identifier's symbol (`SetIdentifierSymbol`, in `MergeFrom`). A **store** consumer reads `GetRootBinding(declaration.Target)` from the declaration record through one helper callable before `SetTargetBinding` (identifier and walrus targets alike). Neither re-derives from names. Rung: checker fact.
- **D2 — every consumer reads it.** Each census site mapped to a consumer (T6) reads D1's fact: the callee resolver, lambda-body inference (callee and operand) and partial target, store validation (type, `const`/`let` mutability, `??=`, walrus, `out`/`ref` arguments), definite assignment (`DefiniteAssignmentAnalysis`, `MustAssignDataflow`), and the rebinding symbol of a declared store. A sibling function with no declaration reads its own innermost binding (N1-innermost); an unassigned nearer local there is N5.
- **D3 — R-TA.** A `global`-declared module symbol is in D1's pre-pass record before the first `ComputeNarrowingFlow`; an enclosing binding a `nonlocal` names is decided at the read (facts are symbolic, resolved at `TypeChecker.Expressions.cs:825–858`). `NarrowingFlowAnalysis`, `TypeNarrowingContext` (the 4 `ApplyNarrowings` routes) and `HasRemoveNoneFact` never narrow a declared binding; the narrower never re-derives it by name. A read keeps the declared type; the R-TA cells print `None`, in either order for `global` (a reader ahead of a `nonlocal` def: #2674); a binding no function declares still narrows (the 22 controls).
- **D4 — R-SY.** A store to a module binding from a type-body initializer — a walrus, a comprehension walrus, a property default, and an `out` / `ref` argument naming it (Q2, worked → refused) — is refused at the checker with **SPY0621** (Q1) and a type-body steer. `AdmittedRefusals["R-SY"]` gains SPY0621 in T7. A lambda in an initializer hosts its own scope: an undeclared store there is N6's crossing store (SPY0621). A property as the argument stays `kind:SPY0389`.
- **D5 — emitter.** `ModuleMemberContainerSegments` and `RuntimeAssignedFlagFor` stop calling `GetBindingChain(symbol)[0]`: the checker records the chain root (and its container) on the symbol's `CodeGenInfo`; the emitter reads it. Layout is unchanged (R-SS).
- **D6 — R-SZ.** `FindNonlocalBinding` refuses (SPY0623) a binding made after the nested def, and a nearer enclosing function that binds the name later than the def stops the search with a refusal; `docs/language_specification/variable_scoping.md` gains the sentence R-SZ directs (the one spec edit).
- **D7 — steer.** SPY0621's choice of `global` / `nonlocal` reads the governing declaration of the intermediate function: a function that declares `global x` makes the steer `global x`.
- **D8 — declaration position (#2424 c12–c13).** CPython 3.15.2's table (stage 0 generates it): a read, store, augmented store, subscript store or `for x[0]` target above the declaration, or between two declarations of the name, is SyntaxError → SPY0623, a walrus included; after an adjacent repeat each runs and keeps running. A nested def's default naming the spelling is SPY0401 wherever it sits. `global` over a module class, struct or def is SPY0623 (7430743614).
- **D9 — W4's moved rows (owner, 2026-12-06, #2424 comment 7462798194).** T3's 14 #2025 `SiblingRead/*/InParameter/*/global` rows (FalseRefusal → Ice, CS1628) stay #2025's under `# owner-ruling D9`. The comment sets the seed 957 (W5's +20) and keeps 7430743614 narrow (wider `global` class: #2834).

## Implementation

### Phase 1: the fact and its consumers (Semantic)

**Goal:** every consumer reads the declared binding.

**Acceptance (class-level, measurable):**
- Matrix that goes green: the 603 rows citing #2424 not R-SZ's (91), D8's (28) or 7430743614's (160), which drain in Phase 2; the 30 citing #2025 stay red.
- Guard mutation: M1 — revert T2's three callee sites (`ResolveBareCallee`, `InferParamTypesFromCall`, `CheckFunctoolsPartialCall`) to their lookups → 182 rows red (178 Call, 4 PartialCall; `InferParamTypesFromCall`'s cells are Phase 2's), the undeclared `Call` half green; restore → green.
- Allowlist entries that drain: the #2424 rows of Phase 1.
- Execution evidence: c1–c6, c11 by `sharpyc run`.

#### Tasks

- **T1. The pre-pass and the store helper** — `TypeChecker.N6Declarations.cs`, `TypeChecker.Definitions.cs` (the pass ahead of the first body), `SemanticInfo` (the node-keyed dictionary, `MergeFrom`), `SemanticInfoMergeConformanceTests` (pin 90), `TypeChecker.N6Stores.cs` (the root helper). D1.
- **T2. Callee resolution and the rebinding symbol** — `TypeChecker.CalleeResolution.cs`, `…Lambdas.cs`, `…Calls.cs` (`CheckFunctoolsPartialCall`), `TypeChecker.N6Stores.cs`. D2; c1, c6. Then regenerate spy-stdlib C#, spy-test C# and stdlib docs; `git diff` empty.
- **T3. Store validation** — `TypeChecker.N6Stores.cs`, `TypeChecker.Statements.cs` (`CheckAssignment`, `CheckWalrusExpression`, `CheckNullCoalesceAssignment`), the `const`/`let` checks. D2; c4, c5. Drains the 7 `ArgumentAfterStore/outer=ModuleProperty/InParameter` rows (SPY0390, unadmitted since 0617be83a). The `??=` hand axis: StoreTargetMatrixTests gains a nearer axis over `N6Nearer`.
- **T4. Definite assignment** — `Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs`, `MustAssignDataflow.cs`, and `Semantic/Validation/DefiniteAssignmentValidator.cs`, which gains the accessor bodies (property get/set, module accessor). D2; c2, c3; the 12 accessor-body N5 rows (CS0165) need the validator. Drains the 2 `RefArgument/outer=ModuleProperty/UnassignedLocal` rows (SPY0600).
- **T5. R-TA narrowing** — `NarrowingFlowAnalysis.cs`, `TypeNarrowingContext.cs`, `TypeChecker.Expressions.Operators.cs` (the 4 routes), `TypeChecker.Statements.cs:234`. D3; the 178 R-TA rows.
- **T6. Consumer guard** — the census is stage 0's (`N6LookupCensus_EverySiteIsAConsumerOrOutWithItsReason`): T1–T5 move each consumer's sites onto D1's fact and re-pin its row (a site left on a lookup keeps its rows red; a new site is red until mapped). Mutation M2: append a `Lookup` site to `TypeChecker.CalleeResolution.cs` → the census red (unmapped count); restore → green.

### Phase 2: refusals and the steer

**Goal:** R-SY, R-SZ, D7, D8.

**Acceptance:** the 40 #2151 rows, the 91 R-SZ rows, the 28 D8 rows and 7430743614's 160 drain; R-SZ and D8 refuse with SPY0623 by direction (`run`); positive controls: a `nonlocal` over a binding above the def, and an adjacent repeat, keep running.

#### Tasks

- **T7. R-SY refusal** — `TypeChecker.N6Stores.cs` (type-body host); SPY0621's `DiagnosticExplanations` entry gains the type-body steer; `AdmittedRefusals["R-SY"]` gains SPY0621. D4.
- **T8. R-SZ and the spec** — `TypeChecker.N6Declarations.cs` (`FindNonlocalBinding`), `variable_scoping.md`. D6.
- **T9. Steer, declaration position and escaped identity** — SPY0621 text (D7, fixture with `@line:col` and the message); D8 in `DeclareN6Names` (a repeat keeps only the first line; a class, struct or def → SPY0623) and `CheckN6DeclaredNameUses` (the `for x[0]` receiver); the escaped-identity hand matrix (declaration × use × module spelling, each {bare, escaped}: 8 cells by `run`, the folded cell → SPY0336): `LookupBySpelling`'s escape branch and the callee's (`TypeChecker.Expressions.Access.Calls.cs:298`) read the record. Fixtures under `Integration/TestFixtures/scoping/`.

### Phase 3: emitter and LSP

#### Tasks

- **T10. D5** — `CodeGen/RoslynEmitter.Expressions.cs:554`, `RoslynEmitter.Statements.Assignments.cs:1190`, `CodeGenInfo`; snapshots unchanged.
- **T11. LSP** — c16: `Sharpy.Lsp/Handlers/DeclarationCursorResolver.cs` walks the chain to the declared binding (rename / references); c17: `CompletionHandler` offers `global` / `nonlocal` only at statement start. `Lsp.Tests` cells over `N6Nearer` for both.

## Testing Strategy

- The sweep: stage 0's cells; the rows citing #2424 / #2151 drain by D1–D4, D6, D8.
- Hand axes the generator cannot carry: `??=` and `|>` over `N6Nearer` (no `TwinRenderer` row; T3); the escaped identity (T9); the steer (T9 fixture); LSP (T11).
- Positive controls: a `nonlocal` over a binding above the def; a walrus and an `out` argument in a method under `global`; a lambda in an initializer; the narrowing controls; an adjacent repeat.
- Mutations: M1 (T2, 182 rows), M2 (T6, the census), M3 (T5: narrow declared symbols again → the 178 R-TA rows red, the 22 controls stay green), M4 (T7: drop the type-body host check → the 40 #2151 rows red; the 20 refused by the position's SPY0401 / SPY0704 stay green).
- Sweeps named: `ScopeMeaningDifferentialTests`, `Sharpy.Stdlib.Tests`, `Sharpy.Cli.Tests`, `FrontEndParityTests`, `InteropConformance`, `MetamorphicCorpus`, `DifferentialExecution`.
- Gate: `/ci-gate` at the pushed tip (CLAUDE.md's local fallback on exit 3).

## Owner questions

All ruled: Defect Class › Owner rulings, and D9.

### Deferred findings (pass 2's warnings: `/implement-plan`'s first task)

- **W1:** closed in stage 0 (323e23569): the census reads `SymbolTable.Resolve`, 11 sites mapped; M2 with a `Resolve` site is red.
- **W2:** the Store arm throws via the R-T read side (`TypeChecker.Expressions.cs:843–858`), not `HasRemoveNoneFact`: T5/M3's seam. Proof: 39 `Narrowing/*/Store/*` rows green, red under M3.
- **W3:** a message-substring fixture for a lambda in an initializer (N6's text, not D4's steer). Proof: D4's host check in the lambda reds it.
- **W4:** T3 moves the 14 #2025 SiblingRead rows FalseRefusal → Ice (CS1628). Proof: the sweep's `moved` check.
- **W5:** `N6NearerSources` maps `ParameterModifier.Ref` / `Out` (as `InParameter`). Proof: the generator run; new rows are an owner number.
- **W6:** SPY0401 is scoped in stage 0 (`ScopedAdmissions`, 0617be83a); narrow `IsDeclaredImportStore` to Read. Proof: the product fact pins Read as the sole imported consumer.

## Issues to Close

- #2424 — N6 consumers — closed by T1–T11; **close criterion:** 0 allowlist rows cite #2424, c1–c17 (bar c14–c15, #2826's) measured by `run` @ the gate sha. The #2025 rows are that tracker's.
- #2151 — type-body stores — closed by T7; **close criterion:** 0 rows cite #2151; the four initializer cells refuse by direction.

## Class trackers this plan may post cells to

- #2424 — N6 consumers; #2151 — type-body stores; #2674 — narrowing (P94); #2826 — REPL (P110); #2153 — emitter half (P108); #1974 — module initializers (P21b); #2427 — steer text; #2025 — by-ref parameter hosts (P17d). Out-of-contract cells go here as comments (§10); no implementer runs `gh issue create`.

## Revision log

- @ 3b123fb0e — revised before the first pass, on the owner's Q1–Q4 (#2424 comment 7421509157): D4 (SPY0621, `out`/`ref`); stage 0 at every holder (5a05422e4); undeclared CS1628 rows → #2025; Q5–Q6 owed.
- @ 6ed76eef8 — revised after the 1st pass (NEEDS REVISION, Dimension 6, with 3, 4, 7): F1 (stage 0 3c845ceb2), F2 (14 rows → #2025), F3–F5, F7, F9–F11 taken in D1–D5, T3, T4, T9, T11; M1–M4 named; D8 drops the nested-def default; Q7–Q8 owed.
- @ 1e6db1296 — revised after the 2nd pass (NEEDS REVISION, Dimension 6, with 3, 4, 7): D1, D3, T1 (F-A, F-B); stage 0 @ 323e23569 (F-C, F-D, W1); D8, T5, M3 counts; W2–W6 deferred; seed 1852 owed.
- @ 4e4ee265a — revised after the stage-0 review (Codex, independent reviewer; no verify pass): stage 0 0617be83a (R1–R3, R5–R7, Codex 1–5, 8; 7 declined); 7429217065, 7430743614 recorded; counts; seed 1859 owed.

## Implementation Checklist

Base `00db42231` (the plan PR #2832's merge); branch `claude/p79b`. Unstamped full plan: the owner answered check_plan_ready's ASK "Proceed" in chat (2026-12-05). Baseline: 88834/0/10 @ 00db42231 (measured, run 47487890356).

- [x] DF. Deferred findings W5, W6 — test-expert — W6 a86d80a79 (pre-rewrite id); W5 e599380de after the drain, as the owner ruled ("Land W5 after the drain"): `N6NearerSources` maps `ref`/`out`; pool 16108 → 16224 (python agreed 16224/16224, uncached wall 949.3 s against 1000 s); the 32 #2424 rows measured before the drain are green; +20 rows, all Ice CS1628 citing #2025 (the old evidence's #2025 rows exactly), allowlist 937 → 957, no ruling line; mutations: drop the mapping → the axis guard red 1 (cells stay: the generator enumerates the enum); drop the cells → pool pins red 2; restored green. Owner number: `allowlist_rows_seed` 937 → 957 (+20, W5). W1 closed in stage 0; W2 rode T5; W3 rode T7; W4 rode T3.
- [x] T1. Pre-pass record (D1) and the store-root helper; SemanticInfo dictionary in `MergeFrom`, pin 89 → 90 — semantic-expert — 888dcb73d (the pre-pass runs in `CheckModule`, `TypeChecker.cs`, ahead of the module's own `ComputeNarrowingFlow`, the first one; lead re-ran the MergeFrom mutation: red 2, green 13/13; its dispatch site rostered in 076feb6fa)
- [x] T2. Callee resolution, lambda inference, partial target, rebinding symbol (D2; c1, c6); M1 — semantic-expert — e8abfb0bf (c1 `101` → `2`, python `2`; c6 SPY0908 → SPY0389; allowlist 1859 → 1592, seed baseline lowered; M1 measured 268, not 182: 162 non-allowlisted Call + 106 moved back — lead re-ran M1 uncached in a worktree: non-allowlisted 162, moved 106, stale 0; the plan's 4 PartialCall rows are UnassignedLocal cells, still SPY0600, T4's). Open: the severity check is red on 106 rows T2 moved to SilentWrong (Call ModuleClass 28, ModuleStruct 28, ModuleDef 24; LambdaBodyCall ModuleDef 26), all under 7430743614's outers, running with python's value where SPY0623 is owed; T9's refusal drains them, so V checks the severity gate on the PR range — no ruling lines added
- [x] R. Regen spy-stdlib C#, spy-test C#, stdlib docs after T2 — lead — regen no diff @ e8abfb0bf (clean worktree: all three regenerators exit 0, `git status` empty; earlier: no diff @ d6f60a250)
- [x] T3. Store validation (D2; c4, c5); `??=` nearer hand axis; W4 — semantic-expert — 22dd1d49f (c5 SPY0225/SPY0390 → `3 5`/`3`, python same; c4 ICE CS0037 → SPY0222, the no-nearer control's verdict; allowlist 1592 → 1524, 68 #2424 drained incl. the 7 ArgumentAfterStore/ModuleProperty/InParameter rows; mutation: sweep red 99 non-allowlisted + 14 moved, StoreTargetMatrixTests 16 red, LSP 11 red — lead re-ran it in a worktree: StoreTargetMatrixTests 16/1928 red, N6DeclaredBindingSetLspTests 11/414 red; restored green; T11's 10 InParameter cells un-skipped, green). W4: the 14 #2025 SiblingRead rows moved FalseRefusal → Ice (CS1628); the severity check calls it worse and they stay red in this plan, so V asks the owner for its ruling line (the lead adds none)
- [x] T4. Definite assignment and accessor bodies (D2; c2, c3) — semantic-expert — d722584f6 (c2 `0` → SPY0600, python NameError; c3 SPY0600 → `1`, python `1`; accessor hosts incl. event accessors and observers (same host class); allowlist 1524 → 1434, 90 #2424 UnassignedLocal drained incl. the 2 RefArgument and T2's 4 PartialCall rows; 10 more rows under 7430743614's outers moved FalseRefusal → SilentWrong, T9's (severity open total 130: 116 + W4's 14); mutations A 112 red / B 12 red / C 1 / D 2, restored green — lead re-ran A in a worktree (ForeignIn answers nothing): 6/19 DefiniteAssignmentDeclared* red, the 7th of the agent's 7 being the `??=` ratchet cell)
- [x] T5. R-TA narrowing (D3; W2); M3 — semantic-expert — e848d1362 (one gate `NarrowsBinding`: root of the resolved binding ∉ the declared set (global from D1's record, nonlocal from `DeclareN6Names`); R-TA cells InvalidOperationException → `None`, python `None`; controls `4`; W2: the read-side gate alone carries the Store arm; allowlist 1434 → 1256, RuntimeThrow 178 → 0; refusals by direction under R-TA: a declared `int | None` read narrowed into `int` ran `3` → SPY0220, a payload stored into a declared `T?` ran `5` → SPY0604 (tuple element ICE → SPY0604); M3 `NarrowsBinding => true`: sweep exactly the 178 rows red, 22 controls green — lead re-ran M3 in a worktree: DeclaredBindingNarrowingTests 7/12 red, 5 controls green; restored 12/12)
- [x] T6. Consumer census re-pinned; M2 — lead — census re-pinned incrementally by T2–T5 (324 → 319 → 315 → 313 → 313); M2 by the lead @ e848d1362 in a worktree: a planted `_symbolTable.Lookup` in `TypeChecker.CalleeResolution.cs` → N6LookupCensus red 1/2 ("a by-spelling site with no census row"); restored → 2/2 green. `ResolveNarrowedOperandType` keeps its Narrowing row (its answer is never consumed for a declared binding: the read is gated)
- [x] T7. R-SY refusal (D4); W3 fixture; M4 — semantic-expert — f7cbb2aa4 (`IsTypeBodyHostedStore` → `StoreReach.TypeBodyToModule` → SPY0621 with the type-body steer; field / `@static` / comprehension walrus and property default ICE → SPY0621; `setit(out total)` `3 9` and `bump(ref total)` `3 11` → SPY0621 (Q2, worked → refused); controls in a method under `global` and a lambda's own local keep running; allowlist 1256 → 1216, all 40 #2151 rows drained, `# owner-ruling R-SY store/type-body-store/*` deleted (rows all drained); M4 sweep red exactly 40 + the R-SY admission ratchet, the 20 SPY0401/SPY0704 cells green; W3 mutation red 1 — lead re-ran M4 in a worktree: `type_body_initializer_store_refused_2151` red, 1/56 of the type-body fixtures)
- [x] T8. R-SZ refusal and the spec sentence (D6) — semantic-expert — 9b9abffff (`FindNonlocalBinding` stops at an enclosing function that binds the name below the def → SPY0623; spec: R-SZ's rule sentence verbatim in `variable_scoping.md` + c11 block marked `spec-sweep: error SPY0623`; c11 `2 3` → SPY0623, python `3 1`; controls run; allowlist 1216 → 1129: 87 LaterLocal rows drained, all 21 `# owner-ruling R-SZ` lines deleted (rows all drained). The plan's 91 counted 4 BoundAfter rows (LambdaBodyCall / LambdaBodyOperand) that already refuse SPY0623 but cascade a SPY0343 from lambda inference: moved to T9 (a refused declaration stops every consumer). Mutation (walk probe skipped): sweep red exactly 87, fixture red, `??=` pair red, spec block red — lead re-ran it in a worktree at the agent's site: 3/1959 red (the c11 fixture + the `??=` LaterLocal/nonlocal pair); the lead's first attempt at the refusal site instead stayed refused by the no-binding path (1 red), so the probe is the seam)
- [x] T9. Steer, declaration position, escaped identity (D7, D8); + the 4 BoundAfter cascade rows — semantic-expert — e79387f55 (D8 + 7430743614 + cascade stop), b38fc24d8 (D7), 86b612f4f (escape) (allowlist 1129 → 937: Call ModuleClass/ModuleDef/ModuleStruct 32 each, LambdaBodyCall ModuleDef 32, PartialCall ModuleDef 32, D8 28, the 4 BoundAfter; 7430743614's preamble and 23 R-RK lines deleted; 231 N6-type-kind store cells keep SPY0622 and gain SPY0623 (lead ruled: the declaration refuses, the store's SPY0622 stays (spec), one ScopedAdmission, scope the module's own def/class/struct as the ruling's question put it); severity over 00db42231..86b612f4f: only W4's 14; c1 as filed has a module *variable* `f` and prints 2 (= python), its module-def variant c1_def is the 2 → SPY0623 cell; escape cell e10 (escaped module `sum`, bare `global sum`) `4` → SPY0623 (bare names no escaped binding, #1281; no twin); mutations: (a) 198 sweep rows red, 11/85 targeted; (b) steer fixture red; (c) esc-decl 3, esc-record 2, esc-callee 2, esc-read-full 3 — lead re-ran (a) in a worktree: the same 11 targeted tests red of 160. Open for V: the spec's wider `global` class (enum/union/interface/alias, imported def/class/module: 350 cells, stores already SPY0622, reads run = python) is an owner question)
- [x] T10. D5 emitter reads the recorded chain root — codegen-expert — 9b5242bfd (mutations: materializer records the symbol → red 14; planted GetBindingChain in CodeGen → red 1; snapshots 0 diffs)
- [x] T11. LSP c16, c17 — lsp-expert — d6f60a250 (mutations M-A red 290, M-B red 310, M-C red 10, M-D red 3). Open: 10 `global x` × InParameter cells skipped until T3 (SPY0390, c5): T3 un-skips them
- Commit ids: every subject over 72 characters was shortened by a message-only rewrite (`git diff` old-tip new-tip empty); ids above are pre-rewrite. Map: 4d4f95196 → 5c1538384; a86d80a79 → e61088493; 6d9be75c5 → 444e903aa; 888dcb73d → 8afa3fcbf; a00ba4345 → aa37a0f03; fb9873640 → 4ba466b8b; 076feb6fa → 9df61d181; 9b5242bfd → a7632a6fe; d6f60a250 → 61d5114b8; c8adc7ca3 → 5d41d056d; f6a3672f3 → e2e895ade; 70f1b15f0 → 57dce383e; e8abfb0bf → 863ae6b25; 584fa2c30 → 33b5e9e42; 35fb054bc → 1607a35e3; 22dd1d49f → 782a18cc8; 1da100421 → 111ec85ea; d722584f6 → 53bb3a82f; 3a256e0bf → 83b5d73b5; e848d1362 → 97b76f306; 875838d89 → 8b1684c0e; f7cbb2aa4 → e31dd5340; b0c88b84f → 82902971d; 9b9abffff → ad93b25f3; 9f88f235a → 7f915102e; e79387f55 → d497d8bd8; b38fc24d8 → 48fa50ecd; 86b612f4f → c41df702d; bdbaa4b68 → 51e22ea82; ce996b718 → e599380de.
- [x] V. Final verification (lead + standalone verification-expert) — lead — gate GREEN 89610/0/10 @ 897d8da9b (measured, run 47711899610; Python Build Tools 47711902124 green), baseline 88834/0/10 @ 00db42231. Reds on the way, each fixed: (1) run 47697258737 89609/1/10 @ fdbb3663b, `EveryCorpusPin_IsAnInventoryRow` (976dc25ed made the LSP probe read FixtureRoots): row added 0a1073a84, without it red 1; (2) Python 47701006737, `test_plan_caps` (D9 took the body to 20,957 > 20,480): condensed, no fact dropped, 44cece58b; (3) Python 47706649863, `test_every_recorded_program_still_does_what_its_record_says` (R-SZ 2, R-TA 1–2 landed: `sharpy` is the before value the door reads): recheck accepts `after` (897d8da9b, #2835; mutation red 2 → green), R-SY/R-SZ `after` codes 831cc139d. Owner (#2424 7462798194): W4 → D9, seed 957, wider `global` class → #2834. Verification-expert @ fdbb3663b: no refutation; StoreTargetMatrix 1936/0/0, N6 936/0/0, `_2151|type_body` 53/0/0, Lsp N6 601/0/0; refusals by direction (R-SZ, D8, R-SY) and controls = python 3.15.2. Its plan-text notes: D5's container is not recorded (derived from the root via `_importedMemberContainers`), the pre-pass sits in `TypeChecker.cs` `CheckModule`, D1's key is `object`. Sweep 16224, 0/0/0; severity, scorecard, rulings, subjects, spec blocks, staleness clean.
- [x] F. /format — lead — `format whitespace sharpy.sln --verify-no-changes` exit 0 @ 0a1073a84 (no change)
- [x] PR review (README item 6) — lead + 3 independent reviewers — @ 960908439, then fix rounds 98d17339e, a799fb2b6. Kept: the escaped identity on the own-def arm (98d17339e), every declaration refusal spelled as written (a799fb2b6, 121d8c484; mutation red 5/22). Reverted (28b9557b2): the R-TA reader-ahead-of-`nonlocal` hand fixes d1205003f, fe62071b4. Each round found new cells of one 3-axis matrix, and each fix regressed controls. Filed as a cell group with 8 cells and 5 controls on #2674 (c7468678307), generator first (Rule 13); D3 narrowed to `global`.

## Implementation Verification Record

**Plan:** `docs/process/plans/plan-4f7aad.md` (stamp: none — DRAFT, unstamped; the owner's "Proceed" override; Adequacy: N/A)
**Tier:** full, so Agents 1–4 ran (contract §12)
**Auditors:** Agent 1 (completeness), Agent 2 (regression), Agent 3 (class cure) and Agent 4 (sibling cells) all completed. Codex was not run: it was out of usage until 2026-12-10 (owner, 2026-12-07: "when codex is out of usage, skip it").
**Branch:** `claude/p79b` · **Pull request:** antonsynd/sharpy#2836
**Scope:** `00db42231..1b5f5eaf9`: 48 commits, of which 46 are implementation and 2 are remediation (8976bcd73, 1b5f5eaf9)
**Verified on:** 2026-12-07

### Completeness (Agent 1)

27 deliverables: 2 Issues to Close rows, 3 Phase 1 acceptance bullets (A1–A3), T1–T11, W1–W6, M1–M4 and the docs row.

| Status | Count |
|--------|-------|
| DONE (evidence cited) | 25 |
| Was PARTIAL (now fixed) | 1 |
| Was MISSING (now fixed) | 0 |
| DIVERGED (acceptable, why) | 1 |
| Unresolved | 0 |

- **Was PARTIAL, now fixed: D2.** Agent 3 found four bare constant folds still resolving the name by spelling. Fixed at the read's seam in 8976bcd73; see Fixes Applied.
- **DIVERGED: T5.** The `NarrowsBinding` gate sits at the checker's read side, and `NarrowingFlowAnalysis`, `TypeNarrowingContext` and `HasRemoveNoneFact` are untouched. W2 anticipated this. All three `HasRemoveNoneFact` call sites are gated, and M3 goes red.
- **T4 plan text:** `MustAssignDataflow.cs` has no lookup sites and was not touched.
- **A3:** Agent 1 reproduced c1 (the def variant), c3, c5 and c11. Agent 3 reproduced c2 (`0` → SPY0600, python NameError). Agent 3 named c4 (SPY0908 → `StoreValidationBinding`'s SPY0222) and c6 (`RootOf`, SPY0389) by their checks, not by running them.
- **T7 lead check:** a mutation of `IsTypeBodyHostedStore` turns `type_body_initializer_store_refused_2151` red, so that fixture guards the fix. `type_body_lambda_crossing_store_2151` (W3) gives SPY0621 at BASE too, so it is an over-application control by design.

Issues to Close:
- **#2424: CLOSEABLE.** 0 allowlist data rows cite #2424; the 15 `#2424` hits are `#` provenance comment lines. Cells measured by `run` @ 16c454704:
  - c1: `101` → `2`; `global f` over a module def → SPY0623 (7430743614).
  - c2: `0` → SPY0600.
  - c3: SPY0600 → `1`.
  - c5: SPY0225 → `3`/`10`.
  - c7: SPY0908 CS8917 → SPY0336.
  - c8: SPY0222 → SPY0623.
  - c11: `2 3` → SPY0623.
  - c12–c13 (D8): fixtures refuse at HEAD and run at BASE.
  - c16–c17 (LSP): `N6DeclaredBindingSetLspTests`, `N6KeywordStatementStartCompletionTests`; mutations red 370 / 350 / 8.

  The 14 #2025 rows stay #2025's under D9.
- **#2151: CLOSEABLE.** 0 rows cite #2151. Each initializer cell refuses with SPY0621 by `run` @ 16c454704:
  - field walrus, `@static` field and comprehension walrus: SPY0908 CS0103 → SPY0621;
  - property default: SPY0909 → SPY0621;
  - `setit(out total)`: `3 9` → SPY0621 (Q2).

### Regressions (Agent 2)

- **Baseline @ HEAD:** 89615 passed, 0 failed, 10 skipped @ 16c454704 (measured, run 47731144946; Python Build Tools 47731147529 green)
- **Post-remediation @ FINAL:** 89623 passed, 0 failed, 10 skipped @ 1b5f5eaf9 (measured, run 47742792812; Python Build Tools 47742796668 green). +8 = the new `N6ConstantFoldTests`. The gate script exited 3 (runs queued past 900 s); the same runs then completed, read with `ci-gate --run`, and the local fallback was stopped unused
- **Regressions found (red @ HEAD, green @ BASE):** 0
- **Pre-existing reds (red at both):** 0
- **Expectation changes in range:** 0 `.expected` modified (11 `.expected`/`.error` added, all under `scoping/`), 0 `.skip`. The changed test literals each carry their ruling: SPY0622 → SPY0623+SPY0622 (7430743614); `MaximumSideTableFieldCount` 89 → 90 (7429217065); census re-pins (T2–T9, verify 313 → 309); the classifier's SPY0343/UNROUTED (T9).

### Attribution (control run)

- **Control @ BASE:** none needed, because there was no red at HEAD. The CI plan baseline is 88834/0/10 @ 00db42231 (measured, run 47487890356). Fixtures and probes ran at both shas (Agents 2–4).

### Class contract status (Agents 3 + 4)

- **Violated contract:** Defect Class › Violated contract (D2's predicate, R-SY, R-TA).
- **Standing harness:** `NameResolutionDifferentialTests` sweep. Green @ 16c454704 (302/302 in CI's name-resolution step; uncached sweep 16224 cells, 0 non-allowlisted, 0 stale, 0 moved).
- **Allowlist delta:** 922 drained (#2424: 882 at stage 0's count, all; #2151: 40, all); 20 added (W5's Ref/Out cells, citing #2025); 14 moved FalseRefusal → Ice (D9, owner); 0 stale. 1859 → 957.
- **Cells probed / passed / failed:** 50 / 50 / 0, plus one LSP group (matrix source: built by Agent 4 from the touched dispatch sites).
  - Axis changes spent: narrowing construct, multi-module host.
  - Not reached: decorators, `with`/`try` flows in definite assignment, a class-scope `nonlocal`, REPL.
- **Seam-or-arm verdicts:**
  - 11 SEAM: D1, T2, T3, T4, T5 (`global`), T7/D7, T8, T9 D8, T9 7430743614, T9 escaped identity, T10, T11.
  - 1 ARM: the bare constant fold, now fixed at the seam (8976bcd73, 1b5f5eaf9).
  - T5 for a `nonlocal` reader spelled ahead of the declaring def is filed: #2674 comment 7468678307, 8 cells and 5 controls, generator first. A hand fix was reverted (bb341529c) after three review rounds.
- **Refusals by direction:**
  - 6 ICE → diagnostic: R-SY ×5, and escaped `global sum`.
  - 4 wrong output → diagnostic: c2, c11, the D8 walrus, D8 `for x[0]`. A 5th, the tuple slice bound under a nearer `const`, comes from the fold fix (1b5f5eaf9 records it).
  - 6 worked → rejected, each ruled: Q2 ×2, 7430743614 ×2, R-TA ×2 (`breaks_running: true`).
  - 0 unruled.

### Guards mutation-tested (Agent 3)

- **Red when broken:** 15 re-run by Agent 3:
  - M1 red 5; M2 red 1; M3 red 7 (controls green); M4 red 1;
  - D5 materializer red 26; D5 emitter red 1;
  - D8 ×2 red 1 each; 7430743614 red 4; R-SZ red 3;
  - escaped declaration red 3; escaped callee red 2+;
  - LSP c16 ×2 red 370 / 350; LSP c17 red 8.

  The lead re-ran the fold fix: mutation A red 6, mutation B red 2, restored 10/10.

  Not re-run (recorded in their commit bodies): T3, T4, D7, W5, W6, the T1 `MergeFrom` drop, a799fb2b6, ed938ac66.
- **Vacuous / inverted / inert:**
  - 1 equivalent mutant: the escaped-identity read ignoring `BareSpellingReaches`, which always equals `!Target.IsNameBacktickEscaped`. It is not a broken guard. Suggestion S1 (make it computed) is declined here.
  - 0 inert: M1, M4 and D5 reverted production hunks, and each went red.
  - 1 weak control fixed: the fold's divisor control (1b5f5eaf9).
- **Absence assertions given a positive control:** the escaped-identity "no SPY0908" cells sit beside refusing cells; the fold cells' "no SPY0908" sits beside their expected outputs.

### Architectural Review (Agent 3, Section B)

- **Critical:** 1, fixed: the constant fold (8976bcd73).
- **Warnings:** 2.
  - R-SY not in the spec, filed with R-TA as #2838.
  - T4's plan file list (text only).
- **Suggestions:** 3, none taken.
  - S1 `BareSpellingReaches` computed.
  - R-SZ's message parses the `function:` scope name.
  - `GetRebindingTree`'s per-request scan.

### Generated artifacts

- Regenerated at 16c454704 (spy-stdlib, spy-test C#, stdlib docs) with the HEAD sharpyc: no diff. The staleness gate @ FINAL is CI's two staleness steps in the gate run.

### Fixes Applied

| Commit | Description | Category |
|--------|-------------|----------|
| 8976bcd73 | A bare constant fold (divisor rule, implicit constant conversion, constant initializer, constant bound) reads the declared binding through one `FoldedConstOf` on the read's seam. Census 313 → 309; the `Const` reason narrowed. | missing-impl / seam-fix |
| 1b5f5eaf9 | The fold's controls decide (a parameter default that compiles only when the fold answers), and every fold caller has a declared cell. | guard-fix |

The review of 8976bcd73 came back "merge". 1b5f5eaf9 is test-only and was read by the lead.

### Issues Created (one per class — contract §10)

| Issue | Class (contract) | Cells | Lane | Reach | Tracker existed? |
|-------|------------------|-------|------|-------|------------------|
| #2838 | a ruled rule the compiler enforces is not in the spec (Rule 7) | 2 (R-TA, R-SY) | lane:false-refusal | reach:program | new |

- Ledger: cells recorded 2 → issues filed 1 → tracker comments 0 → deviation rows 0. Member narrowing across a call is already on #2674 (7449322504).
- **Round ratio:** filed 1 / closed 2 (#2424, #2151 on merge).

### Unresolved Items

- **R-TA for a reader ahead of a `nonlocal` def.** #2674 comment 7468678307, generator first; D3 is narrowed to `global`.
- **`ConstEligibility.Resolve` (`:625–648`), latent.** By reading, from the fold review:
  - A checker-bound non-const falls through to the by-name walk, so `const Y: int = x + 1` under `global x` with a nearer `const x` records `Y.ConstantValue = 3` while the compile-time fact stays false.
  - No reader of a function-local const's `ConstantValue` runs after `AnalyzeModule` (grep), so nothing observes it.
  - It is the same at BASE and is not in the census, because the walk is symbol-free.
- **A refused `global X` with a default `= X` adds a cascade SPY0401 after SPY0623.** ConstantPositionValidator does not ask `ReadsRefusedN6Name`, and BASE gives SPY0623 alone. The program is already refused; earlier rounds declined the same cascade class.

### Files Changed

`git diff --stat 00db42231..1b5f5eaf9`: 85 files changed, 3621 insertions(+), 1447 deletions(-)
