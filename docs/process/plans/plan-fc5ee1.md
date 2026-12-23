<!-- Verified by /verify-plan on 2026-12-23 @ cd292e50d -->
<!-- Verification result: NEEDS REVISION -->
<!-- Adequacy: N/A -->
<!-- Scope: ONE-GROUP · Generator: not-required -->

# SCG — CodeGen simplification: one rule spelled once in the emitter

## Context

Round 2 of the simplify pass (#2884, #2910, #2912, #2913, #2921) left `Semantic/`, `Lowering/` and `CodeGen/` out, because contract §12 (c) makes any group there `full`. This plan takes `CodeGen/` first: 31,533 lines against `Semantic/`'s 93,314, four public types, and the one stage whose whole output is a syntax tree a machine can compare.

## Current State

Measured @ 36edef5c3 (the plan branch's code):

- **Size:** `src/Sharpy.Compiler/CodeGen/`, 42 `.cs` files. Public: `ICodeEmitter` and `EmittedTreePrecedence` (with `OperandSlot` and `Violation`).
- **Work list:** `docs/process/plans/notes-plan-fc5ee1-candidates.md`: 98 candidates, each re-read against D1 to D9: 68 land on their own, 22 inside a class or another candidate, 8 are dropped. What remains is about 3,000 lines: 819 net for the six classes, measured on scratch copies, the rest estimated.
- **Pins:** 43 test classes open `CodeGen/` source (the notes file's census list, with the command that finds them). The largest, `emitter-inspection-allowlist.txt`, holds 214 exact per-file counts and fails in both directions.
- **Oracle:** nothing in CI compares emitted C# for the whole corpus. A scratch prototype of T1's recorder took 49 s for one pass over 4,115 inputs in the suites' own configuration (2,924 fixtures that emit, 1,189 that do not, and the stdlib and spy-test projects with 180 units). Two records of one compiler differed in 2 inputs, both only in the order of diagnostics between files.
- **Per-commit filter:** 1,395 passed, 0 failed, 0 skipped in 2 min 54 s.

## Scope

- **Group:** SCG — CodeGen simplification (no charter row; chores riding along: none)
- **Tier:** full (c: the seam is `CodeGen/`) — derived, not ruled (contract §12)
- **Alone:** no — by contract nothing printed or emitted changes; a candidate that would change either is dropped (D1)
- **Gates:** 1
- **Generator:** not required by §11 (no Defect Class matrix); T1's axes are closed by reflection
- **Filing:** cells outside the contract go to the findings ledger; the lead files by class (contract §10)
- **Work list:** the notes file holds each candidate's form, sites, census edits, probe and order; this plan holds the decisions
- **Override (scope):** none

## Defect Class

Defect Class: N/A — no bug input. The pass is a behaviour-preserving refactor; its contract is D1 and its harness is T1.

## Adversarial Review (pre-mortem)

- **Inert or wrong:** two copies that look alike differ in one argument, and the helper keeps one. The corpus may not reach the other: a tree-only change to three `with` and loop sites showed in 1 of 4,115 inputs, and K3 without its dunder guard changed none of the 123 async and generator fixtures that emit. Hence D2's probe programs, which stay in the repository.
- **The comparison could lie:** both compilers crash alike, a leg stops emitting, or the base is compared with itself. T1 fails on each (M3 to M6).
- **Same text, different tree:** `Identifier("@x")` and `EscapedIdentifier("@x")` print alike, but the source-generator path hands the tree to Roslyn unparsed (every other route parses the text again). T1 compares token value text and node kinds (M2).
- **Order is output:** generating operands in another order renumbers fresh names (D4).
- **Blast radius:** `Sharpy.Compiler.Tests`, `Sharpy.Stdlib.Tests` and the spy tests through regenerated C#, `Sharpy.Cli.Tests`, `Sharpy.Lsp.Tests` (`FrontEndParityTests` builds the emitter), `Sharpy.Compiler.Benchmarks` (compiles against it).
- **Generated artifacts:** none may move (T5, Phase 5).
- **Other sessions:** the lane merges `origin/dev` before the gate and compares again on a new base (T9).

## Design Decisions

No decision adds a behaviour, so none has a layer-ladder rung.

- **D1. The contract is identity.** For every input: the emitted C# (tokens with their value text, trivia, node kinds, member order, `#line` directives, using lists, generated names) and the diagnostics (code, text, position, and their order within a file) are the same before and after. The exit code and the rendered text are decided outside `CodeGen/` from those facts. Predicate: T1 reports 0 differing inputs between base and tip; `git diff <base>..<tip> -- src/Sharpy.Compiler/CodeGen/ICodeEmitter.cs` is empty; no changed line of the `CodeGen/` diff declares a `public` or `protected` member (control: the same search over the whole of `EmittedTreePrecedence` finds its public declarations).
- **D2. One candidate or class, one commit, in the notes file's form.** Before the commit: build `src/Sharpy.Compiler.Tests`; T1 over the whole corpus and every probe so far, against the base; the notes file's per-commit filter. A difference is never repaired by adapting the helper until it goes away: the candidate is narrowed to the sites that agree, or dropped, and the difference goes to the ledger. A form that is not in the notes file lands only after a skeptic that did not write it has attacked it. Predicate: every commit body names the candidate, its probe, the T1 counts, the filter's counts and each census edit with its letter.
- **D3. A census follows the source; it never grows.** Allowed, in the commit that causes them: (a) a count lowered because a counted site was deleted or merged; (b) a line-exact exemption re-pointed at the same token after lines moved; (c) a roster entry removed with its member; (d) roster rows re-keyed to the helper that replaces the members they named: every added row names that helper, and more rows go than come; (e) the unit tests of `TypeSyntaxMapperTests` that call only the mapper methods MEMBERS-18 deletes, deleted with them; (f) a census's own wording (test name, doc comment, reason string) where it states a lowered count or a removed member. Not allowed: a raised count, any other added row, a changed expected value of a behaviour test, any `.expected*` or fixture file. New test cases that pass on the base are not census edits (T1's class and its probes; the nine flagged trees of OPS-12). A candidate that needs more is narrowed or dropped. A census is a class on the notes file's list, which its command re-derives. Predicate, per commit and over the lane: the notes file's two diff commands print only allowed paths, and every `+` row of a census file is one of (a) to (f). **Owner rulings, 2026-12-23** (no comment link; to be lettered at the next `/batch-issues`): (a) to (c) "Allow census edits"; (d) and (e) "Extend the ruling"; (f) "Yes, keep it true"; more than one row under (d) "Yes, if rows fall".
- **D4. A shared builder takes finished syntax.** A helper introduced here receives syntax its callers already built (`ExpressionSyntax`, `TypeSyntax`, `StatementSyntax`, `SyntaxToken`), or plain AST and string values it reads without side effect (a docstring, a type-parameter list, a parameter name); it generates no operand unless every copy it replaces did so in the same order. Callers keep their generation order, sink pushes and using registrations. Predicate: the commit body answers the notes file's **Differs** line, one clause per difference.
- **D5. Spellings stay apart.** The caller passes the finished name (`global::` or plain) and the finished identifier token; explicit parentheses, argument labels and `ref` stay at their sites. Predicate: no helper of this plan chooses between `Identifier` and `EscapedIdentifier`, or between the two qualifications.
- **D6. No new helper file.** A helper stays beside the code it generalises when one file or group uses it; one that all of `CodeGen/` uses joins the existing block of static syntax helpers in `RoslynEmitter.cs` (from `WrapInIEnumerable` to `EscapedIdentifier`), which cannot move, because its raw parses are exempt only under that file name. The notes file names each home. A helper that names a counted identifier (a symbol or semantic type, `TaskType()`, `NullableType(...)`) lives in the file whose row already counts it. A body taken out of a file that `EmitterBannedTokenScanTests` walks from a root is searched for that test's tokens first: moved out, it is no longer walked, and nothing turns red. Predicate: the commit body gives the allowlist rows before and after, and "no walked token in the moved body" where it applies. `RoslynEmitter.TaskType()` written with its class name escapes the scanner and is not a way to place a helper.
- **D7. Names a test reaches stay.** `GenerateExpression`, `GenerateBodyStatement` and `GenerateComprehensionIterator` are called by reflection: name, signature and class stay. Any other rostered member keeps its name, and its file where the roster's key holds one, unless the commit makes a D3 (c) or (d) edit. A member is dead when the solution builds without it (0 warnings) and no string literal under `src/` or `build_tools/` names it as a member; a word search only finds candidates, since `IsCollection` and `SharpyName` have living namesakes.
- **D8. No new per-node allocation.** Where the replaced code allocated none, a call to a helper allocates no delegate, closure, array or boxed value. This holds for helpers this plan adds and for existing ones it routes a site through; hence fixed-arity overloads in K4 and K5. Checked by T7's reviewer: the allocation gate runs on `mainline` only.
- **D9. No type or lowering decision moves or is added.** The Rule 2 sites and the defects the reviewers found are ledger seeds: fixing one changes output. A helper may branch on the syntax it is given, or be a predicate over a source name or a lookup that returns an AST node, if it reads no symbol and no semantic type and its callers decide on the answer. A duplicate decision may be deleted in favour of an existing member that already makes it identically (EXPR-7, EXPR-11, EXPR-24). OPS-10 shares construction only. Hoisting state stays as it is: K2's two instance helpers reach it through `HoistEvaluation` alone.

## Implementation

One serial lane, `claude/simplify-codegen`, cut from `origin/dev`. Every build waits on one lock and 15 of the 28 files Phase 4 touches belong to two or more groups, so parallel chains would save no build time and would collide on lines and on census rows. At about 5 minutes of build, record and filter each, the 77 commits cost about 6 to 7 hours of machine time.

### Phase 1: harness and ledger

**Goal:** a committed old-against-new comparison, and the noticed defects filed.

**Acceptance:** M1 to M6 recorded; an A/A comparison of the base reports 0; every seed has its destination.

#### Tasks

- **T1. The recorder**, one test class beside the emitter tests in `Sharpy.Compiler.Tests`. It touches no product code, so the compiler built at its commit is the base.
  - **Inputs:** `FixtureRoots.All` through `FixtureDiscoveryHelper` (its entry rule, skips and features), `src/Sharpy.Stdlib/spy/stdlib.spyproj`, `src/Sharpy.Stdlib.Tests/Spy/tests.spyproj`, and the probe directory. Each compiles the way its suite does and stops after emission.
  - **Configurations:** the suite's own, and one pass over the single-file fixtures with `TargetsTestHost` and `EmitLineDirectives` both off (the REPL; the CLI keeps `#line` directives on). Totality: the settable properties of `CodeGenContext`, read by reflection, are each mapped to the values the record must contain (the two switches, entry point, package init, and a namespace that is absent, simple and dotted) or to a reason why not; an unmapped property or an unseen value fails.
  - **Record per input:** every unit's text with `#line`, a digest of token kinds, texts and value texts, a digest of node kinds, the diagnostics grouped by file and in order within one, paths normalised; plus the hash of the compiler assembly.
  - **Compare:** fails naming each differing or missing input. It refuses two records of one assembly hash unless an A/A run is asked for. It fails on either side when the driver throws, when a diagnostic is SPY0900 to SPY0999 (the base has none), or when an input with an `.expected` emits nothing.
  - An environment variable turns recording on. Always on: the totality assertion, compare's own cases (M3 to M6), and every probe emits at least one unit. The class holds no integer pin, so `corpus-pin-inventory.txt` needs no row.
  - **M1** (text): qualify `WrapInIEnumerable` with `global::`; the prototype showed 39 inputs. **M2** (tree): `EscapedIdentifier` to `Identifier` at the loop variable's declarator (`RoslynEmitter.Statements.ControlFlow.cs:735`); 1 input, equal text. The corpus reaches no escaped name at that file's four other user-named declarators. **M3:** one `#line` moved, one diagnostic's column changed, or one of a file's diagnostics reordered. **M4:** an input missing on one side, or a feature flag not passed. **M5:** a throw, or SPY0909, on both sides alike. **M6:** one hash on both sides. Each goes red; the unchanged pair and the A/A pair stay green.
- **T2. The ledger seeds**, by the kind the notes file gives each. 42 defects: the 35 already shown at the base are filed by class or join the open issue the row names; the other 7 are tried with `run`, by direction (contract §3). 8 Rule 2 sites: one comment on #2443. Comment-only rows: T4.
- **T3. The base:** a worktree at the merge base with T1's class in it, built once. It is the reference for every comparison, and it records each new probe before the changed compiler does. A lost container costs one rebuild and one record.

### Phase 2: dead code

**Goal:** delete what nothing reaches, so that no later commit merges it.

**Acceptance (also for Phases 3 and 4):** T1 0 differing inputs at the phase tip; the per-commit filter at every commit and the notes file's phase filter at the tip, 0 failed; the allowlist only shrinks; build with 0 warnings; the review of T7 answered.

- **T4. MEMBERS-1, DECL-12, DECL-2, MEMBERS-19, DECL-10, STMT-15, EXPR-8, EXPR-26, MEMBERS-18, MEMBERS-5, OPS-1**, then one commit that corrects the stale comments the notes file lists.
- **T5. Regeneration check**, after T4's first commit and at every phase close: `regenerate_spy_stdlib.sh --check` and `regenerate_spy_tests.sh --check` with `SHARPYC` set to a freshly built `sharpyc` (unset, they start an unserialised `dotnet run`).

### Phase 3: classes that span file groups

**Goal:** one helper set per class, for all of `CodeGen/`, before any per-file candidate touches the same lines.

- **T6. K2** (initialised local declaration), **K3** (async and generator return type), **K4** (declaration epilogue), **K5** (static helper calls), **K6** (receiver parameter), **K7** (Optional and Result construction), in this order, K4 in three commits and the others in one each. The merged form is in the notes file's class section. Each was applied to a scratch copy and attacked by a skeptic; against the base, in the suites' configuration, K2, K4, K5 and K7 showed no difference in trees over the whole corpus, K3 and K6 none in text over their probes and selected fixtures. The six have not been built together.
- **T7. Phase review**, for Phases 2, 3 and each file block of Phase 4: a reviewer that wrote none of it reads the diff against the notes file and D1 to D9. A `fix` verdict is fixed on the lane; a difference from the base is never recorded as "known".

### Phase 4: per-file candidates

**Goal:** the remaining candidates, one commit each, in the notes file's order: operators, patterns, statements, expressions, modules and types, class members, type mapper, `EmittedTreePrecedence`.

- **T8. One implementer per file block, one block at a time.** OPS-12 comes last: nine flagged trees join `EmittedTreePrecedenceTests` first and pass on the old walkers (eight as `CrossCheckCases` rows, the interpolation hole as a fact of its own, because it survives a reparse); then the rewrite, with one mutation per case (case dropped, red; restored, green). The corpus has no violation, so T1 cannot see a dropped case.

### Phase 5: assembly and gate

**Goal:** one gate on the merged tip.

**Acceptance:** T1 0 differing inputs twice: the lane's tip against T3's base, and the merged tip against a second base built at the merged `origin/dev` commit; M1 repeated on the merged tip, red; both regeneration checks clean; D3's lane predicate; `/ci-gate` `passed/failed/skipped @ sha (measured)`, or on exit 3 the local fallback (`.claude/scripts/dotnet-serialized test --filter "Category!=Benchmark" --logger "console;verbosity=normal"`); a control run at the base for every red; lines removed, measured.

- **T9. Merge `origin/dev`**, build the second base, compare, gate.
- **T10. Independent review and Codex review** as `docs/process/README.md` says; the PR body carries the per-commit table and every candidate dropped in flight with its reason.

## Testing Strategy

- No fixture is added and none changes. The corpus, the snapshots and the regeneration checks are the tests, and T1 compares them old against new.
- **Probe programs** are committed in T1's probe directory, named by candidate, outside `TestFixtures`. Each reaches every merged site, in the configuration the notes file gives (plain, test host, library, project, stdlib import). Every later comparison and the merged tip run them all, which is where two commits to one method are first seen together.
- The notes file holds the two filters. Per commit: every census and every test that builds the emitter by hand. At a phase close, and for a commit that touches parentheses, precedence or tokens, also `ReparseEquivalenceConformanceTests`, `GenerateExpressionReentryTests` and `CorpusPinInventoryTests` (1,425 passed, 0 failed, 0 skipped in 5 min 32 s).
- `Sharpy.Compiler` targets net10.0 only, so netstandard2.1 is not involved.

## Issues to Close

- None. The pass closes no issue; T2 files what it finds.

## Class trackers this plan may post cells to

- #2443 — the emitter inspects semantic types instead of reading a recorded fact — the Rule 2 seeds, as one comment.
- #2697, #2703 — CodeGen classes a verified seed may belong to; any other class gets the tracker the lead finds at T2, or a new one where contract §10 allows. No implementer runs `gh issue create`.

## Revision log

- @ f8cefb520 — revised before the first pass: D3's owner door replaced by the owner's ruling ("Allow census edits", 2026-12-23).
- @ d1d8c8769 — revised after the 1st pass (NEEDS REVISION, Dimension 4, Dimension 7; also 3, 5, 8, 9): T1 is an in-process recorder that compares trees, not a command-line tool (F1 to F11, F25); D3 extended by the owner's three further answers and its census list derived by a command (F12 to F14); D6 drops the new file (F16); D7 to D9 reworded (F14, F18, F19); one serial lane replaces the five chains (F15, F17, F24); K2 to K7 have one merged form each, tried and attacked (F8, F16); every candidate re-read, 8 dropped; per-commit filter, regeneration and gate steps added (F20 to F22); seeds split by kind (F23).

## Verification Summary

**Result:** NEEDS REVISION (Dimension 4; also Dimensions 5 and 7)
**Adequacy:** N/A (no bug, ICE or regression input)
**Verified on:** 2026-12-23 @ cd292e50d (code identical to 36edef5c3)
**Plan file:** `docs/process/plans/plan-fc5ee1.md`; work list `docs/process/plans/notes-plan-fc5ee1-candidates.md`

This is the 2nd pass of 2 (R-LW). No candidate was refuted: every scheduled group was applied to a scratch copy, and none changed an emitted tree, text or diagnostic where it was compared. What fails is the wording of six decisions and T1's configuration list. Read literally, they forbid scheduled work or miss a route the plan says is covered. Findings R1 to R7 each change a decision, so none is deferrable.

### Paraphrase
- **Changes:** remove duplicated code in `CodeGen/` without changing any output. First build an in-process recorder (T1) that compares emitted trees, text and diagnostics, old against new, over the whole corpus. Then make 77 commits on one serial lane from the notes file: dead code, six cross-file helper classes (K2 to K7), per-file candidates. Census tests are edited only as D3 (a) to (f) allow. Defects found on the way are filed, not fixed. Then merge `origin/dev`, record a second base, run the gate and the reviews. · **Today:** 31,533 lines in 42 files spell the same syntax-building rules in many places, pinned by 43 source-reading census classes; nothing in CI compares emitted C# for the whole corpus. · **Could not paraphrase:** none

### Findings that need a decision
Labels are against the pass at d1d8c8769. Each gives the recommended answer.

- **R1. T1 records no input the way the CLI compiles it** (error; re-opened, F7 and F25). The CLI runs with the test host off, `#line` on, an entry point and no namespace. T1's two passes hold no such record, and its second pass matches only the REPL. Probe: a mutation of a `#line` directive on that route gave 0 differences in T1's two passes and 46 with a CLI pass added. **Recommend:** make the second pass the CLI's configuration, add a small pass with both off for the REPL and one source-generator program, and assert totality over the (host, lines, entry, namespace) tuples of the named routes. Each probe states its configuration, defaults to the CLI's with Core and Stdlib referenced, and the recorder asserts it.
- **R2. D9 and D4 forbid helpers the work list schedules** (error; new). K7, EXPR-9, EXPR-10, OPS-2, OPS-4, OPS-9, OPS-11, DECL-13, DECL-16, STMT-13 and MEMBERS-7 put a symbol read, a recorded fact or operand generation inside a helper. DECL-9, EXPR-6 and OPS-3 are missing from D9's closed list. **Recommend** one clause in place of the list, referred to from D4: "Identical copies of a read, a test or a name choice may be merged in one helper, new or existing, when every copy read the same fact on the same input at the same point, no caller gains a read or a decision, and no census count rises."
- **R3. D1's public-member predicate is red on MEMBERS-18** (error; new). It deletes five `public` members of `internal` types; the named search prints all five. **Recommend:** compare the public and protected members of the exported types of the namespace by reflection, with `EmittedTreePrecedence` as the control.
- **R4. D3 (c) and (d) are worded by member, not construct** (warning; new). EXPR-1, EXPR-11, STMT-6, STMT-7, OPS-2 and OPS-8 re-key a row whose member stays, which the text forbids although row counts fall. The predicate also reads only `+` rows, so a deleted `[Fact]` or assertion is not seen. **Recommend:** "re-keyed to the helper that now holds the construct they listed", the same for (c), and classify `-` rows and root build files too. The owner's "Extend the ruling" already covers the intent.
- **R5. Nothing measures whether a merged site is reached** (warning; new). The K2 declaration at Assignments 569 and EXPR-10's two keyword tails are reached by no corpus input; both were found by hand. **Recommend:** D2 gains one scratch build with a marker at each merged site, and its predicate gains "merged sites reached / not reached".
- **R6. Three forms break D8** (warning; new). EXPR-4's `TupleOf(IReadOnlyList<ArgumentSyntax>)` makes an array for a 1-element tuple, MEMBERS-11 sends singletons through a list, and OPS-8 returns a list. **Recommend:** `TupleOf` takes `IReadOnlyList<ExpressionSyntax>`; limit D8 to per-expression paths for the other two.
- **R7. Four smaller wordings** (notes; new). D6's placement rule disagrees with homes the notes name (`LinqCall`, EXPR-4, EXPR-22, MEMBERS-6, MEMBERS-12, OPS-11): let the notes file's home win. D7 calls the methods of MEMBERS-18 alive because their unit tests call them: add "apart from the unit tests D3 (e) removes". D2's predicate cannot hold for the comment commit: it reports T1 and the filter only. D5's predicate bars a helper that fixes the one spelling every copy used: allow it.

### Corrections Made
Plan body:
- Context: "two public types" → "four public types".
- Current State: 49 s is one pass in the suites' own configuration, not both passes.
- Pre-mortem: the REPL parses the text again; only the source-generator path hands over the tree.
- T1: "both off (the CLI and the REPL)" → "(the REPL; the CLI keeps `#line` directives on)". The missing CLI pass is R1.
- M2: "three local declarations" → the loop variable's declarator (`RoslynEmitter.Statements.ControlFlow.cs:735`), the only one the corpus reaches.
- T2: "36 defects, 28 shown, 8 open" → 42, 35, 7.
- T6: K3 and K6 were compared as text only, all in the suites' configuration, and the six were not built together.
- T8: nine rows → eight `CrossCheckCases` rows and one fact.
- Phase 5: the fallback command gains its `--logger`.

Work list (its own commit): census row 10 (7 routes); K2 to K7 header; K4's line split, pin and After; K5's out list and `Math.Round` sentence; the DECL-9 and DECL-13 totals; one owner for the comment at Methods 422-425; probes of K2, DECL-6, MEMBERS-12, MEMBERS-13, MEMBERS-16, EXPR-1, EXPR-10, EXPR-11, EXPR-24, DECL-16, OPS-2, OPS-12, STMT-3 and STMT-10, which named programs the compiler refuses or a configuration that does not reach the site; six defect seeds added, one moved from open to shown.

### Adequacy
- N/A. The Defect Class section says so and is right: no input is a bug.
- **Layer:** no decision adds a behaviour; none needs a rung.

### Scope & convergence
- **Group:** one · **Alone:** yes, required · **Gates:** 1, plus two T1 runs at the end
- **Generator:** not required. T1 is a differential over an existing corpus; no matrix is named.
- **Trackers named:** #2443, #2697, #2703 (open; also #2383, #2400, #2402, #2817 in the seeds) · **Fidelity rows:** none needed
- **Convergence:** not CONVERGED. R1 to R7 change a decision's predicate or T1's configurations. A further pass runs only if the owner asks for one.

### Falsifiability
- M1 (text): named; reproduced, 39 inputs. M2 (tree): named; reproduced, 1 input with equal text.
- M3 to M6: named; not run, because T1's compare does not exist yet.
- T1, `#line` on the CLI route: MISSING. Expected: change one directive on that route; red only once R1's pass exists.
- T1, an input that emits nothing on both sides: MISSING. Expected: drop one fixture's reference on both sides; today green.
- T1, a feature flag dropped on both sides: MISSING. Expected: clear the `Features` mapping; today green.
- OPS-12: 15 mutants, all red; old and new `Violations` equal over 7,400 kind pairs. The interpolation hole cannot be a `CrossCheckCases` row (1 failed of 1,407 when it was).
- Exemptions: none is the subject. Positive controls: D1's search has one, but reads the wrong set (R3).

### Warnings
Each can be fixed in the revision without a ruling; the catcher is named.
- T1 should require every project, and every fixture with no `.error`, to emit; treat SPY0524, SPY0550 and SPY0599 as compiler failures, since they sit outside 09xx; and place `.runtime-error` fixtures. (new; caught by the second T1 row above)
- Map `CodeGenContext.Features` to every CodeGen-scoped flag, and split "always mapped" from "seen while recording" in the totality rule. (new; third row above)
- Hashes of the built assembly differ between worktrees of identical source, and an unrebuilt lane passes. Record source checksums as well. (new)
- Say that the raw tree is captured through `ICodeEmitterFactory`, and that token value type counts. The order of diagnostics between files varies from run to run (2 inputs, A against A), so compare within a file only. (new)
- T1's own class may match a pattern of the corpus pin inventory: run that test at T1's commit. (new)
- `EmittedOptionalConstructionConformanceTests` and `StaticInitializerCensusTests` build the emitter but are outside the per-commit filter. (new)

### Missing Steps Added
- A background `/ci-gate` at the close of each phase; the plan runs the whole solution only at the end. (new)
- One scratch build of Phase 2, K2 to K7 and Phase 4 together before T4 starts. (new)

### Unchecked Claims
- The stacked state of all 77 commits in Order, and each commit's own state: only groups were built, each against the base.
- The comment commit: its ranges were read, not applied.
- The phase filter, the excluded sweeps, both regeneration checks and the whole solution on an edited tree: not run. The base builds with 0 warnings.
- DECL-16's site in `RoslynEmitter.Expressions.Access.cs`: no program was found that reaches it.
- D8 was read, not measured.
- Churn: none.

**Evidence.** Base record: 4,115 inputs. Phase 2 (11 candidates), the declaration and member batches (21), the 15 expression candidates, and the statement and operator batches: 0 differing inputs each, and the per-commit filter green except for the OPS-12 row above. The census edits as written are the ones the censuses demand. Two of 39 findings were refuted and two were duplicates. **Codex** (gpt-6.2-sol, high, read-only): 16 findings, all reproduced at least in part (6 in part only); one more reader, a completeness critic, added 7.
