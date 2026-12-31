<!-- Verified by /verify-plan on 2026-12-31 @ 6ce0b0536 -->
<!-- Verification result: NEEDS REVISION -->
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
- **Both sides lose the same.** One maker now serves the loader and the declaring file, so a scan that compares the two sees less (D4). New facts stand beside it.
- **`dev` moves under the lane.** Two open pull requests, 3023 and 3038, edit files of this slice. The rule for it is under Implementation.
- **Blast radius:** every program; the CLI, the language server, the REPL, the standard library, the incremental cache.
- **Generated artifacts:** none may move (T5).

## Design Decisions

No decision adds a behaviour, so none has a layer-ladder rung. D1 to D10 are those of `docs/process/plans/plan-273798.md` and, through it, of `docs/process/plans/plan-961087.md`, `docs/process/plans/plan-607bbb.md` and `docs/process/plans/plan-fc5ee1.md`. Below is what differs; where nothing is said, their text binds, read with the 103 files.

**Where this slice differs from slice 3:**

- One linear lane, not groups side by side: 47 of the 90 product files are touched by more than one commit.
- Public members go, by a ruling. R1 is therefore the one commit with a difference, and the base of those behind it.

**D1 to D10**

- **D1. The contract is identity,** the public surface of `CodeGen/`, `Lowering/` and `Semantic/` included. Predicate: T1's comparison prints `differing=0 missing=0 problems=0 unanswered=7` over the full input set, both sides recorded at one checkout path, with one temporary folder.
  - **R1 alone differs:** `differing=0 missing=0 problems=7`, and the list holds only seven rows `public surface: lost`: `OverridesClrBaseMember`, `GetForwardingConstructors`, `GetSelfInterfaceBridges`, `GetSynthesizedInterfaces` of `SemanticBinding`; `IdentifierSymbolCount` with its getter and `GetBracketAttributeResolvedNamespace` of `SemanticInfo`. The seventh member of the ruling, `ContinueAfterError`, belongs to the internal `TypeChecker` and has no row.
  - K and K91 are compared with R1.
  - A program on which the base never finishes is listed, not compared: seven ring shapes. The comparison stays green if the tip answers one, so its list is read: the same seven.
- **D2. One candidate, one commit, in the notes' order.** A difference is never explained away: the candidate is narrowed or dropped. Predicate: the body names the candidate, its order and facts, allocations, frames and each census edit with its letter.
- **D3. Census edits (a) to (f)**, by the owner's word of 2026-12-29. Used: (a), (b), (c), (d), (f), in 13 test files, +40 −67; no count rises. Outside the letters are only the fact that G17 deletes (ruled) and K's comment in one test. The weakest reading is K91 under (c): its method was gone before. Predicate: the notes' path command prints only the files that the notes list, T8's among them.
- **D4. What a shared helper may do:** as in slice 2. Red at the base, and silent or seeing less in the trial (planted on trial 1, run 52634921865, and locally): the look-up census with B6, C2, C7, F13a, G6; the binder roster with E1, G10; `DiagnosticCodeEmissionSiteTests` with D2; `DeclarationKindDispatchTotalityTests` with G17; `SymbolFactMirrorConformanceTests` with E2, X2, X4, D15, D16, which sees 5 of 38 lost facts. These fourteen pairs are accepted by the owner, and no other may fall silent. **Three more do** (planted: red @ e8885c4ac, green @ be62c5a9e): the census with F10 and G8, the roster with G14. One look-up or binder now serves two uses, so a lost use is no lost site. They are not accepted: see "Owner decisions". Seven lost calls, and G14's, are seen by the recorder alone. Predicate: T7 repeats the plants, with three for these, and finds the accepted pairs and no other.
- **D5. Text, code and position that differ stay with the caller;** the code is passed by name. Predicate: no call of the node overload of `AddError` in the lane passes the code by position.
- **D6. No new product file.** Predicate: `git diff --diff-filter=A` over `src/Sharpy.Compiler/` is empty; the one deleted file is `src/Sharpy.Compiler/Diagnostics/SemanticAnalysisException.cs` (R1). Edited outside the 103: 13 `TypeChecker*.cs`, 4 of `Semantic/Validation/`, 12 elsewhere.
- **D7. Dead means dead.** 24 commits make such a claim. The notes answer each, under **Dead (D7)**, for a cold build, a symbol from the cache (unchanged or edited), a module outside the project, a circular base, a referenced assembly and the other hosts; where a private member has lost its last caller, one answer serves all routes.
- **D8. No new allocation per expression.** Of 127 constructs none takes 24 bytes more at the tip (run 52851685413), and the semantic phases take 0.06 % less over 4,110 fixtures. Named exceptions, sizes of trial 1:
  - per compilation: G1 (192 bytes), G10 (16 to 96), and H7 and H6 where the registry is loaded;
  - per .NET type: H7 (88), H6 (a view), H10 (at most 792 for a fixture);
  - per declared or imported type: F15 (128, with two interfaces), F7 (64, with a synthesized generic one); read, not measured: C9, D9, D12;
  - per name that is not found: E12. Only in a refused program: B15, D1. At the prompt: G11.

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

