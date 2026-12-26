<!-- Verified by /verify-plan on 2026-12-25 @ 76f6516d7 -->
<!-- Verification result: PASS WITH CORRECTIONS -->
<!-- Adequacy: N/A -->
<!-- Scope: ONE-GROUP · Generator: not-required -->

# SLV — Lowering and Validation simplification: one rule spelled once, and the recorder for the rest of `Semantic/`

## Context

Slice 1 of 4 of the pass that did `CodeGen/` in plan-fc5ee1 (#2960): the same code with each rule spelled once and dead code gone. For every input, nothing a user or a tool can observe changes. Semantic analysis also produces results that never reach the C#, so the recorder is extended first; slices 2 to 4 reuse it.

## Current State

Measured @ 025d763b8:

- **Size:** `src/Sharpy.Compiler/Lowering/` 12 files, 2,472 lines; `src/Sharpy.Compiler/Semantic/Validation/` 55 files, 14,760 lines.
- **Work list:** `docs/process/plans/notes-plan-607bbb-candidates.md`: 67 candidates in 80 commits, 2,323 product lines net, each built and pushed on scratch branches and compared with the base. The joined tree is `claude/slv-l` (0d9107156). 9 more were dropped, and the larger forms of two.
- **Recorder:** `claude/slv-recorder` (c9a810ac2), 11 commits, tests only, +7,551 −67 lines: 40,936 inputs, about 14 minutes on a CI runner. 29 mutants, all seen; the recorder of plan-fc5ee1 would have seen 7. A/A of the base: 0.
- **Gates and coverage:** `docs/process/plans/coverage-plan-607bbb.md`, one row per commit. Of the replaced ranges the record runs 2,077, 20 in part, 51 not at all; the last two kinds have an account each.
- **Whole solution:** 89,719 passed, 0 failed, 10 skipped @ 0d9107156 (run 51694418855). The recorder's branch has had no whole-solution run.

## Scope

- **Group:** SLV — Simplify Lowering and Validation (no charter row; chores riding along: none)
- **Tier:** full (c: the seam is `Semantic/` and `Lowering/`) — the owner's flag `--full`; the letter is derived (contract §12)
- **Alone:** no — nothing printed or emitted changes (D1)
- **Gates:** 1
- **Generator:** not required by §11 (no Defect Class matrix); T1 finds its axes by reflection
- **Filing:** cells outside the contract go to the findings ledger; the lead files by class (contract §10)
- **Override (scope):** none. Slices 2 to 4 are plans of their own; what was seen for them is in the notes file

## Defect Class

Defect Class: N/A — no bug input. The pass is a behaviour-preserving refactor; its contract is D1 and its harness is T1.

## Adversarial Review (pre-mortem)

- **Look alike, are not alike:** two checks differ in code, text, position, or in which reports first. The notes' **Differs** lines name each; two skeptics per candidate looked for the input.
- **One report moved changes others:** the kept list drops duplicates and stops at a limit. The legs `limits` and `crowded` and the "as reported" channel exist for that. Two checks swapped were missed by the first recorder.
- **A guard goes blind:** a construct moves into a helper that a scan does not follow. The notes' scan table shows each scan's set in both trees and a planted new caller; for three helpers no scan sees a new caller, and none saw one before.
- **Deeper recursion:** a helper on a recursive path costs a frame per level; no output shows it (D10).
- **Release only:** the recorder is a Debug build (#2916).
- **Blast radius:** the test projects of the compiler, the standard library, the CLI and the language server; the incremental cache.
- **Generated artifacts:** none may move (T5).

## Design Decisions

No decision adds a behaviour, so none has a layer-ladder rung. D1 to D9 are those of `docs/process/plans/plan-fc5ee1.md`, read with `Lowering/` and `Semantic/Validation/` for `CodeGen/`. Below is what differs here; where nothing is said, its text binds.

- **D1. The contract is identity, and it is wider here.** The same before and after, for every input: the emitted C#; every diagnostic with code, text, position, span and producer, in order, **as reported and as kept**, also for refused programs and under an error limit; every fact in `SemanticInfo`, `SemanticBinding` and `CodeGenInfo`, every symbol, and the lowered IR; the debug log; the language server's answers; a warm and an edited incremental build; the public surface of the namespaces `CodeGen`, `Lowering` and `Semantic`. Predicate: T1's comparison of base and tip prints `differing=0 missing=0 problems=0` over the full input set.
- **D2. One candidate, one commit, in the notes' form.** B10.1 and B10.2 are one commit per group. A commit is green when (1) its recorder job is 0/0/0 over the full set, (2) the scans in that job pass, and (3) each replaced statement that nothing runs has an account in the coverage file. **A difference is never explained away:** the candidate is narrowed to the sites that agree, or dropped, and the difference goes to the ledger. Predicate: the commit body names the candidate, its gate run, each census edit with its letter, each D8 exception, and each unreached statement with file, line and account. The trial bodies lack some of these: the implementer adds them.
- **D3. Census edits (a) to (f)** apply as ruled on 2026-12-23. The notes file lists every edit with its letter. Two needed the owner's word, given on 2026-12-24 (https://github.com/antonsynd/sharpy/pull/2935#issuecomment-8049990499): B4.1 merges two reader rows of `ScopeMeaningDifferentialTests.Axes.cs` and keeps both hosts; B3.9 may delete one fact of `DeclarationKindDispatchTotalityTests`, and needs less: the fact is re-pointed at the surviving switch. No other test is deleted or re-pointed. Predicate: the notes' path command prints only the files it lists.
- **D4. What a shared helper may do.** It takes AST nodes, symbols, types and finished strings. It reports a diagnostic only where every copy it replaces did, at the same point in the order. Predicate: the commit body answers the notes' **Differs** line.
- **D5. Text, code and position that differ stay with the caller.** No helper picks between two messages or two positions by itself. The overloads of W0 take line, column and span from one node, so only calls that took all three from one expression use them. The code is passed **by name** (`code:`): `ClrMemberFidelityMatrixTests` counts that text. Predicate: in the lane's diff no call of a node overload passes the code by position.
- **D6. No new helper file.** Each helper lives in the file the notes name. `Node.FindDescendants` is in `src/Sharpy.Compiler/Parser/Ast/Node.cs` and not in `AstHelper.cs`, because `EllipsisStubAuthorityConformanceTests` exempts the latter by file name and would not look into the helper. Predicate: `git diff --diff-filter=A` over `src/Sharpy.Compiler/` is empty.
- **D7. Dead means dead:** as in plan-fc5ee1. A member that only tests use stays.
- **D8. No new allocation on a per-node path.** Named exceptions, each small and none per expression: B3.4 (a set per class or struct body), B2.2 (the decorator array boxed per method or event), B4.1 (iterators, per attribute), B4.4 (a one-element array for a starred or parenthesised target), B7.2 (a delegate per finite `match` with an unguarded total arm), B8.6 (an enumerator, only when SPY0470 is reported), B9.2 (iterators, only for an interface or delegate with a variant type parameter), B3.9 (a record per type declaration), B4.2 (iterators per dataclass or struct), B5.5 (an iterator per ancestor walk), B6.2 (three arrays and a closure per `__exit__`), B1.5 (a builder per `for` over an eligible list, only with `opt_stack_collections`). A commit that needs another one is dropped.
- **D9. No decision moves, and no fact.** The merge clause applies to reads. No candidate moves, adds or removes a write to `SemanticInfo`, `SemanticBinding`, `CodeGenInfo` or the symbol table, nor a scope change, a narrowing or a speculative check. Predicate: no changed line of the lane calls a writer of the three stores.
- **D10. No earlier stack overflow (new).** A commit that adds a frame per nesting level of user code lands only if, for the nesting it affects, base and tip accept the same depth, or another phase overflows first in both. B1.5, B6.3, B8.3 and B8.4 pass by measurement (notes). B4.3 was dropped: 10,000 operands became 8,000 (class #2876).

## Implementation

Lane `claude/simplify-lowering`, cut from `origin/dev`. T1 lands first, then T2; T3's nine groups run in parallel, each on a branch cut from T2 and merged into the lane; then T4 and T5. The groups share no product file. Agents working at once each use a worktree of their own.

**The trial commits are the implementation.** Each can be cherry-picked in the notes' order. What is left to check: that the resulting `src/Sharpy.Compiler/` equals the trial commit's (`git diff --quiet <trial> <commit> -- src/Sharpy.Compiler`), for then the trial's recorder gate holds; that `src/Sharpy.Compiler.Tests` outside `CodeGen/` equals the trial's too, for then its scans hold; and D2's commit body. A commit whose tree differs is recorded, or scanned, again. **Both JOIN commits are recorded again:** their trials lack B3.9, and T4 rewords a comment. B4.1 and B4.4 each also run `ScopeMeaningDifferentialTests` and `InitializerDependencyDifferentialTests`, which the trial's scan filter leaves out. A merge of groups has no gate of its own; Phase 3 gates the tree they make.

**If `dev` has moved:** compare `025d763b8` with the new merge base over `src/` and `docs/design/lowering-ir.md`. Nothing changed: go on. Otherwise the new merge base is the base of every comparison: run its A/A, re-read each candidate whose files changed against the notes' **Sites**, **Differs** and **Trap**, take census numbers from the new tree and never from the trial, and record every commit again.

### Phase 1: the recorder

**Goal:** the harness lands before any candidate.

**Acceptance:** the test files equal those of `claude/slv-recorder`; A/A 0/0/0; every mutant of the notes' table red, the unchanged compiler green; `/ci-gate` on the pushed tip.

- **T1. The recorder** — `src/Sharpy.Compiler.Tests/CodeGen/EmittedCodeIdentityTests.cs` with its partial files, helper classes and two probe directories. Cherry-pick the 11 commits. Its rules, its channels, what is unstable at the base (#2914, #2752) and what it cannot see are in the notes' section "The recorder (T1)"; they bind.
  - **Mutations:** the notes' table, by channel. They ran on `claude/slv-ci-38`, `-48`, `-49` and `-55`. Since `-38` the recorder has gained inputs and no longer runs a lowering pass on that pass's own output, so its four IR mutants run again on the landed files; the other runs count while the test files equal `claude/slv-recorder`. The two mutants that ran locally run once on GitHub. A channel changed in flight needs its mutant again.
  - Totality: a store field the reader cannot read and a server request without a question fail a test, so a new store cannot be missed.

### Phase 2: the candidates

**Goal:** 67 candidates, 2,323 lines net.

**Acceptance:** D2 for every commit; build with 0 warnings; allowlists only shrink; every recording run holds one mutant, and it is red.

- **T2. W0** (`44380d56d`) — `ISemanticValidator.cs`, `ValidatingAstWalker.cs`: the overloads that take a node. Every group builds on it.
- **T3.1 LOW** (9 commits, net 307) — `src/Sharpy.Compiler/Lowering/`, `src/Sharpy.Compiler/Project/ProjectCompiler.CodeGen.cs`: children held once, one result walk, dead IR.
- **T3.2 DECO** (9, 349) — `DecoratorValidator*.cs`: one scan of a function's decorators, guards that repeat.
- **T3.3 MEMB** (10, 246) — `EventValidator.cs`, `PropertyValidator.cs`, `FinalFieldValidator.cs`, `FrozenDataclassValidator.cs`, `NestedTypeIndex.cs`: accessor signatures, field stores.
- **T3.4 CONST** (8, 111) — `ConstantPositionValidator.cs`, `ConstantDefaultClassifier.cs`, `InitializerCycleValidator.cs`, `WalrusPositionValidator.cs`: slots, store targets.
- **T3.5 SIGA** (7, 250) — `OperatorValidator.cs`, `ProtocolValidator.cs`, `EqualityContractValidator.cs`, two tables made `internal` in `Semantic/`: one operator table, one missing-dunder report.
- **T3.6 SIGB** (10, 341) — `SignatureValidator.cs`, `DunderSignatureValidator.cs`, `AccessValidator.cs`, `InterfaceImplementationValidator.cs`, `SemanticContext.cs`: arity, signatures, the traversal context goes.
- **T3.7 FLOW** (6, 263) — `ControlFlowValidator.cs`, `ExhaustivenessValidator.cs`, `GeneratorValidator.cs`, `MatchArmOrderValidator.cs`, `ExceptHandlerOrderValidator.cs`: one descendant walk, one exhaustiveness rule.
- **T3.8 NAME** (9, 270) — `NamingConventionValidator.cs`, `UnusedVariableValidator.cs`, `UnusedImportValidator.cs`, `TransitionWarningValidator.cs`, `BuiltinNameShadowingValidator.cs`, `SuppressionCollector.cs`: name checks and body walks.
- **T3.9 TYPE** (9, 163) — `VarianceValidator.cs`, `ModuleLevelValidator.cs`, `DeclarationPositionValidator.cs`, `SourceGeneratorValidator.cs`, `EnumRulesValidator.cs`: positions and refusals.
- `DispatchSiteInventoryTests.cs` is the one file two groups edit (T3.3, T3.4; different rows).
- **T4. JOIN** (2, 32), after T3 is merged — B2.5 and B7.1b need two groups each. In B2.5, reword the comment at `UnusedImportValidator.cs:73` as the notes say: a comment only.

### Phase 3: assembly

**Acceptance:** the lane's tip against the base 0/0/0, and one mutant red in the same run; the product tree equals `claude/slv-l`'s but for the comment of T4, or each difference is named in the pull request; both regeneration checks clean; D3's and D6's commands; `/ci-gate` as `passed/failed/skipped @ sha (measured)`, with a control run at the base for a red; lines removed, measured.

- **T5. Regeneration checks** — `build_tools/regenerate_spy_stdlib.sh --check` and `build_tools/regenerate_spy_tests.sh --check`, after T3 and at the tip.
- **T6. Merge `origin/dev`**, compare with the merged base, gate.
- **T7. Independent review**, by a reader that wrote none of it, of the diff against the notes and D1 to D10, with the scan table repeated on the final tree; and the Codex review as `docs/process/README.md` says. The pull request holds the per-commit table and each candidate dropped in flight with its reason.

## Testing Strategy

- No fixture is added or changed, and no expected value. The recorder's wrong programs and probes are test data of T1, outside the fixture directories.
- **Where:** recordings and scans on GitHub, one job per commit on a throwaway branch `claude/slv-ci-<n>`; the notes give the workflow and the join with `git merge-tree`. Locally only a build and a filtered test.
- **Not shown by any run:** the notes' list "What it cannot see". For those, reading is the evidence, and T7 repeats it: Release-only paths, the order of two reports that no input draws together, unreached statements, stack depth, allocation.
- **Blast radius:** the whole solution, at T1 and at the tip.

## Owner decisions

None blocks the plan: each default is what the trial tree does.

- **Q1. B1.9, the unread `symbolTable` parameter of `LoweringPass.Lower`** (about 6 lines). It needs two edits in the test helper `src/Sharpy.Compiler.Tests/CodeGen/EmitterTestPipeline.cs`, beyond D3. Options: no; yes. Recommended and default: **no**.
- **Q2. The larger B3.2** (about 21 lines): two switches with one arm become `OfType<EventDef>()`. Two facts of `MemberKindValidatorTotalityTests` would then have no switch to read, so only deleting them would do. Recommended and default: **no**.
- **Q3. The larger B3.5** (about 27 lines): one enumerator for events and properties. Two facts would become one, re-pointed as in B3.9; not tried. Options: no; a candidate for a later slice. Recommended and default: **no**.
- **Q4. B8.4 lets `Semantic/Validation/SuppressionCollector.cs` call `LoweringPass.DecoratorsOf`**, the first reference from `Semantic/` to `Lowering/`. It works and no test forbids it, but it points against the pipeline order. Options: (a) accept it; (b) move the method to `src/Sharpy.Compiler/Parser/Ast/StatementExtensions.cs` now, which re-keys one roster row for one and the file constant of `DecoratorCoverageTests`, beyond D3; (c) drop B8.4 (49 lines). Recommended and default: **(a)**, and move the method in slice 4 together with its twin in `src/Sharpy.Compiler/Pretty/UnparseVisitor.cs:177`: two rows then become one, which D3 (d) allows.

## Issues to Close

- None. The pass closes no issue. **Close criterion of the plan:** D1's predicate at the merged tip, `/ci-gate` with 0 failed, and the slice's line count measured.

## Class trackers this plan may post cells to

- #2443 (a consumer works out a fact that another stage recorded), #2457 (a guard that does not see its class), #2914 (order), #2876 (stack depth). The defects found while planning are filed. For any other class the lead finds the tracker. No implementer runs `gh issue create`.

## Verification Summary

**Result:** PASS WITH CORRECTIONS
**Adequacy:** N/A
**Verified on:** 2026-12-25 @ 76f6516d7 (product claims against 025d763b8 and the trial tree 0d9107156)
**Plan file:** `docs/process/plans/plan-607bbb.md`

### Paraphrase
- **Changes:** first a test harness that records everything a compilation finds out, not only its C#: diagnostics as reported and as kept, facts, symbols, IR, log, language-server answers, warm builds, public surface. Then 80 small commits in nine groups over disjoint files remove 2,323 lines of copied or dead code in `Lowering/` and `Semantic/Validation/`; each must record the same as the base. The commits exist already; the implementer cherry-picks them and carries over the trial's gate where the tree is equal. · **Today:** one rule is spelled in several validators and lowering arms, and the recorder of plan-fc5ee1 sees the C# and the diagnostics only. · **Could not paraphrase:** none

### Corrections Made
- **Pending rows:** B3.9, the r84 cells and the joined tree were `pending` → 0/0/0 (ci-53, ci-54, ci-55); the whole solution was cited at an earlier join → 89,719 passed, 0 failed, 10 skipped @ 0d9107156 (run 51694418855). Every row was filled from an annotation read here.
- **Carry-over (Implementation):** only the product tree had to equal the trial's → the test tree outside `CodeGen/` too, because D2's scans read it. Both JOIN commits are recorded again: their trials lack B3.9, so equality cannot hold.
- **Scans per commit:** nothing said that the trial's filter leaves out `ScopeMeaningDifferentialTests` and `InitializerDependencyDifferentialTests` → said in all three files; B4.1 and B4.4 run them.
- **D8:** the list of allocations lacked B1.5, B4.2, B5.5 and B6.2 → added; none is per expression.
- **T1, mutations:** "with equal test files those runs count", but most ran on an older recorder → the four IR mutants run again, since that channel's reader changed after them.
- **Coverage account** of `src/Sharpy.Compiler/Semantic/Validation/OperatorValidator.cs:472` and `:474`: "the type checker reports first" → dead by proof, `BinaryOperatorToDunder` maps neither operator.
- **Notes, "What it cannot see":** added run-time, CLI and REPL behaviour, the order of files in a list, duplicates before the merge, one file's `SemanticBinding` after an abort, leg b without facts, API only tests call, instance identity of a pass; and, for later slices, a renamed store.
- **Notes, mutants:** two added, which ran here (below).

### Adequacy
- N/A: no bug input. The contract is D1; the harness is T1.

### Scope & convergence
- **Group:** one · **Alone:** no — required? no · **Gates:** 1
- **Generator:** not required by §11: no defect matrix; the recorder's axes are found by reflection
- **Trackers named:** #2443, #2457, #2914, #2876 · **Fidelity rows:** none needed

### Falsifiability
- **Recorder, diagnostics:** mutation named and run (ci-38, ci-48, ci-55); exemption not subject; positive control yes; by-direction n/a
- **Recorder, variants:** no mutant was seen by them alone. Run here: one word of the SPY0708 text for a member inside a block: 52 inputs, all variants. The gap was in the mutants, not in the variants
- **Recorder, `CodeGenInfo`:** no mutant of its own. Run here: a local's `OriginalName`: 5,602 of 6,836 inputs, that channel only
- **Recorder, totality:** run here: a store of a type no rule writes, added to `SemanticInfo`: 3 tests red, 81 green; restored by `cp`, `cmp` equal
- **Recorder, IR, log, language server, warm, surface:** each has a mutant that only its channel sees (annotations of ci-38 read)
- **Scans:** each scan's set in both trees and planted callers (notes); three helpers have no scan of their callers, as at the base

### Warnings
- **Small savings:** B3.8 (8 lines) and B4.6 (6) were dropped as too small, while B1.11 (7), B1.10 and B2.3 (8 each) stay. Reading them, each states one rule once and none is harder to read; the bar is uneven, not the result.
- **Q4** is sound as defaulted: one assembly, no cycle, no test forbids it.
- **Module order:** `sharpyc project` lists files in an order that differs between two runs of the base (#2914). Compare such output sorted.
- **Codex: not run (logged out).**

### Missing Steps Added
- The four IR mutants again and the two new ones once on GitHub (T1); the two left-out test classes for B4.1 and B4.4.

### Unchecked Claims
- The 320 programs through Release builds, and the planted-caller table: read, not repeated. T7 repeats the scan table.
- The recorder's branch has had no whole-solution run; T1's `/ci-gate` is that run. Its own class ran here: 85 passed, 36 s.
- What was run on both compilers: 1,260 programs made by crossing fixtures, 101 projects of several files, 21 written for the candidates, and nesting to the depths of D10: no difference. Equal output says nothing of lines no program ran; for those every product diff was read.

## Implementation Checklist

Code closed @ 3af894ec6. Net product lines removed: 2,285 (-3,396 +1,111).

Lane `claude/simplify-lowering`, cut from `origin/dev` 228918ed5. Done by the lead; reviews by agents that wrote none of it.

- [x] T1 the recorder: 11 commits, then an exemption row, the revert of its eighth commit, and one test (below)
- [x] T2 to T5: 78 commits in nine branches, each recorded alone against the base
- [x] T6 assembly: nine merges, two joining commits, one commit from the `/simplify` step
- [x] T7 scan table on the final tree; independent review; Codex review: not run (owner, 2026-12-25: "no codex this session")

### What differs from the trial tree 0d9107156

Where this list and the notes disagree, this list holds.

| Candidate | Change | Why |
|---|---|---|
| B1.1 | one remark on `IrNode.Children` corrected | it also covered `IrScopeGuard`, which stores its children |
| B1.5 | the statement is copied only when its iterator is replaced (net 16, not 20) | the trial returned a new tree on a second run. `IIrPass.Rewrite` forbids that, and five inputs had shown it |
| B2.5 | one comment reworded (net 11, not 12) | the lookup it described is now `DottedModulePath` |
| B7.2 | the gap question stays in `DescribeGap`; no new overload in `Shared/`; no delegate, so D8's exception for B7.2 is not used | three scans read `Semantic/` and not `Shared/` |
| B7.3, B8.3 | loops instead of queries and closures | allocations that D8 does not name |
| B9.4 | the 13 labels stand on `default:`, so the census edit (D3 c) is not made | `ReadPositionRoster` reads labels |
| new | one commit with leftovers from `/simplify` | reuse and a few allocations per type body |

### The recorder

- **Taken back:** its eighth commit skipped a pass that the compiler had already run. It was made because trial B1.5 differed there, so it hid a real difference. It is reverted; line 76 above and "whether a lowering pass returns the same instance" in the notes' list of blind spots no longer hold. `StackCollectionsPassTests.SecondRun_ReturnsTheSameInstance` keeps the rule in the commit gate.
- **Kept, for the owner to judge:** its sixth commit reads lowered nodes by public property and no longer by private field, after trial B1.1 moved `Children` to the base record. The independent reviewer found nothing real that this hides.
- **Added:** a row in `ProcessGlobalStateConformanceTests`, which the plan did not list. T1's own gate was red without it (89728/1/10 @ 59f9324e5, run 51704575665).

### Scans that see less than the base

- B4.1 and B3.9, as the owner approved.
- B3.7, not foreseen: `ExplicitInterfaceKeyCensusTests` misses a grouping by name alone if the local is renamed as well. The likely mistake, in place, is still red. A comment at the site names the scan.

## Implementation Verification Record

**Plan:** `docs/process/plans/plan-607bbb.md` (stamp: PASS WITH CORRECTIONS; Adequacy: N/A)
**Tier:** full: Agents 1–4 (contract §12)
**Auditors:** completeness, regression, guards and census (the class-cure auditor in two halves), four aimed probers by candidate group: all completed. Codex: not run ("no codex this session").
**Branch:** `claude/simplify-lowering` · **Pull request:** https://github.com/antonsynd/sharpy/pull/2967
**Scope:** `228918ed5..59da2c9b1` (base = parent of the first implementation commit; 105 implementation commits, merges included; 3 remediation commits, then this record)
**Verified on:** 2026-12-26

**Result: no difference between base and tip was found that comes from this change.** Two guards were weaker than stated; both are repaired here.

### Identity, recorded anew

Base and tip were built and recorded on GitHub at one path. Every row is `differing / missing / problems`.

| Recording | Inputs | Result | Run |
|---|---|---|---|
| all legs, Debug, 386dae5d8 | 40,936 | 0/0/0 | 51833801754 |
| all legs, Release, 386dae5d8 | 40,936 | 0/0/0 | 51833801754 |
| base against itself | 40,936 | 0/0/0 | 51833801754 |
| fixtures with every optimisation flag | 11,006 | 0/0/0 | 51833801754 |
| fixtures with every feature | 6,015 | 0/0/0 | 51833801754 |
| variants with every optimisation flag | 25,255 | 0/0/0 | 51833801754 |
| variants, new draws 1, 2, 4 | 3 × 25,255 | 0/0/0 | 51833801754 |
| variants, new draws 5, 6 | 2 × 25,255 | 1 input each, unstable at the base | 51833801754 |
| crowded programs, new draws | 4 × 24,000 and 6 × 8,000 | 0/0/0 | 51831492744, 51832234019 |
| crowded programs, draw 4 | 24,000 | 2 inputs, unstable at the base | 51831492744 |
| all legs, Debug, new recorder and probes, fa01623f8 | 40,972 | 0/0/0; a broken compiler in the same run: 5 | 51879079551 |

- **The four single differences** were recorded 12 times on each tree (run 51837132615). Three take the same set of results at base and tip. The fourth, `crowded/100/10073`, never gives the same record twice on either tree; only the order of `_typeAnnotations` moves.
- **One draw of variants (3) and one of crowded programs (6) have no base record:** each drew a program that overflows the stack at the base (#2769). Six smaller draws replace the crowded one. One Release recording of crowded programs had 12 differences in the `limits` leg, all from checkout paths of different length; it was not repeated.
- **Programs written for the candidates**, broken ones included: about 9,000 by four probers, through the recorder, the CLI, the language server or project builds. Nothing separated the trees but run-to-run noise that the base also shows and the name of the checkout.
- **CLI:** 1,238 pairs of runs with the same text and exit code but for times, memory and the build's sha. Compile time, memory and nesting depth: no difference above the spread.

### Completeness (Agent 1)

| Status | Count |
|---|---|
| Candidates landed, folded or dropped with a reason | 67 of 67 |
| Trial commits with exactly one landed commit | 80 of 80 |
| Was missing, fixed here | 2 (below) |
| Unresolved | 0 |

- **D8, not named in the commit bodies:** B4.2 (17ad50a87, iterators per dataclass or struct), B5.5 (87a5f16dc, an iterator per ancestor walk), B6.2 (0489299e5, three arrays and a closure per `__exit__`). D8 lists all three. They are named here and in the pull request; history is not rewritten.
- **Q4:** the pull request said that the owner accepted the dependency. No ruling is recorded: the default (a) was taken. The text is corrected.
- **Notes:** T1's tip never had a green gate of its own (the final one covers it); 3af894ec6 has no coverage account; T7 left no table of the scans on the final tree, and the `ReadPositionRoster` row of the notes does not hold after B9.4; a comment in `UnusedVariableValidatorTests` names the deleted field `_currentDefined`; the new row of `ProcessGlobalStateConformanceTests` cites no issue.

Issues to close: none.

### Regressions (Agent 2)

- **Baseline @ HEAD:** 89730 passed, 0 failed, 10 skipped @ 386dae5d8 (measured, run 51750202658)
- **Control @ BASE:** 89717 passed, 0 failed, 12 skipped @ 025d763b8 (measured, run 51577730384; same product as 228918ed5)
- **Post-remediation:** 89730 passed, 0 failed, 10 skipped @ fa01623f8 (measured, run 51879129406). 59da2c9b1 changes comments only and this record is text; the pull request's own checks at the tip run the same tests before the merge
- **Difference in tests, by name:** 11 new, 2 renamed, 2 that the base run skipped because it measured coverage. None lost.
- **Regressions:** 0 · **Pre-existing reds:** 0 · **Expectation changes:** 0 `.expected`, 0 `.error`, 0 `.skip` · **Allowlist files:** unchanged

### Census edits and scans (Agent 3)

About 20 constructs planted at base and tip.

- **Lost and not declared, repaired:** `DiagnosticInterpolationScanTests` finds a raw type in a message by the ending of a name. B6.2 bound the value in the three `__exit__` messages to a local `annotation`, so the scan no longer saw them. a8323a3e9 names it `annotatedType`: planted, green before and red after. Two fixtures had held the defect meanwhile.
- **B3.7 is wider than declared above.** `ExplicitInterfaceKeyCensusTests` also misses a grouping by name with the local's name kept, if it has a `static` lambda, a tuple key or a `Where` before the `GroupBy`. The base's own spelling (`Dictionary<string, List<PropertyDef>>`) and the plain `properties.GroupBy(p => p.Name)` are red. The fixture `explicit_interface_bare_pair_2390` holds the defect itself.
- **B4.1 and B3.9** lose what the owner approved, and no more.
- Every other edited list still finds its construct. About 33 further scans read no file that the range touches.

### Guards mutation-tested (Agent 3)

29 new broken compilers, most of them one token, aimed at where the recorder looked blind.

| | Before (run 51867835196) | After (runs 51879085275, 51879116965) |
|---|---|---|
| Unbroken compiler | 0/0/0, 2486 scans passed | 0/0/0 |
| Red in the recorder or a scan | 9 | 27 |
| Passed both | 20 | 2 |

- **fa01623f8** adds the probes r85 to r102 for 18 of the 20, and for one that only a scan had caught. Broken one at a time, each changes its own probe and no other. The commit's body says 18 and 16; the right numbers are 20 and 18.
- **The two that remain:** `memb-override-falls-through` adds a second report with the same code and place, which the diagnostic bag drops. For `memb-nested-parent` no program was found that shows it.
- **Recorder:** it left out a module that a pass returned as an equal new instance. It now compares instances: 0 inputs before, 32 after, for a compiler that does so.
- **What this means:** the 31 of 31 above says that the recorder can fail, not that it sees every slip. 20 of 29 aimed slips passed it. Base and tip agree on the program written for each.

### Independent review

@ fa01623f8: merge; 4 applied, 1 declined (the name of r96 says one refused half, both are refused; its header is right). It counted the mutants again and corrected the numbers. 59da2c9b1 changes comments only.

### Generated artifacts

`regenerate_spy_stdlib.sh --check` and `regenerate_spy_tests.sh --check` are clean in the CI job at 386dae5d8; 61 generated stdlib files are equal at base and tip.

### Fixes Applied

| Commit | Description | Category |
|---|---|---|
| a8323a3e9 | `__exit__` messages back in the type scan | guard-fix |
| fa01623f8 | 18 probes; the recorder compares module instances | guard-fix |
| 59da2c9b1 | three comments made exact | cleanup |

### Issues

All pre-existing, with the same result at base and tip.

| Issue | Class | Cells | Lane | Reach | |
|---|---|---|---|---|---|
| #2968 | the usage rules of a .NET attribute are left to Roslyn | 3 | ice | program | new |
| #2769 | a declaration that names itself overflows the stack | 2 | ice | probe | comment |
| #2443 | `__next__` returning `Self` | 1 | ice | probe | comment |
| #2791 | `== None` on a type parameter's value | 2 | ice | program | comment |
| #2793 | a default for an `object` parameter | 3 | ice | program | comment |
| #2143 | override types that C# refuses | 2 | ice | program | comment |
| #2958 | a type parameter and a parameter of one name | 1 | ice | probe | comment |

- **Round ratio:** filed 1 / closed 0.
- **Seen, not filed:** the SPY0470 hint for a lone surrogate says "(1), not the … count (1)"; `InitializerDependencyDifferentialTests` does not hold the list and star arms of `StoreTargetParts`, though the roster cites it (the same at the base; the recorder holds the star arm); `ComprehensionFusionPass` rebuilds a loop it has already marked; the recorder cannot write a record that holds a lone surrogate; the namespace of an unresolved import holds the checkout path.

### Files Changed

`git diff --stat 228918ed5..59da2c9b1`: 207 files changed, 9008 insertions(+), 3488 deletions(-). The remediation touches one product file (a local's name and a comment) and test files.

### Unresolved Items

None that blocks. The recorder's sixth commit (lowered nodes read by public property) stays for the owner to judge; no auditor found anything that it hides.
