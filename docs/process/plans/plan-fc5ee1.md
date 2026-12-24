<!-- DRAFT, not verified: revised by /create-plan on 2026-12-23 @ 5a3eacb09 after pass 2; no /verify-plan pass has stamped this text. -->

# SCG — CodeGen simplification: one rule spelled once in the emitter

## Context

Round 2 of the simplify pass (#2884, #2910, #2912, #2913, #2921) left `Semantic/`, `Lowering/` and `CodeGen/` out (contract §12 (c): `full`). This plan takes `CodeGen/` first: 31,533 lines against `Semantic/`'s 93,314, and the one stage whose whole output is a syntax tree a machine can compare.

## Current State

Measured @ 36edef5c3:

- **Size:** `src/Sharpy.Compiler/CodeGen/`, 42 `.cs` files. Public: `ICodeEmitter` and `EmittedTreePrecedence`.
- **Work list:** `docs/process/plans/notes-plan-fc5ee1-candidates.md`: 98 candidates, each re-read against the decisions: 68 land on their own, 22 inside a class or another candidate, 8 are dropped. About 3,000 lines go: 819 net for the six classes, measured on scratch copies, the rest estimated. The file also holds the recorder's rules, the reach table and every command; this plan holds the decisions.
- **Pins:** 43 test classes open `CodeGen/` source. The largest pin, `emitter-inspection-allowlist.txt`, holds 214 exact per-file counts and fails in both directions.
- **Oracle:** nothing in CI compares emitted C# for the whole corpus. A scratch recorder took 41 s for the 4,115 inputs in the suites' own configuration (2,924 fixtures that emit, 1,189 that do not, the stdlib and spy-test projects with 180 units) and 28 s for the single files as the CLI compiles them. Two records of one compiler differed in 2 inputs, both only in the order of diagnostics between files.
- **Reach:** of 667 site ranges, the corpus runs nothing in 40; 14 of those are deleted code.
- **Per-commit filter:** 1,401 passed, 0 failed, 0 skipped in 3 min 34 s.

## Scope

- **Group:** SCG — CodeGen simplification (no charter row; chores riding along: none)
- **Tier:** full (c: the seam is `CodeGen/`) — derived, not ruled (contract §12)
- **Alone:** no — by contract nothing printed or emitted changes; a candidate that would change either is dropped (D1)
- **Gates:** 1
- **Generator:** not required by §11 (no Defect Class matrix); T1's axes are closed by reflection
- **Filing:** cells outside the contract go to the findings ledger; the lead files by class (contract §10)
- **Override (scope):** none
- **Verify passes:** two, the cap (R-LW). Owner, 2026-12-23, "Adopt all & revise": R1 to R7 of pass 2 adopted in their corrected wording, no third pass (precedent R-SX).

## Defect Class

Defect Class: N/A — no bug input. The pass is a behaviour-preserving refactor; its contract is D1 and its harness is T1.

## Adversarial Review (pre-mortem)

- **Inert or wrong:** two copies that look alike differ in one argument, and the helper keeps one. The corpus may not reach the other: swapping two arguments at `RoslynEmitter.Statements.Assignments.cs:1450` changed 0 inputs. Hence D2's reach rule and committed probes.
- **The comparison could lie:** both compilers crash alike, a leg stops emitting, the base is compared with itself, or a route is never recorded: a wrong `#line` on the CLI's route showed in none of the suites' inputs. T1 fails on each (M3 to M7).
- **Same text, different tree:** `Identifier("@x")` and `EscapedIdentifier("@x")` print alike, but the source-generator path hands the tree to Roslyn unparsed (other routes parse the text again). T1 compares token value text and node kinds (M2).
- **Blast radius:** `Sharpy.Compiler.Tests`, `Sharpy.Stdlib.Tests` and the spy tests through regenerated C#, `Sharpy.Cli.Tests`, `Sharpy.Lsp.Tests` (`FrontEndParityTests` builds the emitter), `Sharpy.Compiler.Benchmarks` (compiles against it).
- **Generated artifacts:** none may move (T5, Phase 5). **Other sessions:** T9 compares again on the merged base.

## Design Decisions

No decision adds a behaviour, so none has a layer-ladder rung.

- **D1. The contract is identity.** For every input: the emitted C# (tokens with their value text, trivia, node kinds, member order, `#line` directives, using lists, generated names) and the diagnostics (code, text, position, and their order within a file) are the same before and after. (The exit code and the rendered text follow from those.) Predicate: T1 reports 0 differing inputs between base and tip; `git diff <base>..<tip> -- src/Sharpy.Compiler/CodeGen/ICodeEmitter.cs` is empty; and the public surface of `CodeGen/` is equal: the exported types of namespace `Sharpy.Compiler.CodeGen`, their base types, and their declared public and protected members with signatures and enum values, listed by reflection (control: the list holds `EmittedTreePrecedence.Violations`). A `public` member of an `internal` type is not surface.
- **D2. One candidate or class, one commit (K4 three, T6), in the notes file's form.** Before the commit: build `src/Sharpy.Compiler.Tests`; T1 over the whole corpus and every probe so far, against the base; the per-commit filter. A difference is never repaired by adapting the helper until it goes away: the candidate is narrowed to the sites that agree, or dropped, and the difference goes to the ledger. A form that is not in the notes file lands only after a skeptic that did not write it has attacked it.
  - **Reach.** Before a commit that merges, moves or reroutes code, the corpus or a probe has run every base statement it replaces, by T3's line coverage: equal output says nothing about code no input runs. One that nothing runs needs an account in the commit body: a unit test that asserts its result; the diagnostic, grammar rule or earlier return that keeps every program away; or, for a throw or guard, the callers that never produce its case. Without one it stays as it is, outside the helper. The notes file's section "Reach" holds the rest; it binds.
  - Predicate: the body of every candidate or class commit names the candidate, its probe, the T1 and filter counts, each census edit with its letter, and each replaced statement nothing runs, with file, line and account. A commit that answers T7's review names the candidate it corrects and the same facts. T4's comment commit changes no code line and names its ranges, the counts and any census edit.
- **D3. A census follows the source; it never grows.** Allowed, in the commit that causes them:
  - (a) a count lowered because a counted site was deleted or merged;
  - (b) a line-exact exemption re-pointed at the same token after lines moved;
  - (c) a roster entry removed with its member or, when the member stays, with the construct it listed, once that is deleted or merged into one another row lists. A name in a scan's list of accepted calls is a roster entry; a scan root or a banned token is not;
  - (d) roster rows re-keyed to the helper that now holds the construct they listed, whether or not the members they named stay: every added row names that helper and keeps the classification of the rows it replaces (reason strings may be joined or adapted), and in each re-key more rows go than come;
  - (e) the unit tests of `TypeSyntaxMapperTests` that call only the mapper methods MEMBERS-18 deletes, deleted with them;
  - (f) a census's own wording (test name, comment, reason string) where it states a lowered count, a removed member, or something the commit makes false.

  Not allowed: a raised count; any other added row; a test, assertion, theory case, scan root or scan pattern removed or changed other than by (a) to (f); a changed expected value of a behaviour test; any `.expected*` or fixture file. New cases that pass on the base are not census edits (T1's class and probes, OPS-12's flagged trees). A candidate that needs more is narrowed or dropped. A census is a class on the notes file's list. Predicate: over the lane, the notes file's path commands print only allowed paths; per commit, every non-blank added and removed line of a test file or an allowlist carries its letter in the commit body, except the lines added as new cases. **Owner rulings, 2026-12-23** (no comment link; to be lettered at the next `/batch-issues`): (a) to (c) "Allow census edits"; (d) and (e) "Extend the ruling"; (f) "Yes, keep it true"; more than one row under (d) "Yes, if rows fall"; (c) and (d) for members that stay, (f) for text the commit makes false, and the check on removed lines "Adopt all & revise".
- **D4. A shared builder takes finished syntax.** A helper introduced here receives syntax its callers already built (`ExpressionSyntax`, `TypeSyntax`, `StatementSyntax`, `SyntaxToken`), plain AST, strings, flags or token kinds, or a symbol, type or recorded fact where D9's merge clause allows it. It generates an operand, draws a temp name, hoists, pushes a sink, reports a diagnostic or changes emitter state only where every copy it replaces did the same, in the same order (another order renumbers fresh names) and through the existing sink methods. Everything else stays with the callers in its present order, using registrations included. Predicate: the commit body answers the notes file's **Differs** line, one clause per difference.
- **D5. Spellings stay apart.** Where the copies a helper replaces build different names (`global::` or plain; `Identifier` or `EscapedIdentifier` for a name that can carry `@`), the caller passes the finished name or token; differences in parentheses, argument labels or `ref` stay at their sites. Where every copy builds the same name, the helper may build it; for a constant without `@` the two constructors give one token. Predicate: no helper of this plan has a branch or a parameter that selects between `Identifier` and `EscapedIdentifier`, or between the two qualifications.
- **D6. No new helper file.** A helper goes in the file the notes file names for it; one added in flight gets its home there first. Its "syntax block" and "static helper block" both mean the static syntax helpers in `RoslynEmitter.cs` around `WrapInIEnumerable` to `EscapedIdentifier`, which cannot move, because its raw parses are exempt only under that file name. A helper that names a counted identifier (a symbol or semantic type, `TaskType()`, `NullableType(...)`) lives in the file whose row already counts it. A body taken out of a file that `EmitterBannedTokenScanTests` walks from a root is searched for that test's tokens first: moved out, it is no longer walked, and nothing turns red. Predicate: the commit body gives the allowlist rows before and after, and "no walked token in the moved body" where it applies.
- **D7. Names a test reaches stay.** `GenerateExpression`, `GenerateBodyStatement` and `GenerateComprehensionIterator` are called by reflection: name, signature and class stay. Any other rostered member keeps its name, and its file where the roster's key holds one, unless the commit makes a D3 (c) or (d) edit. A member is dead when, with the commit's own D3 edits applied, the solution builds without it (0 warnings) and no string literal under `src/` or `build_tools/` still names it (a word search only finds candidates).
- **D8. No new allocation on a per-node path.** Where code runs once per expression, statement, pattern or type annotation, a call to a helper, new or existing, allocates no delegate, closure, array, list, iterator or boxed value where the replaced code allocated none. Syntax nodes do not count, nor does an array or list that replaces one the site already allocated. A path that runs once per file, type or member is outside the rule (MEMBERS-11). One exception: OPS-8 adds, per `match` emitted as an is-chain, one list and, for a match expression, one more entry in each arm's body list. T7's reviewer checks this by reading.
- **D9. No type or lowering decision is added or changed.** A test of the AST, a source name, a flag, a token kind or finished syntax is not such a decision, and a helper may make it. **Merge clause:** a read of a symbol, a semantic type or a recorded fact, a test on it, or a C# name chosen from it may be merged into one helper, new or existing, or one place in the same method, when all four hold. (1) For every input that reaches a site, the merged code gives the answer that site's copy gave; where the copies are not the same text, the commit body shows this from the source, not from the corpus. (2) Nothing that runs between a read's old place and its new one can change its answer, and no diagnostic is added, lost or reordered. (3) What differs between the copies stays visible: a value the caller passes, or a test kept at its site. (4) Every census edit of the commit is one D3 allows. A recorded fact is never replaced by a test that works out the same answer again. Reads only: a helper defines no symbol and writes nothing to the symbol table, `SemanticInfo`, `SemanticBinding` or a symbol. The Rule 2 sites and the defects the reviewers found are ledger seeds: fixing one changes output. OPS-10 shares construction only.

## Implementation

One serial lane, `claude/simplify-codegen`, cut from `origin/dev`. Every build waits on one lock, and 15 of the 28 files Phase 4 touches belong to two or more groups, so parallel chains would save nothing and collide. At about 5 minutes of build, record and filter each, the 77 commits cost 6 to 7 hours of machine time; coverage adds about 30 minutes.

### Phase 1: harness and ledger

**Acceptance:** M1 to M8 recorded; an A/A comparison of the base reports 0; T3's coverage control holds; T3b compared; every seed has its destination.

#### Tasks

- **T1. The recorder**, one test class beside the emitter tests in `Sharpy.Compiler.Tests`. It touches no product code, so the compiler built at its commit is the base. Its full rules are the notes file's section "The recorder (T1)"; they bind.
  - **Inputs:** every fixture, `src/Sharpy.Stdlib/spy/stdlib.spyproj`, `src/Sharpy.Stdlib.Tests/Spy/tests.spyproj`, and the probe directory; it stops after emission.
  - **Configurations:** (a) the suites' own; (b) the CLI's (test host off, `#line` on), every fixture; (c) the REPL's (both off), the `@test` fixtures and every single-file probe; (d) two programs committed with T1, a single-file library and a project with a source generator. A probe states its configuration as data.
  - **Totality:** every settable property of `CodeGenContext`, read by reflection, is mapped to values or to a reason why not (always on), and every mapped value is seen in each full record.
  - **Compare** fails on a differing or missing input, one that should emit and does not, a compiler failure on either side, two records of one compiler (unless A/A), a stale build, or a changed public surface (D1).
  - **Mutations**, each red, the unchanged and the A/A pair green: **M1** text; **M2** tree with equal text; **M3** a `#line`, a column, a diagnostic's order; **M4** an input or a feature flag missing; **M5** a failure or a silent leg on both sides alike; **M6** one compiler on both sides, or a stale build; **M7** a `#line` moved on the CLI's route only; **M8** a member missing from one surface list.
- **T2. The ledger seeds**, by the kind the notes file gives each. 42 defects: the 35 already shown at the base are filed by class or join the open issue the row names; the other 7 are tried with `run`, by direction (contract §3). 8 Rule 2 sites: one comment on #2443. Comment-only rows: T4.
- **T3. The base:** a worktree at the merge base with T1's class in it, built once. It is the reference for every comparison, and it records each new probe before the changed compiler does. It is also recorded once per configuration under line coverage (the notes file's commands; no new package). Control, without probes: `RoslynEmitter.Statements.Assignments.cs:531` is reached, `:569` is not (@ 36edef5c3).
- **T3b. One scratch build,** not pushed, of Phase 2, K2 to K7 and Phase 4 together, compared with the base, before T4 starts: they have only been built apart. A difference changes the notes file first.

