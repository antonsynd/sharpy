<!-- Verified by /verify-plan on 2026-12-23 @ d1d8c8769 -->
<!-- Verification result: NEEDS REVISION -->
<!-- Adequacy: N/A -->
<!-- Scope: ONE-GROUP · Generator: not-required -->

# SCG — CodeGen simplification: one rule spelled once in the emitter

## Context

Round 2 of the simplify pass (#2884, #2910, #2912, #2913, #2921) left `Semantic/`, `Lowering/` and `CodeGen/` out, because contract §12 (c) makes any group there `full`. This plan takes `CodeGen/` first: 31,533 lines against `Semantic/`'s 93,314, two public types, and the one stage whose whole output is text a byte comparison can check. `Lowering/` (2,472 lines) is too small to carry a plan of its own and is not in this one.

## Current State

Measured @ 36edef5c3:

- **Size:** `src/Sharpy.Compiler/CodeGen/`, 42 `.cs` files (the directory also holds `README.md` and `emitter-annotation-consumption-allowlist.txt`). Public: `ICodeEmitter` and `EmittedTreePrecedence` (with `OperandSlot` and `Violation`); every other type is internal. No commit touched the directory in the last 14 days.
- **Candidates:** five read-only reviewers proposed 98; a skeptic per file group attacked each: 61 keep, 35 narrow, 2 drop. Reviewers' estimate for the 96 survivors: about 3,900 lines (not measured). Nothing was built from a changed tree, so each "none found" rests on reading and on base-compiler probes. The work list is `docs/process/plans/notes-plan-fc5ee1-candidates.md`.
- **Traps the skeptics found:** 19 candidates have a concrete input for which a careless merge changes output: fresh-name numbering (`__spy_pm_N`, `__loopVar_N`), `global::` against plain qualification, explicit parentheses, labels on named and `ref` arguments. Each is recorded on its candidate.
- **Pins:** `src/Sharpy.Compiler.Tests/CodeGen/emitter-inspection-allowlist.txt` holds 214 rows of exact per-file counts (sum 649) and fails in both directions; the skeptics name it as a pin of 30 candidates. Twelve other source censuses name emitter members or count their sites (D3).
- **Oracles in CI:** 160 `.expected.cs` snapshots, `build_tools/regenerate_spy_stdlib.sh --check`, `build_tools/regenerate_spy_tests.sh --check`, the run output or refusal of 3,889 fixtures (4,122 `.spy` files) under `src/Sharpy.Compiler.Tests/Integration/TestFixtures`. No check compares emitted C# for the whole corpus; round 2 used a scratch tool that died with its container.
- **Cost of a full comparison:** `sharpyc emit csharp` on 80 fixtures took 30 s at 4 jobs, so about 26 minutes per compiler for the 4,122 files.

## Scope

- **Group:** SCG — CodeGen simplification (no charter row; chores riding along: none)
- **Tier:** full (c: the seam is `CodeGen/`) — derived, not ruled (contract §12)
- **Alone:** no — by contract nothing printed or emitted changes; a candidate that would change either is dropped (D1)
- **Gates:** 1
- **Filing:** cells outside the contract go to the findings ledger; the lead files by class (contract §10). The 38 ledger seeds in the notes file are T2's input
- **Work list:** the notes file, not this plan; the plan states decisions
- **Override (scope):** none

## Defect Class

Defect Class: N/A — no bug input. The pass is a behaviour-preserving refactor; its contract is D1 and its harness is T1.

## Adversarial Review (pre-mortem)

- **How the pass could be inert or wrong:** two copies that look alike differ in one argument, and the merged helper keeps one. The corpus may not reach the other. Hence D2's per-candidate probe: programs that reach every merged site, emitted by both compilers.
- **How the comparison could lie:** both compilers crash or time out on an input and the outputs "agree". T1 counts such pairs and fails on them (M2).
- **Order is output:** generating two operands in a different order renumbers fresh names and moves hoisted statements (D4).
- **Blast radius:** `Sharpy.Compiler.Tests` (all shards: `CodeGen/`, `Conformance/`, `Integration/`, `RoslynParseablePropertyTests` and `ILCompilesPropertyTests`, `ReparseEquivalenceConformanceTests`), the sweeps job, `Sharpy.Stdlib.Tests` and the spy tests through regenerated C#, `Sharpy.Cli.Tests`. `Sharpy.Lsp` does not call the emitter's internals.
- **Generated artifacts touched:** none by contract. `regenerate_spy_stdlib.sh --check` and `regenerate_spy_tests.sh --check` run at each phase close as evidence that nothing moved.
- **Other sessions:** a lane that edits `CodeGen/` while this one is open conflicts with it. The lane merges `origin/dev` (never rebases) before the gate and re-runs T1 on the merged tip.

## Design Decisions

No decision adds a behaviour, so none has a layer-ladder rung.

- **D1. The contract is byte identity.** For every input, the emitted C# (tokens, trivia, member order, `#line` directives, using lists, generated names and their numbers), the diagnostics (code, text, position, order) and the exit code are the same before and after; the public and protected surface of `Sharpy.Compiler` is unchanged. Predicate: T1 reports 0 differing inputs between the base build and the tip; `ICodeEmitter` and `EmittedTreePrecedence` have no changed `public` or `protected` declaration line in the diff.
- **D2. One candidate, one commit, in its vetted form.** The form is the notes file's **Form** line (the narrowed one where there is one). Before the commit: build `src/Sharpy.Cli` (the `sharpyc` T1 runs loads the `Sharpy.Compiler.dll` in its own output directory, which only that build refreshes); run the candidate's **Probe** programs and a corpus sample (`--every 6`) through T1 against the base build. A difference is not repaired by adapting the helper until the diff goes away: the candidate is narrowed to the sites that agree, or dropped, and the difference goes to the ledger. A candidate that is not in the notes file (including its "missed" list) lands only after a skeptic that did not propose it has attacked it the same way. Predicate: every commit body names its candidate id, its probe and the T1 counts.
- **D3. A census follows the source; it never grows.** Three edits to census files are allowed, in the commit that causes them: a count lowered because a counted site was deleted or merged; a line-exact exemption re-pointed at the same token after lines above it moved; a roster entry removed with the member it named. Not allowed: a new row, a raised count, a new file key, a changed expected value of any behaviour test, any `.expected*` or fixture file. A candidate that needs one of those is narrowed or dropped. The census files: `emitter-inspection-allowlist.txt`, and the constants or rosters in `SinkPushingTotalityTests`, `ModuleCalleeQualificationMatrixTests`, `NameResolutionDifferentialTests` (N6 lookup census), `EmitterDiagnosticLocationRosterTests`, `OperandOrderEntryPointTotalityTests`, `EmitterAnnotationRederivationScanTests` (exactly six sites in `RoslynEmitter.Operators.cs`: no candidate adds or removes one there), `ExplicitInterfaceKeyCensusTests` (exemption at `RoslynEmitter.ModuleClass.cs:135`), `DispatchSiteInventoryTests`, `SymbolFactMirrorConformanceTests`, `LayoutFactConsumerScanTests`, `GlobalQualifiedNameConformanceTests`, `EmitterBannedTokenScanTests`. Predicate: in the lane's diff of `emitter-inspection-allowlist.txt` every changed row is deleted or has a lower count; no test file outside this list changes. **Owner ruling:** owner 2026-12-23 "Allow census edits", answering whether the pass may make these mechanical edits to source-census test files (Critical Rule 1 is about expected values of behaviour; a source census is not one). To be lettered at the next `/batch-issues`.
- **D4. A shared builder takes finished syntax.** A helper introduced here receives `ExpressionSyntax`, `TypeSyntax` or `StatementSyntax` its callers already generated; it never calls `GenerateExpression` on more than one operand unless every copy it replaces did so in the same order. Callers keep their generation order, their sink pushes and their using registrations. Predicate: for each new helper, the notes file's **Copies differ** line is answered in the commit body, one clause per difference.
- **D5. Spellings stay apart.** A `global::`-qualified site and a plain-qualified site never share a builder unless the spelling is a parameter the caller passes; explicit parentheses, argument labels and `ref` stay at their sites (EXPR-4, EXPR-5, EXPR-12, EXPR-13, DECL-4, OPS-14 name the inputs).
- **D6. Syntax-only helpers live in one new partial, `RoslynEmitter.SyntaxBuilders.cs`.** Static, no `Symbol` or `SemanticType` parameter, no semantic query. A helper that reads a symbol stays in the file whose inspection row already counts that read. Predicate: the new file has no row in `emitter-inspection-allowlist.txt`, and `EmitterCarrierOnlyConformanceTests` passes without one.
- **D7. Names a test reaches stay.** Private members called by reflection (`GenerateExpression`, `GenerateBodyStatement`, `GenerateComprehensionIterator`) and members a roster names (`GenerateFunctionDeclaration`, `GenerateClassMethod`, `GenerateLocalFunction`) keep their names and signatures. A dead member is deleted only after a word grep of `src/` (every test project), `build_tools/` and `docs/` finds its declaration alone.
- **D8. No new per-node allocation.** A helper on a per-expression or per-statement path takes no delegate and no `params` array where the code it replaces allocated none.
- **D9. Rule 2 sites and defects are not this plan.** The emitter sites that make a type or lowering decision, and the defects the reviewers noticed, are ledger seeds: fixing one changes output. LINE-directive code (`LineDirectiveTreeRewriter` has no production caller by design) is left as it is.

## Implementation

### Phase 1: harness and ledger

**Goal:** a committed old-against-new comparison, and the noticed defects filed.

**Acceptance:** the tool's pytest module green; M1 and M2 recorded; base outputs recorded @ the merge base; the 38 seeds each verified or refuted @ sha.

#### Tasks

- **T1. A new `emit_corpus_diff.py` in `build_tools`**, with its pytest module `test_emit_corpus_diff.py` beside the other build-tool tests.
  - `record <sharpyc> <outdir> [--every N] [--jobs J] [--inputs FILE]`: for each `.spy` under the fixture corpus and `src/Sharpy.Stdlib/spy/`, run `emit csharp --show-line-directives -o <a directory private to that input>` (with the fixture's `.features` flags; `-t library -n Sharpy` for the stdlib sources, which plain `emit csharp` refuses with SPY0403; a directory fixture through its entry file, every emitted unit kept) and store stdout, stderr, exit code and the C#, with the output directory and the repository root normalised. `compare <dirA> <dirB>`: exit 1 naming each differing input.
  - Totality: recorded inputs = enumerated inputs; a timeout, or an exit that is neither 0 nor a refusal with at least one `SPY` diagnostic, fails the run on either side even when both sides agree.
  - **M1:** change one emitted token in a scratch build of the head (for example the qualification in `WrapInIEnumerable`); `compare` goes red naming at least one fixture; restore; green. **M2:** in the pytest, a fake compiler that crashes on both sides turns the totality check red; a normal refusal stays green (positive control).
- **T2. Verify the 38 ledger seeds** against the base with `run`, by direction (contract §3); the lead files what reproduces by class. Rule 2 sites are cells on #2443.
- **T3. Record the base:** build the merge base in a worktree, copy its compiler directory, `record` the whole corpus once (about 26 minutes). Every later comparison reads this directory.

### Phase 2: dead code

**Goal:** K1 and the dead-code candidates (DECL-1 with MEMBERS-1, DECL-2, DECL-10, DECL-12, MEMBERS-5, MEMBERS-18, MEMBERS-19, STMT-15, EXPR-8, EXPR-26, OPS-1), each per D2 and D7.

**Acceptance:** 0 differing inputs on the whole corpus at the phase tip; the inspection allowlist changes downward only; build with 0 warnings.

- **T4. One commit per candidate**, on the lane, in the order above (DECL-1 and MEMBERS-1 are one commit).

### Phase 3: classes that span file groups

**Goal:** K2 to K8 of the notes file, each once for all of CodeGen, before any per-file candidate touches the same lines.

**Acceptance:** as phase 2, plus each helper's D4 clauses in its commit body.

- **T5. K2 to K8, one commit per class**, serially on the lane: the initialised local declaration (STMT-1, EXPR-2, OPS-6, OPS-7), the return-type wrap (DECL-3, MEMBERS-15, STMT-14), the declaration epilogue (DECL-5, MEMBERS-3, MEMBERS-4, DECL-8), static helper calls (EXPR-5, OPS-5, OPS-14), the receiver test (MEMBERS-9, MEMBERS-14, OPS-16), Optional and Result construction (EXPR-12, OPS-15), the scope sink (DECL-18, EXPR-20).

### Phase 4: per-file-group chains

**Goal:** the remaining candidates, in five chains by file group (DECL, MEMBERS, EXPR, OPS, STMT), each in its own worktree cut from the phase-3 tip, each candidate one commit in the notes file's **After** order.

**Acceptance:** per chain head, 0 differing inputs on the whole corpus; then a reviewer that wrote none of the chain reads it against the notes file and D1 to D8.

- **T6. Five chains**, one implementer each; a file belongs to exactly one chain, and a candidate with a site in another chain's file goes to the chain that owns most of its sites, last.
- **T7. Chain review**, one reviewer per chain; a `fix` verdict is fixed on the lane, a difference from the base is never recorded as "known".

### Phase 5: assembly and gate

**Goal:** one lane, one gate.

**Acceptance:** T1 `compare` of base against the assembled tip: 0 differing inputs over every enumerated input; `regenerate_spy_stdlib.sh --check` and `regenerate_spy_tests.sh --check` clean; no `.expected*`, fixture or non-census test file in `git diff --stat`; `/ci-gate` `passed/failed/skipped @ sha (measured)`; lines removed, measured.

- **T8. Assemble** by cherry-pick in chain order, merge `origin/dev`, re-run T1 on the merged tip.
- **T9. Gate, independent review and Codex review** as `docs/process/README.md` items 5 and 6 and its Codex GPT-Sol review section say; the PR body carries the per-commit table and every candidate dropped in flight with its reason.

## Testing Strategy

- No fixture is added and none changes: the corpus, the snapshots and the regeneration checks are the tests, and T1 is what compares them old against new.
- A candidate's **Probe** programs cover what the corpus may not: each is written to reach every merged site (for example a generator dunder for K3, a keyword-named field for MEMBERS-6, a named and a `ref` argument for EXPR-5) and is kept in the commit body, not in the repository.
- The unittest emission (STMT-4, STMT-5, DECL-7) is reached only by test sources: `regenerate_spy_tests.sh --check` is its byte oracle and runs with each of those commits.
- A comparison that prints "0 differences" proves nothing alone; M1 is its positive control and is re-run once on the assembled tip.
- netstandard2.1 is not involved: `Sharpy.Compiler` targets net10.0 only.

## Issues to Close

- None. The pass closes no issue; T2 files what it finds.

## Class trackers this plan may post cells to

- #2443 — the emitter inspects semantic types instead of reading a recorded fact — the Rule 2 sites among the ledger seeds go here as cells.
- #2697, #2703 — CodeGen classes a verified seed may belong to; any other class gets the tracker the lead finds at T2, or a new one where contract §10 allows. No implementer runs `gh issue create`.

## Revision log

- @ f8cefb520 — revised before the first pass: D3's owner door replaced by the owner's ruling ("Allow census edits", 2026-12-23).

## Verification Summary

**Result:** NEEDS REVISION (Dimensions 4 and 7; also 3, 5, 8 and 9)
**Adequacy:** N/A
**Verified on:** 2026-12-23 @ d1d8c8769 (code identical to origin/dev @ 36edef5c3; solution built at this sha, 0 warnings)
**Plan file:** `docs/process/plans/plan-fc5ee1.md` (committed at every result, NEEDS REVISION included)
**Method:** `check_plan_refs.py --issues`: RESULT OK (body 15,018 / 20,480 before corrections). Eight refuting probers, each followed by an adversarial verifier that re-ran every finding, then a completeness critic (17 agents); the lead re-ran the decisive probes (marked *lead*). **Codex:** gpt-6.2-sol, 11 findings and 2 suspicions reported; 11 reproduced (each appears below under the finding that carries it).

### Paraphrase
- not written: author's session (plan PR #2935 carries this session's id). The session's context was cleared before the pass, so the two lines below were read from the body alone; the owner should still weigh them as the author's.
- **Changes:** a behaviour-preserving refactor of `CodeGen/`: delete dead code, then put each duplicated syntax-building rule in one helper (classes K2 to K8 that span file groups first, then five parallel chains by file group), one candidate per commit from the 96 surviving candidates of the notes file. The contract is byte identity of emitted C#, diagnostics and exit code, checked by a new `emit_corpus_diff.py` in `build_tools` that records `emit csharp` output for the corpus with the base compiler and compares each tip against it, plus per-candidate probe programs. Source-census tests may be edited downward only (owner-ruled). Defects noticed on the way are filed, not fixed. · **Today:** 31,533 lines in 42 files, two public types, pinned by a both-directions inspection allowlist and other source censuses; CI checks snapshots, regenerated C# and fixture output, but nothing compares emitted C# for the whole corpus. · **Could not paraphrase:** none.

### Corrections Made
- Current State, Size: "42 files" → "42 `.cs` files" with the two other files named (44 entries in the directory).
- Current State, Oracles and Cost: "4,122 fixtures" → "3,889 fixtures (4,122 `.spy` files)" with the root named; "for 4,122" → "for the 4,122 files".
- D2: "build `src/Sharpy.Compiler`" → "build `src/Sharpy.Cli`" with the reason (F4).
- T1 `record`: `emit csharp` → `emit csharp --show-line-directives -o <private directory>`, `-t library -n Sharpy` for the stdlib sources, and the two things to normalise named (F1, F2, F6). These are facts about the CLI; the design questions T1 still has are F3, F5 to F10.
- T9: the Codex review is a separate section of the README, not an item.

### Findings the revision must answer
Each names the plan text it is against. "error" = the claim is false or two decisions contradict; "warning" = a missing step or an unchecked hazard.

**The oracle: T1 against D1 (Dimensions 4 and 7)**
- **F1 (error, corrected in part) — `#line` was unobserved.** D1 lists `#line` directives; `emit csharp` strips them unless `--show-line-directives` is passed. *Lead:* `basics/integer_variables_0027.spy`: 0 `#line` lines by default, 11 with the flag. Still open: M1 needs an arm that moves one directive; the directive path is absolute and must be normalised.
- **F2 (error, corrected in part) — the stdlib leg compared nothing.** *Lead:* plain `emit csharp` on `src/Sharpy.Stdlib/spy/*.spy`: 0 of 61 exit 0 (SPY0403), which T1's totality rule accepts as agreeing refusals; with `-t library -n Sharpy`: 61 of 61. Still open: totality needs a liveness count per leg (inputs that emitted at least one unit, equal to the base's; about 2,600 of the 3,889 fixtures emit at the base), and a refusal of an input that has an `.expected` must be red.
- **F3 (error) — test-host emission is outside T1, and the sentence that covers it is false.** `emit csharp` cannot set `TargetsTestHost` (`CompilerOptionsFactory.cs:155-180`). *Lead:* `unittest/assert_rewriting.spy` through the CLI: 0 occurrences of `Xunit`; its snapshot: 18. The in-process harness compiles every fixture with `TargetsTestHost = true` and multi-file fixtures under root namespace `Sharpy.Test` (`IntegrationTestBase.cs:340, :685`), so the C# the suite snapshots is not the C# T1 records. D2 sends every Probe "through T1", and the Probes of DECL-1, DECL-2, DECL-3, DECL-7, DECL-8, DECL-15, STMT-1, STMT-4, STMT-5 and STMT-14 need a test host. Testing Strategy's "reached only by test sources: `regenerate_spy_tests.sh --check` is its byte oracle" fails for DECL-7: the 119 spy test sources hold no `@test.fixture`, async test, skip, mark or collection. Options: a `.spyproj` input kind with `TestHost=true`, recorded with `sharpyc project --emit-cs-to` (keeps `#line`; exits 2 with SPY0908 because xUnit is unreferenced, so the leg's health rule is the emitted stem set); or an in-process recorder in a test project. Needs the author's decision.
- **F4 (error, corrected in part) — the per-commit comparison could compare the base with itself.** `sharpyc` loads `src/Sharpy.Cli/bin/Debug/net10.0/Sharpy.Compiler.dll` (*lead:* a file distinct from the one under `src/Sharpy.Compiler/bin`). Still open: `record` should store the hash of that DLL and `compare` refuse two records made by one binary; the plan should name the `sharpyc` path (a second copy sits under `src/Sharpy.Cli.Tests/bin`).
- **F5 (warning) — the totality rule accepts a compiler crash.** A caught internal exception is `error[SPY0909]`, exit 1 (`ProjectCompiler.cs:382-429`), which "a refusal with at least one `SPY` diagnostic" admits, against the pre-mortem's "T1 counts such pairs and fails on them". M2's fake compiler prints no SPY text. Cure: SPY0900 to SPY0999 and the internal CodeGen codes fail the run on either side unless listed at the base (one fixture, `multi_file/unimported_module_codegen_error_2028`, prints SPY0500 as its expected refusal); M2 gains a fake that prints `error[SPY0909]` and exits 1.
- **F6 (warning) — "the fixture corpus" names no root and no enumeration rule.** The count in Current State is the Compiler.Tests root. `src/Sharpy.Stdlib.Tests/Integration/TestFixtures` (257 `.spy`, 18 snapshots) is where programs that import stdlib modules live (the inputs for DECL-16 and EXPR-24) and is not named. Non-entry modules of a directory fixture are not inputs (233 files; 29 of 30 sampled refuse with SPY0403); 10 `.features` files start with a `#` comment line. T1 names no existing code it reuses: `FixtureRoots.All` and `FixtureDiscoveryHelper.cs:100-185` define the roots, entry rule and skips, and nothing would hold a new Python walker to them.
- **F7 (warning) — one configuration is compared.** Library mode, a dotted root namespace and the project route emit different module-class and entry-point text; the notes file has no library-mode probe (`grep -ci library` → 0), DECL-14 needs `-n`, DECL-16 needs `-r`.
- **F8 (error) — same text, different tree: K2's vetted form.** STMT-1's Form builds the declarator with plain `Identifier(name)` at sites that use `EscapedIdentifier` today (at least `Assignments.cs:162, 534, 572, 1431`; `ControlFlow.cs:735, 1436, 2017`); EXPR-2 and OPS-6 of the same class generalise the `EscapedIdentifier` copy. The printed C# is identical, so T1 reports 0, but the token's `ValueText` changes and a tree handed to Roslyn without re-parsing (REPL, the source-generator path) no longer binds (CS0103 in the verifier's standalone Roslyn probe; not re-run by the lead). `ReparseEquivalenceConformanceTests` would see it, and the plan first runs it at the Phase 5 gate. The K2 commit needs one stated form (the helper takes a `SyntaxToken` or uses `EscapedIdentifier`; `TestFixtures.cs:321` stays out) and T1 or D2 needs a tree-level check.
- **F9 (warning) — M1 and M2 mutate one channel each.** Unmutated: a moved `#line`; an emitter diagnostic's text or position; a token in a stdlib module; a token in the test-host lowering; a recorded input dropped (the totality equation); a `.features` flag dropped (the refusal is accepted today); a difference inside a normalised region; how a `--every 6` sample is compared with a full base. No A/A control (contract §5): two records of the base with different output directories and `--jobs` must compare 0 (*lead:* one file identical; verifier: 60 of 60 once the output-directory line in stdout is normalised).
- **F10 (warning) — the assembled tip is under-compared.** T8 merges `origin/dev` and re-runs T1 against the T3 record of the old merge base: a second base at the new `origin/dev` tip is needed, and the pre-merge comparison kept as its own line. Probe programs live in commit bodies and each ran once on its own chain's tree; nothing re-runs them on the assembled tip, which is where two chains' edits to one method first meet. T3's directory has no stated location (a scratch directory dies with its container, as the round-2 tool did).
- **F11 (warning) — OPS-12 and D1's surface predicate.** `EmittedTreePrecedence.Violations` runs in production (SPY0524), but the corpus yields no violation at the base, so T1 sees a rewritten walker only if it over-reports; OPS-12's own Probe is synthetic trees, not a program. Gate that commit on the `EmittedTreePrecedence` tests with a mutation record. D1's "no changed `public` or `protected` declaration line" misses `ICodeEmitter.GenerateCompilationUnit` (*lead:* `ICodeEmitter.cs:12`, an interface member with no modifier).

