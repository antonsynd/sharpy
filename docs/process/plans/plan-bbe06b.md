<!-- Verified by /verify-plan on 2026-12-31 @ 67b4267c6 -->
<!-- Verification result: PASS WITH CORRECTIONS -->
<!-- Adequacy: N/A -->
<!-- Scope: ONE-GROUP · Generator: not-required -->

# SXD — Simplification of the rest of `Semantic/`: one rule spelled once in 103 files

## Context

Slice 4 of 4, the last, of the pass that did `CodeGen/` (plan-fc5ee1), `Lowering/` with `Semantic/Validation/` (plan-607bbb) and the type checker (plan-961087, plan-273798): the same code with each rule spelled once and dead code gone. For every input, nothing a user or a tool can observe changes. The one exception is ruled: members without a caller (R1).

## Current State

Base 4b5d8cd73. The recorder is `claude/sxd-recorder-3` (e8885c4ac), the trial on it `claude/sxd-trial-4` (be62c5a9e). "Trial 1" is a896a0650, on the older base 6cfe47c62.

- **Size:** the 103 files hold 37,256 lines, 34,321 in the trial.
- **Work list:** `docs/process/plans/notes-plan-bbe06b-candidates.md`: 158 proposals, 112 candidates left, then R1, K (comments) and K91 (a stale row): 115 commits, 3,185 product lines net in 90 files.
- **Recorder:** 23 commits, tests only; 45,783 inputs, before 45,171. A/A 0/0/0, `unanswered=7` (run 52851649099).
- **Gate:** the last commit before R1 against the base, K and the tip against R1: 0/0/0 (runs 52851649099, 52851658020). R1: 0/0 and its seven rows. Each other commit has its own 0/0/0, 95 of them on trial 1, by an equal patch.
- **Mutants:** 976 on trial 1: 858 seen, 68 holes, all closed since, 49 that change nothing, one not reached. 28 more on trial 3 and the tip.
- **Coverage, plants, depth, memory, time:** `docs/process/plans/coverage-plan-bbe06b.md`, which says for each the tree it was measured on.
- **Builds:** each of the 115 commits, 0 warnings (run 52851671472).
- **Whole solution:** base with recorder 90060/0/10 @ e8885c4ac (measured, run 52851643663); tip 90059/0/10 @ be62c5a9e (measured, run 52851643280). The one less is the fact that G17 may delete.

## Scope

- **Group:** SXD — Simplify the rest of `Semantic/` (no charter row; chores riding along: none)
- **Tier:** full (c: the seam is `Semantic/`) — the owner's flag `--full`; the letter is derived (contract §12)
- **Alone:** no — nothing printed or emitted changes (D1)
- **Gates:** 1
- **Generator:** not required: no defect matrix; the recorder finds its axes by reflection
- **Filing:** cells outside the contract go to the findings ledger; the lead files by class (contract §10). Filed so far: #3005 to #3008, and #3034, the code that only tests use
- **Override (scope):** none. 29 product files outside the 103 change as callers or homes of a rule (D6)

## Defect Class

Defect Class: N/A — no bug input. The pass is a behaviour-preserving refactor; its contract is D1 and its harness is T1.

## Adversarial Review (pre-mortem)

- **Order is behaviour.** Reports, facts, imports and definitions may swap places and every single output still look right. The notes' **Trap** lines name each order.
- **"Dead" on another route.** D7 asks for each route by name; the legs `shapes`, `warm`, `edited` and `registry` hold such programs.
- **Both sides lose the same.** One maker now serves the loader and the declaring file, so a scan that compares the two sees less (D4).
- **`dev` moves under the lane.** It has: on 6c95212de all 138 commits apply without a conflict, each with an equal patch; 15 touch a file that it changed (notes, "On `dev` @ 6c95212de").
- **Blast radius:** every program; the CLI, the language server, the REPL, the standard library, the incremental cache.

## Design Decisions

No decision adds a behaviour, so none has a layer-ladder rung. D1 to D10 are those of `docs/process/plans/plan-273798.md` and, through it, of `docs/process/plans/plan-961087.md`, `docs/process/plans/plan-607bbb.md` and `docs/process/plans/plan-fc5ee1.md`. Below is what differs; where nothing is said, their text binds, read with the 103 files.

**Where this slice differs from slice 3:**

- One linear lane, not groups side by side: 47 of the 90 product files are touched by more than one commit.
- Public members go, by a ruling. R1 is therefore the one commit with a difference, and the base of those behind it.

**D1 to D10**