**Not practical, and so not done:** a red mutant for A7 (its one mutant changes nothing), R1 (deletes only) and K (comments); depth at each commit on the final chain; the coverage again.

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

**The gate of a commit,** in both cases: every one of the 115 is recorded and scanned once on the lane. 95 have a record of their own only on the product of 6cfe47c62, and the gate's filter lacks eleven scan classes. The workflow is the one file of `claude/sxd-ci-100`; reuse it on throwaway branches from `claude/sxd-ci-108` on. Change the shas, and add to its filter the eleven classes that the notes name under "What the filter lacks". K and K91 go in a run of their own with R1 as base (`claude/sxd-ci-101`). Keep these branches, and `-72` and `-102` to `-107`, until the lane has landed.

**Every recording run holds one red mutant,** as the trial's did. Red is `differing` above 0: the workflow's own test also passes a lost input (`missing=1`), so mend it. Not seen means the run proves nothing. Use F8 with its first supertype lost (a67ba7ef0) and, for the run on R1, H15 with `<<` lost (64a6a91c6), rebuilt if the base moved.

**A commit repaired in flight** is recorded again with every later one, and its mutants run again.

### Phase 1: the recorder

**Goal:** the harness lands before any candidate.

**Acceptance:** the test files equal those of e8885c4ac; A/A 0/0/0 over 45,783 inputs, `unanswered=7`, the seven of the notes; `/ci-gate` on the pushed tip.

- **T1. The recorder** — `src/Sharpy.Compiler.Tests/`, one file of `src/Sharpy.Lsp.Tests/`: 23 commits.
  - **Mutations of the harness:** in the bodies of fifteen commits, red, then green without them; the notes' table of the 23 says what each adds. The other eight add or mend inputs and state no mutant of their own.
  - **Mutations of the candidates:** the coverage file's tables. They count while the `src` trees are the trial's.
  - `super` leaves the list `Hangs`; this base answers it.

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
  - **Plants on the final tree** (`claude/sxd-ci-72`, 44 patches): on e8885c4ac and be62c5a9e all apply but one, the tip's plant for C9; fit it by hand. A `NOAPPLY` line is a failure. The mirror's 38 facts are no patches; drop them again by the coverage file's table.
  - The independent review of the pull request, which gets the diff and not the plan, and the Codex review, both as `docs/process/README.md` says.
  - The pull request holds the per-commit table and each candidate dropped in flight with its reason.

## Testing Strategy

- **Where:** recordings, scans, plants and mutants on GitHub, on throwaway branches. Locally only a build and a filtered test, in a checkout that is not below the temporary folder: `ModulesOutsideTheTreeTests` is red there at the base too.
- `ScopeMeaningDifferentialTests` and `InitializerDependencyDifferentialTests` are not in a commit's scans; the whole solution runs them at T1 and at the tip.