### Phase 2: dead code

**Acceptance (also for Phases 3 and 4):** T1 0 differing inputs at the phase tip; the per-commit filter at every commit and the notes file's phase filter at the tip, 0 failed; the allowlist only shrinks; build with 0 warnings; the review of T7 answered; `/ci-gate` on the pushed tip, in the background, counts cited.

- **T4. MEMBERS-1, DECL-12, DECL-2, MEMBERS-19, DECL-10, STMT-15, EXPR-8, EXPR-26, MEMBERS-18, MEMBERS-5, OPS-1**, then one commit that corrects the stale comments the notes file lists.
- **T5. Regeneration check**, after T4's first commit and at every phase close: `regenerate_spy_stdlib.sh --check` and `regenerate_spy_tests.sh --check` with `SHARPYC` set to a freshly built `sharpyc`.

### Phase 3: classes that span file groups

- **T6. K2** (initialised local declaration), **K3** (async and generator return type), **K4** (declaration epilogue), **K5** (static helper calls), **K6** (receiver parameter), **K7** (Optional and Result construction), in this order, K4 in three commits and the others in one each. The merged forms are in the notes file's class section, each tried on a scratch copy: no difference from the base, in the suites' configuration only.
- **T7. Phase review**, for Phases 2, 3 and each file block of Phase 4: a reviewer that wrote none of it reads the diff against the notes file and D1 to D9. A `fix` verdict is fixed on the lane; a difference from the base is never recorded as "known". At each such point the lane is recorded once under coverage: a new `CodeGen/` statement that nothing runs gets a probe or an account (D2), or is removed if the base has no counterpart.