- **D1. The contract is identity,** the public surface of `CodeGen/`, `Lowering/` and `Semantic/` included. Predicate: T1's comparison prints `differing=0 missing=0 problems=0 unanswered=7` over the full input set, both sides recorded at one checkout path, with one temporary folder.
  - **R1 alone differs:** `differing=0 missing=0 problems=7`, and the list holds only seven rows `public surface: lost`: `OverridesClrBaseMember`, `GetForwardingConstructors`, `GetSelfInterfaceBridges`, `GetSynthesizedInterfaces` of `SemanticBinding`; `IdentifierSymbolCount` with its getter and `GetBracketAttributeResolvedNamespace` of `SemanticInfo`. The seventh member of the ruling, `ContinueAfterError`, belongs to the internal `TypeChecker` and has no row.
  - A program on which the base never finishes is listed, not compared: seven ring shapes. The comparison stays green if the tip answers one, so its list is read: the same seven. One more, no input: base hangs, tip answers, by B3 (notes, "Rings").
- **D2. One candidate, one commit, in the notes' order.** A difference is never explained away: the candidate is narrowed or dropped. Predicate: the body names the candidate, its order and facts, allocations, frames and each census edit with its letter.
- **D3. Census edits (a) to (f)**, by the owner's word of 2026-12-29. Used: (a), (b), (c), (d), (f), in 13 test files, +40 −67; no count rises. Outside the letters are only the fact that G17 deletes (ruled) and K's comment in one test. The weakest reading is K91 under (c): its method was gone before. Predicate: the notes' path command prints only the files that the notes list, T8's among them.
- **D4. What a shared helper may do:** as in slice 2. In 24 cases a scan is red at the base and silent, or sees less, at the tip. The owner accepted all; the notes have the plants.
  - **Fourteen, 2026-12-30:** the look-up census with B6, C2, C7, F13a, G6; the binder roster with E1, G10; `DiagnosticCodeEmissionSiteTests` with D2; `DeclarationKindDispatchTotalityTests` with G17; `SymbolFactMirrorConformanceTests` with E2, X2, X4, D15, D16, which sees 5 of 38 lost facts. Seven lost calls of these are seen by the recorder alone.
  - **Ten, 2026-12-31:** the census with F10, G8; the roster with G14; `DispatchSiteInventoryTests` with C9, G17 and twice G11; `DiagnosticCodeEmissionSiteTests` with C3, F12, G5. For each a named ordinary test is red at the tip when the same code is lost.
  - **A later case** with such a test is accepted, listed here and told to the owner. Without one it goes to the owner.
  - Predicate: each of the eight jobs of T7's run prints `bad 0`, and the mirror sees its 5. F11 and D17 change colour there and are no case (notes).