## Owner decisions

**Open, and before the lane starts: may the census see less for F10 and G8, and the roster for G14** (44 lines)? The ruling of 2026-12-30 names seven pairs of these two scans, not these. (a) Accept them for its reason: a lost use is red elsewhere, F10 and G8 in fixtures, G14 in three inputs of the recorder. (b) Drop the three; the tree is then not the trial's. Recommended: (a).

Ruled on pull request 3004:

- **2026-12-29, the request** ([text](https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8175099395)): D3 (a) to (f) of 2026-12-23 apply, anything beyond is a question; no behaviour fix, however small; allowlists only shrink, no expected value and no fixture changes except comments; comments in tests and fixtures that this slice makes stale may be corrected; a program on which the base never finishes is only listed.
- **2026-12-29, four questions, "Accept all four"** ([text](https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8175099684)): `ContinueAfterError` and six public queries go in one commit (R1); code that only tests use stays, in one issue (#3034); G17 may delete the fact `NestedTypeDecorators_Arms_MatchNestedTypeUniverse`, and no other test.
- **2026-12-30, the scans that see less, "Accept all four"** ([text](https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8227203448)): the pairs of D4, with two new tests: `LoadModule_RecordsHowEveryNameIsWritten` and `TestAccessDecorator_OnANestedTypeOfEveryKind`. No other scan may go silent.

- **2026-12-31, the line that H1 makes false, "correct it in the lane"** ([text](https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8240757517)): T8, that one line and no other file outside the slice.

**Left as it is,** so that `src/` stays the measured one: a false comment in `ConstEligibility.cs` (notes), a cell for #2458.

## Issues to Close

- None. **Close criterion of the plan:** D1's predicate at the merged tip, `/ci-gate` with 0 failed, and the slice's line count measured.

## Class trackers this plan may post cells to

- #3005 to #3008, #3034; #2458 (stale texts), #2457 (a guard that does not see its class), #2876 and #2769 (stack), #2914 (order), #2114 (restored symbols), #1915, #2074, #2406. No implementer runs `gh issue create`.

## Verification Summary

**Result:** NEEDS REVISION, Dimension 4: D4 against the ruling of 2026-12-30. One answer of the owner closes it; every other finding is corrected below.
**Adequacy:** N/A
**Verified on:** 2026-12-31 @ 6ce0b0536 (product at 4b5d8cd73 and be62c5a9e, tests at e8885c4ac)
**Plan file:** `docs/process/plans/plan-bbe06b.md`

### Paraphrase
- **Changes:** 23 commits first widen the recorder that compares two compilers. Then 115 small commits, already written, are cherry-picked in one line over the 103 files of `Semantic/` that slices 2 and 3 left: each folds copied rules into one helper or deletes dead code, and each must record the same as the base. One of them removes seven public members, by a ruling. 3,185 product lines go, and nothing a user or a tool sees may move. · **Today:** the 103 files spell many rules several times and hold branches that no input reaches. · **Could not paraphrase:** none

### Corrections Made
- **D4:** "finds these pairs and no other" → three more pairs fall silent, F10 and G8 in the look-up census and G14 in the binder roster; the notes had them as "read only". The question is in "Owner decisions", which said "Nothing blocks the lane". The notes and the coverage file carry the plants.
- **The gate's filter:** nine missing classes → eleven, with `TypeResolverModifierTailScanTests` and `TypeNameMessageSourceScanTests`. The notes' "55 patterns" → 56, 54 of them different.
- **D1:** its predicate asks `unanswered=7` too. The comparison stays green when the tip answers an input on which the base hangs.
- **The red mutant:** "not seen" was undefined, and the workflow takes `missing=1` for a red one → red is `differing` above 0. "Eleven gate runs" → no number; with `claude/sxd-ci-48` there are twelve.
- **T8, new,** by the owner's ruling of 2026-12-31 on `.claude/agents/semantic-expert.md`. With it: 139 commits, 138 of them compared with the trial; `src` tree for tree; Phase 2's acceptance; D3's path command, in the notes, lists the file. "Left as it is" no longer names it.
- **Notes, G11:** four readers of a target's parts stay behind and are named now, one of them in this slice (`AsyncGuardedUseAnalyzer.cs`, `IsElementOf`).
- **Coverage file, D10:** a refused program counts as answered in the CLI search; 37 of the 528 shapes are refused or without an answer.
- **Cut for the cap,** each held elsewhere: two pre-mortem lines, the shas of T1 and the frame sizes of D10 (notes and coverage file), and five short repeats.

### Adequacy
- N/A: no bug input. The contract is D1, the harness is T1. No decision adds a behaviour, so none has a rung.

### Scope & convergence
- **Group:** one · **Alone:** no, required? no · **Gates:** 1
- **Generator:** not required: no defect matrix
- **Trackers named:** yes · **Fidelity rows:** none needed

### Falsifiability
- **Recorder (D1, T1):** mutation named and seen in the job logs: 367 and 10 inputs differ (runs 52851649099, 52851658020); A/A 0/0/0; exemption (inputs that hang) not the subject; positive control yes; by-direction n/a.
- **Scans (D4, T7):** 43 of the 44 patches apply with `git apply --check`, as T7 says. Three plants of this pass, one lost use each: F10 and G8, the census red at e8885c4ac and green at be62c5a9e; G14, three facts of the roster red and 83 of 83 green. A lost use at the tip: F10, 7 tests red and G8, 61, in runs that were stopped once red; G14, no test of `NameResolverTests`, the recorder in 3 inputs (coverage file).
- **The eleven classes:** 207 of 207 @ be62c5a9e (measured).
- **Lane equals trial:** both cherry-picks from 4b5d8cd73 without a conflict, 138 of 138 `src` trees equal, the end is the tree of be62c5a9e. T8 tried on top: the file alone, 1 and 1, `src` equal, `check_skill_refs.py` OK, and D3's command prints it.
- **D3, D5, D6, D9:** the predicates hold on the trial, by script.
- **Own programs, base against tip:** 14,328 compiled in one process (blocks of the documentation, strings of the tests, mutated programs, 2,600 projects of several files), all diagnostics, all C# and the sizes of the fact stores compared: 5 differ in the order of SPY0450 and 4 circular or crashing projects in what varies at the base against itself (60 repeats). Positive control: the F8 mutant is red in 3. 80 incremental project builds (cold, warm, two edits): 0 differ.
- **Source:** 56 of the 115 commits read against their diffs, every letter: no difference for a program found.

### Warnings
- **T7 needs six more patches,** base and tip for F10, G8 and G14; `claude/sxd-ci-72` has none.
- **D8, D10, time:** the logs agree with the plan (runs 52851685413, 52851678705, 52851692334, 52851698779). The one loss that run 52851678705 prints is the leaf that the coverage file explains.
- **Codex** (`gpt-6.2-sol`, read-only, @ 6ce0b0536): 17 findings. 5 reproduced and corrected above: D4's pairs, the red control, the hangs, the CLI search, G11's copies. 12 hold by reading but need a null, a hand-made tree or a logger that asks the symbol table from inside; no program, tool or host of the repository does that, so they are outside D1's record and nothing was changed for them. It found no program whose output changes.

### Missing Steps Added
- T8; the test for a red mutant; the reading of the list of hangs.

### Unchecked Claims
- **The other 59 commits:** their gate results and the per-commit table were read, not their diffs.
- **Mutants, coverage, frames:** totals and samples read in the logs, not run again. **"Dead" by proof:** 24 answers read, none refuted; it stays a reading.
- **The language server and the prompt:** only through the recorder.