### Phase 4: per-file candidates

- **T8. One implementer per file block, one block at a time.** OPS-12 comes last: nine flagged trees join `EmittedTreePrecedenceTests` first and pass on the old walkers; then the rewrite, with one mutation per case (case dropped, red; restored, green). The corpus has no violation, so T1 cannot see a dropped case.

### Phase 5: assembly and gate

**Acceptance:** T1 0 differing inputs twice: the lane's tip against T3's base, and the merged tip against a second base built at the merged `origin/dev` commit; M1 repeated on the merged tip, red; both regeneration checks clean; D3's lane commands; `/ci-gate` `passed/failed/skipped @ sha (measured)`, or on exit 3 the local fallback in `CLAUDE.md`; a control run at the base for every red; lines removed, measured.

- **T9. Merge `origin/dev`**, build the second base, compare, gate.
- **T10. Independent review and Codex review** as `docs/process/README.md` says; the PR body carries the per-commit table and every candidate dropped in flight with its reason.

## Testing Strategy

- No fixture is added and none changes. T1 compares the corpus old against new; the snapshots and the regeneration checks stand.
- **Probe programs** are committed in T1's probe directory, named by candidate, outside `TestFixtures`. Together with the corpus they reach every merged site (D2), each in the configuration the notes file gives. Every later comparison and the merged tip run them all.
- The notes file holds the two filters. Per commit: every census and every test that builds the emitter by hand; MEMBERS-16 and MEMBERS-18 also run `TypeSyntaxMapperTests`. At a phase close, and for a commit that touches parentheses, precedence or tokens, the phase filter, which adds three classes (1,431 passed, 0 failed, 0 skipped in 5 min 10 s).

