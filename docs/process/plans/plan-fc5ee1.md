<!-- DRAFT, not verified: revised by /create-plan on 2026-12-23 @ f8cefb520 before the first pass; no /verify-plan pass has stamped this text. -->

# SCG — CodeGen simplification: one rule spelled once in the emitter

## Context

Round 2 of the simplify pass (#2884, #2910, #2912, #2913, #2921) left `Semantic/`, `Lowering/` and `CodeGen/` out, because contract §12 (c) makes any group there `full`. This plan takes `CodeGen/` first: 31,533 lines against `Semantic/`'s 93,314, two public types, and the one stage whose whole output is text a byte comparison can check. `Lowering/` (2,472 lines) is too small to carry a plan of its own and is not in this one.

## Current State

Measured @ 36edef5c3:

- **Size:** `src/Sharpy.Compiler/CodeGen/`, 42 files. Public: `ICodeEmitter` and `EmittedTreePrecedence` (with `OperandSlot` and `Violation`); every other type is internal. No commit touched the directory in the last 14 days.
- **Candidates:** five read-only reviewers proposed 98; a skeptic per file group attacked each: 61 keep, 35 narrow, 2 drop. Reviewers' estimate for the 96 survivors: about 3,900 lines (not measured). Nothing was built from a changed tree, so each "none found" rests on reading and on base-compiler probes. The work list is `docs/process/plans/notes-plan-fc5ee1-candidates.md`.
- **Traps the skeptics found:** 19 candidates have a concrete input for which a careless merge changes output: fresh-name numbering (`__spy_pm_N`, `__loopVar_N`), `global::` against plain qualification, explicit parentheses, labels on named and `ref` arguments. Each is recorded on its candidate.
- **Pins:** `src/Sharpy.Compiler.Tests/CodeGen/emitter-inspection-allowlist.txt` holds 214 rows of exact per-file counts (sum 649) and fails in both directions; the skeptics name it as a pin of 30 candidates. Twelve other source censuses name emitter members or count their sites (D3).
- **Oracles in CI:** 160 `.expected.cs` snapshots, `build_tools/regenerate_spy_stdlib.sh --check`, `build_tools/regenerate_spy_tests.sh --check`, the run output or refusal of 4,122 fixtures. No check compares emitted C# for the whole corpus; round 2 used a scratch tool that died with its container.
- **Cost of a full comparison:** `sharpyc emit csharp` on 80 fixtures took 30 s at 4 jobs, so about 26 minutes per compiler for 4,122.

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
- **D2. One candidate, one commit, in its vetted form.** The form is the notes file's **Form** line (the narrowed one where there is one). Before the commit: build `src/Sharpy.Compiler`; run the candidate's **Probe** programs and a corpus sample (`--every 6`) through T1 against the base build. A difference is not repaired by adapting the helper until the diff goes away: the candidate is narrowed to the sites that agree, or dropped, and the difference goes to the ledger. A candidate that is not in the notes file (including its "missed" list) lands only after a skeptic that did not propose it has attacked it the same way. Predicate: every commit body names its candidate id, its probe and the T1 counts.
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
  - `record <sharpyc> <outdir> [--every N] [--jobs J] [--inputs FILE]`: for each `.spy` under the fixture corpus and `src/Sharpy.Stdlib/spy/`, run `emit csharp` (with the fixture's `.features` flags; a directory fixture through its entry file, every emitted unit kept) and store stdout, stderr, exit code and the C#, with temporary paths normalised. `compare <dirA> <dirB>`: exit 1 naming each differing input.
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
- **T9. Gate, independent review and Codex review** as `docs/process/README.md` items 5 and 6 say; the PR body carries the per-commit table and every candidate dropped in flight with its reason.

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