**Decisions that contradict each other or the work list (Dimension 4)**
- **F12 (error) — D2 binds the notes' Form; D3, D7 and Phase 5 forbid some of those Forms.** MEMBERS-18 (Phase 2) deletes three unit tests in `TypeSyntaxMapperTests.cs:453-486` with the methods they call: D7's grep finds a test caller, and D3's "no test file outside this list changes" bars the edit; its Sites also cover live code (*lead:* `MakeArrayType` is called at `TypeSyntaxMapper.cs:134, 449, 1053`; `CollectionTypeRegistry.cs:12-13` are read in `Literals.cs`). MEMBERS-6 lowers `SeamSiteCount` 5→4 and `NullSentinelCount` 4→3 in `EmitterParameterDefaultSeamConformanceTests` (*lead:* lines 84, 95), a census D3 does not list. STMT-2 needs a new `StoreSeam` entry (`InitializerDependencyDifferentialTests.Locations.cs:253`). STMT-6, STMT-7, OPS-8, EXPR-9 and EXPR-13 need a roster row re-keyed to the new helper, which is a new row (about 210 of the 3,900 estimated lines). DECL-10's wrapper raises the `RoslynEmitter.cs | Symbol` row in its own commit, which D3's lane-diff predicate cannot see. The ruling quoted in D3 covered three mechanical edits; a deleted behaviour test and a re-key were neither. **Owner ruling, 2026-12-23, after this pass:** asked "Does 'Allow census edits' also cover re-keying a roster row to a new helper and deleting the three mapper unit tests, or only the three mechanical edits D3 lists?", the owner answered "Extend the ruling". So D3 may also allow (d) a roster row re-keyed to the helper that replaces the members it named (rows removed, one row added under the new key) and (e) the three unit tests of `TypeSyntaxMapperTests.cs:453-486` deleted with the dead mapper methods they call (MEMBERS-18). Not asked and not ruled: a raised count (DECL-10's wrapper, K3 in a file with no `TaskType` row), a census row added with none removed (STMT-2's `StoreSeam` entry, a row for the new `SyntaxBuilders.cs`), and any other behaviour-test change. The revision writes (d) and (e) into D3 with the owner's words, adds the unlisted census files MEMBERS-6 lowers, and states the disposition of what stays barred.
- **F13 (error) — D3 against OPS-1.** D3: "exactly six sites in `RoslynEmitter.Operators.cs`: no candidate adds or removes one there". OPS-1 (Phase 2) deletes the methods holding three of them (*lead:* sites at 213, 336, 398, 678, 712, 739; 398, 678 and 712 are in `GenerateBinaryOperator`, `GenerateUnaryOperator`, `GenerateConversionOperator`); `ControlSiteCount` goes 6→3 and the positive control's name and doc go stale.
- **F14 (error) — D3's census list is a hand list and is not closed.** "Twelve other source censuses" is a false count: at least 17 more test classes read `CodeGen/` source or pin an emitter file, member or site count (among them `EmitterParameterDefaultSeamConformanceTests`, `EmitterConstEmissionSeamConformanceTests`, `EmitterTypeAnnotationConsumptionTests` with `CodeGen/emitter-annotation-consumption-allowlist.txt`, `EmitterLocalStateScanTests`, `InitializerDependencyDifferentialTests.Locations`, `DeclarationStatementDispatchTests`, `DispatchSiteScanTests`, `ComprehensionClauseDispatchTotalityTests`, `EllipsisStubAuthorityConformanceTests`, `WrapperNodeUnwrapConformanceTests`, `BuiltinTypeNameComparisonScanTests`, `IrWrappedElementLookThroughTests`, `StructHostMemberMatrixTests`, `LiteralValueClassifierTests`), plus about 15 whole-compiler scanners and `corpus-pin-inventory.txt`, which pins the allowlist's column shape. The effect is fail-closed (an unlisted census goes red and may not be edited), so the cost is candidates that cannot land. Close the list by an enumeration the plan cites (every test class whose source reaches the CodeGen directory, by a stated grep), not by more names. D7 has the same shape: its six names are examples of about 209 emitter method names that 20 census files hold; read as a rule, "members a roster names keep their names" contradicts D3's third allowed edit; rosters key on `file::member`, so "names and signatures" must also say "file". D7's predicate "finds its declaration alone" cannot be met as worded: a write-only field has its writes, built DLLs under `bin/` and `obj/` match, and the notes file under `docs/` names most members. A command that works: `git grep -nw <member> -- src build_tools docs ':!docs/process/plans'` shows only lines the commit deletes.
- **F15 (error) — D6 against T6, and T6 against the work list.** D6 puts every syntax-only helper in one new file; T6 gives each file to one chain; all five chains hold Phase 4 candidates whose Form is such a helper (19 by reading). By the Sites lines, 15 of the 28 files Phase 4 touches are touched by two or more groups; after applying the narrowed Forms, 13 candidates still make a firm edit in a file another chain edits (DECL-6, -9, -15, -17, -19, MEMBERS-13, -21, -22, EXPR-6, -13, OPS-4, -13, STMT-9, -11); T6's rule decides none of three 1:1 ties (DECL-15, DECL-19, EXPR-6); the plan carries no file-to-chain map. Census rows collide the same way: DECL-9 and MEMBERS-20 each lower `RoslynEmitter.ClassMembers.cs | name-lookup | predicate` from 3 to 2, the identical edits cherry-pick cleanly to 2 where the scanner will count 1, and T8 re-measures no census.
- **F16 (warning) — D6's placement test is not what the scanners measure.** The inspection scanner is name-based: a call to the emitter's own `TaskType()` is a `type-name | TaskType` site (*lead:* rows at allowlist lines 64, 145, 204, 209, 213, 241). The K3 helper is static and syntax-only by D6's test, so D6 sends it to the new file, where it needs a new row that D6's predicate and D3 forbid; DECL-3 and MEMBERS-15, both K3, name different homes. Four guards are scoped by file or by a same-file call walk (`EmitterBannedTokenScanTests`' roots; the `RoslynEmitter*.cs` glob of `SinkPushingTotalityTests`), so a method moved out of a root's file leaves the guard with every census green. D6 should be stated in the scanners' terms, and say where an instance helper that reads no symbol goes (EXPR-2 `HoistToTemp`, OPS-6 `HoistEvaluations`). Each K commit merges 2 to 4 candidates whose Form lines name different helpers and signatures: the merged form is one no skeptic attacked, which D2 says needs one.
- **F17 (warning) — two candidates own one site, and After is not an order.** Pairs with different Forms: DECL-10 / MEMBERS-19; MEMBERS-18 / EXPR-26; EXPR-26 (Phase 2) folds `GenerateForEachCore`, which STMT-7 and EXPR-6 (Phase 4) name; STMT-15 / OPS-14 (`ControlFlow.cs:1502-1505, 1556-1559`); STMT-11 against OPS-7 on `Expressions.Operators.cs:1362-1366, 1440-1447, 1500-1510`; DECL-17 / EXPR-3. DECL-2 says three uncalled predicates over a range that holds four (*lead:* `HasExecutionOrderIssues` is called at `Assignments.cs:1255, 1324`). Seven After pairs are circular, Phase 2 lands EXPR-8 before EXPR-7 and EXPR-26 before EXPR-6 against their After lines, and the MEMBERS group writes ids as M1, M4. The plan should list each chain's order.
- **F18 (warning) — D8 has no predicate and bars scheduled forms.** OPS-14 (K5, Phase 3) routes hand-built names through `MakeGlobalQualifiedName(params string[])` (`RoslynEmitter.cs:780`); STMT-6 takes a `Func<StatementSyntax>`; one K5 site (`Expressions.Access.cs:1807-1812`) allocates no array today. The allocation gate runs on `mainline` only (`benchmarks.yml:9-10, 23-24`). Say whether D8 governs only helpers this plan introduces, and who checks it.
- **F19 (warning) — D9 against OPS-10.** OPS-10's vetted Form extracts the lookup from `(unionCase, scrutineeType)` to a synthetic case shape, i.e. the `OptionalType` / `ResultType` and case-name tests at `Patterns.cs:965-987` that the ledger seeds list as Rule 2 sites and D9 sets aside. Keep the decision in its callers and share only construction over finished syntax, or drop OPS-10.

**Steps and gates (Dimensions 5 and 8)**
- **F20 (warning) — no test runs before the Phase 5 gate.** D3 wants each census edit "in the commit that causes" it and the censuses fail in both directions, but D2 runs a build, probes and a T1 sample, and the Phase 2 to 4 acceptances name no test. `/implement-plan`'s pre-push filter (`Infrastructure|Conformance`) misses `EmitterCarrierOnlyConformanceTests` and seven other listed censuses, which are in the `CodeGen` and `Semantic` namespaces. Also unseen by T1 until the gate: 277 tests that construct the emitter directly, and `ReparseEquivalenceConformanceTests`. Add one named filter to D2 (per commit, or per commit whose Pins name a census) and to each phase close, with its count and wall time measured once in Phase 1.
- **F21 (warning) — regeneration and gate rows.** Contract §7 wants the regeneration result after the first CodeGen-touching commit, not at the first phase close; with `SHARPYC` unset the two `--check` scripts run an unserialised `dotnet run`, with it set they test that binary (F4); the stdlib check covers 18 of 61 modules and deletes `#line` lines first. Phase 5 names neither the gate's fallback command nor a control run at the base for a red. The blast radius omits `Sharpy.Lsp.Tests` (`FrontEndParityTests`, contract §6), the benchmarks and `Sharpy.TestInfrastructure`, which construct `RoslynEmitterFactory` (the gate runs them: a listing gap).
- **F22 (warning) — the plan's own test file fails its own predicates.** T1 adds `test_emit_corpus_diff.py` to the build-tool tests; D3's "no test file outside this list changes" and Phase 5's "no … non-census test file in `git diff --stat`" are false from Phase 1. Scope both by path and name the command and range.
- **F23 (warning) — T2's instrument fits about 21 of the 38 seeds.** 6 rows are comment-only, 7 or 8 are Rule 2 sites (cells on #2443, read at a file:line, no `run`), 4 are dead code, and two are already Phase 2 work (the `fieldTypeMapping` row is MEMBERS-5; the empty `if (varDecl.IsConst) { }` is in STMT-15). Split the table by kind and give each its check and destination.

**Scope and convergence (Dimension 9)**
- **F24 (warning) — no cost is stated.** Measured in this pass: about 23 minutes per whole-corpus record and 3.8 minutes per `--every 6` sample on 4 cores, so about 9 hours of T1 over the commits of Phases 2 to 5 before builds, checks, the gate and reviews; every `dotnet` build queues behind one per-user lock, so five worktrees do not divide it. The plan does not say who creates the five worktrees or on which branches (`/implement-plan`'s agents share one tree by contract §9).
- **F25 (warning) — no `Generator:` row.** §11's trigger is a Defect Class matrix, and there is none, so the stamp reads `not-required`. But T1's input space is two hand-listed axes (corpus root × compile route) and F2, F3, F6 and F7 are each one more value of one of them. State the axes as closed sets with their source (`FixtureRoots.All`; the routes that construct the emitter: `emit csharp` exe and library, `project`, test host) and have T1's totality assert them, so a missing route is a red test and not a finding of the next pass.

### Adequacy
- **Contract:** N/A — no bug, ICE or regression input; the Defect Class line says so and names D1 and T1.
- **Matrix / Axes:** N/A for the defect class; for T1 see F25.
- **Cure:** N/A · **Harness:** T1, Phase 1 (design open: F1 to F11).
- **Layer:** no decision adds a behaviour; "none has a layer-ladder rung" not refuted.

### Scope & convergence
- **Group:** one (SCG; no charter row: `grep -rln simplif docs/process/rounds docs/process/rulings` → none; tier derived from §12 (c)) · **Alone:** no — required? no, while D1 holds · **Gates:** 1
- **Generator:** not required by §11's letter; T1 is the first task (F25). Stage 0: none; `git diff --name-only 36edef5c3..d1d8c8769 -- ':!docs/process/plans/'` is empty.
- **Trackers named:** #2443, #2697, #2703 (all open, `class-tracker`) · **Fidelity rows:** N/A (no Python-parity cell)

### Falsifiability
- T1 `compare`: mutation named (M1, one C# token on the fixture leg); per-leg arms MISSING (F9); exemption not subject; positive control yes (M1); A/A control MISSING.
- T1 totality: mutation named (M2); the fake models a crash the rule already catches and not SPY0909 (F5); drop-one-input and dropped-`.features` arms MISSING.
- D1 surface predicate (absence): positive control MISSING; misses interface members (F11).
- D3 predicate "changed rows are deleted or lower" (absence over the lane diff): cannot see a per-commit rise (F12) or a double-lowered row (F15); no run of the census tests before the gate (F20).
- D6 predicate: correct, and would catch K3's row when `EmitterCarrierOnlyConformanceTests` runs; no task runs it (F16, F20).
- D5, D7, D8, D9: no predicate (F14, F18).
- Phase 5 "no `.expected*`, fixture or non-census test file": no command, no range, false for T1's own test (F22).
- By-direction probe: no new refusal is added; T2 names it for the seeds (F23).

### Warnings
- Dimension 3, lowering against emitter: K2's hoist-to-temp helpers and K8's scope sink give the emitter's hoisting state shared helpers, while #2443 moves that state to `Lowering/`. The plan should say the consolidation is chosen knowing that. Reuse: 16 static syntax helpers already sit together at `RoslynEmitter.cs:684-872`; D6 does not say why that is not the home.
- DECL-1 / MEMBERS-1: the throw the notes fear cannot happen through `ParameterCSharpName` (it throws only for `Kind == Variable`); the loops' one effect is a trace line. Three DECL-1 Sites ranges are 1 to 4 lines too wide (`Methods.cs:625`, `Properties.cs:213, 611`): use MEMBERS-1's.
- The notes file says the cross-group classes land in "(plan-fc5ee1 phase 2)"; the plan lands them in Phase 3. "19 candidates have a concrete input" does not reproduce from the Trap lines (28 name an input or condition). OPS-14's Trap says `ReparseEquivalenceConformanceTests` "compares trees"; it compares binding diagnostics and ignores node kind.
- Stage trail item 4: the draft commit f8cefb520 staged two files (the plan and its 193 KB notes file).
- A defect at the base beside STMT-5's lines, not among the 38 seeds: the unittest-helper rewrites (`RoslynEmitter.Statements.cs:423-459`) test `_isInTestFunction` and not the test host, so a `@test` function calling `assert_true` emits `Xunit.Assert.*` outside a test host (prober's `run`; a ledger row for T2).

### Missing Steps Added
- None added to the plan body: each is a decision above (F3, F5 to F10, F20 to F22, F24).

### Not refuted (what was tried)
- 31,533 / 93,314 / 2,472 lines (`cat *.cs | wc -l`); no CodeGen commit in 14 days (`git log --since`); two public type families; `Sharpy.Compiler` targets net10.0 only; 214 allowlist rows, sum 649, failing both ways (awk; the test's header); 160 snapshots; 98 candidates, 61 / 35 / 2 (EXPR-18 and EXPR-19 dropped, in no phase); 38 seeds; 30 candidates pinned by the allowlist; the exemption at `ModuleClass.cs:135`; three reflection targets (8 lookups); `LineDirectiveTreeRewriter` has six callers, all tests or benchmarks; `Sharpy.Lsp` names no CodeGen internal; 80 fixtures in 25 to 31 s at 4 jobs; no other open lane edits `CodeGen/`; the hooks allow worktrees, cherry-pick and a merge of `origin/dev`.

### Unchecked Claims
- **D3's owner ruling** ("Allow census edits", 2026-12-23) is cited by quotation, not by a comment link; it appears only in this plan and in PR #2935's body, both written by this session. The owner extended it in this session on 2026-12-23 ("Extend the ruling"; scope in F12), which also confirms the original; both still have no comment link and are to be lettered at the next `/batch-issues`.
- **The 74 Phase 4 Forms were not re-read one by one**; Phases 2 and 3 (33 candidates) were. Their catcher is D2's per-commit probe, once F1 to F9 make that probe able to see.
- Not executed in this pass: any test suite (so the proposed census filter's count and wall time, and the scanner's behaviour on a new `SyntaxBuilders.cs`, are read from source); a project-only build showing the stale `sharpyc` (F4 rests on the file layout); F8's Roslyn probe by the lead.
- "about 3,900 lines": the reviewers' estimate; candidates share sites (F17) and some cannot land (F12).