## Issues to Close

- None. The pass closes no issue; T2 files what it finds.

## Class trackers this plan may post cells to

- #2443 — the emitter inspects semantic types instead of reading a recorded fact — the Rule 2 seeds, as one comment.
- #2697, #2703 — CodeGen classes a verified seed may belong to; for any other class the lead finds the tracker at T2, or files where contract §10 allows. No implementer runs `gh issue create`.

## Revision log

- @ f8cefb520 — revised before the first pass: D3's owner door replaced by the owner's ruling.
- @ d1d8c8769 — revised after the 1st pass (NEEDS REVISION, Dimension 4, Dimension 7; also 3, 5, 8, 9): T1 in process, comparing trees; D3 extended; D6 to D9 reworded; one serial lane; K2 to K7 in one form each; 8 candidates dropped.
- @ cd292e50d — revised after the 2nd pass (NEEDS REVISION, Dimension 4; also 5, 7), no third pass (`## Scope`): T1's routes and stale-build rule (R1); D9's merge clause, D4 (R2); D1's surface by reflection (R3); D3 by construct, removed lines checked (R4); D2's reach rule, T3 and T7 coverage (R5); D8 per node, OPS-8 excepted (R6); D5 to D7 (R7); T3b and a gate per phase.

## Implementation Checklist