- **D5. Text, code and position that differ stay with the caller;** the code is passed by name. Predicate: no call of the node overload of `AddError` in the lane passes the code by position.
- **D6. No new product file.** Predicate: `git diff --diff-filter=A` over `src/Sharpy.Compiler/` is empty; the one deleted file is `src/Sharpy.Compiler/Diagnostics/SemanticAnalysisException.cs` (R1). Edited outside the 103: 13 `TypeChecker*.cs`, 4 of `Semantic/Validation/`, 12 elsewhere.
- **D7. Dead means dead.** 24 commits make such a claim. The notes answer each, under **Dead (D7)**, for a cold build, a symbol from the cache (unchanged or edited), a module outside the project, a circular base, a referenced assembly and the other hosts; where a private member has lost its last caller, one answer serves all routes.
- **D8. No new allocation per expression.** Of 127 constructs none takes 24 bytes more at the tip (run 52851685413), and the semantic phases take 0.06 % less over 4,110 fixtures. Named exceptions, sizes of trial 1:
  - per compilation: G1 (192 bytes), G10 (16 to 96), and H7 and H6 where the registry is loaded;
  - per .NET type: H7 (88), H6 (a view), H10 (at most 792 for a fixture);
  - per declared or imported type: F15 (128, with two interfaces), F7 (64, with a synthesized generic one); read, not measured: C9, D9, D12;
  - per key of a deeply nested type (from three levels, by the names' length): E7.
  - per name that is not found: E12. Only in a refused program: B15, D1. Per starred target and at the prompt: G11.

  A commit that needs another one is dropped.
- **D9. No decision moves, and no fact.** Seven commits change a call that writes a fact: equal writes folded into fewer (C2, F1, G5), the same write with its arguments spelled anew (C8, C9, C11), two writes re-indented (H10). **F1 also removes five writes** of an index access's type that `CheckExpression` stores last on the same node. A1, A2 and A3 rewrite the merges and the gates inside the two stores, table by table. No store is renamed, moved or removed. Predicate: a call of a writer of `SemanticInfo`, `SemanticBinding` or `CodeGenInfo` differs in those seven commits only.
- **D10. No earlier stack overflow.** Optimised Release, `DOTNET_TieredCompilation=0`. The final tip against the base: 528 shapes on a painted stack, mixed ones among them (a chain inside hundreds of `try`, `while` and `if`), and 35 by search with the CLI on 2 MB (runs 52851678705, 52851692334): none overflows earlier, 19 of the 35 go 13 to 53 % deeper. Each commit apart: 327 shapes, on trial 1 only (run 52634358161). Between E6 and F4 a few shapes take 32 to 64 bytes more, once, at the leaf.
  - **Twelve recursive frames are larger** (run 52851685413), by 16 to 40 bytes: eight `Equals` (E6), `ExpandAlias` (F6), `ExpandAliasAtUse` and `ResolveTypeParameterDefault` (F5), `TargetNames` of the REPL (G11). They are named, not repaired, as in slice 3.
  - Predicate: the tables of the coverage file. A tree that differs from the trial's in a frame listed there is measured again.

**Stated costs.** The lead's decision; no approval of the owner is claimed for them.

- The twelve frames of D10.
- The inherit phase takes 0.7 to 1.8 % longer on three runners, 2 to 3 ms over 685 fixtures; the semantic phases and the whole do not (run 52851698779). The commit was not looked for.
- The parse phase allocates 3 KB more per compilation, by H7 and H6; over all phases +0.02 % (run 52851685413).

## What cannot be seen

The notes hold the full list under the same heading; T7 reads these places.

- Stack depth, memory and time: measured, guarded by no test. What only a Release build does.
- A program just over the edge of the stack sometimes hangs instead of dying, at the base too.
- What the base leaves unordered (#2914): reports of sibling modules, warnings that a warm build replays.
- Statements that no input runs: each has an account, and "dead" is a reading. The coverage was measured on trial 1 and not again.
- Facts that only a unit test shows: a table lost in `MergeFrom`, a write to a frozen store, a null operator name.
- Half-typed programs in the language server, beyond a sample; the prompt, but for one session by hand.
- Platforms other than Linux x64.

## Implementation

Lane `claude/simplify-semantic`, cut from the `origin/dev` of that day. **The trial commits are the implementation:** first T1, `git cherry-pick 4b5d8cd73..e8885c4ac`, then `git cherry-pick e8885c4ac..be62c5a9e`, then T8, one linear lane of 139.

**Has `dev` moved?** With `M` the merge base of the lane and `origin/dev`:

```bash
git diff --quiet 4b5d8cd73 "$M" -- src global.json Directory.Build.props && echo same
# per commit, old and new in the same order:
[ "$(git rev-parse <old>:src)" = "$(git rev-parse <new>:src)" ] || echo differs
```

- **Same:** each of the 138 picked commits must have the trial's `src` tree. Then the trial's mutants, builds, depth and memory hold for it. One that differs is a mistake of the lane.
- **Moved:** `M` with T1 is the new base of every comparison; run its A/A first. `git range-diff` lists what changed. For a commit that conflicts or whose patch differs, and for each whose files `dev` changed, a reader who did not build it checks **Sites**, **Differs**, **Trap** and **Dead** again. Census numbers come from the new tree, never from the trial. Such a commit runs its mutants again, and the tip its depth, frames and memory. Search what `dev` added for the names that the slice removes, and for a new copy of a rule that now has a home.

**The gate of a commit,** in both cases: every one of the 115 is recorded and scanned once on the lane. 95 have a record of their own only on the product of 6cfe47c62. The workflow is the one file of `claude/sxd-ci-100`; reuse it on throwaway branches from `claude/sxd-ci-109` on. Change the shas, and add to its filter the seventeen classes that the notes name under "What the filter lacks". K and K91 go in a run of their own with R1 as base (`claude/sxd-ci-101`). Keep these branches, and `-72` and `-102` to `-108`, until the lane has landed.

**Every recording run holds one red mutant,** as the trial's did. Red is `differing` above 0: the workflow's own test also passes a lost input (`missing=1`), so mend it. Not seen means the run proves nothing. Use F8 with its first supertype lost (a67ba7ef0) and, for the run on R1, H15 with `<<` lost (64a6a91c6), rebuilt if the base moved.

**A commit repaired in flight** is recorded again with every later one, and its mutants run again.

### Phase 1: the recorder

**Goal:** the harness lands before any candidate.

**Acceptance:** T1's files equal those of e8885c4ac; A/A 0/0/0 over 45,783 inputs (or more, by what `dev` brought), `unanswered=7`, the seven of the notes; `/ci-gate` on the pushed tip.

- **T1. The recorder** — `src/Sharpy.Compiler.Tests/`, one file of `src/Sharpy.Lsp.Tests/`: 23 commits.
  - **Mutations of the harness:** in the bodies of fifteen commits, red, then green without them; the notes' table of the 23 says what each adds. The other eight add or mend inputs and state no mutant of their own.
  - **Mutations of the candidates:** the coverage file's tables. They count while the `src` trees are the trial's.

### Phase 2: the candidates

**Goal:** 3,185 lines net.

**Acceptance:** D2 and the gate for each of the 115 commits; T8 its own; build with 0 warnings; allowlists only shrink; no expected value changes.

| Task | Stretch of the notes | Commits | Net | Files, the chief ones in `src/Sharpy.Compiler/Semantic/` |
|---|---|---|---|---|
| **T2.1** | Facts and bindings | 7 | 266 | `SemanticInfo.cs`, `SemanticBinding.cs`, `DualWriteAssertions.cs` |
| **T2.2** | Codegen facts, synthesis, analyzers | 15 | 351 | `CodeGenInfoComputer.cs`, `SynthesisAnalyzer.cs`, `ConstEligibility.cs`, `ExecutionOrderAnalyzer.cs` |
| **T2.3** | Type inference | 13 | 318 | `TypeInferenceService.cs`, `GenericTypeInferenceService.cs`, `IntegerConstantEvaluator.cs` |
| **T2.4** | Types, symbols, scopes | 9 | 228 | `TypeUtils.cs`, `SemanticType.cs`, `SymbolTable.cs`, `TypeSubstitution.cs` |
| **T2.5** | Imports and modules | 10 | 338 | `ImportResolver*.cs`, `ModuleLoader.cs`, `ModuleResolver.cs` |
| **T2.6** | Makers of symbols | 11 | 396 | `ModuleLoader.cs`, `NameResolver*.cs`, `Symbol.cs` |
| **T2.7** | Registries and protocols | 16 | 441 | `Registry/`, `ProtocolMembership.cs`, `Discovery/` |
| **T2.8** | Type references | 18 | 432 | `TypeResolver.cs`, `GenericReferenceResolver.cs`, `GenericInstantiationWalker.cs` |
| **T2.9** | Name resolution | 12 | 280 | `NameResolver*.cs`, `InheritanceResolver.cs`, `FunctionBlockBindings.cs` |
| **T2.10** | C10 | 1 | 12 | `ConstEligibility.cs`, `TypeUtils.cs` |
| **T3** | R1, the ruled members | 1 | 82 | `SemanticInfo.cs`, `SemanticBinding.cs`, `TypeChecker.cs`, `FileCompilationPipeline.cs` |
| **T4** | K and K91, comments and a row | 2 | 41 | 36 product files, two test files |

The notes say which orders bind; keep the chain's. R1 stays behind all candidates, because the base changes there.

- **T8. The agent's line,** the lane's last commit, ruled 2026-12-31: line 136 of `.claude/agents/semantic-expert.md` names `WideningRank`, the order that H1 leaves, for the "Promotion priority system (0-100 scale)". **Acceptance:** `git show --numstat` prints that file alone, 1 and 1; `HEAD:src` is `HEAD~:src`; `build_tools/check_skill_refs.py` is OK. So it needs no gate, build or mutant of its own.

### Phase 3: assembly

**Acceptance:** the tip against the base shows R1's seven rows and nothing else, against R1 0/0/0, each with its red mutant; the `src` tree equals the trial's or each difference is named in the pull request; the predicates of D3, D5, D6 and D9; both regeneration checks clean; `/ci-gate` as `passed/failed/skipped @ sha (measured)`, one test fewer than at T1, with a control run at the base for a red; lines removed, measured.

- **T5. Regeneration checks** — `build_tools/regenerate_spy_stdlib.sh --check` and `build_tools/regenerate_spy_tests.sh --check` at the tip, `SHARPYC` set to its built `sharpyc`: without it they call bare `dotnet run`.
- **T6. Merge `origin/dev`.** If it brings product code, compare the merged tip with the merged base, that is `origin/dev` with T1, and repeat the search of "Moved" over what came; then `/ci-gate`.
- **T7. Reviews.**
  - A reader that wrote none of it reads the diff against the notes and D1 to D10, and "What cannot be seen" in the source.
  - **Plants on the final tree:** repeat `claude/sxd-ci-108` (64 patches, run 52908251058) with the lane's shas. Each row states its colour; another colour, a patch that does not apply or a red control makes the job red. The jobs `caught-*` build the tip with each of the ten losses: a named test must be red. The mirror's 38 facts are no patches; drop them again by the coverage file's table.
  - The independent review of the pull request, which gets the diff and not the plan, and the Codex review, both as `docs/process/README.md` says.
  - The pull request holds the per-commit table and each candidate dropped in flight with its reason.

## Testing Strategy

- **Where:** recordings, scans, plants and mutants on GitHub, on throwaway branches. Locally only a build and a filtered test, in a checkout that is not below the temporary folder: `ModulesOutsideTheTreeTests` is red there at the base too.

## Owner decisions

Ruled on pull request 3004:

- **2026-12-29, the request** ([text](https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8175099395)): D3 (a) to (f) of 2026-12-23 apply, anything beyond is a question; no behaviour fix, however small; allowlists only shrink, no expected value and no fixture changes except comments; comments in tests and fixtures that this slice makes stale may be corrected; a program on which the base never finishes is only listed.
- **2026-12-29, four questions, "Accept all four"** ([text](https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8175099684)): `ContinueAfterError` and six public queries go in one commit (R1); code that only tests use stays, in one issue (#3034); G17 may delete the fact `NestedTypeDecorators_Arms_MatchNestedTypeUniverse`, and no other test.
- **2026-12-30, the scans that see less, "Accept all four"** ([text](https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8227203448)): the fourteen of D4, with two new tests: `LoadModule_RecordsHowEveryNameIsWritten` and `TestAccessDecorator_OnANestedTypeOfEveryKind`.
- **2026-12-31, the line that H1 makes false, "correct it in the lane"** ([text](https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8240757517)): T8, that one line and no other file outside the slice.
- **2026-12-31, ten more scan cases and a rule for later ones, "yes and yes"** ([text](https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8245226416)): the ten and the rule of D4.

**Left as it is,** so that `src/` stays the measured one: a false comment in `ConstEligibility.cs` (notes), a cell for #2458.

## Issues to Close

- None. **Close criterion of the plan:** D1's predicate at the merged tip, `/ci-gate` with 0 failed, and the slice's line count measured.

## Class trackers this plan may post cells to

- #3005 to #3008, #3034; #2458 (stale texts), #2457 (a guard that does not see its class), #2876 and #2769 (stack), #2914 (order), #2114 (restored symbols), #1915, #2074, #2366, #2406, #2944. No implementer runs `gh issue create`.

## Revision log

- @ 6ce0b0536 — revised after the 1st pass (NEEDS REVISION, Dimension 4): D4 (the ten cases, the rule, the predicate) by the ruling of 2026-12-31; T7 (`claude/sxd-ci-108`); the gate's filter, seventeen classes for eleven.

## Verification Summary

**Result:** PASS WITH CORRECTIONS (pass 2 of 2). The finding of pass 1 (Dimension 4, D4) is settled by the rulings of 2026-12-31; what is new is wording, and corrected.
**Adequacy:** N/A
**Verified on:** 2026-12-31 @ 67b4267c6 (product at 4b5d8cd73 and be62c5a9e, tests at e8885c4ac; the lane tried on `dev` 6c95212de)
**Plan file:** `docs/process/plans/plan-bbe06b.md`

### Paraphrase
- **Changes:** 138 finished commits are cherry-picked in one line onto `dev`: 23 that widen a recorder of everything the compiler answers, then 115 that each give one repeated rule of `Semantic/` a single home, delete code that nothing reaches, or mend a comment. Each is recorded against the base and must be the same; only R1 differs, by the seven rows of the public members that the owner let go. A last commit mends one line of an agent's text. 24 source scans see less, and the owner knows each. · **Today:** the 103 files hold 37,256 lines with the same rule spelled in several places. · **Could not paraphrase:** none

### Corrections Made
- **"`dev` moves" (new):** only the tip had been merged. All 138 commits apply on 6c95212de without a conflict, each with an equal patch; the 15 that touch a file `dev` changed are named in the notes, "On `dev` @ 6c95212de".
- **D1 (new, Codex):** one program on which the base hangs and the tip answers, by B3. The ruling of 2026-12-29 lists such a program only. Notes, "Rings".
- **D8 (new, Codex):** E7 takes more, not less, for a key of a deeply nested type. Named with the other exceptions.
- **D8, G11 (new, after the stamp; Codex's review of the pull request, confirmed in the source):** "At the prompt" was too narrow. `FunctionBlockBindings.AddTarget` takes an array of one per starred target too, in a program that need not be refused. The notes' "only when a refusal asks" says now what asks.
- **T1's acceptance (new, Codex):** on a moved base "the test files equal" and "45,783 inputs" cannot be literal.
- **Notes and coverage file (new):** a commit that answers a hang keeps the comparison green, so the list is read; H1's integer arms and `TargetNames`' brackets are not dead (the behaviour is equal); the emitter's two spellings beside C9; the nine unopened test classes, H2, H8 and G7 in the table of what is no case.
- **Cut for the cap:** "Generated artifacts" of the pre-mortem (T5 says it), "New facts stand beside it" (D4's ruling names them), "K and K91 are compared with R1" (the gate says it), what the last ruling replaces (notes).

### Adequacy
- N/A: no bug input. The contract is D1, the harness is T1. No decision adds a behaviour, so none has a rung.

### Scope & convergence
- **Group:** one · **Alone:** no, required? no · **Gates:** 1
- **Generator:** not required: no defect matrix
- **Trackers named:** yes · **Fidelity rows:** none needed
- **Findings of pass 1:** D4's three pairs, T7's missing patches and the gate's filter are settled; none is re-opened. All of this pass are new, none needs an owner, none is deferred.

### Falsifiability
- **Recorder (D1, T1):** as pass 1 found: red mutants with 367 and 10 differing inputs; the hangs are not the subject; positive control yes; by-direction n/a.
- **D4, T7:** the job logs of run 52908251058: eight times `bad 0`, 32 rows at each end, the ten built losses red. Red at the base and green at the tip are the plan's cases and F11 and D17, no other. All 64 patches, and both red mutants, apply on the lane at 6c95212de. The codes of which a report was lost are nine, by script, and are those of the notes.
- **The lane at 6c95212de (measured):** end built, 0 warnings; the gate's scans with the seventeen classes 2,366/0/0, of which the seventeen 294/0/0; `ClrOverloadChoiceTests`, fixtures of generics and .NET and the library tests 958/0/0; `test_generate_stdlib_docs.py`, a Python reader of the registry, 320 at base and tip.
- **D6, D9 and the sizes:** hold by script: 90 files, 47 touched more than once, 29 outside (13, 4, 12), 13 test files +40 −67, 3,185 net, and the net of each of the 115 entries.
- **B3:** the call put back into the lane's tip: it hangs as the base does.
- **Source:** the 60 commits that pass 1 had not read, against their notes; K by script, equal without comments in 37 files. No difference for a program found but B3's.

### Warnings
- **On 6c95212de the plan's "Moved" case holds,** so fifteen commits need the second reader, and thirteen of them their mutants, before their gate counts.
- **Codex** (`gpt-6.2-sol`, read-only, @ 67b4267c6): 9 findings. 7 reproduced and corrected above (B3, E7, T1, the hangs, `TargetNames`, H1, C9). 2 dismissed: G7 (by reading, the same plant is silent at the base too) and the filter (it ends with the two exclusions, which Codex did not read).

### Missing Steps Added
- none

### Unchecked Claims
- **No recording on 6c95212de,** and no whole solution there: the lane's own gate does both.
- **Mutants, coverage, depth, memory, time:** read in the logs by pass 1, not run again. "Dead" stays a reading.
- **The mirror's 38 facts:** not dropped again.

## Implementation Checklist

Lane `claude/simplify-semantic`, cut from `origin/dev` @ ec726f3e3 on 2026-12-31. `src` differs from 4b5d8cd73 by pull request 3023, so "Moved" holds. T1 ends at 9f4ced597, R1 is 173876d76, K91 be0a408ab, T8 the commit behind it.

- [x] T1, T2.1 to T2.10, T3, T4: 138 commits picked, no conflict, 138 equal patch ids — lead
- [x] T8, the agent's line — lead
- [x] T1 gate: 90091/0/10 @ 9f4ced597 (measured, run 52921534722) — lead
- [x] Each of the 115 commits recorded and scanned, the tip too, `claude/sxd-ci-109`, `-110`: 0/0/0/7, R1 and the tip with the seven rows of R1 — lead
- [x] Each of the 115 commits built, `claude/sxd-ci-111`: no warning — lead
- [x] Frames and allocation `-112`, depth `-113`, depth by the CLI `-114`: none of 127 allocates more, no shape of 528 loses over 1 %, no shape of 35 loses beyond the 0.3 % step — lead
- [x] The mutants of the thirteen moved commits, 120, `claude/sxd-ci-115`: 105 seen, 14 missed as listed, F11.c seen by its unit test — lead
- [x] The fifteen moved commits, second read: no difference found — reader
- [x] T5, both regeneration checks clean at the tip — lead
- [x] T7: the diff read, no defect found — reader; the plants `-116`, all `bad 0`; the mirror's facts `-117`, 79 dropped, 21 silent at base and tip alike — lead
- [x] T6: `origin/dev` had not moved; 90090/0/10 @ b8b82d612 (measured, run 52929359741) — lead
- [x] Pull request 3044; independent review @ a37768093: merge, no finding; Codex @ ca119ff5d: 7 findings, 0 applied, 1 filed on #2876, 6 dismissed — lead

Differences from the plan, found on the lane:

- Mutant E5-1 does not apply since the repair of E5; its recorded successor `E5-countsSelf` ran in its place.
- The mirror's comparison sees `function.DeclarationLine` beside the five facts of D4.
- H2 costs a chain of over 1,200 distinct generic .NET delegates 34 bytes a level (1,262 levels to 1,213 in 1 MB). D10 does not name that frame. Left as it is, stated in the pull request, recorded on #2876.
- C7 costs a chain of consts 3 to 4 % of its levels under the default JIT settings (1,217 levels to 1,178 in 1 MB). D10 is measured with tiering off, where the chain gains 20 %. Left as it is, recorded on #2876.
- The tip gate was red once on the flake of #2458; that job was run again once.

## Implementation Verification Record

**Plan:** `docs/process/plans/plan-bbe06b.md` (stamp: PASS WITH CORRECTIONS; Adequacy: N/A)
**Tier:** full: Agents 1–4 (contract §12)
**Auditors:** completeness; regression; class cure in three readers and one for the guards; sibling cells in two (build routes, single files); a skeptic over their findings: all completed. Codex gpt-6.2-sol @ 0d4470769: 8 findings, 8 dismissed (its first run was stopped by the provider's filter and gave no report).
**Branch:** `claude/simplify-semantic` · **Pull request:** https://github.com/antonsynd/sharpy/pull/3044
**Scope:** `ec726f3e3..b9c3f2709` (base = parent of the first implementation commit; 142 commits to 0d4470769, then 3af701522, one comment, and 16445d66a and b9c3f2709, text of the plan; then this record). `$FINAL` for the product is 16445d66a.
**Verified on:** 2026-12-31

**Result: no difference in behaviour was found outside what the plan or the pull request names. One comment was wrong and is corrected. One cost was not known to the plan: C7 makes a chain of consts overflow the stack about 3 % earlier with the JIT settings that ship.**

### Completeness (Agent 1)

| Status | Count |
|---|---|
| DONE (evidence cited) | 33 of 34 checks |
| Was PARTIAL / MISSING | 0 |
| DIVERGED (acceptable) | 1: D10, by H2's frame; the lane had stated it |
| Unresolved | 0 |

- **D6** holds: no file added, one deleted. **R1:** the six members are gone. **T8:** `check_skill_refs.py` finds nothing broken.
- **Text corrected:** what H2 and C7 cost, the order of SPY0450, and where the messages of G11, E7 and B14 are superseded by the notes.
- **Issues to close:** none. The plan's own criterion holds: D1 at the tip, the gate, and the line count, +2,359 −5,544 in 90 files.

### Regressions (Agent 2)

- **Baseline @ HEAD:** 90090/0/10 @ b8b82d612 (measured, run 52929359741; `src/` equals 0d4470769)
- **Post-remediation @ FINAL:** 90090/0/10 @ 16445d66a (measured, run 53009476993)
- **Regressions (red @ HEAD, green @ BASE):** 0 · **Pre-existing reds:** 0 at either gate; the lane's first attempt was red on the flake of #2458
- **Expectation changes in range:** 0 `.expected`, 0 `.error`, 0 `.warning`, 0 `.skip`

### Attribution (control run)

- **Control @ BASE:** 90091/0/10 @ 9f4ced597 (measured, run 52921534722). The one test fewer is the fact that G17 deletes, as ruled.

### Class contract status (Agents 3 + 4)

- **Contract:** D1, identity. **Standing harness:** `EmittedCodeIdentityTests`, green @ 16445d66a; it compares only when `SHARPY_EMIT_IDENTITY_*` is set, and the lane's runs did that for the tip and each commit
- **Matrix rows probed / passed / failed:** 35 / 35 / 0, base build against tip build (matrix built by Agent 4)
  - 14 rows of build routes: 207 projects, 1,449 pairs of builds, 693 executables run, 34 edits of a fact, 3 REPL sessions, 16 projects in the language server, 42 pairs with a referenced library, 22 with a module outside the project
  - 21 rows of single files: 7,244 programs, a sample of about 17,000 generated
  - The only differences are in the order of SPY0450 and SPY0908, which the base itself does not keep (#2914)
- **Seam or arm:** 124 checks of a shared helper against the copies it replaced: equal. The candidates share existing rules; none adds one
- **Allowlist delta:** none · comparisons with a builtin name in `Semantic/`: 98 and 98
- **Refusals by direction:** 0 new diagnostics, 0 worked→rejected
- **Not covered:** the scripts of the route prober were not tested with a planted defect; the playground

### Stack depth with the shipped JIT settings

D10 measures with tiering off. The released CLI runs with it on, so the 35 CLI shapes were measured again that way: 34 lose nothing beyond one step of the search, 18 of them gain 10 % or more, and `decl/const-chain-reverse` loses 3.6 %. In 1 MB a chain of `const` strings fits 1,217 levels at the base and 1,178 at the tip (5,204 and 6,260 with tiering off). The cause is C7's helper: 80 bytes a level in tier-0 code, 48 won back beside it. Left as it is: 1,178 constants that each name the next is no program anyone writes, and an edit of C7 voids the record of the hundred commits after it. Table in the coverage file, recorded on #2876.

### Guards mutation-tested (Agent 3)

- **Red when broken, green when restored:** 54 of 54 rows, with 86 mutants of the product
- **Vacuous / inverted / inert:** 0
- **Positive control for the absence of a difference:** the recorder's comparison sees a mutant (2 inputs differ) and shows 0 on the unbroken tree
- **Accepted losses of the plan's scans:** red at the base and green at the tip as listed, for those tried; F10, G8, F12, C3 and some of the first fourteen were read, not run

### Architectural Review (Section B)

- **Critical:** 0 · **Warnings:** 0 · **Suggestions:** the text findings above

### Independent review of the fix round

@ 16445d66a: merge after fixes. The comment is true for all three writers of `NarrowedReadKind.Cast`, and the change under `src/` is a comment only. Four findings on the notes applied in b9c3f2709 (the cause of C7's cost was wrong, two omissions). One declined: two neighbouring comments that also say "isinstance narrowing" are older than the lane and stand on #2458.

### Generated artifacts

`regenerate_spy_stdlib.sh --check`, `regenerate_spy_tests.sh --check`, the build of the whole solution (0 warnings) and the whitespace check are clean @ 16445d66a. The stdlib docs and the oracle ledger were regenerated at 0d4470769 without a diff; only a comment changed in `src/` after it.

### Fixes Applied

| Commit | Description | Category |
|---|---|---|
| 3af701522 | the target of a narrowed read's cast may be the type of a walrus's value: comment, two lines for two | cleanup |
| 16445d66a, b9c3f2709 | notes, coverage file and checklist corrected | cleanup |

### Issues Created

The auditors met 61 defects that base and tip share; 59 are real, each reproduced on both builds or read in both trees where it is no program.

| | Count |
|---|---|
| Cell already on its tracker | 36 |
| Posted, in 17 comments | 22: #2114, #2175, #2212, #2406, #2443, #2458 (4), #2594, #2595, #2698, #2752, #2769, #2812, #2914 (3), #2943, #2972, #3009, #3034 |
| New issue | 1: #3045, the prompt compiles against six framework assemblies (4 cells, `lane:ice`, `reach:program`) |

- **Ledger:** 23 cells recorded, 1 issue filed, 17 tracker comments, 0 deviation rows.
- **Round ratio:** filed 1 / closed 0. Open per lane after the round: silent-wrong 131, ice 147, false-refusal 123, missing-refusal 23, runtime-throw 19, message 12, tooling 60.

### Unresolved Items

None that the plan promises. Named and left: the stack cost of C7 and of H2 (#2876).

### Files Changed

`git diff --stat ec726f3e3..b9c3f2709`: 524 files changed, 12332 insertions(+), 5656 deletions(-); `src/Sharpy.Compiler` 90 files, +2359 −5544.