Lane `claude/simplify-codegen`, cut from the plan branch's tip def71304d while its pull request is open. Base 36edef5c3; baseline 89623/0/10 @ 36edef5c3 (measured, run 51317672198). T3b's scratch build is a local stack with one commit per candidate; the lane replays it, each commit gated as D2 says.

- [x] T1 recorder, M1 to M8, A/A — test agent: 9e1b231f0, hardened 9b3de7863
- [x] T2 ledger seeds filed or commented, then the findings of every review — lead: 25 new issues #2936 to #2959 and #2961, and 103 tracker comments
- [x] T3 base record, probes, coverage per configuration, reach list — lead; blocked by T1. Base record 8673 inputs, 6862 units, 201 probes; A/A 0/0/0; M1 run by the lead: 92 differing, restored 0. The 14 later probes run the statements they were written for (coverage on the base)
- [x] T3b scratch stack, tip compared with the base — implementers. Order on the lane: operators and patterns, statements, modules and types, class members, mapper, precedence, then expressions (the notes list expressions earlier); the tested tree is the landed one
- [x] T4 Phase 2, 11 candidates, the comment commit and the review's fixes: 3bdf307f8 to 8118dcba0; gate 89692/0/10 @ 8118dcba0 (measured, run 51492808990)
- [x] T5 regeneration checks: clean after T4 and at the close of Phases 2, 3 and 4 (`regenerate_spy_stdlib.sh --check`, `regenerate_spy_tests.sh --check` at 8aa291749)
- [x] T6 Phase 3, K2 to K7: 5fc9b09e3 to 6b7c5f967; gate 89692/0/10 @ 6b7c5f967 (measured, run 51492924651)
- [x] T7 reviews: Phases 2 and 3; Phase 4 by 14 reviewers, 344 sites, about 4,650 programs. No change of output or diagnostics found; comments corrected (8118dcba0, 7c369245f) and the wording of five commit bodies
- [x] T8 Phase 4: 57 candidates 05d134f99 to 70d03ea83, the review's comment fixes 7c369245f, the simplify pass 8aa291749; gate 89703/0/10 @ 8aa291749 (measured, run 51515499128)
- [x] Per-commit gates run on CI since 4c2277bc5: one job per commit on a throwaway branch `claude/scg-ci-*`, a mutant (M1) refused in each run with 92 differing inputs; a commit landed only with the tree CI tested (runs 51490081200, 51501733177, 51504863427, 51508030448, 51509534305)
- [x] T9 `origin/dev` is still 36edef5c3 at the close: nothing to merge, and the base record is the second base; M1 refused in the last run (51509534305); OPS-12's member-access mutation repeated by the lead: 7 red, restored 67 passed
- [x] T10 pull request antonsynd/sharpy#2960. Independent review @ 8aa291749: merge, 1 finding applied (a27dca7a7); Codex review @ 8aa291749: 4 findings, 0 applied, reasons in the pull request. The merge is `/verify-implementation`'s

## Implementation Verification Record

**Plan:** `docs/process/plans/plan-fc5ee1.md` (stamp: none. Line 1 says "DRAFT, not verified": the owner adopted pass 2's revisions without a third pass, "Adopt all & revise"; Adequacy: N/A)
**Tier:** full, Agents 1 to 4 (contract §12)
**Auditors:** completeness, regression, guards (class cure) and sibling cells: completed. Beside them three source readers (statements, expressions, declarations) and a differential fuzzer: completed. Codex gpt-6.2-sol @ 0c662e0f7: 7 findings, 1 reproduced; on the fixes (two passes): 10 findings, 6 applied, 4 dismissed
**Branch:** `claude/simplify-codegen` · **Pull request:** https://github.com/antonsynd/sharpy/pull/2960
**Scope:** `be617c261..576f4fe9b` (90 implementation commits, 4 of them the plan file's; 3 remediation commits, test code only). Product code at the base equals `origin/dev` 36edef5c3
**Verified on:** 2026-12-24

### Identity (the plan's contract, D1): not refuted

- **Fresh recording on CI:** base 5864167d4 (the recorder with the base's product code) against tip 0c662e0f7: 8673 inputs, 6862 units, 201 probes, 0 differing, 0 missing, 0 problems; `diff -r` of the two records is empty too (run 51530111252). A/A of the base: 0/0/0. Repeated with the corrected recorder on both sides: 0/0/0 (run 51552443656).
- **Mutants of the emitter in the same jobs:** 5 are seen (usings order 6286 inputs, type of a token's value 13, a warning's column 2, a change only the REPL's options reach 235, a public type 2 problems) and a dropped dataclass default 16. Four give 0 differing: two change only elastic trivia, which is not recorded and does not change the text; one changes a log line that no input reaches; one breaks a lone half of an interface property, a shape the parser never builds.
- **Outside the corpus:** 0 real differences in 1,235,299 generated programs (1,180,207 emitted; runs 51539390553, 51543990931), in the 20,415 sources in 101,982 configurations, on 26 projects over every CLI route, and in more than 6,000 programs written against the merged sites. Differences seen in a single run are the hash-order output that the base has too (#2914); each was run again until both sides showed a common output.
- **Reach:** of 1,325 counters on changed lines at the tip, the recorder's corpus runs 1,293, and 1,304 with the generated programs. The other 21 were judged by reading.

### Completeness (Agent 1)

| Status | Count |
|--------|-------|
| DONE (evidence cited) | 98 candidates: 68 with a commit of their own, 22 folded into one, 8 dropped with a reason |
| Was PARTIAL (now fixed) | 1: T2's counts in the checklist (25 issues and 103 comments, not 24 and 92) |
| Was MISSING (now fixed) | 0 |
| DIVERGED (acceptable, why) | 1: D3 allows no fixture edit, and a27dca7a7 corrects one comment that named a deleted method; no expected value changes |
| Unresolved | 1: the coverage runs of T3's control and of T7's review points have no recorded result; the fuzzer's own coverage above stands in for them |

Issues to Close: none in the plan.

### Regressions (Agent 2)

- **Baseline @ HEAD:** 89703 passed, 0 failed, 10 skipped @ the merge ref of 0c662e0f7 (measured, run 51523736426)
- **Post-remediation @ FINAL:** 89719 passed, 0 failed, 10 skipped @ the merge ref of 576f4fe9b (measured, run 51556584527); Python Build Tools green (run 51556584493). The 16 more are the new cases
- **Regressions found (red @ HEAD, green @ BASE):** 0
- **Pre-existing reds (red at both):** 0
- **Expectation changes in range:** 0 `.expected`, 0 `.skip`

### Attribution (control run)

- **Control @ BASE:** 89623 passed, 0 failed, 10 skipped @ 36edef5c3 (measured, run 51317672198)
- No red to attribute. The 80 more tests are 84 added and 4 removed (one renamed, three of deleted methods)

### Class contract status (Agents 3 + 4)

- **Violated contract:** none; the plan's contract is D1. The matrix (route × options × layout × spelling) was built by Agent 4
- **Standing harness:** `EmittedCodeIdentityTests`, green, added by this plan
- **Allowlist delta:** `emitter-inspection-allowlist.txt` 214 to 209 rows, 649 to 599 sites; 0 added, 0 raised, 0 stale
- **Cells probed / passed / failed:** 18 rows of routes and options / 17 / 0; one says nothing about the emitter (both lexers refuse tabs)
- **Seam-or-arm verdicts:** every merged rule is at one seam; 0 ARM
- **Refusals by direction:** none is new

### Guards mutation-tested (Agent 3)

- **Refuted: "no census edit weakens a guard".** Constructs and lowering code had moved into helpers where `SinkPushingTotalityTests` and `EmitterBannedTokenScanTests` no longer saw what a new caller does. Fixed in 3780f7c9a.
- **Red when broken:** 33 of 52 recorder mutants, 14 of 27 precedence mutants and 28 of 33 census plants at 0c662e0f7. After the fixes, 32 of 32 mutants of the changed rules (run 51555064460), restored 194/0
- **Vacuous / inverted / inert:** 15 recorder rules and 3 precedence slots had no case, and the recorder merged lone surrogates; fixed: all of these. Left: equivalent or unchanged code (P10, P11, P15, P18 to P20, P22 to P24, P27; R05, R07 to R09, R52), and R36, the wiring of the stale-build check, which only a recording runs
- **Absence assertions given a positive control:** 0 needed
- The old and the new precedence check agree on 61,958 generated trees

### Architectural Review (Agent 3, Section B)

- **Critical:** 0 · **Warnings:** 0 · **Suggestions:** 0. `BuiltinNames` comparisons 102 at both ends; `Semantic/` is unchanged

### Generated artifacts

- Regenerated at 0c662e0f7: spy stdlib, spy tests, stdlib docs and oracle ledger, no diff; the remediation changes no product code · staleness gate @ FINAL: clean

### Fixes Applied

| Commit | Description | Category |
|--------|-------------|----------|
| 3780f7c9a | give two emitter censuses their reach back; three rows that hid #2939 and #2240 are known red now | guard-fix |
| cd859fae5 | pin the operand slots a conditional cannot tell apart | guard-fix |
| 576f4fe9b | close the gaps in the emitted-code recorder | guard-fix |

Second independent review of these fixes: merge; 5 findings, all applied.

### Issues Created (one per class, contract §10)

None. Two cells of the base went to their trackers as comments: a parenthesised package prefix, `(a.b).c.Z`, on #2414, and a hoisted guard before a string-backed enum check on #2240.

- Ledger: cells recorded 2 → issues filed 0 → tracker comments 2 → deviation rows 0; the ledger's own 2 lines are the census gaps fixed above
- **Round ratio:** filed 0 / closed 0; open per lane: silent-wrong 121, ice 117, false-refusal 88, missing-refusal 19, runtime-throw 15, message 11, tooling 56

### Unresolved Items

- T3's and T7's coverage results are not on record (above)
- The recorder does not record elastic trivia, and it compares nothing unless `SHARPY_EMIT_IDENTITY_*` is set: a green CI is no proof of identity for a later change
- Nothing forces a future helper onto the roster of `SinkPushingTotalityTests`; it is complete today

### Files Changed

`git diff --stat be617c261..576f4fe9b`: 305 files, 12664 insertions, 5345 deletions. `src/Sharpy.Compiler/CodeGen/`: 32 files, 2171 insertions, 5201 deletions. The rest is test code: the recorder, its 201 probe programs, census rows, and one comment in a fixture; and the plan file.
