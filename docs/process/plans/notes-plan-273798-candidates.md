# Notes for plan-273798 — the type checker outside member access and calls: the work list

NOT a plan. This is the work list `docs/process/plans/plan-273798.md` decides over: 85 candidates, six shared commits (W1 to W6) and three commits of comments (C1 in the product, C2 and C3 in tests), 92 commits and C2 and C3, 2,654 product lines net. Each candidate was proposed by a read-only reviewer (129 proposals), attacked by skeptics who did not propose it (one for behaviour, one for tests that pin the source, a third for everything called dead), built as one commit, and read once more by an agent that built none of it. The base is 93e125e19. What the inputs run, the gate of every commit, the mutants, the depth and the allocations are in `docs/process/plans/coverage-plan-273798.md`.

| Branch | Holds |
|---|---|
| `claude/sxc-recorder` (46fcff9bd) | the recorder, T1: 8 commits on the base, tests only |
| `claude/sxc-f1` to `claude/sxc-f6` | groups 1 to 6, each cut from the base, sharing no file |
| `claude/sxc-f7` (d8bf2a677) | the merge of the six (115045c4a), then group 7: the product tree that lands |
| `claude/sxc-f8` (fc2e08ad1) | group 7 and C2 |
| `claude/sxc-f9` (854fb1f77) | the same and C3: the tree that lands |
| `claude/sxc-c2-base-new` (a012aa540) | the recorder's tip with the two fixture texts of C2: the base that C2 is compared with |
| `claude/sxc-c3-base` (808cabbd9) | the same with the fixture text of C3: the base that C3, the tip, is compared with |
| `claude/sxc-join` (323bcca86) | `claude/sxc-f9` joined with the recorder's tip, for the whole-solution run |
| `claude/sxc-l1` to `claude/sxc-l7` | the trial as it was built; history, superseded by the above |
| `claude/sxc-ci-1` to `-53` | throwaway: recordings, gates, plants, mutants, measurements |

Fields. **Form**: what the commit does. **Sites**: line ranges @ 93e125e19 that it replaces, by script from the commit; a name `X.cs` is `src/Sharpy.Compiler/Semantic/TypeChecker.X.cs` where such a file exists, `TypeChecker.cs` is itself, any other name is a file of the compiler; "+n of this lane" counts lines that an earlier commit of the lane wrote. **Net**: product lines removed less lines added. **Differs**: what the copies did differently. **Trap**: the input or the order for which a careless form changes something. **Facts (D9)**: what a commit does near a write to `SemanticInfo`. **Census**: each edit with its D3 letter. **Scan**: what a source scan no longer sees. **Dead (D7)**: why nothing is lost. **Allocation (D8)**, **Frames (D10)**: what a commit adds. **Unseen**: what no input shows; the evidence is reading, by whom is named. **Reach**: the programs of the recorder that were written for the candidate or its mutants; the corpus reaches most of it besides. A field that is absent has nothing to say. The mutants are in the coverage file.

## Order

Groups 1 to 6 share no file, product or test (groups 2 and 7 each take a row out of `DispatchSiteInventoryTests.cs`, in different places), so their commits can be built and recorded side by side; within a group the order below is binding. Group 7 crosses the files of the others and comes after their merge, in its own order; P10.6 needs P5.1 before it.

- **Group 1**, definitions: signatures, metadata, properties, events (net 481): P2.9 `22b30a2a7`, P3.1 `1b4ecef63`, P3.5 `1766d8903`, P3.2 `cea9ec0b6`, P3.3 `a2194a5a0`, P3.4 `9764dd14e`, P3.7 `835987ab4`, P3.9 `4efe67563`, P4.5 `7d768cdd7`, P4.2 `f7cf1f38c`, P4.3 `9bd0af38b`, P4.4 `4b30df60f`, P4.1 `7a469a893`, P4.11 `2bf201ea0`, W1 `df82d1008`.
- **Group 2**, modules, best common type, declared names, scope rules (net 239): P1.1 `ccd65c3a2`, P1.2 `582d7d029`, P1.5 `96ad222dd`, P1.6 `75a04232f`, P2.3 `428710720`, P2.4 `d18192cad`, P2.5 `69ae68c86`, P2.6 `a997add86`, P2.7 `c6fa56acf`, P2.8 `2104c0675`, W2 `feaadfb41`.
- **Group 3**, operators, try and conditional expressions (net 207): P5.1 `6914592a6`, P5.4 `1694e676f`, P6.1 `7447b21bc`, P6.5 `5d0fc4c8f`, P6.7 `1e0e06ac1`, PX.6 `069edeb21`, W3 `1d6030f89`.
- **Group 4**, statements, loops, `with` (net 229): P9.1 `e16487588`, P10.1 `99ca7cf6e`, P10.2 `8ecb4474f`, P10.3 `f13484c7a`, P10.7 `5dc554978`, W4 `6514a8600`.
- **Group 5**, patterns, unpacking, literals, expressions (net 518): P8.1 `6b69fe3a1`, P8.2 `21ca4c3a6`, P8.3 `6d41d155d`, P8.4 `b7b863e17`, P8.5 `4f2ef8962`, P8.6 `3190fa00d`, P8.7 `f9aae4ae1`, P8.8 `ef51f4296`, P11.1 `1b4d1cccc`, P11.2 `338186c96`, P11.3 `871226ce4`, P11.5 `042f8c4cc`, PX.1 `35383b138`, P7.3 `092c90804`, P7.4 `715a5e401`, P7.5 `82f0ab322`, W5 `c2d66d91f`.
- **Group 6**, assignability, narrowing conditions, utilities, store conversion, leftovers of the access files (net 306): P12.1 `c980721d1`, P12.2 `4b0ddaa99`, P12.4 `706a59a69`, P13.2 `f9f8b16a4`, P13.3 `d99d9ae6e`, P13.4 `c214c5c9c`, P13.5 `e32783e2d`, P13.8 `99db44c63`, P14.1 `e63df941d`, P14.2 `5db6d7a3d`, P14.4 `17f4d4214`, P14.6 `73e85b43c`, W6 `15b5f0bdd`.
- **Group 7**, candidates that cross the files of groups 1 to 6 (net 674): P6.3 `780b40676`, P5.2 `479bef881`, P5.3 `ee372cb0e`, P6.2 `d788a282e`, P6.4 `02b881d51`, P6.6 `0493a8b2a`, P7.1 `371a4da45`, P7.2 `5d5851a46`, P9.2 `b2c0c807c`, P9.4 `0e6983710`, P9.3 `7c0bbbd0f`, P2.1 `f15f773e9`, P2.10 `e7c372792`, P1.4 `dcf031d34`, P3.8 `c416c4e66`, P8.9 `116482f6e`, P8.10 `82f0f0aad`, P10.6 `23a0bcf8e`, P10.8 `22e9dffd3`, P12.3 `c5f8cb065`, P13.1 `2cd7679d8`, P14.5 `6f4ed8154`, C1 `d8bf2a677`.
- **C2** (net 0): `fc2e08ad1`, comments in tests and fixtures that this slice or slice 2 made stale.
- **C3** (net 0): `854fb1f77`, eight comments that were false at the base already.

## The gate of a commit

One job per commit on GitHub, on a throwaway branch `claude/sxc-ci-<n>`, never merged; its only file is a workflow (`git show origin/claude/sxc-ci-47:.github/workflows/sxc-recorder.yml`). It records the base once, records every commit, compares each with the base, and runs the source-scanning classes and the unit tests of `Lowering/` and `Semantic/Validation/`. Base and commit are recorded at the same checkout path and with the same temporary folder, because the records contain both. The trial branches do not hold the recorder, so the job joins each commit with the recorder's tip by `git merge-tree --write-tree` and `git commit-tree`. On the lane that lands, T1 comes first and no join is needed. A commit of a stack is compared with the base, not with its parent, so a difference shows in the commit that made it and in every later one. The filter leaves out `ScopeMeaningDifferentialTests` and `InitializerDependencyDifferentialTests` (20 of 25 minutes): the whole-solution run holds them. It also left out, by an oversight that the verification found, `TruthinessConformanceTests` (P5.1 edits it), `LogicalResultSteerMatrixTests`, `AssignmentTargetDispatchTotalityTests`, `DeferBodyControlFlowTotalityTests` and `NarrowingFlowAnalysisTotalityTests`. These ran afterwards on every one of the 94 commits and on the base: 406 tests, all green each time (`claude/sxc-ci-53`, run 52344562865). A new gate adds them to its filter.

Green is all of: `EMIT-IDENTITY ... differing=0 missing=0 problems=0` over the full input set, the scans `rc=0`, and the coverage row of the commit accounted for. A partial comparison gates nothing.

**The trial's gates.** Each of the 92 commits against the base, all inputs, with the scan and census tests: 61 on recorder 7352ca26f (45,167 inputs, `claude/sxc-ci-25`, run 52244667449), P10.3 on the recorder's tip 46fcff9bd (45,171 inputs, `claude/sxc-ci-42`, run 52293051766), and the 30 that a late change of the stack touched on 46fcff9bd again (`claude/sxc-ci-47`, run 52308730230). A commit whose tree did not change kept its result; only its message, or a parent's, did. The runs 52244667449 and 52293051766 read "cancelled" on GitHub, because jobs that a change of the stack had made useless were stopped; the job of every commit counted here succeeded. The result of each is in the coverage file, "Per commit"; C2, C3 and the whole solution are under "Whole trees" there.

## The recorder (T1)

`EmittedCodeIdentityTests` is on `dev` since slice 1. Its variables, inputs, channels and what is unstable at the base are in `docs/process/plans/notes-plan-607bbb-candidates.md`, "The recorder (T1)"; they bind here too. This slice adds a time limit, two legs and programs; no table of facts is renamed or left out.

- **1e104f03d, a time limit.** Each input has one. An input on which the base does not finish is recorded as unanswered and left out of the comparison, by name; one that the base answers and the tip does not is a difference. The owner's ruling of 2026-12-27: a program on which the base never finishes is outside the contract.
- **b1c31d8c9, the leg `shapes`.** Projects whose symbols the compiler restores or loads instead of compiling: a cached class whose .NET base shares its simple name with another type; a path that holds the separators of the type codec (#2123); a module outside the project's sources; a referenced assembly, compiled in memory; a circular base class. Each is built once (cold) or twice (unchanged; `main.spy` edited; edited, with two errors allowed), and the outcome of the last build is recorded.
- **216607053, the leg `echo`.** A valid fixture with one more read of a name that a statement tests or binds: behind the statement, in its suites, to the right of `and` and `or`, in a lambda. So a lost or a leaked narrowing shows in the type of a later line.
- **b08e3ac12, e9cc6b1c9.** No integer pins and CRLF; a merge conflict that shows only behind an error limit.
- **c2d06a3f5 and later.** Programs `r363` to `r892` below `CodeGen/ReportProbes/`: for the report sites and branches that no input ran, for the mutants no input showed, and for the replaced statements no input ran.

**What it holds now.** 45,171 inputs and 17,802 compiled units, against 41,418 and 15,552 before; a full record of 7352ca26f has `problems=0` and `unanswered=8`, and the recorder against itself reads 0/0/0 (coverage file, "Whole trees"). Of the 341 report sites in the 21 files the record ran 270 in full, 9 in part and 62 not at all before, and runs 325 / 8 / 8 now. Of their 10,451 ranges it ran 9,502 / 251 / 698 before and runs 10,110 / 136 / 205 now. Each range that is left has an account in the coverage file.

**The three defects of b551018dc** (slice 2's G1.1, G4.3, G4.4), put back one at a time, are red in the leg `shapes`: the rows `S2` of the table of mutants in the coverage file.

**No store moves.** No candidate renames, moves or removes a table of `SemanticInfo`, `SemanticBinding` or `CodeGenInfo`, so every commit is compared table by table under one set of names. The commits that change a call of a writer say so under **Facts**; for group 5 these are P8.1, P8.5, P8.7, P11.2 and P11.3. P7.4 rewrites a call of `MarkExpressionAsErrorRecovery` only, a mark and no type.

## Census edits

Every edit of a test or census file by the 92 commits, read from the diffs; ten files. Paths are below `src/Sharpy.Compiler.Tests/`, lines @ 93e125e19. Nothing else outside `src/Sharpy.Compiler/` changes, and no merge of the lanes adds a line there. Read against the text of D3 in `docs/process/plans/plan-fc5ee1.md` and the owner's words, on record for slice 2 (https://github.com/antonsynd/sharpy/pull/2977#issuecomment-8097697701): "My 2026-12-23 rulings on census edits, D3 (a) to (f), apply to this slice too. Anything beyond them is a question for me." The same words, and the ruling on stale comments, are on record for this slice: https://github.com/antonsynd/sharpy/pull/2996#issuecomment-8152596401.

**No edit goes beyond (a) to (f), so there is no question here.** (e) is not used. No count rises, and no assertion but for its count, no theory case, scan root, scan pattern, `.expected*` or fixture file changes. The weakest reading is marked in the table (P2.5, the block comment).

| Commit | File and line | Edit | Letter |
|---|---|---|---|
| P2.5 | `Infrastructure/DispatchSiteInventoryTests.cs:442` | the row of `TypeChecker.TargetIdentifiers` goes with its switch. The member stays; the row of `InitializerCycleValidator.StoreTargetParts` (`:193`) lists the switch it reads now | (c) |
| P2.5 | the same, `:438-439` | the block comment loses "and reads a construct target's names". That clause described the row that went. The walk still reads those names, now through `StoreTargetParts`: the weakest reading of (f) in the slice | (f) |
| P3.1 | `Conformance/NameResolutionDifferentialTests.N6Stores.cs:699` | the checker's binder sites 33 to 29 | (a) |
| P3.1 | `Conformance/NameResolutionDifferentialTests.Rosters.cs:441` | `BinderSiteCensus` 69 to 65 | (a) |
| P3.1 | the same, `:440`, `:705` | a sentence of the count's history; "type parameters (13)" is (9) | (f) |
| P3.1 | the same, `:714-718`, `:1726-1730` | in both rosters five rows (`ResolveFunctionSignatureInto`, `CheckFunction`, `CheckInterface`, `CheckDelegate`, `EnterTypeBodyScope`) become one, `DefineTypeParameter(new TypeParameterSymbol)`, with their class `TypeParametersAndDelegates` | (d) |
| P5.1 | `Conformance/NameResolutionDifferentialTests.N6Consumers.cs:329-330` | the rows of `CheckBooleanAndOp` (`AndRight`) and `CheckBooleanOrOp` (`OrRight`) become one, `CheckBooleanOp`, with both narrowings | (d) |
| P5.1 | the same, `:326` | "the narrowing" is "the narrowings" | (f) |
| P5.1 | the same, `:1291` | the sites of `ApplyNarrowings` 4 to 3; the reason string says which three | (a); (f) |
| P5.1 | `Semantic/TruthinessConformanceTests.cs:845` | 13 to 10: the four sites of `and` and `or` are one | (a) |
| P5.1 | the same, `:597`, `:841`, `:844`, `:846` | the words and the sum around the count | (f) |
| P6.2 | `Infrastructure/DispatchSiteInventoryTests.cs:260` | the row of the deleted `OperandNodes` | (c) |
| P6.2 | the same, `:253-259` | the comment of that row | (f) |
| P8.2, P8.3, P11.3 | `Semantic/StoreSeamConformanceTests.cs:355` | 54 to 53, to 51, to 49 | (a) |
| P8.2, P8.3, P11.3 | the same, after `:353` | a sentence of the count's history each | (f) |
| P8.9 | `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs:330`, `:360` | the rows of `CheckComprehensionForClause` and `CheckFor` become one, `RecordIterationSourceFacts`, with their class `Type` | (d) |
| P8.9 | the same, `:444`, `:459`; `:458` | both totals 294 to 293; a clause of history | (a); (f) |
| P12.1 | `Semantic/TypeCheckerClrTypeTotalityTests.cs:15-17` | the note called `ExtractNarrowedTypes` an if-chain. It reads through `NarrowingConditionInterpreter.Recognize` now, whose switch `NarrowingFlowAnalysisTotalityTests` pins | (f) |
| P13.2 | `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs:378` | the row of `TryResolveEventAccess` goes with its look-up, merged into that of `ResolveEventOwner` (`:374`) | (c) |
| P13.2 | the same, `:444`, `:459`; `:458` | both totals 296 to 295; a clause of history | (a); (f) |
| P13.3 | `Analysis/AssignmentTargetDispatchTotalityTests.cs:11-13` | the summary named the deleted `IsValidAssignmentTarget` | (f) |
| P13.4 | `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs:373` | `RegisterScopedTypeAlias` 3 to 2 | (a) |
| P13.4 | the same, `:444`, `:459`; `:458` | both totals 295 to 294; a clause of history | (a); (f) |
| P14.4 | `Semantic/ExplicitInterfaceKeyCensusTests.cs:76` | `Access.Calls.cs:2593` becomes `:2580`, the same token | (b) |

`TypeCheckerClrTypeTotalityTests` and `AssignmentTargetDispatchTotalityTests` read `TypeChecker.Utilities.cs` through `SwitchArmScan`. They are censuses in the sense of D3, and only their comments change.

Predicate, with `BASE` the merge base with `origin/dev`:

```bash
git diff --name-status --no-renames "$BASE"...HEAD -- . ':!src/Sharpy.Compiler/*.cs' ':!docs/process/plans'
```

prints `M` on the ten files of this table and the lines of the recorder, all below `src/Sharpy.Compiler.Tests/CodeGen/`:

- `M` on `EmittedCodeIdentityTests.cs`, on its parts `Cases`, `Compare`, `FactCases`, `Facts`, `Inputs`, `Record`, `Rendering`, `Routes`, `Variants` and `Warm`, and on `ProgramVariants.cs`;
- `A` on its parts `EchoCases`, `Limit`, `LimitCases`, `ShapeCases`, `ShapePrograms` and `Shapes`, on `ProgramVariants.Echoes.cs`, and below `ReportProbes/`.

C2 adds `M` on its five test files and two fixtures, C3 on seven test files and one fixture ("Stale comments"). Every other line is a failure.

**C1** (d8bf2a677) is no census edit. It changes comments only, in four files, all inside `src/Sharpy.Compiler/` and none in tests, so the predicate does not print them:

- `Analysis/ControlFlow/BasicBlock.cs:93`: `CheckMatchSubject` for `CheckMatchExpression` (P7.5).
- `Analysis/ControlFlow/NarrowingFlowAnalysis.cs:97`, `:101-104`, `:151-153`, `:458`: the type checker shares the recogniser (P12.1); `CheckMatchSubject` again (P7.5).
- `CodeGen/RoslynEmitter.Expressions.cs:342` and `CodeGen/RoslynEmitter.cs:585`: `TypeChecker.CheckAssignment` for a citation by line number.

## Scans: old place, new place

For each scan that watches code of a candidate, the defect it looks for was planted at the base in the old place, and in the lane inside the helper and in a caller of it. Measured on GitHub, on throwaway branches: `claude/sxc-ci-11` (run 52211272085) and `claude/sxc-ci-21` (run 52218530728). 317 plants; the control without a plant is green in all 18 jobs. 304 are red with the assertion the plant aimed at, each message read; 13 are silent.

**What the plants do not show.** The plants of lanes 1 to 6 ran at the tip of their own lane; seven runs, of P3.1, P4.3 and P8.2, at the candidate's own commit. Only lane 7, which starts from the merge of the six, was planted in the joined tree. The final verification repeats the table there, 315 plants: two are of P11.6, which was dropped. Sixteen of the 315 no longer apply to that tree and are fitted by hand: P2.4 `lookups` helper; P3.1 `binder` and `binder2` caller (four plants); P4.3 `type` caller; P8.1 `lookup` helper; P8.2 `rawpush` and `storecount` helper; P8.8 `namedcheck` helper; P9.1 `interp` and `steer` helper; P9.2 `fresh` helper; P10.3 `withitem` helper and caller; W2 `interpolation` caller. The job prints `NOAPPLY` for such a patch and stays green, so its log is read for that word.

In the table an id is a plant that is red. "-" is not planted. **Not seen** marks the nine pairs below.

| Scan | Base, old place | Helper or merged method | Caller |
|---|---|---|---|
| `DiagnosticInterpolationScanTests` | P1.2, P1.5, P4.3, P4.4, P4.5, P5.2, P5.3, P5.4, P6.1, P6.4, P7.4, P8.6, P9.1, P13.4, P14.2, P14.4, P14.6, W1 to W6 | P1.2, P4.4, P4.5, P5.2, P5.3, P5.4, P6.1, P6.4, P7.4, P9.1, P13.4, P14.2 | P1.2, P1.5, P4.3, P4.4, P5.3, P6.1, P8.6, P9.1, P13.4, P14.4, P14.6, W1 to W6 |
| `BuiltinTypeNameComparisonScanTests` | P1.4, P7.2, P8.2, P8.4, P8.5, P8.7, P10.7, P11.2, P13.1, P13.8 | P1.4, P8.5, P8.7, P10.7, P11.2, P13.1; **not seen**: P7.2, P8.2, P8.4 | P8.2, P8.4, P10.7, P13.8 |
| `SemanticDisplayKeyScanTests` | P1.2, P1.4, P1.5, P14.5 | P1.2, P1.4, P14.5 | P1.2, P1.5 |
| `NameResolutionDifferentialTests`, the look-up census | P1.6, P2.4, P2.7, P2.8, P3.4, P4.11, P8.1, P8.9, P10.7, P10.8, P11.2, P11.5, P12.3, P12.4, P13.2, P13.4, P14.6 | P2.4, P3.4, P8.1, P8.9, P10.7, P10.8, P11.2, P11.5, P12.3, P12.4, P13.2, P13.4 | P1.6, P2.4, P2.7, P2.8, P4.11, P10.7, P11.2, P13.2, P13.4, P14.6; **not seen**: P8.9 |
| the same, the binder rosters | P3.1, P4.1, P4.2, P9.3, PX.1 | P3.1, P4.1, P4.2 | P4.2, P9.3, PX.1, a direct `Define` in P3.1; **not seen**: a further call of P3.1's helper |
| the same, dead values of the binding-kind roster | P9.3, PX.1 | P9.3, PX.1 | - |
| the same, the narrowing routes (`ApplyNarrowings`) | P5.1 | P5.1, a route more; **not seen**: `or` lost | P5.1 |
| `StoreSeamConformanceTests`, raw write of the expectation and count of `EnterStore` | P6.7, P7.1, P7.5, P8.2, P8.3, P11.3, P14.1 | P6.7, P7.1, P7.5, P8.2, P8.3, P11.3 | P7.5, P14.1, the raw write in P11.3; **not seen**: the count in P11.3 |
| the same, `IsAssignableTo` on data | P12.2 | P12.2 | P12.2 |
| `StoreSeamConformanceTests`, the allowlist of implicit conversions | P7.1, P9.1 | P7.1, P9.1 | P9.1 |
| `LogicalResultSteerMatrixTests` | P1.1, P1.2, P5.3, P6.1, P6.2, P8.6, P9.1, P13.4, P14.2, W3, W4, W5 | P1.1, P5.3, P6.1, P6.2, P9.1, P13.4; **not seen**: P8.6 | P1.1, P1.2, P5.3, P6.1, P9.1, P13.4, P14.2, W3, W4, W5 |
| `TruthinessConformanceTests` | P1.1, P5.1, P10.6, P13.4, W2, W4, W5 | P1.1, P5.1, P10.6, P13.4 | P1.1, P5.1, P10.6, P13.4, W2, W4, W5 |
| `WithItemReaderConformanceTests` | P10.3 | P10.3 | **not seen**: P10.3 |
| `DispatchSiteInventoryTests`, switches | P2.6, P6.2, P12.1 | P6.2 | P2.5, P2.6, P12.1 |
| the same, bare callees | P7.2 | P7.2 | - |
| `EllipsisStubAuthorityConformanceTests` | P2.5 | P2.5 | P2.5 |
| `ExplicitInterfaceKeyCensusTests` | P2.9, P13.5, P14.4, P14.5 | P2.9, P14.5 | P13.5, P14.4 |
| `ClrMemberFidelityMatrixTests`, the count of SPY0336 sites | P2.1, P2.10, P9.1, P9.4, W4 | P2.10, P9.4 | P2.1, P9.1, W4 |
| `ScopeKindRosterTests` | P3.7, P4.1, P7.5, P8.3, P10.1 | P3.7, P4.1, P7.5, P8.3, P10.1 | P10.1 |
| `AssignmentTargetDispatchTotalityTests` | P10.3, P13.3 | P10.3, P13.3 | - |
| `DeferBodyControlFlowTotalityTests` | P10.2 | P10.2 | - |
| `NarrowingFlowAnalysisTotalityTests` | P12.1 | P12.1 | - |
| `BestCommonTypeMatrixTests`, the named checks and the writers of truthiness | P6.7, P8.8, P12.3 | P6.7, P8.8, P12.3 | - |
| `FreshBindingSeamMatrixTests` | P9.2 | P9.2 | P9.2 |
| `DeliberatelyPermissiveRatchetTests` | P2.1, P8.10 | P2.1, P8.10 | - |
| `N6StoreSeamInventoryTests` | P8.1 | P8.1 | - |
| `OperatorLoweringCorpusCensusTests` | P5.2 | - | P5.2 |
| `DiagnosticCodeEmissionSiteTests` | P6.1, W3 | - | P6.1, W3 |

**Four silent plants that lose nothing.**

- `DiagnosticCodeEmissionSiteTests` under P5.4 is silent at the base and in the helper: the name of the method `ReportIntegerPowerOverflow` holds the name of the code, so the scan finds it either way.
- The first plant for the interpolation scan in P7.4 is silent at the base and in the helper: it used `{modArg.InlineType}`, which the scan does not know at either place. Planted again with `{_expectedType}`: red at both.

### The nine pairs that go silent

Red at the base, silent in the lane. Each is a consequence of the merge, and no edit that D3 allows brings it back: that would take a new pattern or a new row. **Accepted by the owner on 2026-12-28, all nine** (https://github.com/antonsynd/sharpy/pull/2996#issuecomment-8153198727), as four, then a fifth, were in slice 2. What a fixture or a recorder input would catch below is read from the programs and the mutants of the candidate; none of it was run against these plants. An input catches a change of what the compiler does today. It does not say that a new call has no row.

1. **P3.1, the binder roster.** Base: `TypeChecker.Definitions.cs:64-78`, `:234-248`, `:1581-1598`, `:1844-1858`, `TypeChecker.DeclarationOrder.cs:442-455`. Lane: `DefineTypeParameter`, `TypeChecker.Definitions.cs:149`, five callers.
   - Unseen: a new place that binds a type parameter through the helper is no site of its own, so nobody has to classify it. All five rows had one class, and a direct `Define` or another kind of symbol in the helper is red.
   - Else: a second type parameter of one name in one scope throws in `Scope.Define` (`Scope.cs:130`). Inputs r405, r662, r671.
2. **P5.1, the narrowing routes.** Base: `TypeChecker.Expressions.Operators.cs:759` (`and`), `:798` (`or`). Lane: one call in `CheckBooleanOp`, `:711`.
   - Unseen: the one call serves only `and`; the right operand of `or` is then read without its narrowing, and a correct program is refused. One more call of `ApplyNarrowings` is red, in the method and in another one.
   - Else: the fixture `narrowing/narrowing_or_rhs` (`x is None or x + 1 > 0`). Input r714.
3. **P8.2, comparison of a builtin type's name.** Base: `TypeChecker.Expressions.Literals.cs:152`. Lane: `CheckListOrSetLiteral`, `:53`, where the name is a local (`:56`).
   - Unseen: `builtinType.Name == name`. The scan wants a string literal or a `BuiltinNames` member beside the comparison, a limit it names itself. Such a test goes by spelling and turns wrong when a canonical spelling changes. The scan's other shape, a pattern `BuiltinType { Name: ... }`, is seen everywhere.
   - Else: inputs r517, r736, r737.
4. **P8.4, the same scan.** Base: `TypeChecker.Expressions.Literals.cs:92`. Lane: `ExpectedElementTypes(string collectionName, ...)`, `:260`.
   - Unseen: the same comparison with the parameter. The base has one such method already, `TryInferEmptyCollectionType` (`:19`).
   - Else: inputs r515, r736, r737.
5. **P8.6, the steer of a refused logical result.** Base: `TypeChecker.Expressions.Literals.cs:993-997`. Lane: the call `ReportStrictOptional(objType, "slicing", ...)`, `:844`; the text is built in `TypeChecker.Expressions.Access.cs:54`.
   - Unseen: a refusal of the family "does not support operator ..." put together from the argument. No literal holds the phrase, so a refusal that skips `ReportValueTypeMismatch`, and with it the steer of #1819, is not found.
   - Else: the fixture `optionals/strict_slice_refused_1792` pins the text of today. Input r753.
6. **P10.3, the readers of `with` items.** Base: `TypeChecker.Statements.cs:1820-1825`. Lane: `ReassignmentFinder.Rebinds`, `:1533-1539`; `WithBindsName` beside it is still seen.
   - Unseen: a new reader of `with` items in `Rebinds` that forgets the target. The scan accepts any member named `Target` in the method, and `Rebinds` reads the target of an assignment and of a `for`. The worst of the nine: a loop variable rebound by `with ... as i` would still count as never negative, the index would be read unchecked, and the program would go wrong without a report.
   - Else: only r726 holds a rebinding by `with` that is read afterwards, and it is the tuple form. **Corrected at the implementation:** this line said that r597 holds the plain form. r597 reads the index inside the `with` only, where `i` is the fresh variable, so a compiler that forgets `with ... as i` passes all 45,171 inputs (run 52371083124). The worst case above is overstated too: `with ... as i` declares a fresh variable and the loop's own keeps its value after the block, so the check that would be lost guards an index that is never negative; no wrong value follows. 392 functions with ten forms of target give the same C# from base and tip. For slice 4: give the recorder `for i in range(3):`, `with CM() as i:`, `print(0)`, and `print(xs[i])` after the block.
7. **P11.3, the count of `EnterStore`.** Base: `TypeChecker.Statements.Patterns.cs:1690`, `:1842`, `:1913`. Lane: `CheckUnpackedValue`, `:1556`, three callers.
   - Unseen: a new caller that pushes a slot and checks a value a second time; the count stays 49. A raw write of `_expectedType` is red in the helper and in a caller.
   - Else: inputs r603, r746, r747.
8. **P7.2, comparison of a builtin type's name.** Base: `TypeChecker.Expressions.cs:962-987`. Lane: `AliasTargetAsValue`, `:871`, with a local name (`:876`).
   - Unseen: a comparison with that local, as in pair 3. The second base copy (`:989-1013`) had such a local, so the scan was blind there already. By the reading of the candidate's author, `builtin.Name == "bytes"` in the helper is still red; it was not planted.
   - Else: inputs r511, r780, r808, r810.
9. **P8.9, the look-up census.** Base: `TypeChecker.Statements.cs:1604`, `TypeChecker.Expressions.Literals.cs:678`. Lane: the look-up in `RecordIterationSourceFacts`, `TypeChecker.Utilities.cs:106`, two callers.
   - Unseen: a new caller looks a name up through the helper without a row. A second look-up inside the helper is red.
   - Else: inputs r779, r818, r860, r862, r863.

## Stale comments

Comments in tests and fixtures that name code which moved, read in the source at the tip of the trial lane. Changing them is no census edit: no letter of D3 covers a comment in a file that is no census, and no fixture file may change under D3. The owner allowed it in the request for this slice: "Comments in tests and fixtures that this slice makes stale may be corrected, comments only (as Q4 in slice 2), and so may the one in builtins/non_constructible_reference.spy that slice 2 left." **C2** (trial `fc2e08ad1`, branch `claude/sxc-f8`, on top of the lane) makes the seven corrections of the first two lists, +15 −14 in five test files and two fixtures. The third list, "False at the base already", is C3. Paths are below `src/Sharpy.Compiler.Tests/` unless they start with `src/`; lines @ 93e125e19.

**Three of the files are inputs of the recorder** (marked "an input"). There every line keeps its length in characters and in bytes, and the comparison base must hold the same text (the trap of W10): the legs `warm`, `edited` and `lsp` record the text or its hash. `claude/sxc-c2-base-new` (a012aa540) is the recorder's tip with the two fixture texts of C2, and nothing else; C2 is compared with it.

### Made false by this slice

- **`src/Sharpy.Lsp.Tests/N6DeclaredNameLspTests.cs:278-279`** (P4.1)
  - Old: "The checker accepts both declarations in every function-like body (each DeclareN6Names call site: a def, a property accessor, a property observer, an event accessor)".
  - False: there are three call sites. An accessor and an observer share the one in `CheckPropertyBody`.
  - New: "... in every function-like body (each body DeclareN6Names is called on: a def, a property accessor, a property observer, an event accessor)".
- **`Semantic/UnionCasePatternVectorTests.cs:53-54`** (P11.2)
  - Old: "Mutation guard: dropping RecordUnionCaseHeadReference leaves the head annotation with no recorded type -> red."
  - False: the method is gone; `TryRecordUnionCaseHead` writes the annotation, and also returns the case.
  - New: "Mutation guard: dropping the SetTypeAnnotation call of TryRecordUnionCaseHead leaves the head annotation with no recorded type -> red."
- **`Semantic/BestCommonTypeMatrixTests.cs:509`** (P11.3)
  - Old: "CheckStarValueElements pushes each RHS element under its target's declared slot (Patterns.cs)".
  - False: the push is in `CheckUnpackedValue`, which it calls.
  - New: "CheckStarValueElements checks each RHS element under its target's declared slot, through CheckUnpackedValue (Patterns.cs)".
- **`Semantic/VoidMatchScrutineeSingleDiagnosticTests.cs:12`** (P7.5)
  - Old: "they share `ApplyVoidScrutineePolicy` but reach it through separate checkers".
  - False: both reach it through `CheckMatchSubject`.
  - New: "both reach `ApplyVoidScrutineePolicy` through `CheckMatchSubject`".
- **`Semantic/StoreConversionMatrixTests.cs:539-542`** (P8.3)
  - Old: "Mutation: drop the AdmitCollectionElements call in CheckListComprehension → the None cell regresses to the container's SPY0220 (...), because ContextualElementType returns the produced type on refusal."
  - False: `CheckListComprehension` is gone. The rest was false at the base: the call was in `JoinCollectionOperands` already, and `ContextualElementType` serves spreads only.
  - New: "Mutation: drop the AdmitCollectionElements call in JoinCollectionOperands → the Mistyped cell regresses to the container's SPY0220 ("Cannot assign type 'list[str]' to variable of type 'list[int32]'" at the declaration), the None cell to SPY0227 from BestCommonType, and the PayloadConstant cell is refused." Measured on the tree of the last lane, in all four hosts: 12 of the 20 cells turn red.
- **`Integration/TestFixtures/narrowing/narrowing_match_expression_1502.spy:6`** (P7.5), an input
  - Old: `# too, and CheckMatchExpression reads the recorded facts. Disabling the CFG subject-recording`
  - False: `CheckMatchSubject` reads them, for both forms.
  - New, the same length: `# too, and so CheckMatchSubject reads the recorded facts. Disabling the CFG subject-recording`

### Left by slice 2

- **`Integration/TestFixtures/builtins/non_constructible_reference.spy:84-85`**, an input
  - Old: `# gated on IsConstructorReferenceCallArgument as well — the gate that repeats every other` / `# exclusion verbatim, leaving type tests and static-member receivers alone.`
  - False: the refusals ask one gate, `IsConstructorReferenceValueOrArgument`, and it holds the exclusions once. Lines 82 and 83 stay true.
  - New, the same lengths: `# gated on IsConstructorReferenceValueOrArgument, for both at once — it makes every other` / `# exclusion once, so type tests and static-member receivers are left alone.`

### False at the base already

Not covered by the request; the owner allowed all eight on 2026-12-28 (https://github.com/antonsynd/sharpy/pull/2996#issuecomment-8153198727). They are **C3** (`854fb1f77`, `claude/sxc-f9`): seven test files and one fixture, comments only. C3 and the tip are compared with `claude/sxc-c3-base` (808cabbd9), the base of C2 with the third fixture text.

- **`Semantic/AugmentedAssignmentParityTests.cs:140`**
  - Old: "(InferNullCoalesceType → ReportUnsupportedBinaryOperator, SPY0222)", for the binary `??`.
  - False: `InferOperatorResult` reports a binary operator through `ReportUnsupportedOperator`. Since P6.2 the named method takes an assignment only.
  - New: "(InferNullCoalesceType → ReportUnsupportedOperator, SPY0222)".
- **`Semantic/LogicalResultSteerMatrixTests.cs:524-525`**
  - Old: "null when it is assigned to a local first, as `ReportUnsupportedBinaryOperator` and `ClassifyMembership` do".
  - False: the local is in `ReportUnsupportedOperator`.
  - New: the same with `ReportUnsupportedOperator`.
- **`Semantic/TypeCheckerTests.cs:1906-1907`**
  - Old: "The TypeNarrowingContext.EnterIsolatedScope() is called in CheckFunction (TypeChecker.Definitions.cs:49) to ensure ...".
  - False: the line; it is 228 at the base and moves in this slice.
  - New: the same without the parenthesis.
- **`Conformance/NameResolutionDifferentialTests.N6Consumers.cs:337-340`**
  - Old: "`TargetIdentifiers` never yields the receiver of `for x[0] in …`, so the walker does not see it (T9 adds it)", under the opening "A use of the declared spelling no `Use` section reaches".
  - False: `VisitTargetReceivers` hands the receiver to the walk, and its `Identifier` section calls `Use`.
  - New: "A use of the declared spelling that `ForStatement`'s own section does not pass to `Use`: the section passes its target's identifiers as a binder, and `VisitTargetReceivers` hands the receiver of `for x[0] in …` to the walk, whose `Identifier` section calls `Use`. A key of `N6UseFormSources` beside the walker's sections."
  - The value of the constant, "(no Use call: T9)", is a roster key, so it is code and stays.
- **`Conformance/RewriteScopeShadowingConformanceTests.cs:75-76`**
  - Old: "`CheckEvent` alone among the accessor paths left `_currentFunctionReturnType` null and that is the gate `CheckFunction` uses to recognise a nested function."
  - Half true: the story of the fix is right, but the gate is `AtNonDeclaringPosition`, which the control-flow depth opens too.
  - New: "... left `_currentFunctionReturnType` null, and `CheckFunction` recognises a nested function by it (`AtNonDeclaringPosition` today)."

- **`Semantic/N6StoreSeamInventoryTests.cs:44-45`**
  - Old: "The star path checks each middle value under the starred leaf's slot before any leaf is bound; the leaf itself is bound by BindAssignmentUnpackingIdentifier."
  - False: `CheckStarValueElements` checks the values beside the star under the slot of their own target, and those that fall into the star with no slot.
  - New: "The star path checks each value beside the star under its own target's slot before any leaf is bound; the starred leaf is bound by BindAssignmentUnpackingIdentifier."
- **`Semantic/ModuleExportTotalityTests.cs:118-122`**
  - Old: "CheckMemberAccessCore has exactly two switches", the one over the exported symbol and `memberAccess.Member switch { "result" or ... }`.
  - False: there is a third, `(effectiveMember, isStringEnum) switch` (`TypeChecker.Expressions.Access.cs:557`). Its arms are literals too, so the conclusion holds.
  - New: "CheckMemberAccessCore has three switches: ..., and two whose arms are literals, over an enum's `.name` / `.value` and over a task's members ...".
- **`Integration/TestFixtures/builtins/constructor_reference_tripwire.spy:122-125`**, an input
  - Old, lines 122, 123 and 125: `Both spellings rescue the` / `# name into a UserDefinedType right after CheckExpression returns Unknown for it, so the name is` / `# and to IsConstructorReferenceCallArgument alike, which is what made it the #1170 over-fire in`
  - False: `CheckIdentifier` gives the enum's own type (`TypeChecker.Expressions.cs:918`); only a refused read is Unknown and restored. An iterator is no direct call argument, which the second predicate asks for. P8.9 (116482f6e) corrects the same sentence over `_currentIterationSource` in `TypeChecker.cs`.
  - New, the same lengths: `Under both spellings, the` / `# name has the enum's own UserDefinedType, restored after a read that is refused, so the name is` / `# and so to IsConstructorReferenceValueOrArgument, which is what made it the #1170 over-fire in`

### Read and left alone

Searched: every method the slice deletes or renames, and every identifier that leaves the changed files, over `src`, `docs`, `.claude` and `build_tools` without the plans; citations of `TypeChecker` files by line; and the comments in tests that name a method whose body changes.

- Still true: `Integration/AccessorVariadicErrorRecoveryTests.cs:19` (three loops; they share `AccessorParameter` only), `Integration/BlockKinds.cs:113-119`, `Semantic/N6StoreSeamInventoryTests.cs:47-48`.
- History, not corrected: the mutation record in `Semantic/ComprehensionContextualTypingTests.cs:27-29`, whose `ContextualElementType` serves spreads only, at the base too; `UnwrapNullable` in `docs/audits/audit-2026-06-20.md`; the line numbers in `docs/design/builtintype-singleton-inventory.md`, and `Operators.cs:1210` in `Semantic/BuiltinTypeNameComparisonScanTests.cs:77`.
- No comment: `Semantic/StoreSeamConformanceTests.cs:79` lists a method `TrySameArgumentOverloadRefusal` that does not exist, at the base too. It is an entry of an allowlist.

## What cannot be seen

What no run of this slice shows. For these the evidence is reading, or a measurement of its own, and the final verification repeats the reading. What a single commit hides is under **Unseen** in its entry.

- **Release only.** The recorder is a Debug build. An assertion that stops the base stops the input too, so such a program cannot be one.
- **Stack depth and allocation.** No record holds them and no test guards them. They were measured apart (coverage file).
- **Order.** The order of two reports, or of two writes to one table, that no input draws together.
- **Unreached statements.** Those a commit replaces are in the coverage file with an account each. "Dead by proof" there is a reading.
- **Facts only.** Some rules show in a table of `SemanticInfo` and in no output that a user reads: the mark that a node is already reported, the type of a node inside a refused statement, the end column of a declared name, the declaring type of a type parameter. The recorder compares the tables, so a change is red there, but a program that fails records less.
- **Scans.** Nine pairs of helper and scan are red at the base and silent after ("The nine pairs that go silent"). What the scan guards for a call that nobody has written yet, no input can show.
- **Programs that never finish at the base.** Eight inputs of the leg `shapes`, each with a class that is its own ancestor, are recorded as unanswered and not compared. On one of them, `shapes/outside-ring-super/cold`, the base hangs and the tip answers SPY0313: P13.5 replaces a walk without a visited set by one that has it. That is outside the contract by the owner's ruling of 2026-12-27, and is said here because it is the one input known to end differently. The recorder states which inputs hang and is red when a base answers one of them: warm builds have more such programs: of 15 projects in which a class has the name of the .NET base of a cached class (`class E(MemoryStream)` in `lib.spy`, then `class MemoryStream(E)` in `main.spy`), the base hangs on all, the tip on 5, and on none that the base answers (verification). Whoever records this tip as a base (slice 4) first takes `Cold` out of `Hangs` for `super` in `EmittedCodeIdentityTests.ShapePrograms.cs`.
- **Programs that stop the compiler.** `def f(f: int): yield f` stops a Debug build of the base and is no input.
- **The constructor of `TypeChecker` that takes `CompilerServices`.** Product code never calls it; four unit tests do.
- **The language server and the REPL.** The leg `lsp` compares what an analysis answers for a sample of files; half-typed programs were compared by hand on some forty programs only.
- **The final assembly.** The recorder stops after emission: SPY0908, what a program does when it runs, and what the command line prints around a result are no channels. `/ci-gate` covers them.
- **Order between scopes and between modules.** The order of several SPY0450, of several SPY0908 and of reports from modules that do not import each other changes from run to run at the base too (#2914), and so does the presence of some rows of `_typeAnnotations` (r717, r865).
- **Other platforms.** Everything ran on Linux x64. On Windows `EveryProbe_EmitsWithoutAnError_InItsConfiguration` fails at the base with the same four programs; no workflow runs that class there.

### Programs for the next recorder

Found at the verification with 47 planted defects of its own. Base and tip agree on each program below; a compiler with the named defect does not, and all 45,171 inputs miss it. Slice 4 adds them before it records its base.

| Defect | Program | Unbroken | With the defect |
|---|---|---|---|
| P3.9: SPY0248 is asked inside an interface | `interface IA:` with `def hi(self) -> int:` / `return 1`; `interface IB(IA):` with `hi` again, `return 2`; `class C(IB)`; `b: IB = C()`, `print(b.hi())` | prints 2 | SPY0248 |
| P1.5: a static field is bound through `C?.` | `class C:` with `@static` / `s: str = "a"`; in `main`, `y = C?.s` | SPY0908 | compiles |
| P10.7: a task without a result binds the manager | `class M` with `async def __aenter__(self):` and `__aexit__`; in an async `main`, `async with M() as m:` / `y: M = m` | SPY0220 | no SPY0220 |
| P10.3: an inner `for` is no rebinding | `xs: list[int] = [1, 2, 3]`; `for i in range(len(xs)):` holding `for i in range(-1, 0):` / `print(1)` and then `print(xs[i])` | the checked indexer | the unchecked one; same output |
| `CheckConditionalExpression`: the narrowing of a conditional used as a condition stays | `def f(x: int \| None) -> int:` with `if (x > 1 if x is not None else False):` / `return 1`, then `y = x + 1`, `return y` | SPY0222 | compiles, prints 1 |
| P3.7: `DetectGeneratorAttributes` skips a struct | `gen.spy` with a `SourceGenerator` whose output is `def greeting() -> str`; `main.spy` with `@[AddGreeting]` on a `struct` | the function is in the assembly | it is missing |
| P11.5: two enum symbols are compared by name | `lib.spy`: `enum Color`; `reexp.spy`: `from lib import Color`; `main.spy`: `import reexp`, `from reexp import Color`, and `case reexp.Color.GREEN:` over a `Color` | SPY0220 | SPY0909 |

## Group 1 — definitions: signatures, metadata, properties, events

### P2.9 — One search per kind of declared member
Trial `22b30a2a7` · **Net:** 17 · **Sites:** `DeclarationOrder.cs`:208-217,221-229

- **Form:** `FieldDeclaredAt` and `NestedTypeDeclaredBy` ask `Find` of the member list, where each walked its one list by hand. `SymbolMemberList.Find` forwards to the backing list: the first match in index order, or null.
- **Trap:** the field goes by name and by its declaration, the nested type by `IsDeclaredBy`, which compares positions and asks for no kind of type. A search that finds constants or classes only leaves a forward read of an `auto` static untyped (P2.9-m2, -m1).
- **Allocation (D8):** a closure and its delegate per call: per unannotated field and per nested type of a type body, not per expression.
- **Unseen:** a search by the name alone. A second declaration of the name is refused first (SPY0204); neither a skeptic, the builder nor the reader found a program that shows it, so it is no mutant.
- **Reach:** r676, r677.

### P3.1 — One definition of a type parameter
Trial `1b4ecef63` · **Net:** 53 · **Sites:** `DeclarationOrder.cs`:442-455; `Definitions.cs`:64-78,234-248,1581-1598,1844-1858

- **Form:** `DefineTypeParameter(typeParam, declaringType)` for five copies of the same `TypeParameterSymbol`: the signature pass and the body pass of a def, an interface's method, a delegate, a type body.
- **Differs:** the declaring type. It is null for the own parameter of a def or of an interface's method, else the delegate or the type. The loop and the scope stay with the caller.
- **Trap:** one `Define` per parameter, at the same place: it throws on a repeated name, in base and tip alike (SPY0909).
- **Census:** `BinderSiteCensus` 69 to 65 and the total of the N6 binders 33 to 29, (a); five rows become one in `BinderSites` and in `N6DeclaredBinders`, keyed to the helper, with the same classification, (d); "type parameters (13)" is (9), and the summary of the census says why, (f).
- **Scans:** `BinderSiteRoster` no longer sees a new caller: a second call of the helper, planted in `CheckDelegate`, is silent, where the same fault was red at the base. This is what (d) costs. A `Define` planted in the helper or in a caller is red.
- **Unseen:** a wrong declaring type changes facts only (P3.1-m2).
- **Reach:** r662, r671.

### P3.5 — Checks that have no effect
Trial `1766d8903` · **Net:** 45 · **Sites:** `Definitions.cs`:301-303,673-683,703-732,1132-1135

- **Form:** `ValidateSelfParameter` and its call go; two locals of `ValidateOverrideRequirements` go; so does the early return of `ExtractCacheConfig` for no arguments. Its comment, reworded, stands at the return that is left.
- **Dead (D7):** these statements run and change nothing. Both arms of the first held a comment only. `isInAbstractClass` served only `isAbstractMethod`, which nothing read. Without arguments `argExpr` is null, and the test below returns the same `(true, 128)`. What went reads the syntax tree and, of a symbol, a plain property into a local without a reader; so a cached symbol, one of a module outside the project, a circular base or a referenced assembly changes nothing.
- **Trap:** the report on an `@abstract` method with a body (SPY0247) stays, and not one with the stub body (P3.5-m2); a bare `@lru_cache` still means 128 (-m1).
- **Reach:** r684, r685.

### P3.2 — When a method is static; what a missing return type means
Trial `cea9ec0b6` · **Net:** 35 · **Sites:** `Definitions.cs`:80-99,255-260,507,511-525,1095-1098,1108,1601-1615,1893-1898

- **Form:** `IsDeclaredStatic` for four copies of "marked `@static`, or the first parameter is not `self`"; `ResolveReturnAnnotation` for "void without an annotation", used by `ResolveReturnType`, an interface's method and a delegate.
- **Differs:** the two passes of a def also ask for a current class. `__init__` returns nothing by `ResolveReturnType` alone; an interface's `__init__` keeps the type it was given (P3.2-m1).
- **Trap:** the annotation of `__init__` is resolved before its type is dropped, or an unknown name in it is not reported there (P3.2-m2). An interface's method resolves the return type before the parameters, a delegate after them.
- **Dead (D7):** the test `returnType == Unknown` beside the null test of the annotation: `ResolveTypeAnnotation` answers Unknown for null before cache, fact and report. The claim reads the annotation, which comes from the parsed tree, never from a symbol, be it cached, from outside the project, on a circular base or from an assembly.
- **Reach:** r668, r679.

### P3.3 — One text for the generator and the async mark
Trial `a2194a5a0` · **Net:** 32 · **Sites:** `Definitions.cs`:131-133,136-152,154-163,961-981,992-993,998-1014

- **Form:** `ApplyGeneratorSignature` and `ApplyAsyncSignature` mark the symbol they are given and wrap its return type; the signature pass and the body pass each had both texts.
- **Differs:** which symbol, and whether the def is one at all: both stay with the caller. The signature pass skips `__init__` for async; the body pass has its own tests, its assertion and `MarkAsGenerator`.
- **Trap:** the generator first, then async: an async generator is `IAsyncEnumerable<T>`, not a `Task` of it (P3.3-m2). A dunder keeps its element type (-m1). A generator without an annotation is not wrapped (-m4), which shows only at a use above the def. An async def that returns nothing is a `Task` without a result (-m3).
- **Facts (D9):** the writes are to the symbol (`IsGenerator`, `IsAsync`, `ReturnType`), the same in number and order. The signature pass now reads the return type from the symbol; the line before it stored the local there.
- **Unseen:** one pass that forgets its mark for a def used only below its declaration, since the other pass sets it (the reader).
- **Reach:** r431, r664, r680.

### P3.4 — The class's own method at this def
Trial `9764dd14e` · **Net:** 15 · **Sites:** `Definitions.cs`:368,414-417,442-445,448,950-958,988,996-997,1032-1036,1064-1073; +1 of this lane

- **Form:** `OwnMethodOf` is the search in `Methods` by name and line, which stood in five places. `LookupMetadataTarget` asks it for `__init__`, so the passes for generators, async and caches make one look-up. `ProcessAsyncMetadata` loses a parameter it never read.
- **Differs:** the pass for an overridden .NET member asks `OwnMethodOf` only, without the fallback: a nested def overrides nothing.
- **Trap:** by name and line, never by name alone, or the first overload is marked (P3.4-m5). The look-up stays inside the scope of the def, where a parameter of the def's own name hides it; the base reports SPY0274 or SPY0904 there, and so does the tip (-m2, -m3).
- **Facts (D9):** the call of `MarkOverridesClrBaseMember` is written anew; same symbol, same condition.
- **Corrected:** the old summary said that the passes never reach a constructor by name. It is in `Methods`, so they do.
- **After:** P3.3, whose calls stand in the two passes.
- **Unseen:** the fallback given to the pass for a .NET member: a nested def gets a binding fact that the emitter does not read (a skeptic); no mutant.
- **Reach:** r665, r681 to r683.

### P3.7 — One body for a class and a struct
Trial `835987ab4` · **Net:** 12 · **Sites:** `DeclarationOrder.cs`:326,401; `Definitions.cs`:1293-1294,1296,1298-1299,1302,1308,1311,1317-1319,1514-1533,1548,1669,1752

- **Form:** `CheckClassOrStructBody(definition, symbol, body)`: enter the type body, record the base lists, look for generator attributes, resolve the declared members, check the statements.
- **Differs:** the look-up of the symbol and its early return stay with each caller; the forwarding constructors and the bridges of a self interface stay with the class, after the scope is closed.
- **Trap:** `RecordCompletedBaseAnnotations` before `RecordBaseListReferences`, both inside the scope. The order shows only over modules: a default that names a type the importer does not import is reported by the first and filled in silence by the second (P3.7-m1).
- **Frames (D10):** one more per nested type body.
- **Unseen:** `DetectGeneratorAttributes` lost for one of the two kinds: it needs a source generator on a class or struct, and no input has one.
- **Reach:** r675, r688, r691.

### P3.9 — Two queries over the interfaces
Trial `4efe67563` · **Net:** 16 · **Sites:** `Definitions.cs`:566,568-581,626-641

- **Form:** in `ValidateOverrideRequirements` a loop with a `break` is a `FirstOrDefault`, a nested loop with a flag an `Any`.
- **Differs:** the first asks the interfaces of the current class, the second those of the class that owns the base method (P3.9-m2). The third walk, between them, stays.
- **Trap:** the first method of the name in each interface decides; a later overload with a body does not (P3.9-m1). The first interface that has such a default is the one SPY0248 names (-m3). The first query is still not made in an interface or for a method marked `@override`.
- **Allocation (D8):** one delegate per checked method, since the two queries exclude each other.
- **Unseen:** the first query made in an interface too: no input shows it (verification; program below, "Programs for the next recorder").
- **Reach:** r666, r689.

### P4.5 — The parameters of a signature without a body
Trial `7d768cdd7` · **Net:** 23 · **Sites:** `Definitions.cs`:184-196,203,1617-1648,1865-1892

- **Form:** `ResolveSignatureParameters(parameters, owner, receiver)` for an interface's method and a delegate; `DeclaredParameter` builds the symbol for both and for a nested def in the body pass.
- **Differs:** the first words of the report, and the receiver. Only an interface's method has one, so a delegate's `self` needs an annotation (P4.5-m1). An unannotated `self` that is not first is silent in an interface, as before.
- **Trap:** each annotation is resolved, then a missing one refused, parameter by parameter. A delegate's parameters come before its return type, an interface's after (-m4). `IsLateBound` is not copied: that is a fault of the base, and copying it shows (-m2).
- **Scans:** the local keeps the name `paramType`, by which `DiagnosticInterpolationScanTests` sees a raw type in the message; planted red in the helper.
- **Unseen:** a field of the symbol that no caller uses (the reader). **Corrected at the verification:** the modifier of an interface's parameter, named here before, is seen by r678.
- **Reach:** r668, r678.

### P4.2 — The parameter symbol of an accessor
Trial `f7cf1f38c` · **Net:** 38 · **Sites:** `Definitions.cs`:2066-2092,2095,2243-2257,2260,2377-2401,2404

- **Form:** `AccessorParameter(param, isFirst)` builds the symbol for a class property, a module property and an event.
- **Narrowed:** the helper builds, the caller defines. `Define`, `SetParameterSymbol` and `SetVariableType` stay in each loop, because the binder census classifies the event's row otherwise than the two of the properties: one row for all would go beyond D3 (d).
- **Differs:** a module property passes `isFirst: false`. A parameter named `self` was refused there before the loop.
- **Trap:** only a first `self` is the receiver (P4.2-m1), and its annotation is not resolved, so an unknown name in it stays silent (-m3).
- **Facts (D9):** the three calls of `SetVariableType` take the type from the symbol that was just built with it.
- **Unseen:** a lost error mark or a lost position of the name is in the facts only (-m2); the position also serves hover and rename.
- **Reach:** r661.

### P4.3 — One path through the type of an event
Trial `9bd0af38b` · **Net:** 39 · **Sites:** `Definitions.cs`:1925,1927-1985,1987-2017

- **Form:** `ResolveEventTypes` leaves early instead of nesting; the report that the type is no delegate stands once; the static local function `HandlerAnnotation` finds the handler's annotation.
- **Trap:** the event's own type is resolved first, then the handler of `add`, then that of `remove`, and these two only when both have an annotation (P4.3-m3). The mismatch (SPY0374) stands at the `remove` accessor (-m1), comes before the delegate test (SPY0373) and does not replace it (-m2). A generic delegate is a delegate (-m4).
- **Dead (D7):** the test for more than one definition: an `add` and a `remove` were both found, and one definition has one accessor. The branch for a handler without an annotation: the resolver answers Unknown for null. Both read the parsed definitions of this body, never a symbol, be it cached, from outside the project, on a circular base or from an assembly.
- **Scans:** the locals keep `addType`, `removeType` and `resolvedType`, by which the interpolation scan sees them.
- **Reach:** r663.

### P4.4 — One report for a refused default
Trial `4b30df60f` · **Net:** 27 · **Sites:** `Definitions.cs`:2734,2754-2756,2762,2814-2816,2845-2851,2855-2859,2864-2870,2874-2878,2894-2900

- **Form:** the local function `Refuse(what, problem)` writes SPY0396 for the five arms of `ValidateTypeParameterDefaultConstraints`. The texts are word for word those of the base.
- **Differs:** the arm for a type constraint says "type" for a type parameter too (P4.4-m2); the class and the struct arm have different words (-m1, -m3).
- **Dead (D7):** two tests for a missing default. Each of the two methods has one caller, inside `if (tp.DefaultType != null)` on the same element of the parsed list. A cached symbol, a module outside the project, a circular base or a referenced assembly gives symbols, and no symbol is read there.
- **Allocation (D8):** 40 bytes per type parameter with a default: the local function is called, never made a delegate, but it captures.
- **Reach:** r674. Without it three of the five texts ran in no input (a skeptic, over the record of the base).

### P4.1 — The body of a property accessor or an observer
Trial `7a469a893` · **Net:** 83 · **Sites:** `Definitions.cs`:2151-2152,2234-2237,2263-2265,2267-2274,2276-2279,2281,2283-2286,2288-2294,2296,2313-2316,2366-2369,2407-2444,2466-2467,2505-2540

- **Form:** `CheckPropertyBody(body, name, returnType, isOverride)` for the accessor of a module property, that of a class property and an observer: enter a function body, isolate the narrowing, set nine fields by `ScopedValue`, declare the N6 names, check the statements.
- **Differs:** a module property's `init` body is checked against the property's type, a class property's returns nothing (P4.1-m1). Only a class property's accessor can be an override (-m2). An event accessor is not routed through here: it sets the return type alone, and the helper would remove a report the base makes (-m5).
- **Order:** the enclosing body and the isolated narrowing are entered after the parameters are defined and left before the scope is, where the base did both around the scope. Nothing between reads either (read at the verification).
- **Trap:** the scope and the parameters come first, since the narrowing flow looks names up in that scope.
- **Dead (D7):** nothing goes. A module property now also sets the override and the dunder mark to false; they are false there, because it is checked only outside a class and at a declaring position. The fields are now restored after an exception too, which ends the check of the file.
- **Frames (D10):** one more per property body.
- **Unseen:** the pushes for generator, async, depth and dunder: they write the value that is there (a skeptic).
- **Left stale:** `N6DeclaredNameLspTests.cs:278-279` counts the accessor and the observer as two call sites of `DeclareN6Names`; they are one.
- **Reach:** r672, r673, r692.

### P4.11 — `ScopedValue` in two more checks
Trial `2bf201ea0` · **Net:** 11 · **Sites:** `Definitions.cs`:2106-2107,2118-2119,2643-2645,2647-2659

- **Form:** the return type in `CheckEvent` and the owner of an initializer in `CheckMemberAttributeArguments` were saved and written back by hand, the second in a `finally`.
- **Differs:** `CheckEvent` sets this one field of a body and no other.
- **Trap:** the reader of the attribute's arguments is made before the field is set, and the early return stands before the push. The event's return type is now restored after `ExitScope`, which does not read it.
- **Unseen:** the state after an exception; the checker is not used again then.
- **Reach:** r407, r693.

### W1 — Reports at one node take the node
Trial `df82d1008` · **Net:** 35 · **Sites:** `Definitions.Dataclass.cs`:37-40,49-52,56-59; `Definitions.cs`:327-329,558-561,619-622,648-651,666-669,686-687,2205-2207,2787-2789; +10 of this lane

- **Form:** 14 calls, 11 in `TypeChecker.Definitions.cs` and 3 in `TypeChecker.Definitions.Dataclass.cs`, use the short `AddError`.
- **Differs:** not converted: `Parameter` and `TypeParameterDef`, which are no `Node`, and a line and a span of two elements. The two event reports gave the code by position; it is named now (D5).
- **After:** P3.9 and P4.3, whose reports it shortens.
- **Unseen:** the callback for a dataclass field declared without a type runs in no input; the reader checked it by reading.
- **Reach:** r663, r674, r690.

## Group 2 — modules, best common type, declared names, scope rules

### P1.1 — One lowering of an expression statement
Trial `ccd65c3a2` · **Net:** 19 · **Sites:** `TypeChecker.cs`:1046,1049-1052,1057-1061,1070-1074,1078-1083,1085-1100

- **Form:** `RefuseExpressionStatement(statement, message)` holds the code and the position of SPY0603 for three arms; one `SetStatementLowering` takes the kind from a conditional in the order of the old arms.
- **Narrowed:** the texts stay at the arms as direct arguments. In a local, `TruthinessConformanceTests` and `LogicalResultSteerMatrixTests` would not see them; planted red in the helper and in a caller.
- **Trap:** a refusal still leaves before the lowering is recorded (P1.1-m1). A conditional, not a `switch`: `CheckStatementCoreTotalityTests` reads every switch of this method as a statement arm. The line is the statement's, the span its expression's, so this is no call for the short `AddError`.
- **Facts (D9):** four calls of `SetStatementLowering` become one, with the same value. The method-group question is now asked for a `None` too; it only reads, and the kind for `None` comes first.
- **Frames (D10):** one more `bool` in `CheckStatementCore`, by reading.
- **Unseen:** P1.1-m1 is in the facts of programs that fail, and nowhere else.
- **Reach:** r698, r699; -m2 the fixture `statements/expression_statement_refuse_paren_lambda_1622`.

### P1.2 — Best common type: one list, one rule
Trial `582d7d029` · **Net:** 59 · **Sites:** `BestCommonType.cs`:53,56-58,72-81,92-100,105,108-114,120-121,125-126,128-133,137,140,144-146,148-153,158-165,170-203,210-211,213,216-221

- **Form:** one dictionary of distinct types, filled in operand order, for a list and a dictionary filled by two loops. `AcceptsEveryOperand` holds the test of one candidate. With a slot, a bare `None` goes through the same `CheckStore` as every operand.
- **Differs:** the two reports for a row without a type stay two calls with their own text (P1.2-m4).
- **Trap:** only `Refused` refuses a candidate; every other verdict admits it (-m1). The test of a bare `None` stands before the comparison of keys and answers false (-m2). The winners are counted: the loop does not stop at one, and two winners are a refusal (-m3).
- **Dead (D7):** `!hasNone` beside the count of winners: the operand that sets it makes every candidate fail. The null test of a node that is a `NoneLiteral`. Both read one local list, the class of a node and of its type, never a symbol, be it cached, from outside the project, on a circular base or from an assembly.
- **Scans:** the names `candidateType` and `type` are kept, by which the interpolation scan sees a raw type; planted red.
- **Allocation (D8):** one list fewer for a row without a slot; an iterator for the names in the last report.
- **Unseen:** a lost early stop, or one `ClassifyStore` more (the reader).
- **Reach:** r705, r706.

### P1.5 — Four repetitions of the type receivers
Trial `96ad222dd` · **Net:** 14 · **Sites:** `TypeDenotingReceiver.cs`:87,90-95,119,142-144,158-160,185,194-196,327-329

- **Form:** (a) `RecordNestedEnumMemberReference` asks `IsNestedUnderGeneric`; (b) `BindStaticValueThroughType` returns the type and no longer stores it; (c) three tests for an empty member name go; (d) SPY0203 goes through `ReportAbsentMember`, without a suggestion.
- **Trap:** the returned type is the closed one, for a nested type and for a constructed generic (P1.5-m2, -m3). A suggestion in (d) would change the text (-m4). `SetMemberAccessResolution` stays before `GetVariableType(field)`, which can check a declaration at its first read.
- **Dead (D7):** (b) `CheckExpression`, the only caller of `CheckMemberAccess`, stores the type of the same node last. (c) The three methods are called from `CheckMemberAccessCore` only, after its return for an empty name. Both proofs read the node and the call graph, never a symbol, be it cached, from outside the project, on a circular base or from an assembly.
- **Facts (D9):** two writes of `SetExpressionType` go, as in G1.12 of slice 2; the recorder's table `_expressionTypes` is the proof.
- **Unseen:** the order in (b), and a type that is missing after an exception; the test for `?.` at the top of `BindStaticValueThroughType` (verification; program below).
- **Reach:** r696, r713. The base ends in SPY0908 on r696 and the mutant compiles: once that defect is fixed, -m1 needs another program.

### P1.6 — `CheckModule` and its context
Trial `75a04232f` · **Net:** 13 · **Sites:** `TypeChecker.cs`:434-435,437-444,449-450,737-738,740-747,806

- **Form:** one conditional for the two constructors and `??=` for the file path in `CreateSemanticContext`; one pattern in the fold loop of the module constants; a count that nothing read goes.
- **Trap:** the loop runs again when any constant of the pass folded, a float included (P1.6-m1), not when the last one did (-m2). The two `Lookup` calls stay two: `N6LookupSites` counts them.
- **Dead (D7):** `diagnosticCountBeforeMerge` has no reader, and `GetAll` copies under a lock. No symbol is involved, so its origin is no question.
- **Unseen:** the constructor with `CompilerServices`: no input of the recorder runs it; four tests of `CompilerServicesIntegrationTests` do. One pass more or fewer in which nothing folds costs time only.
- **Reach:** r695, r700; -m3 the fixture `imports/circular_import_annotation_only`.

### P2.3 — One admission rule of a sibling read
Trial `428710720` · **Net:** 13 · **Sites:** `ClassScopeRule.cs`:32-33,141,351-366,572,579-583

- **Form:** `ClassBodyReadAdmits` goes. `ClassBodyReadReaches(member)` says the rule: a const, or a `@static` member that is no event.
- **Differs:** nothing, for the four positions that ask. The table refused a `@static` member in a parameter default and its one caller let it through again, so that SPY0401 is its verdict (P2.3-m2 loses it).
- **Dead (D7):** the arm `_ => false` for the body positions: the one call stands behind the return for `IsBodyPosition`, and the reader is not reassigned. The claim reads a position, an enum of this file; no fact of a member enters, whether the symbol is cached, from outside the project, on a circular base or from an assembly. A new position is still a compile error in `IsBodyPosition`, whose switch has no default.
- **Unseen:** `IsConstant ||` left out: a const is static today. It stays because it is the rule's word.
- **Reach:** r697, r708.

### P2.4 — One walk to the scope that hosts a position
Trial `d18192cad` · **Net:** 19 · **Sites:** `N6Declarations.cs`:528-529,531-543; `N6Stores.cs`:131-145

- **Form:** `HostScope` walks to the nearest function-like scope, type body or module. `OwningFunctionScope` asks whether that is a function, `IsTypeBodyHostedStore` whether it is a type body.
- **Trap:** the walk names the three kinds it stops at, never those it passes: a scope that no family claims has no kind, and the base passed it too. A block does not host its stores (P2.4-m1).
- **Scans:** a look-up planted in the helper falls into the row of the whole file `TypeChecker.N6Declarations.cs`, where at the base it was a method without a row; red both ways.
- **Unseen:** a scope without a kind between a position and its host: no input makes one. The two returns after the loops never ran at the base: the outermost scope is `global`, which is a module's.
- **Reach:** r710.

### P2.5 — The parts of a store target, listed once
Trial `69ae68c86` · **Net:** 38 · **Sites:** `N6Declarations.cs`:782,784-802,816-842; `InitializerCycleValidator.cs`:820

- **Form:** `StoreTargetParts` of `InitializerCycleValidator`, now internal, is the one list of compound targets. `TargetLeaves` walks it; `TargetIdentifiers` keeps the names, `VisitTargetReceivers` visits the rest.
- **Narrowed:** the list does not move to `AstHelper.cs`, the file that `EllipsisStubAuthorityConformanceTests` leaves out.
- **Trap:** two passes: every name of a target, then every receiver, each in source order (P2.5-m1, -m3). A starred part is no leaf (-m4). A `let` target visits no receiver.
- **Allocation (D8):** per binder target of a function with a `global` or `nonlocal` declaration, or of one in which a nested def's `nonlocal` is looked for, a list of one per leaf and the iterators of `SelectMany`; the base made an iterator per part. Not per expression.
- **Census:** `DispatchSiteInventoryTests`, the row of `TargetIdentifiers` goes with its switch, (c); the comment above it, (f).
- **Unseen:** the arms for a list and for parentheses: the parser makes these targets canonical, and no input ran them at the base.
- **Reach:** r711.

### P2.6 — A refused read is found by the shared walk
Trial `a997add86` · **Net:** 14 · **Sites:** `N6Declarations.cs`:53-69

- **Form:** `ReadsRefusedN6Name` asks `AstHelper.ContainsDescendant` in place of a stack of its own.
- **Differs:** the order of the walk. The answer is whether such a node exists and the predicate only reads, so the order cannot show.
- **Trap:** no `stopAt`: a nested lambda and a default are looked into (P2.6-m1). The count of refused reads is tested first.
- **Allocation (D8):** the predicate, only in a program with a refused declaration, where the base made the stack.
- **Frames (D10):** recursion in place of the stack. The reader ran a lambda body with a chain of `+`: at 3,300 operands the base overflows, in `CheckExpression`, and the tip of the trial does not.
- **Unseen:** the count test left out: the same answers, more work.
- **Reach:** r703.

### P2.7 — The record of an N6 declaration, built once
Trial `c6fa56acf` · **Net:** 11 · **Sites:** `N6Declarations.cs`:176-185,422-434

- **Form:** (a) the pre-pass enters each module binding where it finds it, and the second loop over the record goes; (b) the arm for the module's own def or type reports and leaves the switch, and the unrefused `N6Declaration`, built twice with the same values, is built after it.
- **Trap:** in (b) the record stays unrefused, so a store under the declaration is still reported (P2.7-m3). In (a) the binding of an escaped variable is not recorded for a bare name (-m1).
- **Dead (D7):** the test for `Global` in the second loop: the binding is null for every other kind by the condition that computes it, and a null records nothing. That holds whatever symbol was found, cached, from outside the project, on a circular base or from an assembly.
- **Facts (D9):** `RecordN6DeclaredBinding` fills a set of the type checker, no table; between two entries nothing reads it.
- **Unseen:** a wrong `BareSpellingReaches` for the module's own def or type is in the facts only: the program is refused already (-m4).
- **Reach:** r701, r704.

### P2.8 — One report of a store that crosses
Trial `2104c0675` · **Net:** 21 · **Sites:** `N6Stores.cs`:212-214,216-217,230,234-235,237-239,244,248,255,264-265,272-293

- **Form:** `TryRefuseCrossingStore` takes the reach in place of two flags derived from it, and its two calls in `TryRefuseStore` are one. SPY0621 has one head and a tail for a type body, a lambda or a function.
- **Differs:** the three tails, word for word; `global` is literal in the type body's.
- **Trap:** both reaches to the module count as the module: else a type body's store is told as one to the enclosing function (P2.8-m1). The two early returns, now one, stay before `SetTargetBinding`, and that before every report.
- **Allocation (D8):** strings of a report only.
- **Unseen:** the early return for a property that is passed as an argument: SPY0389 is reported before this method is asked, so its loss would not show (a skeptic and the reader).
- **Reach:** r694, r709.

### W2 — Reports at one node take the node
Trial `feaadfb41` · **Net:** 18 · **Sites:** `BestCommonType.cs`:65-66,229-230; `DeclarationWithoutInitializer.cs`:42-43,84-85,88-89,97; `TypeDenotingReceiver.cs`:372-374; `TypeChecker.cs`:1126-1131,1136-1141,1190-1193

- **Form:** seven reports use the short `AddError`: `break` and `continue` in an `except*` handler, the default arm of `CheckStatementCore`, SPY0290, two of `BestCommonType`, and SPY0620, whose helper takes the node of its two callers. The default arm gave its code by position; it is named now (D5).
- **Differs:** not converted: `RefuseExpressionStatement`, whose line and span are of two nodes, and the reports of `TypeChecker.ClassScopeRule.cs`, which P2.1 replaces.
- **After:** P1.2 converted the other three reports of `BestCommonType`.
- **Unseen:** the default arm: no parsed program reaches it. A wrong span of SPY0290 changes the length of the caret line only (W2-m1).
- **Reach:** r702, r706, r707, r713.

## Group 3 — operators, try and conditional expressions

### P5.1 — One check for `and` and `or`
Trial `6914592a6` · **Net:** 38 · **Sites:** `Expressions.Operators.cs`:22,24-29,738,740-764,766-776,780,785-787,789-792,798-799,806-808

- **Form:** `CheckBooleanOp` in place of `CheckBooleanAndOp` and `CheckBooleanOrOp`; its local function `Refuse` holds the one text of the refusal.
- **Differs:** the word in the text (`GetOperatorSymbol`) and the polarity given to `ExtractNarrowedTypes`: `and` true, `or` false.
- **Trap:** behind an Unknown left operand the right one is checked once, by plain `CheckExpression`, and nothing is reported. The right operand's report stands after the narrowing scope is closed and after the test for Unknown.
- **Allocation (D8):** the text, joined from three strings, per report.
- **Frames (D10):** unoptimised, measured by the builder: `CheckBooleanOp` 272 bytes for 256, `CheckBinaryOp` 1376 for 1408, so 16 less per nested level.
- **Census:** `N6NarrowingRouteSources` (`NameResolutionDifferentialTests.N6Consumers.cs:329-330`), two rows to one that keeps both narrowings, (d); `:1291`, 4 to 3, (a); `TruthinessConformanceTests.cs:845`, 13 to 10, (a); the wording of both, (f).
- **Scans:** the scan of the `ApplyNarrowings` sites does not see `or` lose its narrowings any more: the one call serves both (planted: red at the base, green at the tip). The fixture `narrowing/narrowing_or_rhs` holds the rule.
- **Unseen:** a truthiness fact on the right operand behind an Unknown left shows in the recorded facts only (a skeptic's and a reader's reading).
- **Reach:** r714.

### P5.4 — Constant integer results
Trial `1694e676f` · **Net:** 30 · **Sites:** `Expressions.Operators.cs`:545,561-564,574,576-577,579-580,583-590,595-596,658-674,676,692-693,698-701,712-715,723,728-731

- **Form:** `TryFoldIntegerPower` has one rung for `uint64`; a pair classified as `uint64` skips the `int` and `long` rungs. `ReportIntegerPowerOverflow` answers Unknown itself. The overflow check of `+ - *` keeps one bool for the width.
- **Trap:** `4UL ** 2` stays `uint64`. A result type other than `int` and `long` returns first (`3000000000U + 1U`). Shifts stay out of the test for a nested overflow: `(1 << 40) + 1` reports SPY0348 twice at the base (a skeptic's measurement).
- **Dead (D7):** the arm of the `uint64` pair is the last rung: `IntegerPowerRules.Classify` answers `uint64` only when the left type is `uint64`, and then the rung's condition holds. Both operands are primitive integers there, so no symbol enters: not from the cache, not from another module, no base, no assembly.
- **Comment corrected:** `2 ** 63UL` never reached the last rung, since the constant 2 converts first; `(-3) ** 40UL` does.
- **Scans:** `DiagnosticCodeEmissionSiteTests` does not see SPY0328 lose its report, at the base and at the tip alike: the name of the method holds the name of the code.
- **Reach:** r719, r720.

### P6.1 — The seven refusals of `?`
Trial `7447b21bc` · **Net:** 24 · **Sites:** `Expressions.Operators.cs`:3108,3110-3113,3121,3123-3126,3132,3134-3137,3151,3153-3166,3168-3171,3178-3184,3186-3190,3194,3196-3199

- **Form:** a local function `Refuse(message, code)` in `CheckQuestionMarkExpression` reports at the whole `?` expression and answers Unknown.
- **Differs:** text and code. None marks error recovery, before or after.
- **Trap:** no function, a lambda and `finally` are asked before the operand is checked, so the operand's reports do not exist then. An Unknown operand answers in silence. `IsAssignable` is asked once, with its arguments in the same order. The operand starts where the expression starts, so a report at the operand differs in the span only (P6.1-m2).
- **Frames (D10):** unoptimised, measured by the builder: `CheckQuestionMarkExpression` 960 to 448 bytes.
- **Reach:** r722.

### P6.5 — The shared base of several exceptions
Trial `5d0fc4c8f` · **Net:** 40 · **Sites:** `Expressions.Operators.cs`:3006-3016,3030,3035-3042,3044,3046-3055,3058-3075

- **Form:** `FindCommonExceptionBase` intersects the chains with one `Where`; `GetExceptionAncestorChain`, which only forwarded, goes; `IsExceptionSubtype` is one expression.
- **Trap:** the result keeps the order of the first chain, most specific first; an Unknown type takes no part; an empty intersection stays empty and ends in the fallback, it does not start again from the next chain. Types are compared by `SemanticTypesAreSame`, not `Equals`.
- **Kept:** the test for an empty chain, though `GetAncestorChain` ends every chain in `object`.
- **Allocation (D8):** a closure for every type of `try[A | B]` and of a bound `except (A, B) as e`; for each after the first a delegate and an iterator. The closure per ancestor was there.
- **Reach:** r724; the fixture `except_tuple_binding_common_base`.

### P6.7 — The store of a conditional expression
Trial `1e0e06ac1` · **Net:** 22 · **Sites:** `Expressions.Operators.cs`:2209-2221,2240-2241,2271-2283,2286,2293,2322-2332,2334

- **Form:** `CheckConditionalExpression` keeps the enclosing store as one `StoreContext?` in place of five locals; `AdmitConditionalBranchesIntoSlot` asks for the two verdicts once.
- **Differs:** `BestCommonType` gets `StorePosition.Declaration` by name: it is reached only without a slot, where the local had that value.
- **Trap:** the second question, `IsAssignable(elseType, thenType)`, picks nothing, and the first draft dropped it. Two skeptics refuted that with programs of two modules: `IsAssignable` resolves the type arguments of the supertypes it walks, which can report SPY0202 and record. The question stays, with a comment. Both branches are classified before either is reported. The store's operator and dunder are not given to the branches.
- **Frames (D10):** unoptimised, measured by the builder: `CheckConditionalExpression` 720 to 704 bytes, `AdmitConditionalBranchesIntoSlot` 368 to 352.
- **Unseen:** an operator or dunder given to the branches on a route whose message prints neither (a reader's account).
- **Reach:** r716, r717 (the second question, P6.7-m1), r718.

### PX.6 — One table of the binary operators' text
Trial `069edeb21` · **Net:** 30 · **Sites:** `UnparseVisitor.cs`:818; `Expressions.Operators.cs`:3209-3239

- **Form:** `GetOperatorSymbol(BinaryOperator)` answers `UnparseVisitor.BinaryOperatorText`, which becomes `internal`: one word in `Pretty/UnparseVisitor.cs:818`, outside the 21 files. The two tables held the same 27 rows and the same default (compared by three skeptics, once by script).
- **Kept:** the table of the unary operators, which has no twin.
- **Trap:** from here on a change of the unparser's spelling changes the messages, and nothing at that method says so.
- **Unseen:** the rows `is`, `is not` and `|>`: the builder, a skeptic and a reader found no message that prints them. Only the unparser's tests hold them.
- **Reach:** r714, r721; for `not in` the fixture `in_needle_not_in_mismatch`.

### W3 — Reports at one node through the short `AddError`
Trial `1d6030f89` · **Net:** 23 · **Sites:** `Expressions.Operators.cs`:240-242,648-651,929-930,948-949,1135-1136,1193-1195,1244-1247,1511-1514,2395-2397,2634-2636,2881-2882,2891-2893

- **Form:** twelve calls of `TypeChecker.Expressions.Operators.cs` pass the node, with the code by name (D5).
- **Differs:** not converted: the calls that P5.3 and P6.4 rewrite, and those whose position and span come from two nodes (a keyword of a pipe, a pipe's call and its callee, a needle and its link).
- **Trap:** a negative shift count is reported at the count, a void operand of a comparison at that operand, not at the left one.
- **Reach:** r715, r723; the report at `:928`, "only 1 is provided via pipe", which no input ran before, r495.

## Group 4 — statements, loops, with

### P9.1 — The right side of a collection mutation
Trial `e16487588` · **Net:** 57 · **Sites:** `Statements.cs`:718-719,721,729,734-768,771-784,787-811,814-864,866-869,871-873

- **Form:** `ValidateCollectionMutationRhs` is void, since its one caller discards the bool; the early returns are else-ifs; the four operator refusals go through a local `RefuseShape`, the two projections through a local `RecordProjection`.
- **Differs:** the steer; the comparison (`IsVarianceConvertible` for a list and a set, `IsAssignable` for the count and the pairs, `Equals` for a dict); the slot of the projection (the element for a list, none for pairs).
- **Trap:** the projection is classified only after the element check: before it, a refused tuple gets SPY0220 for each element. The four tests of a length stay: a type restored from the cache can be short (a skeptic measured a `dict` with one argument, the wrong split of #2123).
- **Dead (D7):** `default: return false`: the four members of `RhsShapeKind` each have an arm, and the value is a constant of `AugmentedCollectionAssignment.Classify`. No cached symbol, foreign module, base or assembly makes a fifth.
- **Facts (D9):** two calls of `SetIterableProjection` become one; same node, same value.
- **Scans:** the code is passed by name, or `ClrMemberFidelityMatrixTests`, which counts the text `code: ...AmbiguousCallableReference`, would miss a new emitter there.
- **Unseen:** nothing known. **Corrected at the verification:** this line named the slot given for pairs; r599, r728 and r729 see it.
- **Reach:** r728 (accepted), r729 (refused).

### P10.1 — The statements of a block, checked once
Trial `99ca7cf6e` · **Net:** 28 · **Sites:** `Statements.cs`:1512-1516,1530-1534,1541-1545,1565-1569,1682-1686,1691-1693,1911-1915,2032-2036,2050-2054,2378-2384

- **Form:** `CheckBlockAndExitScope(body)` raises the control-flow depth, checks the statements, lowers it and leaves the scope, for nine blocks.
- **Differs:** the else bodies of `while` and `for` do not raise the depth; `except`, `with` and the cases of a match raise it before their items. They are no callers.
- **Trap:** `EnterScope` with its literal stays at each caller: `ScopeKindRosterTests` reads the literal, so the helper does not take the name. One step moves: a `for` unmarks its non-negative induction variable after `ExitScope`, not before. `ExitScope` does not read that set; only an index access does.
- **Frames (D10):** one small frame per nested block. The builder measured, on a stack of 1,024 KB, the longest sum below 0 and 80 nested blocks at P10.7 against the base: no kind of block lost.
- **Unseen:** the unmarking dropped altogether: no later statement can name the symbol. No scan pairs `EnterScope` with `ExitScope`, at the base neither.
- **Reach:** r725.

### P10.2 — The escape walk takes a body
Trial `8ecb4474f` · **Net:** 21 · **Sites:** `Statements.cs`:2042-2045,2373-2375,2388,2393,2396,2398-2487

- **Form:** `ReportEscapingControlTransfer` takes the statements of a block; a local `Descend` carries the three arguments that never change.
- **Trap:** the `return` of an arm is a `break` now; a `return` left behind drops the statements after it (P10.2-m4). Both bodies of a loop count as inside it; `elif` comes before `else`. `DeferBodyControlFlowTotalityTests` pins the names `brk`, `cont` and `insideLoop`.
- **Allocation (D8):** an array of one element per decorated statement inside a `finally` or `defer` body.
- **Frames (D10):** two small ones per level instead of one, on a walk that runs before the deeper `CheckStatement` recursion over the same body.
- **Unseen:** the arm of a decorated statement runs in the record, but no program named here has a jump in it. **Corrected at the verification:** the program given here, a refused decorator (SPY0105) before a `break`, does not use the arm: the parser keeps the plain `break`, and a compiler without the arm reports the same. Only `@suppress` makes the node, and a jump after it is refused (SPY0100). No program is known.
- **Reach:** r868, r869, r877.

### P10.3 — Loop rebinding, one predicate per node
Trial `f13484c7a` · **Net:** 26 · **Sites:** `Statements.cs`:1772-1773,1798-1839

- **Form:** the visitor `ReassignmentFinder` overrides `Visit` and asks one predicate, `Rebinds`, of every node; its six overrides, each a test and the descent, go.
- **Trap:** a with item and an except handler are no nodes, so both are asked at their statement. The class keeps its name: `ReassignmentFinder.TargetBindsName` is a roster key, and a re-key of one row to one is no edit of D3. The `with` arm is a method of its own, `WithBindsName`, so that its reader still shows a dropped target.
- **Allocation (D8):** none new. The first form asked `AstHelper.ContainsDescendant` and saved 18 lines more; measured, it allocated 72 to 120 bytes per statement of the body, and again for each such loop around it, so it was replaced.
- **Frames (D10):** one small frame more per level of the walk.
- **Scans:** `WithItemReaderConformanceTests` does not see a new reader of with items written inside `Rebinds`, which also reads the `Target` of an assignment and of a `for`. Red at the base, silent after. The reader that is there is seen.
- **Unseen:** the answer shows only in the indexer that the C# uses, and only over a list whose type is written (`xs: list[int]`), a skeptic's measurement. An inner `for` over the same name, forgotten, shows in no input (verification; program below).
- **Reach:** r726.

### P10.7 — A with item asks for its protocol once
Trial `5dc554978` · **Net:** 52 · **Sites:** `Statements.cs`:2260-2262,2276-2278,2280-2286,2288,2291-2299,2506-2507,2509,2511-2526,2530-2532,2534-2560,2562-2570,2604,2606,2610-2611,2616-2623

- **Form:** `ContextManagerProtocolOf` answers both methods or null, `EnteredType` the type of the `as` name, `IsDisposableType(type, isAsync)` serves both interfaces.
- **Trap:** the dunder protocol first, then the interface; a builtin with a CLR type is asked for `IDisposable` in a sync `with` only, so `async with open()` stays refused; a task is unwrapped for `async` only; a void or absent return type gives the manager's own type; the return type of a generic manager's `__enter__` is taken without a substitution.
- **Dead (D7):** the null tests of the two methods behind a dunder kind. The kind is given only after the same look-up found both in the same list. Cached symbol: the list may lack a method, but both questions read the one list. Module outside the project: the same. Circular base: no base is walked. Assembly: the same list, or no protocol. A skeptic ran warm projects and circular bases: `:2556` never ran.
- **Facts (D9):** the call of `SetContextManagerLowering` is written anew, one per accepted item with the same three values.
- **Unseen:** another overload of `__enter__` or `__exit__` than the first (a reader found no such type past the validators); an async `__aenter__` without a result behind an `as` name, which no input has (verification; program below).
- **Reach:** r730, r731.

### W4 — Reports at one node through the short `AddError`
Trial `6514a8600` · **Net:** 45 · **Sites:** `Statements.cs`:29-30,38-39,74-75,132-133,141-142,320-322,345-347,356-358,410-411,426-428,628-630,655-657,940-942,1130-1131,1357,1384-1386,1393-1394,1423-1424,1434-1436,1461-1463,1476-1478,1588-1589,1848-1849,1902-1904,1932-1934,2014-2016,2207-2208,2269-2272,2365-2367

- **Form:** 29 calls of `TypeChecker.Statements.cs` pass the node. Three gave the code by position; it is named there now (D5).
- **Differs:** not converted: the refusal of an augmented store to a tuple (position of the target, span of the assignment), the reports at a handler or a with item, which are no nodes, and the three that P9.4 and P6.4 rewrite.
- **Trap:** `X ??= 3` on a constant is reported at the assignment; the target starts at the same place, so only the span tells them apart (W4-m4).
- **Reach:** r727.

## Group 5 — patterns, unpacking, literals, expressions

### P8.1 — An unpacking leaf takes only what it uses
Trial `6b69fe3a1` · **Net:** 65 · **Sites:** `Statements.Patterns.cs`:1969-2000; `Statements.Unpacking.cs`:93,100,129-138,147,217-232,236-237,246-247,253,258,262,283-286,296-298,326,341-344,346-348,355-356,376,378

- **Form:** one index in `CheckUnpackingTargets` picks both the type and the value node of a target: from the front before the star, from the end after it. `ValueNodeForTarget` and `NonStarTargetType` (P11.4) go, and with them six parameters of the three leaf binders.
- **Differs:** only the positional arm marks a leaf of Unknown type as error recovery; it still does.
- **Trap:** the star at the front, `*q, last = (1,)`: the rest is empty and the computed index of the star is -1, so the starred leaf must not ask for a value node (P8.1-m2). A target after the star counts from the end for its node too (P8.1-m3).
- **Dead (D7):** `NonStarTargetType` always gave back its fallback: the per-element types exist only together with a source tuple built from the same list. Its last `return fallback` (`Statements.Patterns.cs:1991`) runs on no input. Cached symbol, module outside the project, circular base, referenced assembly: no symbol takes part. A tuple type from the cache has no literal beside it, so both forms read the same list.
- **Facts (D9):** the call of `SetTargetBinding` asks `predecessor != null` where it asked for the kind; every caller passed the two in step.
- **Unseen:** a lost or an added recovery mark on a leaf of Unknown type shows in the facts only (a skeptic's and a reader's account).
- **Reach:** r755; order of reports r540, r547, r548, r603.

### P8.2 — One check of a list or set literal
Trial `21ca4c3a6` · **Net:** 44 · **Sites:** `Expressions.Literals.cs`:41,44,46,49,53-54,56-57,64,66,68,73,78-82,86,88,152-198,498-502,541-545; `Expressions.cs`:46,48

- **Form:** `CheckListOrSetLiteral(literal)` for `CheckListLiteral` and `CheckSetLiteral`, called from the dispatch without a wrapper. The steers of the best common type are two static fields; the comprehensions read them too.
- **Differs:** the name of the expected generic, the hint of the empty literal, the noun of the report, the steer. All four are chosen by kind in the method. The first two and the steer have a mutant each; the noun has none, and r516 prints both.
- **Trap:** a set literal under a list slot takes nothing from it, and the reverse (P8.2-m2). The definition stamped on the result is that of its own kind (P8.2-m3).
- **Frames (D10):** one method in place of the other, not on top of it. The builder's Debug measurement at the tip of the group, smallest stack that suffices in steps of 16 KB, base and tip: 120 nested lists 1448 and 1448, sets 1448 and 1463.
- **Census:** `StoreSeamConformanceTests`, 54 to 53, (a); a sentence of the count's history, (f).
- **Scans:** `BuiltinTypeNameComparisonScanTests` accepts only a literal or a `BuiltinNames` constant as comparand, so a builtin type's name compared with the local `name` is not seen. With a constant the comparison is seen: planted in the dict literal beside it, for the merged method a skeptic's reading.
- **Reach:** r736, r737; order of reports r515, r516; the empty set r517.

### P8.3 — One check of a list or set comprehension
Trial `6d41d155d` · **Net:** 32 · **Sites:** `Expressions.Literals.cs`:340-341,346,350,463,465,467,472,474,482-483,494-495,497,506-540,546-549; `Expressions.cs`:51-52; +2 of this lane

- **Form:** `CheckListOrSetComprehension(comprehension)` for the two methods. The slot is read once, before the scope is entered. `ContextualElementType` loses `element`.
- **Differs:** name, scope name, noun, steer. A comprehension stamps no `GenericDefinition` on its result, a literal does; both stay so.
- **Trap:** the two `EnterScope` calls stay, with one literal each: `ScopeKindRosterTests` throws on a computed argument, a conditional included. The expectation is read before it is cleared, and the join runs after the scope is left.
- **Dead (D7):** neither caller of `ContextualElementType` passed `element`, so it was always null; no symbol takes part.
- **After:** P8.2, for the steers.
- **Census:** `StoreSeamConformanceTests`, 53 to 51, (a); a sentence of the count's history, (f).
- **Left stale:** a comment of `StoreConversionMatrixTests.cs:539` names `CheckListComprehension`. It was half false at the base: the method calls `JoinCollectionOperands`, not `AdmitCollectionElements`.
- **Reach:** r736, r737; order of reports r515, r516.

### P8.4 — Expected element types read in one place
Trial `b7b863e17` · **Net:** 11 · **Sites:** `Expressions.Literals.cs`:22-24,29,52,100-106,124,126,132,138,310-311,323-324,556; +3 of this lane

- **Form:** `ComprehensionElementExpectations`, now `ExpectedElementTypes(name, count)`, also answers for the empty literal, the list or set literal and the dict literal: the type arguments of an expected generic of that name with that many arguments.
- **Trap:** every site reads it once, before an element is checked. The empty literal still copies the list. The slot of a dict's values is used twice, for the check and for the join (P8.4-m3).
- **After:** P8.2 and P8.3.
- **Scans:** `BuiltinTypeNameComparisonScanTests` sees a builtin type's name compared with a constant, and the three literals used constants; in the helper the comparand is a parameter, which it does not see. The old helper and `TryInferEmptyCollectionType` were blind in the same way.
- **Left as it is:** the second paragraph of the helper's summary still speaks of comprehensions only.
- **Reach:** r736, r737; order of reports r515.

### P8.5 — A builtin slice records its lowering once
Trial `4f2ef8962` · **Net:** 16 · **Sites:** `Expressions.Literals.cs`:1006-1038

- **Form:** the five arms of `CheckSliceAccess` choose a `SliceLoweringKind`; one statement records it, one gives the result.
- **Differs:** list, bytes and ndarray return the type of the object, with its `| None`; `str` returns `str` without it; an array returns `list[T]`.
- **Trap:** the array's element is read from the receiver's view, not from the object, which can be `array[int] | None` (P8.5-m4). An array without exactly one type argument falls on to the next questions. The order stays: list, str, bytes, array, ndarray, then `__getitem__`, then the tuple.
- **Facts (D9):** five calls of `SetSliceLowering` become one; same node, same values.
- **Reach:** r752, and r751 for the ndarray; order of reports r537.

### P8.6 — The refusals of a slice are written once
Trial `3190fa00d` · **Net:** 14 · **Sites:** `Expressions.Literals.cs`:993-997,1094-1106,1108-1115

- **Form:** the refusal of an Optional goes through `ReportStrictOptional`, which has the same text, code, position and span. The two bounds of a tuple slice are one condition with one refusal.
- **Differs:** the refusal of the step has another text and stays apart.
- **Trap:** both bounds must pass (P8.6-m3); an absent one keeps 0 or the arity. A refused slice returns the type of the whole tuple (P8.6-m4).
- **Scans:** `LogicalResultSteerMatrixTests` does not see a phrase of its families that reaches `ReportStrictOptional` as an argument, such as "operator slicing". The helper's older callers have the same blind spot at the base.
- **Unseen:** the stop resolved although the start is refused. `TryResolveConstantIntBound` reports nothing, so no output differs.
- **Reach:** r753; r537, r538.

### P8.7 — Slice and format ask for the receiver symbol
Trial `f9aae4ae1` · **Net:** 22 · **Sites:** `Expressions.Literals.cs`:910-916,1043,1045-1049,1051-1072

- **Form:** two switches over `UserDefinedType` and `GenericType` are `TypeInferenceService.OperatorReceiverSymbol`, the same arms. The look-up of `__getitem__`, operator table first and then protocol table, is one condition.
- **Trap:** the receiver is the view, not the object, for `T | None` (P8.7-m1). Only the first table that has the name is searched. An inherited `__getitem__` is refused before and after.
- **Dead (D7):** the base also went on to the second table when the first held a null list. None does: `RegisterDunderMethod`, `CachedModuleDiscovery`, `DataclassSynthesis` and `BuiltinRegistry` each store a list (read by a skeptic and again by the independent reader). Cached symbol: the tables are derived again from the methods, and a warm build of a class with `__getitem__(self, s: slice)` answered as the cold one. Module outside the project: the same writers. Circular base: no base is walked. Referenced assembly: `CachedModuleDiscovery`.
- **Facts (D9):** a call of `SetSliceLowering` is indented anew.
- **Unseen:** the order of the two tables; `__getitem__` stands in one of them only.
- **Reach:** r752, r753, r741; r519, r537.

### P8.8 — A tuple literal decides its types once
Trial `ef51f4296` · **Net:** 15 · **Sites:** `Expressions.Literals.cs`:234-239,248-249,256,258-267,269-270,272-275

- **Form:** the element types were copied and then assigned again on both ways; the copy goes. The named tuple is built with its names, not copied to get them.
- **Differs:** the form with a spread has no names and keeps its own return.
- **Trap:** `AdmitTupleElements` is asked before `DecideTupleIndexTypes`, and not at all when a slot holds a type parameter: `t: tuple[T, int8] = (v, 1)` stays refused (P8.8-m3).
- **Dead (D7):** the first copy, by definite assignment; no symbol takes part in any of the four cases.
- **Allocation (D8):** one list fewer per tuple literal, one record fewer per named one.
- **Narrowed:** the like change in `CheckMultiAxisAccess` is left out. The parser builds a `MultiAxisAccess` only when a dimension is a slice, so no source program runs that half; r528 was written for it.
- **Unseen:** `ElementNames` empty in place of null: `IsNamed` tests the length, so only the table of types in the facts could tell. No mutant.
- **Reach:** r737, r743; order of reports r544.

### P11.1 — One builder of the two synthetic unions
Trial `1b4d1cccc` · **Net:** 50 · **Sites:** `Statements.Patterns.cs`:1463-1464,1467-1471,1473-1492,1494,1496,1500-1504,1507-1508,1510-1511,1514-1518,1520-1538,1540,1543-1547,1550,1552-1556,1558-1565,1567-1568

- **Form:** `GetSyntheticOptionalUnion` and `GetSyntheticResultUnion` name their cases; `CreateSyntheticUnion` and `CreateSyntheticCase` build the symbols and link each case to its union.
- **Differs:** the name of the field (`error` for `Err`, else `value`), its type parameter, and `None`, which has no field.
- **Trap:** the link from a case to its union: without it the payload stays `E` (P11.1-m3). Both unions are built once per checker, as before.
- **Allocation (D8):** small arrays, once per checker.
- **Reach:** r735; r558.

### P11.2 — The head of a pattern is resolved once
Trial `338186c96` · **Net:** 24 · **Sites:** `Statements.Patterns.cs`:947-951,953-954,956-957,968-971,973-977,983-987,1001,1003-1029,1098,1100-1119,1121-1144

- **Form:** `TryRecordUnionCaseHead` resolves a head as a case of the scrutinee's union and records it, for three patterns. `TryResolveDestructuringHead` adds the class test for the two that take the subject apart. `RecordUnionCaseHeadReference` is part of the first.
- **Differs:** the noun of the class test; the positional pattern alone refuses a class that cannot be taken apart.
- **Trap:** the union is asked first (#1562). `SetPatternType` and `SetTypeTestType` stay with the type pattern: an `as` around another pattern reads the absence of the pattern type, and would else bind the case in place of the union (P11.2-m1).
- **Facts (D9):** three calls of `SetPatternUnionCase` become one. For a type pattern the annotation of the head is now written before `SetPatternType`, not after it: two tables, and nothing reads between.
- **Unseen:** in the refusal of positional deconstruction, the test that the base of the class is a union, which stays. A skeptic found no program that reaches it with a union there.
- **Left stale:** `UnionCasePatternVectorTests.cs:53` names `RecordUnionCaseHeadReference`.
- **Reach:** r742; r611. P11.2-m4, a head without its reference, changes no output of the compiler: only the facts, hover and go-to-definition.

### P11.3 — One check of an unpacked value in its slot
Trial `871226ce4` · **Net:** 33 · **Sites:** `Statements.Patterns.cs`:1684-1702,1753-1761,1839-1852,1868-1875,1910,1913-1918,1920-1921,1923,1927-1928

- **Form:** `CheckUnpackedValue(valueNode, valueType, slot)` checks the source node of an element under the slot of its target, for a name, a member or index target and the elements beside a star, and gives a `None` the type of a nullable slot (#1707).
- **Differs:** beside a star the caller goes on with the slot in place of void; the flat arms go on with void. Either one done the other's way is a mutant (P11.3-m2, -m3).
- **Trap:** without a slot, the node is checked only when the caller has a placeholder type.
- **Facts (D9):** three calls of `SetExpressionType` become one, right after the check, where the flat arms wrote after the report of the store. `VoidType.IsAssignableTo` accepts any `NullableType` first, so there is no report, and nothing between reads the type of the node.
- **Frames (D10):** one more below the check of each value; none is held while a nested target is checked.
- **Census:** `StoreSeamConformanceTests`, 51 to 49, (a); a sentence of the count's history, (f).
- **Scans:** a new caller of `CheckUnpackedValue` pushes a slot and does not move that count. A raw write of `_expectedType` is still seen.
- **Left stale:** `BestCommonTypeMatrixTests.cs:509` says that `CheckStarValueElements` pushes each element; it does so through `CheckUnpackedValue`.
- **Reach:** r746, r747; r603.

### P11.5 — Flatten `CheckMemberAccessPattern`
Trial `042f8c4cc` · **Net:** 23 · **Sites:** `Statements.Patterns.cs`:1198,1200,1203-1204,1206,1208-1218,1220,1253,1255,1261,1270,1275,1277-1295,1302,1308,1310-1312,1318-1331

- **Form:** the walk over the modules is one loop that stops at the first segment that is not exported, or is neither a type nor a module. The blocks for a union and an enum return once; field and property are two arms of one chain. `parts` is read throughout.
- **Trap:** an enum over `E | None` is accepted (P11.5-m2). A path that goes on after a case or a member belongs to neither block and falls on to the fields (P11.5-m4). An unknown member of an enum is reported before a wrong subject type.
- **Dead (D7):** `typeIndex = 0` for a type as first segment: it is 0 already.
- **Unseen:** the two enum symbols compared by name instead of by identity. It takes two symbols of one enum. **Corrected at the verification:** a re-exported enum has two, and the program is under "Programs for the next recorder".
- **Reach:** r591 (a package below a package), r738, r748; r611.

### PX.1 — One maker of a captured variable
Trial `35383b138` · **Net:** 36 · **Sites:** `Expressions.Literals.cs`:695-709; `Statements.Patterns.cs`:206-217,686-697,732-743,1778-1789

- **Form:** `NewCapture(name, type)` makes the variable for five sites: a binding pattern, a refused capture, an `as`, a flat tuple target, the target of a comprehension.
- **Differs:** only the comprehension passes the escape of the name (#1326); the other four do not, as before. `Define` and every fact after it stay with the caller, so the binder census keeps its five keys.
- **Trap:** no span, no file, no name end: the rename request of the language server answers for a symbol that has a file or a span, so to add one is a change. The escape on a flat tuple target would repair a defect of the base (SPY0230 for `int("5")` after `` `int`, y = t ``), and so is a difference (PX.1-m2).
- **Position:** two sites read it from the binding pattern, now from its name; the parser gives both the same token.
- **Unseen:** a wrong type on the symbol changes no output at the four pattern sites, because `SetVariableType` is written right after it. Only the state of the symbol in the facts holds it. No mutant.
- **Reach:** r732, r739, r740; r521, r590.

### P7.3 — `None` is typed in the dispatch
Trial `092c90804` · **Net:** 26 · **Sites:** `Expressions.cs`:37,601-626

- **Form:** `CheckNoneLiteral` read nothing and returned `SemanticType.Void`; its one caller, the dispatch of `CheckExpression`, says so itself. A summary that told of a record it no longer made goes with it.
- **Trap:** the arm itself stays, else `None` falls to the default arm and is reported as an unknown kind.
- **Reach:** r746, r747.

### P7.4 — Refuse a pending `out auto` where found
Trial `715a5e401` · **Net:** 15 · **Sites:** `Expressions.cs`:536-547,550-556,558,560-564,567-574

- **Form:** the iterator that listed the pending arguments and the loop that refused them become `RefuseUnresolvedAutoOutBinding`, asked for each positional and then each keyword argument.
- **Trap:** the iterator was lazy, so test, report and mark already took turns; the order from left to right stays (P7.4-m1). The report points at the argument and spans the modifier.
- **Allocation (D8):** one iterator fewer per call expression.
- **Unseen:** the loop over the keyword arguments, kept on both sides. The parser puts an `out` argument among the positional ones only (`k=out c` is SPY0104), so `Expressions.cs:571-573` runs on no input and would need its own proof to go. The recovery mark is in the facts only.
- **Reach:** r749; order of reports r496, r545.

### P7.5 — One prologue for the subject of a match
Trial `82f0ab322` · **Net:** 12 · **Sites:** `Expressions.cs`:1215-1232; `Statements.Patterns.cs`:76,78-83,85-87,89-90,92

- **Form:** `CheckMatchSubject(scrutinee)` for the statement and the expression: the facts at the dispatch point, the mark that suppresses a cast (#1370), the check, the policy for a void subject.
- **Trap:** `_currentFacts` is assigned and not restored on return: the arms read it, and `CheckStatement` restores it (P7.5-m4). The mark stands on the node inside the brackets of `match (x):` (P7.5-m1).
- **Frames (D10):** one small frame more for each match expression that is the subject of another, `match match x:`. The parser stops at 120 levels; 118 compile, and the builder's Debug measurement gives the same stack for base and tip.
- **Left stale:** `VoidMatchScrutineeSingleDiagnosticTests.cs:12` tells of two checkers, and the fixture `narrowing/narrowing_match_expression_1502.spy:6` names `CheckMatchExpression` as the reader of the facts. The like comments in `BasicBlock.cs` and `NarrowingFlowAnalysis.cs` are corrected by C1.
- **Reach:** r754, r756; order of reports r524, r543, r606.

### W5 — Reports at a node through the short `AddError`
Trial `c2d66d91f` · **Net:** 80 · **Sites:** `Expressions.Literals.cs`:35-36,219-221,374-376,666-667,861-862,1086-1087,1135-1136,1160-1161,1204-1206; `Expressions.cs`:89-91,120-122,217-220,230-232,250-252,368-370,393-395,582-583,596-597,635-636,646-647,665-667,701-702,732-733,747-749,783-785,1280-1282,1325-1327; `Statements.Patterns.cs`:54-56,566-568,588-590,608-610,874-876,891-893,905-907,919-921,1050-1052,1079-1081,1156,1159-1160,1228-1230,1267-1269,1299-1301,1339-1341; `Statements.Unpacking.cs`:57-58; +11 of this lane

- **Form:** 47 calls of the group's four files pass the node: 18 in `Expressions.cs`, 10 in `Expressions.Literals.cs`, 18 in `Statements.Patterns.cs`, 1 in `Statements.Unpacking.cs`. The candidates' proposals call it P7.W, P8.W and P11.W.
- **Differs:** not converted: a position and a span of two nodes (the inline modifier, the target of a comprehension's clause, a divergent `as`, a name bound inside an alternative), the error position of an unpacking, a report without a span, and what another candidate rewrites.
- **Frames (D10):** eight reports of `CheckPattern` keep the long form. Converted, the frame of that recursive method takes 672 bytes in optimised Release, for 608 at the base and 592 now, and nested patterns overflow earlier. `NoInlining` on the short `AddError` does not help (measured).
- **Trap:** the report for an expression of unknown kind gave its code by position; it is named there now (D5). The undefined name keeps the data of its suggestion (W5-m3), which no text of the compiler shows: it feeds the editor's quick fix.
- **Unseen:** that report itself, `Expressions.cs:215-220`: every kind has an arm, so no program reaches it. Reading only.
- **Reach:** r750.

## Group 6 — assignability, narrowing conditions, utilities, store conversion, leftovers of the access files

### P12.1 — Read a condition with the shared recogniser
Trial `c980721d1` · **Net:** 38 · **Sites:** `Utilities.cs`:357-360,366-404,795-796

- **Form:** `ExtractNarrowedTypes` reads the condition through `NarrowingConditionInterpreter.Recognize`, which has the same five arms in the same order and polarity, and resolves the facts in one loop.
- **Trap:** a later fact wins on the same key, so the indexer, not `TryAdd`; a fact that resolves to nothing removes no earlier entry. Resolving is not pure (it can type a module value at its first read): its calls keep their number and order. Recognising now runs for the whole condition first; it only looks up a name.
- **Allocation (D8):** one dictionary and one delegate per question instead of per operand; a `Concat` object per composite. A reader measured 1,200 operands on one key at 1.2 s before and 1.5 to 1.7 s after, 300 distinct keys at 1.0 and 0.6 s.
- **Census:** `TypeCheckerClrTypeTotalityTests.cs:15-17`, the note that this method is an `if` chain, (f).
- **Left stale:** three comments in `Analysis/ControlFlow/NarrowingFlowAnalysis.cs`; C1 corrects them.
- **Reach:** r831 to r834.

### P12.2 — Each arm of `IsAssignable` answers once
Trial `4b0ddaa99` · **Net:** 34 · **Sites:** `Utilities.cs`:1078,1080-1081,1083-1084,1086-1116,1133-1134,1136-1137,1140-1146,1171,1173-1185,1218,1220-1225,1457-1460,1487-1488

- **Form:** a raw test in front of `IsAssignable` of the same pair goes, since that method starts with it; the function arm returns inside its loop; variance answers yes, no or no opinion through one pattern; the supertype match asks `NamesSameDeclaration`.
- **Differs:** the supertype match gives `NamesSameDeclaration` the target first, where the base put the supertype first; both predicates inside are symmetric.
- **Trap:** the raw test from the source's parameter to the delegate's stays in front: without it the reverse question can start a walk over supertypes, which can record. So the two function arms stay apart. "No opinion" still goes on to the CLR fallback, "no" does not. `targetDef != null` stays.
- **Dead (D7):** the way on for a function type of equal arity that failed: `FunctionType` is sealed, has no CLR type and no declaring symbol, is no instantiated generic, and the last arm wants a generic target. The proof is on the kind of the record, so the cache, a module outside the project, a circular base and an assembly do not matter. A type restored with a wrong count does not enter the arm, before or after.
- **Cost:** the target's definition is resolved once per supertype; that is a look-up only when the type carries none (a reader's account).
- **Unseen:** the raw test dropped: a reader found no program with another answer.
- **Reach:** r760, r764, r835, r836.

### P12.4 — A type test records its decision once
Trial `706a59a69` · **Net:** 17 · **Sites:** `Utilities.cs`:491-492,494-497,500,603-616,618,620-621,727-736

- **Form:** `DecideBoundTypeTest` chooses the type in three arms and records it once; `BuildClosedTypeTestType` goes; `ClassifyTypeTestAnnotation` asks for the three modifiers once.
- **Trap:** the order: an array for a bare `list` that is not escaped, a name without parameters, a generic name filled from the subject; the last walks supertypes. A wrapped spelling is still resolved once before it is left unrecorded: `except Missing?:` gets its SPY0202 only there (a skeptic's measurement).
- **Facts (D9):** three calls of `SetTypeTestType` become one; the same node and flag, and in the first arm the subject's own type object.
- **Unseen:** an equal type built anew in the first arm (a reader's account).
- **Reach:** r770, r775, r837, r838.

### P13.2 — One resolver of an event's owner
Trial `f9f8b16a4` · **Net:** 34 · **Sites:** `Utilities.cs`:3114-3122,3179-3209

- **Form:** `TryResolveEventAccess` asks `ResolveEventOwner`, whose body it repeated, and then searches the event. `FindEventInHierarchy`, with this one caller, goes.
- **Trap:** the owner is asked once and before the search: `GetVariableType` can type a module value at its first read. `ResolveEventOwner` answers the receiver's type, not the ancestor that declares the event, and is untouched.
- **Census:** `NameResolutionDifferentialTests.N6LookupCensus.cs:378`, the row of `TryResolveEventAccess`, (c); `:444` and `:459`, 296 to 295, (a); `:458`, a clause of the count's history, (f).
- **Reach:** r762, r763, r839 to r841.

### P13.3 — Drop unreached members and arms
Trial `d99d9ae6e` · **Net:** 45 · **Sites:** `Utilities.cs`:2322-2330,2377-2379,2382-2384,2425,2444-2451,2456-2462,2870-2878,2916-2927; `AstHelper.cs`:167,178

- **Form:** `IsValidAssignmentTarget`, `ExtractElementType`, `GetTypeAncestorChain`, `SetErrorRecoveryType` and three arms of `GetAssignmentTargetDescription` go. A summary moves to the method it describes, `FirstInvalidAssignmentTarget`; two comments in `Shared/AstHelper.cs:167,178` follow.
- **Dead (D7):** the four are private and named nowhere, in source or in a string. The arms: the one caller is the fallback of `InvalidAssignmentTargetMessage`, whose own arm takes a star; the message gets a spread or what `FirstInvalidAssignmentTarget` returns, which descends into a tuple and never returns one. The proof reads kinds of nodes, so a cached symbol, a foreign module, a circular base and an assembly do not enter.
- **Facts (D9):** `SetErrorRecoveryType` held a call of `SetExpressionType`; it goes with the method, which nothing called.
- **Kept:** the arm for a list display, unreached by a target too (a reader's account); the comment that said so went with the tuple arms. The words "documented-by-design": `DispatchSiteInventoryTests` reads them.
- **Census:** the summary of `AssignmentTargetDispatchTotalityTests`, `:11-13`, (f).
- **Unseen:** P13.3-m3 changes the count of recovery marks beside the removed method and showed nothing on the command line; the builder expects it in the facts only.
- **Reach:** r769, r773, r842.

### P13.4 — One look-up and refusal of a scoped alias
Trial `c214c5c9c` · **Net:** 16 · **Sites:** `Utilities.cs`:3244-3245,3252,3254,3257-3263,3269-3275,3279-3280,3283-3289

- **Form:** `RegisterScopedTypeAlias` looks its own name up once before the checks; a local `Refuse(message, code)` reports only at a position that does not declare.
- **Trap:** the order: the same node again, no target, two targets, the name is taken. The look-up after `Define` stays. `Refuse` takes the whole message: with the tail alone `LogicalResultSteerMatrixTests` would lose a phrase that begins with a quote (a skeptic's reading).
- **Census:** `N6LookupCensus.cs:373`, 3 to 2, and `:444`, `:459`, 295 to 294, (a); `:458`, a clause of the history, (f). After P13.2, on the same lines.
- **Unseen:** the refusals "must have a type" and "cannot have both": no program found reaches them.
- **Reach:** r757, r758, r843; the fixture `errors/alias_redeclared_in_def_2360`.

### P13.5 — `super()` asks the shared field walk
Trial `e32783e2d` · **Net:** 17 · **Sites:** `Utilities.cs`:2511-2514,2516-2525,2537,2540-2544,2546-2553,2555-2556,2787,2789-2795

- **Form:** the loop over a parent's fields is `FindFieldInHierarchy`; the two tests that defer an initializer set are one; the nested ifs of the `@override` rule are one.
- **Trap:** the walk starts at the base, not at the class. One constructor is no set. A dunder that overrides may call another dunder.
- **Circular base:** the loop had no end there, the shared walk keeps a visited set. A cycle written in source is cut earlier (SPY0285, a reader's measurement), and a program on which the base never finishes is outside D1. The recorder holds one, a ring of classes outside the project's sources: no answer in 10 s at the base, SPY0313 once group 6 is in (the lead's measurement, not traced to this commit).
- **Allocation (D8):** one `HashSet` per `super().x`, where the base made a delegate per level.
- **Unseen:** the order of the two deferral tests: both give the same value. **Corrected at the verification:** the arm for several constructors (`:2550`), said here to run on no input, is run and seen by r890.
- **Reach:** r844 to r846, r871 to r873.

### P13.8 — Take wrapper names from the CLR bridge
Trial `99db44c63` · **Net:** 13 · **Sites:** `Utilities.cs`:1731-1734,1736-1742,1775-1783

- **Form:** `IsUnmaterializedClrSequence` and `IsMaterializableElement` ask `ClrTypeBridge.SpecialCases.SharpyCollectionFullName` in place of a switch each.
- **Differs:** a missing or empty origin answers no in the first and yes in the second.
- **Trap:** the bridge also knows `frozenset` and `frozendict`, so both methods keep the test of the three names. Without it a LINQ result over `list[frozenset[int]]` would be copied (a skeptic measured that the base does not copy it).
- **Unseen:** the same test in the first method: no mutant drops it, and a reader doubts that such a value arrives.
- **Reach:** r759, r847 to r849.

### P14.1 — A store scope reads what it restores
Trial `e63df941d` · **Net:** 16 · **Sites:** `StoreConversion.cs`:759-761,775,793,808-810,815,826,835,837-852,856-858

- **Form:** `StoreScope` takes the checker and saves the three store fields itself; its four makers passed or copied the same three.
- **Differs:** which fields are written stays with the maker: `ClearExpectation` clears the expectation only, `EnterDeclarationStore` all three.
- **Trap:** the scope is made before the first write. Made after it, the expectation leaks into what follows.
- **Allocation (D8):** none; the same one object.
- **Unseen:** a scope that does not restore `_parameterTypedArgument`: a skeptic found no output that shows it.
- **Reach:** r765, r771, r851, r852.

### P14.2 — Write a refused store's texts once
Trial `5db6d7a3d` · **Net:** 15 · **Sites:** `StoreConversion.cs`:432-433,466,600-611,613-614,621-625,628-633,638-639,649-651,667,689-690,695-697

- **Form:** four positions (a member, an index, a dict store, an element of a collection) had the text of the fallback arm; `FormatStoreError` reads `_storeContext`, which its one caller passed; the steers of an `and` or `or` value are one sentence with three endings.
- **Kept:** the arm for `TruthinessTest`. Two skeptics proved it dead, but `StoreConversionMatrixTests.cs:262-265` holds its text, an expected value that D3 does not let go.
- **Trap:** a nullable and an Optional left operand both take the `??` steer; the two rewrites differ in the order of the operands (#1922).
- **Unseen:** the arm for an f-string hole: neither a skeptic nor a reader found a program that reaches it.
- **Reach:** r853 to r855.

### P14.4 — Shorten the same-argument refusal
Trial `17f4d4214` · **Net:** 13 · **Sites:** `Expressions.Access.Calls.cs`:2135,2137,2149-2161,2163,2169,2176,2221-2222

- **Form:** `TryReportSameArgumentRefusal` asks for the type of the one refused keyword, where a dictionary of all was built; the position follows from the keyword; no type and Unknown are one test.
- **Trap:** the measured types still come first: a probed `None()` has no recorded type (#1810). For a repeated keyword the dictionary kept the last type. It was built only for the CLR route (`Access.Calls.Clr.cs:970`), and there a second keyword for one parameter does not bind, so no type refusal arrives with one: a skeptic and a reader ran such calls.
- **Allocation (D8):** a dictionary less per refusal.
- **Census:** `ExplicitInterfaceKeyCensusTests.cs:76`, `Access.Calls.cs:2593` to `:2580`, the same token, (b).
- **Unseen:** P14.4-m3, an argument without a type taken as reported, showed nothing on the command line; by the builder's reading no such argument arrives.
- **Reach:** r766, r767, r856, r859.

### P14.6 — Small leftovers of the access files
Trial `73e85b43c` · **Net:** 18 · **Sites:** `Expressions.Access.Calls.Clr.cs`:835,850-854,914-917; `Expressions.Access.Calls.Construction.cs`:123,445-448; `Expressions.Access.Calls.cs`:1111,2652-2653,2659,2684,2781,2784,5894; `Expressions.Access.Lambdas.cs`:548,554,561,564,567-573,575-579,581-583

- **Form:** `InferParamTypesFromCall` asks `LeadingSelfCount`; `CloseGenericCall` finalizes its answer, which both callers did next; `InitializerOverloadsOf` at three more places; `ReportClrSameArgumentRefusal` quotes the expected types before it removes repeats.
- **Trap:** the bound of the loop counts the leading `self`, or a call with one placeholder too many reads past the list. The return type of an overload without type parameters keeps its own `FinalizeCallReturnType`.
- **Allocation (D8):** a list less per CLR refusal.
- **Unseen:** a return type finalized twice (a reader's account).
- **Left stale:** the summary of `CloseGenericCall` still counts three steps; the finalizing is named before them.
- **Reach:** r768, r774, r857, r858.

### W6 — Report at a node in the utilities
Trial `15b5f0bdd` · **Net:** 30 · **Sites:** `Utilities.cs`:2088-2091,2116-2117,2477-2479,2494-2496,2505-2507,2607-2609,2747-2749,2759-2761,2768-2770,2775-2777,2807-2809,2816-2818,2850-2852; +6 of this lane

- **Form:** 15 calls of `TypeChecker.Utilities.cs` pass the node.
- **Differs:** not converted: the refusal of an open generic type (`:716`), whose span can be the caller's, and the one in `ReportNotTruthTestable` (`:309`), which no skeptic judged.
- **Trap:** some refusals of `super()` stand at `super()`, others at the member access. Both start at the same place, so a wrong one differs in the span only (W6-m1, W6-m3).
- **Reach:** r772, r844, r850.

## Group 7 — candidates that cross the files of groups 1 to 6

### P6.3 — One table of the augmented operators
Trial `780b40676` · **Net:** 36 · **Sites:** `Expressions.Operators.cs`:3253-3270; `Statements.cs`:451,691-715; `TypeInferenceService.cs`:1475

- **Form:** `AugmentedBinaryOperator` goes; `TypeInferenceService.AssignmentOperatorToBinaryOperator` held the same 14 rows and becomes internal. `GetAssignmentOperatorSymbol` answers the binary operator's text and `=`, in place of a third table.
- **Trap:** a plain `=` has no binary twin and keeps the enum member's name as its text.
- **Allocation (D8):** a concatenated string for an operator that is reported.
- **Unseen:** the arm for a plain `=` runs on no input. A wrong row of `GetOperatorSymbol` now changes the binary and the augmented text together, so no comparison of the two shows it.
- **Reach:** r802.

### P5.2 — One classifier of an operator's lowering
Trial `479bef881` · **Net:** 56 · **Sites:** `Expressions.Operators.cs`:139-142,144-186,401-402; `Statements.cs`:515-517,519-561

- **Form:** `ClassifyArithmeticLowering`, a switch over the binary operator, for the binary site and the augmented one. The summary of `ClassifyIntegerPower` said that both pass the effective types; it now says what each passes.
- **Differs:** the node of the tag, and the pair of types a power is classified from: effective for `**`, as written for `**=`. `u64 ** 2` emits `(ulong, ulong)`, `u64 **= 2` emits `(ulong, long)`. Both stay with the callers.
- **Trap:** the augmented site passes both operands' types as written, never the effective ones. The coalesce arm is never reached from there: `??=` leaves `CheckAssignment` before it (`Statements.cs:366-370`). If it ever did, it would get a tag that the old code did not write.
- **Facts (D9):** the calls of `SetOperatorLowering` become one per site; same node, same value. The old tests excluded each other by operator, so at most one tag was written.
- **After:** P6.3, whose table the augmented site asks.
- **Left stale:** the summary of `IntegerPowerRules` says that the constant pre-step runs first; for the tag of `**=` it does not, at the base too.
- **Reach:** r798.

### P5.3 — The refusals of a pipe, written once
Trial `ee372cb0e` · **Net:** 68 · **Sites:** `Expressions.Access.Calls.cs`:3488-3491; `Expressions.Operators.cs`:851-861,875-880,906-911,937-946,954-956,970-971,974,984-987,1015-1032,1037,1040-1053,1061-1072,1081-1083,1092-1096,1111-1118,1156-1166

- **Form:** `RefusePipeTarget` reports SPY0231 at the target for five sites, `ReportPipedArgumentMismatch` SPY0220 for the two forms of callee; three count texts are one with its range chosen first. The two keyword reports go through the helpers of the call route.
- **Differs:** the words that name the slot. "is not callable", the count reports and "Pipe target must be callable" of the call route keep their own code and node; the last mixes the call's position with the target's span.
- **Trap:** the report stands at the target as written, parentheses included. This route offers no did-you-mean, so it passes no spellings. `IsAssignable` can report: as many calls, in the same order.
- **Dead (D7):** the `TypeSymbol` arm behind the check of the target: the same look-up answers before it, and checking one identifier defines no type. The `break` for an index past the parameters: the count test above excludes it, over the same list. Cached symbol, module outside the project, circular base, referenced assembly: the origin takes no part in either.
- **Reach:** r799, r800, r801.

### P6.2 — An augmented assignment names its operands
Trial `d788a282e` · **Net:** 27 · **Sites:** `Expressions.Operators.cs`:3202-3205,3377-3380,3382-3387,3423-3430,3437-3445,3457-3458; `Statements.cs`:487-488,671; +2 of this lane

- **Form:** `ReportUnsupportedBinaryOperator` takes the assignment and reads operator, target and value from it. `OperandNodes`, and the form of `PromotionRefusalSteer` that found the operands by the node's shape, go.
- **Trap:** the span is the statement's, not the target's; line and column are equal, so only the span tells them apart (P6.2-m3). The text of `??=` was a literal and now comes from the table of P6.3.
- **Dead (D7):** the arm for a `BinaryOp` and the default arm of `OperandNodes`: every caller passes a variable of type `Assignment`. The form of `PromotionRefusalSteer` that takes a node: nothing calls it. No symbol takes part, so cache, outside module, circular base and referenced assembly do not enter.
- **Census:** the row of `OperandNodes` in `DispatchSiteInventoryTests` and its comment, (c).
- **Left stale:** `AugmentedAssignmentParityTests.cs:140` sends the binary `??` through `ReportUnsupportedBinaryOperator`, and `LogicalResultSteerMatrixTests.cs:525` says that this method builds the message; both false at the base too.
- **Reach:** r802.

### P6.4 — One demand that a type is an exception
Trial `02b881d51` · **Net:** 17 · **Sites:** `Expressions.Operators.cs`:2926-2942; `Statements.cs`:2116,2147,2174-2175,2179,2181,2185-2188

- **Form:** `try[E]` asks `RequireExceptionDerivation`, as the two forms of `except` do.
- **Differs:** the words that name the place, an argument.
- **Trap:** an Unknown type is still added to the list and reported by nobody here, else an undefined name is refused twice (P6.4-m1).
- **Scans:** the helper's parameter is named `resolvedType`, so `DiagnosticInterpolationScanTests` still sees a raw type in the message; the text of `except` it did not see at the base.
- **Unseen:** the exit for a missing `Exception` symbol, which lets the type pass; no program reaches it.
- **Reach:** r724, r804.

### P6.6 — One nullable layer, taken off by its helper
Trial `0493a8b2a` · **Net:** 15 · **Sites:** `Expressions.Access.Calls.cs`:6567-6573; `Expressions.Operators.cs`:2464-2469; `Expressions.cs`:451,467-473

- **Form:** `UnwrapOneNullableLayer` (G2.12 of slice 2) for three more switches: the target of a coercion, the receiver of a `ref`, `out` or `in` operand read with `?.`, the receiver of a refused member call. The third stands in `Access.Calls.cs`; slice 2 left it over.
- **Trap:** one layer only. The third receiver may have no recorded type and the helper takes no null, so that test stands before it and the test for Unknown after it. A plain access, without `?.`, is not unwrapped.
- **Census:** none; the edit in `Access.Calls.cs` stands below the line key of `ExplicitInterfaceKeyCensusTests`.
- **Reach:** r792, r803, r815, r816.

### P7.1 — The version a rebinding takes, decided once
Trial `371a4da45` · **Net:** 62 · **Sites:** `Expressions.cs`:1124-1128,1130-1156; `Statements.Patterns.cs`:1708-1714,1716-1750; `Statements.cs`:229-234,237-263

- **Form:** `RebindingTypeOfStore` for the plain store, the walrus and the tuple element: the payload first for a narrowed wrapper, else the declared slot, then Float32 or Decimal for a narrowed constant.
- **Differs:** the position, the node of the report, what a refusal does (return, Unknown, continue) and the question whether the target is narrowed, each with its own key; all stay with the callers.
- **Trap:** `IsAssignable` and `ClassifyStore` can report and record: as many calls, in the same order, with the same arguments. A refusal answers null, not Unknown. "Is it narrowed" is now asked before the wrapper is taken apart, also for a slot that is none; both questions only read.
- **Allocation (D8):** an enumerator of the current facts when the slot is no wrapper; only a value that the slot does not directly admit comes here.
- **Frames (D10):** `CheckWalrusExpression` and `CheckTupleUnpackingElements`, both recursive, lose locals.
- **Scans:** the helper stands in `TypeChecker.Statements.cs`, not in `TypeChecker.StoreConversion.cs`, which two assertions of `StoreSeamConformanceTests` leave out.
- **Reach:** r805, r806, r807, r817.

### P7.2 — The two readings of an alias as a value
Trial `5d5851a46` · **Net:** 28 · **Sites:** `Expressions.Access.cs`:419; `Expressions.cs`:880,955-960,962-989,991-995,997-1001,1004-1010,1012

- **Form:** `AliasTargetAsValue(alias, exported)` for a local alias and for `lib.A`. The summary of `SynthesizePrimitiveFunctionType` stood over another method and goes back.
- **Differs:** an exported alias asks the registry for the name written in it and is Unknown when it names neither a builtin nor a user type; a local one asks for the resolved type's name and keeps the target. Both are the base's.
- **Trap:** the test for an alias without an annotation is redundant, not dead: it runs for `type F = (int) -> int` and for a cached alias. `ResolveAliasTarget` gives the same Unknown first, before it enters a scope. The annotation's name is read only for a builtin, where there is one.
- **Scans:** `BuiltinTypeNameComparisonScanTests` does not see a comparison with the helper's local `name`: silent, red at the base in the local copy. It did not see one in the exported copy. `builtin.Name == ...` in the helper is red.
- **Unseen:** a local alias of a builtin that is no conversion (`Expressions.cs:973`) runs on no input; read.
- **Reach:** r780, r808, r810.

### P9.2 — A fresh binding without a type
Trial `b2c0c807c` · **Net:** 19 · **Sites:** `Statements.Patterns.cs`:1766-1774,1934-1943; `Statements.cs`:200,202-209,211,1088-1097

- **Form:** `FreshBindingType` asks `BestCommonType` for the four sites that refuse `x = None` or a void call as the only source of a type.
- **Differs:** the position, the node of the report, and the noun of a starred element without a name, which is still called `rest` in the steer.
- **Trap:** the value goes in as written: `w = (None)` keeps the text of a void call, so the helper must not strip parentheses.
- **Dead (D7):** the second test for `VoidType` in the plain store, nested in the same test with no write between. A test of a local; cached symbol, module outside the project, circular base and referenced assembly take no part. The assignment behind it (`Statements.cs:211`) runs on no input: without a slot a void operand always answers Unknown (a skeptic's reading).
- **Scans:** the helper stands in `TypeChecker.Statements.cs`: `FreshBindingSeamMatrixTests` looks for a second refusal text by file and leaves out `TypeChecker.BestCommonType.cs`.
- **Frames (D10):** `CheckStarValueElements` 32 bytes more in Debug, still smaller than at the base.
- **Reach:** r820, r822.

### P9.4 — One report of a store to a constant
Trial `0e6983710` · **Net:** 14 · **Sites:** `Expressions.cs`:1064-1066; `Statements.Patterns.cs`:1666-1667; `Statements.Unpacking.cs`:319-320; `Statements.cs`:169-170,1017-1018,1020-1021,1026,1217,1219-1231

- **Form:** the declaration and the walrus report SPY0225 through the method of the statement stores, now `ReportStoreToConstant`, which takes the node.
- **Differs:** whether the store introduces its name (redefine or reassign), and " in tuple unpacking"; arguments. The look-up that finds the constant stays at each site.
- **Trap:** only a constant is refused: a plain variable declared again in one scope falls through (P9.4-m3). The walrus is refused at itself, not at its value.
- **Reach:** r821, r823, r825.

### P9.3 — One maker of a bound variable
Trial `7c0bbbd0f` · **Net:** 89 · **Sites:** `Expressions.cs`:325-338,1160-1173; `Statements.Unpacking.cs`:358-372; `Statements.cs`:267-281,1194-1208,1237-1251,1638-1651,1984-1998,2228-2242,2304-2318

- **Form:** `NewVariable` builds the `VariableSymbol` that ten statements and expressions wrote by hand; an overload takes the declaration's node. Takes in PX.2 (`except`, `assert_raises`, `with`, `out let`).
- **Differs:** the declaring position and span, the position of the name and its end column, `const`. The end column is absent for the assignment, `for`, the unpacking, the walrus and `out let`, and must stay so. An `ExceptHandler` and a `WithItem` are no nodes, and `out let` takes position and span from two.
- **Trap:** the maker never defines: the binder census reads each `Define` with its method and argument. The sites that set fewer facts (`Patterns.cs:206`, `:686`, `:732`, `:1778`, `Literals.cs:695`) are not converted: converted, the last of `Patterns.cs` accepts a program that is refused with SPY0230 (a skeptic's program).
- **Frames (D10):** `CheckTry` and `CheckModifiedArgument` 16 bytes more in Debug than before the commit, still smaller than at the base. Both overloads carry `MethodImplOptions.NoInlining`: inlined into `CheckWith`, the arguments made its frame 528 bytes for 432 in optimised Release, and nested `with` overflowed 7 % earlier (measured).
- **After:** P9.4, whose lines lie beside its own.
- **Unseen:** a wrong end column shows in the symbol's facts only; for a name without one the language server works out the same number (a skeptic's reading).
- **Reach:** r778, r819, r821.

### P2.1 — A refused expression, in one call
Trial `f15f773e9` · **Net:** 21 · **Sites:** `ClassScopeRule.cs`:425-432,562-568,575,585-595,708-716; `Expressions.cs`:1408-1414; `Statements.cs`:1353,1358-1360; `TypeDenotingReceiver.cs`:369,375-376; +2 of this lane

- **Form:** `RefuseExpression(at, message, reason, code)` reports at a node, marks it as error recovery and answers Unknown, for seven sites. Takes in PX.4 (the load-time read of a redeclared builtin, the read past a block-scoped variable, the instance member named through a type).
- **Differs:** message, code and reason; the sites whose method answers a bool keep their own return, and the load-time read still adds itself to `_loadTimeAmbiguousReads`.
- **Trap:** the code has no default, since a forgotten one would be a silent SPY0200. The reason is a string and its kind is fixed, so a deliberately permissive recovery cannot pass through and miss its ratchet.
- **Facts (D9):** the pair "report, mark" keeps its order and its node.
- **Narrowed:** two sites of this shape in `Access.cs` (SPY0608 at `:131-136`, SPY0214 at `:355-359`) belong to slice 2's files.
- **Unseen:** a mark that is not made (P2.1-m3) changed no output of the programs tried; only the table of marks in `SemanticInfo` holds it.
- **Reach:** r708, r794.

### P2.10 — The store seam takes the node it reports at
Trial `e7c372792` · **Net:** 17 · **Sites:** `ClassScopeRule.cs`:6,862,889,927-928; `Expressions.cs`:1050-1053,1055; `N6Stores.cs`:3,160-163,171-172,182-183,198,208,222,250,294,310,333; `Statements.Patterns.cs`:1643-1645; `Statements.Unpacking.cs`:302-304,306; `Statements.cs`:60; +4 of this lane

- **Form:** the methods behind `TryRefuseBareStore` and `TryRefuseArgumentStore` pass one node instead of a line, a column and a span. Two files lose their last use of `Sharpy.Compiler.Text`.
- **Trap:** the node of the binding and the node of the report stay two parameters. They differ for an assignment only: the target is bound, the statement is reported. Line and column are equal there, so a mix-up shows in the span (P2.10-m1, -m2).
- **Unseen:** the statement passed for both at the call in `CheckAssignment` would record the binding on the statement, and no report would move; a reader expects only the unused-variable check or the outline to tell.
- **Reach:** r795, r796.

### P1.4 — One substitution of a type's parameters
Trial `dcf031d34` · **Net:** 19 · **Sites:** `GenericHost.cs`:73,83-104; `TypeDenotingReceiver.cs`:215; `Utilities.cs`:2262,2265

- **Form:** the host view of a constructed generic closes a type through `SubstituteTypeParameters`, which becomes static; its copy `SubstituteThroughDefinition` goes. The argument list is read-only, so `ClosedByReceiverChain` copies nothing.
- **Trap:** a definition without parameters answers the type itself. That test stays in the closure: the shared method would rebuild the type, and a rebuilt function or tuple type loses its flags.
- **Allocation (D8):** one list fewer per member read through a constructed receiver.
- **Unseen:** that test. Two skeptics and the author found no program that shows it gone; it rests on reading.
- **Reach:** r793, r829.

### P3.8 — A definition without a symbol just returns
Trial `c416c4e66` · **Net:** 30 · **Sites:** `Definitions.cs`:473,478,491-505,1288-1289,1291,1509-1510,1512,1543-1544,1546,1724-1725,1727,1747-1748,1750,1833-1834,1836; `TypeChecker.cs`:1178; `DeclarationPositionValidator.cs`:58

- **Form:** `SkipUndeclaredTypeDefinition` had an empty body and goes with its six calls. The reason for the silence moves to the remarks of `LookupTypeDefinitionSymbol`, which each site calls; three comments that named the method are corrected, one of them in `DeclarationPositionValidator.cs`.
- **Trap:** the six returns stay. Without one, a local enum is checked against a scope that is not its own (P3.8-m1).
- **Dead (D7):** a private static method without parameters and without a statement has no effect, whatever the symbol: cached, from a module outside the project, with a circular base, from a referenced assembly.
- **Reach:** r797.

### P8.9 — An enum as a source of iteration
Trial `116482f6e` · **Net:** 14 · **Sites:** `Expressions.Literals.cs`:675-685; `Statements.cs`:1600-1611; `Utilities.cs`:85; `TypeChecker.cs`:195-196

- **Form:** `RecordIterationSourceFacts` turns a refused enum name into the enum's type; the `for` statement and the comprehension did it right before they called it.
- **Trap:** the arm looks dead and is not. `for c in Color` no longer enters it, since a type name reads as its own type. A refused read does: an ambiguous glob import, the bare read of an enum declared in backticks, a load-time read of a later enum. The old comment said otherwise and is corrected. Enums only: a refused class stays Unknown.
- **Facts (D9):** two calls of `SetExpressionType` become one; same node, same value, still between the check of the source and the first question about it.
- **Census:** `N6LookupCensus`: the rows of `CheckComprehensionForClause` and `CheckFor` go, one of `RecordIterationSourceFacts` comes with their class, (d); both totals 294 to 293, (a); a clause of the count's history, (f).
- **Scans:** the look-up census does not see a new caller of the helper, which now looks a name up through it: silent, red at the base. A second look-up inside the helper is red.
- **Frames (D10):** `RecordIterationSourceFacts` 80 bytes more in Debug; it ends before the body is checked.
- **Reach:** r779, r818, r860, r862, r863.

### P8.10 — A target's type and its mark
Trial `82f0f0aad` · **Net:** 19 · **Sites:** `Expressions.Literals.cs`:713-718,728-733; `Statements.Patterns.cs`:1806-1811; `Statements.cs`:300-305,1625-1630,1665-1670

- **Form:** `SetTargetType` records a binding target's type and marks an Unknown one as propagated, for six sites: assignment, tuple element, `for` twice, comprehension twice.
- **Differs:** the words of the reason, an argument.
- **Trap:** targets that record a type without a mark stay out: member and index targets, the tuple of a `with`, star and assignment leaves. The plain leaf of an unpacking marks too, but its type is recorded in `DefineUnpackingSymbol`.
- **Facts (D9):** six calls of `SetExpressionType` and six marks become one of each; same nodes, same order.
- **Unseen:** a missing mark (P8.10-m2) and a missing type (P8.10-m1) changed no output of the programs tried; only tables of `SemanticInfo` hold them.
- **Reach:** r826, r861, r864.

### P10.6 — A truthiness verdict that is only reported
Trial `23a0bcf8e` · **Net:** 15 · **Sites:** `Expressions.Literals.cs`:754-759; `Statements.Patterns.cs`:68-73; `Statements.cs`:1503-1507,1523-1527,1557-1561,2581-2585

- **Form:** an overload of `ReportNotTruthTestable` takes the verdict of `CheckTruthinessTest`: `if`, `elif`, `while`, `assert`, the guard of a case, the filter of a comprehension.
- **Differs:** message and code: SPY0241 for the guard and the filter, SPY0220 for the others. `and`, `or`, `not` and the test of a conditional use the type or act between check and report, and stay.
- **Trap:** the test is written twice in each call; `elif` with the test of `if` compiles (P10.6-m3).
- **Census:** none. The messages stay literals of a call with that name, because `TruthinessConformanceTests` counts them: 10, as before the commit (13 at the base; P5.1 lowers it).
- **Reach:** r781.

### P10.8 — A disposable's interfaces, asked directly
Trial `22e9dffd3` · **Net:** 30 · **Sites:** `Statements.cs`:2646-2664,2667-2668; `Utilities.cs`:6,2855-2869

- **Form:** `IsImplementingInterface` asks `GetInterfaces`, whose set `CollectAllInterfaces` copied; its last two answers are one condition. The copy goes. Takes in P13.6.
- **Trap:** the look-up by name stays once, in this method. An inherited interface counts, and so does the CLR type of one.
- **Dead (D7):** `CollectAllInterfaces` had this caller only. Cached symbol, module outside the project, referenced assembly: both forms ask `GetAllInterfaces` of the same symbol with the same binding. At a circular base that walk stops, in both.
- **Allocation (D8), an exception:** a closure and a delegate per context manager of a `with`, for one copied set fewer.
- **Left:** `TypeSymbolSet` has no user in the compiler now, only its own tests.
- **Unseen:** a wrong comparison by name would show only for an interface symbol without a CLR type, such as a cached one (a reader's note).
- **Reach:** r777, r782, r788.

### P12.3 — The truthiness classifier answers a tag
Trial `c5f8cb065` · **Net:** 28 · **Sites:** `Expressions.Operators.cs`:2365-2366; `Utilities.cs`:137-139,141-157,161-165,168,171,174,177,180,183,186,194,203,225,228,239,241-244,246,254-255,257-258,260-261,263-266,269-270,345-350

- **Form:** `ClassifyTruthiness` and its two parts answer the lowering, or null for a type without a falsy case, in place of a flag and a tag that meant nothing when the flag was false. The forwarders `HasDunderInChain` and `HasClrProtocolInterface` go; the calls name `ProtocolMembership`.
- **Trap:** `__bool__` is asked before `__len__`. Unknown counts as testable, or an undefined name is refused twice. A caller must not turn null into the first member of the enum.
- **Dead (D7):** `IsTruthTestable` had no caller, so no symbol reaches it: cached, from a module outside the project, with a circular base, or from a referenced assembly.
- **Facts (D9):** the call of `SetTruthinessLowering` in `CheckTruthinessTest` moves out of its block; same node, same condition.
- **Frames (D10):** `CheckTruthinessTest` 232 to 280 bytes in Debug, on the path of nested `not`, `and`, `or` and conditionals; `RecordBranchTruthiness` 16 more. Each level also passes `CheckExpression`, 224 bytes smaller at the tip.
- **Unseen:** nothing known. **Corrected at the verification:** this line said that the arm for a CLR type with the `bool` protocol (`Utilities.cs:242`) runs on no input; r881 runs it and sees it gone.
- **Reach:** r783, r784, r785.

### P13.1 — One admission of a literal's elements
Trial `2cd7679d8` · **Net:** 28 · **Sites:** `Utilities.cs`:2192-2225,2227,2229,2236,2242,2252; +1 of this lane

- **Form:** `AdmitCollectionElements` takes either the slot all elements share or a slot per index; `AdmitTupleElements`, its copy, goes.
- **Trap:** all elements are classified in index order before any verdict is applied, and only the first refused one is reported. The verdicts write facts, so an early one would leave a trace of a refused literal.
- **Unseen:** the count test of a tuple never fires, because its one caller gives slots only when the counts are equal (`Literals.cs:236`); it stays, first. Nothing stops a later caller that gives neither slot.
- **Reach:** r786, r787.

### P14.5 — A walked supertype and a bound method
Trial `6f4ed8154` · **Net:** 22 · **Sites:** `Definitions.cs`:1388,1461-1472; `Expressions.Access.cs`:1824-1836

- **Form:** `RecordSelfInterfaceBridges` asks `InstantiatedTypeOf`, which built the same type; `InstantiatedInterfaceType` goes. The member of a generic module class asks `ReferenceSignatureOf` for its closed signature.
- **Differs:** the parameters are now closed before the return type is asked for `object`; closing a type is pure.
- **Trap:** one overload is still demanded, and a method that returns `object` still falls through to the properties (P14.5-m2).
- **Allocation (D8), an exception:** the signature and parameter list of a method that returns `object`, per read of one; a delegate, per read of a member with one method of its name.
- **Reach:** r789, r790, r791.

### C1 — Comments that name moved code
Trial `d8bf2a677` · **Net:** 0 · **Sites:** `BasicBlock.cs`:93; `NarrowingFlowAnalysis.cs`:97,101-104,151-153,458; `RoslynEmitter.Expressions.cs`:342; `RoslynEmitter.cs`:585

- **Form:** comments only, in four files that no candidate edits, below `Analysis/ControlFlow/` and `CodeGen/`. `NarrowingFlowAnalysis.cs`: the checker reads conditions through `Recognize` since P12.1, so the recogniser mirrors nothing. The same file and `BasicBlock.cs`: `CheckMatchSubject` reads the narrowing of a match expression's subject since P7.5. The two emitter files cited lines of `TypeChecker.Statements.cs` that had moved at the base; they name `CheckAssignment`.
- **Left stale:** `StoreConversionMatrixTests.cs:539` names `CheckListComprehension`, `UnionCasePatternVectorTests.cs:53` names `RecordUnionCaseHeadReference`. `narrowing/narrowing_match_expression_1502.spy:6` says that `CheckMatchExpression` reads the facts; the fixture is an input of the recorder.

## Dropped after a trial or a verdict

129 proposals were written, P1 to P14 by part of the code and PX over all of it. `Access.cs` and `Access.*.cs` stand for `TypeChecker.Expressions.Access.cs` and its parts. 85 became a commit of their own; the 44 others are here. "Lines" is what the author counted, or a skeptic after him: an estimate, no commit's net.

**Built under another id**

| Id | What | Where it went |
|---|---|---|
| P3.10 | one maker of a parameter's symbol | inside P4.5 (7d768cdd7) |
| P4.6 | what a missing return type means | P3.2 (cea9ec0b6), in P4.6's form: `ResolveReturnAnnotation` |
| P4.7 | one definition of a type parameter | P3.1 (1b4ecef63) |
| P4.8 | one body check for a class and a struct | P3.7 (835987ab4) |
| P4.9 | `SkipUndeclaredTypeDefinition` | P3.8 (c416c4e66) |
| P7.7, and part c of P14.6 | `UnwrapOneNullableLayer` for its copies | P6.6 (0493a8b2a), with all three users |
| P10.4 | an enum as the source of an iteration | P8.9 (116482f6e): P10.4 put `CheckExpression` inside the helper, one more frame for each nested iterator |
| P10.5 | a target's type and its mark | P8.10 (82f0f0aad), six sites instead of four; it keeps each site's words |
| P11.4 | the unread parameters of an unpacking leaf | P8.1 (6b69fe3a1) |
| P13.6 | `CollectAllInterfaces` | P10.8 (22e9dffd3) |
| P13.7 | the static twin of `SubstituteTypeParameters` | P1.4 (dcf031d34) |
| PX.2 | one maker of a bound variable | P9.3 (7c0bbbd0f) |
| PX.4 | a refused expression in one call | P2.1 (f15f773e9), without two sites in `Access.cs` |
| P3.W, P4.W | the short `AddError` | W1 (df82d1008) |
| P1.W, P2.W | the same | W2 (feaadfb41) |
| P5.W, P6.W | the same | W3 (1d6030f89) |
| P9.W, P10.W | the same | W4 (6514a8600) |
| P7.W, P8.W, P11.W | the same | W5 (c2d66d91f) |
| P13.W | the same | W6 (15b5f0bdd) |

**Built, then dropped**

| Id | What | Why not |
|---|---|---|
| P3.6 | the fifteen fields that `CheckFunction` saves and restores (`TypeChecker.Definitions.cs:266-391`) through `ScopedValue` | D10: under a 4 MB stack, in steps of 10, the deepest nesting of defs that still compiled was 1160 with it, 1240 at the base, 1300 at its parent and 1420 in the lane's last tree without it |
| P11.6 | the walk of `CollectPatternBindingNames` over `GetChildNodes`, 37 lines | D8: one iterator of 80 bytes per node for each and-pattern above it, where the base allocates nothing: +80 bytes for two conjuncts, +62,400 for 40, 89.9 MB for 1,500 |
| P11.7 | one arm for `None()` and `None` over an Optional (`TypeChecker.Statements.Patterns.cs:228-249`), 11 lines | D10: in optimised Release the frame of `CheckPattern` grew from 608 to 656 bytes and a chain of and-patterns overflowed 6 % earlier, 2 % at the tip |
| P11.8 | one arm for a refused or-pattern capture (`TypeChecker.Statements.Patterns.cs:389-440`), 12 lines | D10: the frame of `CheckPattern` in optimised Release grew from 608 to 640 bytes and nested patterns overflowed 4 % earlier. Moving the bare-name arm out of `CheckPattern` would pay for it, but re-keys two binder rows and a look-up row one for one, which D3 does not cover |

**Not built**

| Id | What | Why not |
|---|---|---|
| P1.3 | one refusal of `break`, `continue` and `return` in an `except*` handler | after W2 and W4 no line is left to save, and `DiagnosticCodeEmissionSiteTests`, a search of the text, would find the three codes at the calls of the helper even if its report were gone. Two verdicts refuted it as not worth it |
| P1.7 | the narrowing facts of a statement through `ScopedValue` (`TypeChecker.cs:912-923`) | 9 lines, on the path of every nested statement |
| P1.8 | `ContinueAfterError`, which nothing sets (`TypeChecker.cs:335`, `TypeChecker.Utilities.cs:3008-3011`) | 5 lines, and a public property; the rest of the chain lies outside the slice (below). Not judged |
| P2.2 | one phrase, said once, in `DescribeClassBodySiblingRefusal` (`TypeChecker.ClassScopeRule.cs:810-841`) | 9 lines |
| P4.10 | a null test before `ResolveTypeAnnotation`, which answers for null itself | 9 lines; the null reads less clearly at the call |
| P5.5 | comparison links without a set, an array and a list | 8 lines by one verdict; the other refuted it as not worth it |
| P6.8 | two shorter forms in the membership test | 8 lines |
| P7.6 | one comparison behind the four `IsCurrent...` predicates (`TypeChecker.Expressions.cs:169-201`, `Access.Calls.Overloads.cs:1861`) | 9 lines, 8 without the access file |
| P9.5 | aliases and idle tests in `CheckAssignment` | 8 lines |
| P12.5 | the wrapper type of a slot's collection | P13.8 (99db44c63) asks `ClrTypeBridge`, saves more and needs no helper |
| P12.W | the short `AddError` in one call (`TypeChecker.Utilities.cs:308`) | 1 line. Not judged |
| P14.3 | one branch of a conditional value (`TypeChecker.StoreConversion.cs:199-202`, `:296-310`, `:390-400`) | it rested on "`ClassifyStore` writes nothing"; measured, that is false: the walk over supertypes resolves annotations and can report SPY0202. 5 of 8 lines were left |
| P14.W | the short `AddError` in `TypeChecker.StoreConversion.cs` | no call can take it |
| PX.3 | the operand of a bare type test, bound in one place (`TypeChecker.Utilities.cs:505-526`, `Access.Calls.cs:840-859`) | 6 lines; it belongs to the escape gate below. Not judged |
| PX.5 | `IsWrittenGenericTypeReference` in `ClassifyTypeDenotingReceiver` (`TypeChecker.TypeDenotingReceiver.cs:35-42`) | 7 lines. Not judged |

**Parts of a candidate that was built**

| Id | The part | Why not |
|---|---|---|
| P1.1 | the text of the refusal in a local | it puts a local into the recursive frame of `CheckStatementCore`; `RefuseExpressionStatement` takes the text as an argument |
| P2.5 | `StoreTargetParts` in `Shared/AstHelper.cs` | `EllipsisStubAuthorityConformanceTests` leaves that file out; the method stays in `InitializerCycleValidator`, internal |
| P4.2 | a helper that also defines the symbol | the binder rows of the census; it only builds |
| P5.2 | the type pair of `**=` | the binary site classifies the effective types, `**=` the written ones |
| P6.7 | dropping the second `IsAssignable` question | the question can report and record |
| P7.1, P9.2 | a home in `TypeChecker.StoreConversion.cs` or `TypeChecker.BestCommonType.cs` | the scans for a second verdict and a second refusal text leave those files out; both stand in `TypeChecker.Statements.cs` |
| P7.4 | the loop over keyword arguments | no source program reaches it (`v=out x` is SPY0104 in the parser), but that needs a dead claim of its own |
| P8.8 | the last arms of a multi-axis index (`TypeChecker.Expressions.Literals.cs:1219-1236`) | the same: a reader found that no source program reaches them |
| P10.1 | a helper that leaves `ExitScope` at each site | about 14 to 18 lines instead of the 28 the author counted; the name `CheckBlockAndExitScope` says what the taken form does |
| P10.3 | the walk through `AstHelper.ContainsDescendant` | it allocates per node (D8); the class stays a visitor, and a roster row names `ReassignmentFinder.TargetBindsName` |
| P14.2 | the arm for a truth test | `StoreConversionMatrixTests` holds its text |
| P14.6, part f | the variadic parameter asked for once in `ValidateCallArguments` | no line saved |
| PX.1 | a parameter for the declaration's position | a binding pattern and its name start at one token |

## Looked alike, and are not the same rule

Do not propose these again without new evidence. At each point without a mark the cited lines were read at the base for this file; "Reading" marks those that rest on a reviewer's or a builder's reading alone. The list in `notes-plan-961087-candidates.md` still stands.

**Declarations**

- **Static by its parameters.** `TypeChecker.Definitions.cs:84-87` asks for the exact name `self` in the first place; `Shared/MemberClassification.cs:33-35` takes it at any place and in any case.
- **Signature of a def and of an interface's method** (`TypeChecker.Definitions.cs:58`, `:1562-1665`). The interface has no arm for `__init__`, types `self` there, and opens a scope only for type parameters of the method's own. It resolves the return type first; a delegate (`:1893`) resolves it last, so the reports come in another order.
- **Symbols of a type parameter.** `GenericTypeInferenceService.cs:807` has no positions and keeps the escape flag; `TypeResolver.cs:1202` has no variance; `:1249` has no constraints either.
- **A type's own parameters as arguments.** `TypeChecker.Definitions.cs:1351`, `:1377`, `:1488` and `InterfaceInstantiationGate.cs:98` give a name only; `TypeChecker.Utilities.cs:2661-2669` gives constraints and variance too, because the bare name would not compare equal.
- **Completed bases and base references** (`TypeChecker.Definitions.cs:1188`, `:1215`). One walk, two passes: a completion records the reference that the second pass must find.
- **`FindImplementingMethod`** (`:1477`) goes by the number of parameters without `self` and along the base chain; `FindMethodInHierarchy` goes by name. The second half is Reading.
- **The metadata look-ups** (`:447`, `:1067`). The second has no fallback, so a nested def is not marked.
- **An event's body and a property's** (`:2106-2118`). The event sets the return type and nothing else: no method name, no isolated narrowing, no flow of its own.
- **Default of a module property and of a class property** (`:2168-2187`, `:2330-2347`). The module's infers a missing type from the value; the class's does not, and names the owner of the initializer.
- **The symbols of an observer** (`:2470-2503`). They carry fewer facts than an accessor's parameters.
- **`DeclaredModuleVariable` and `DeclaredModuleConst`** (`TypeChecker.DeclarationOrder.cs:124-137`). Only the first asks for the file and for an import binding of the name.
- **Three writes of a declared type** (`TypeChecker.DeclarationOrder.cs:79-84`, `:113-117`, `:394-396`). Two skip Unknown, the third writes it.
- **`CheckStatement` and `CheckValueAtFirstRead`** (`TypeChecker.cs:912`, `TypeChecker.DeclarationOrder.cs:255-275`). Through the first, the declaration's own claim would skip the check.
- **The saved context of a def and `CaptureCheckerContext`.** Reading: the latter restores the `except` flags as well.
- **The two loops over module constants** (`TypeChecker.cs:716-725`, `:731-750`). The first gives every annotated const its type, the second folds to a fixed point. In one loop a forward reference would fold against a type that is not there yet.

**Scopes and names**

- **`IsBoundInTypeBody` and `IsBoundInsideTheReadPosition`** (`TypeChecker.ClassScopeRule.cs:538`, `:495`). One classifies the declaring scope; the other walks from the read and stops at the nearest type body.
- **Walks up the scopes** (`TypeChecker.N6Declarations.cs:112`, `:131`, `:475`; `TypeChecker.ClassScopeRule.cs:284`, `:523`; `TypeChecker.Expressions.cs:1430`). Each stops at another kind, or looks the name up on the way. None fits P2.4's helper.
- **`RecordN6BodyDeclarations` and `N6OwnNodes`** (`TypeChecker.N6Declarations.cs:189-218`, `:552-564`). The first goes into nested bodies, the second does not.
- **The passes over a binder's target** (`:679-681`, `:693-695`, `:732-734`, `:746-748`). Names first, receivers second; one pass changes the order of SPY0623, and one helper takes the sites away from `N6UseSites`.
- **The outermost `for` of a comprehension** (`:741-756`) reads its iterator in the enclosing scope, the others (`:731-736`) in the comprehension's. A `let` target (`:672-676`) visits no receiver.
- **`EnterTypeBodyScope`'s arms**, one literal prefix each. Reading: `ScopeKindRosterTests` refuses a computed name.
- **`ResolveBareCallee`, by identifier and by name** (`TypeChecker.CalleeResolution.cs:68`, `:95`). The first reads what the read recorded, the second has only the spelling.
- **Words for a kind of declaration** (`TypeChecker.Expressions.cs:1489`, `TypeChecker.Utilities.cs:2970`, `TypeChecker.N6Stores.cs:326`, `NameResolver.Members.cs:863`, `ImportResolver.Symbols.cs:537`). Articles, kinds and fallbacks differ, all in messages.

**Types**

- **The definition of a generic** (`TypeChecker.GenericHost.cs:53`, `Access.cs:1364`). One falls back to the name, the other to the recorded .NET origin.
- **Closing a type through a definition without parameters.** `TypeSubstitution` rebuilds a function type without `SkipArgumentValidation` and a tuple without its element names (`TypeSubstitution.cs:64-74`). So P1.4 keeps the test for no parameters at its caller.
- **One layer off a nullable.** `UnwrapNullable` (`TypeInferenceService.cs:2096`) takes every `T | None` layer; `UnwrapOneNullableLayer` one layer of either kind; `PatternPayloadOf` (`TypeChecker.Statements.Patterns.cs:1414`) one `T | None`; `ProtocolReceiverView` (`TypeChecker.Utilities.cs:48`) the same and turns a literal string into `str`.
- **Exception ancestors.** `GetExceptionAncestorChain` (`TypeChecker.Expressions.Operators.cs:3073`) asks without the `SemanticBinding`; `GetTypeAncestorChain` passed it. Both are gone: P6.5 (5d0fc4c8f) asks `TypeHierarchyService.GetAncestorChain` itself, still without the binding, and P13.3 (d99d9ae6e) dropped the second, which had no caller.
- **The two arms for functions in `IsAssignable`** (`TypeChecker.Utilities.cs:1078-1118`, `:1130-1147`). The delegate arm asks the plain `IsAssignableTo` first and refuses unequal counts; the other falls through. A walk can report, so the number of walks counts.
- **`MakeGenericType` under a `catch`** (`:1893-1900`, `:1918-1925`, `:2022-2029`; the tuple at `:1965-1972`). The tuple catches `ArgumentException` only, the others everything.
- **`ContainsTypeParameter` and `ContainsTypeParameterType`** (`:923`, `:2305`). The first lacks the arms for a result, a union and a task: a question of behaviour.
- **`HasRemoveNoneFact` and `ResolveNarrowedTypeFromFacts`** (`:798`, `:808`). The second keeps the last fact of each kind.
- **Dunder names** (`:2466`, `Shared/DunderDetector.cs:21`). More than 4 characters and more than 5: `_____` tells them apart. `TypeChecker.Definitions.cs` uses both.
- **The two walks for a constructor** (`:2537-2569`, `:2713-2737`). They ask for a .NET type before and after the constructors, and the first tells three cases apart that the second answers with null.
- **`FindEventInHierarchyWithOwner`** (`:3124-3146`) follows `BaseType` without the binding and sees the receiver's own interfaces only. Reading: `TypeHierarchyService.FindMember` has no arm for events.

**Stores and values**

- **`RefusedNullableIntoOptional`** (`TypeChecker.StoreConversion.cs:132`) looks unread. `TypeChecker.BestCommonType.cs:191` refuses on `Refused` alone, so with one verdict `[o, n]`, of `int?` and `int | None`, would become SPY0227.
- **`StorePosition.DictStore`** (`TypeChecker.StoreConversion.cs:57`). No code passes it; `:649` only lists it in an arm. `StoreConversionMatrixTests.cs:166` and `LogicalResultSteerMatrixTests.cs:43` name it in a string, so it is not dead by D7.
- **`CheckStoreAt` and `CheckStoreQuietly`.** Reading: the first needs the verdict for its report; 4 lines.
- **`None` and `void` among operands** (`TypeChecker.BestCommonType.cs:122-134`, `:168-184`). The first loop notes a `None`, the second refuses the candidate for it.
- **The augmented store's literal** (`TypeChecker.Statements.cs:459-469`) applies the verdict itself and re-types for two verdicts only; P7.1's rule gives every accepted value a type and applies no verdict where the value goes into the payload of a nullable slot.
- **The leaf of an unpacking** (`TypeChecker.Statements.Unpacking.cs:326-339`) keeps the declared type; a flat tuple re-types by the payload.
- **The symbol of a flat tuple element** (`TypeChecker.Statements.Patterns.cs:1778-1804`) sets no file, no span and no escape flag; `DefineUnpackingSymbol` sets them. A question of behaviour.
- **Captures of a pattern** (`:206`, `:686`, `:732`). PX.1 (35383b138) builds the variable for them; what follows stays apart, since the roster gives the binders three images, which D3 does not let us merge.
- **The name of `assert_raises` and of `with ... as`** (`TypeChecker.Statements.cs:2228-2250`, `:2304-2327`). One text, and two roster rows on purpose. P9.3 (7c0bbbd0f) shares the symbol only.
- **`StarTargetForValueIndex`** (`TypeChecker.Statements.Patterns.cs:1957`) maps a value to its target, P8.1's index a target to its value.
- **The two `EnterStore` of a walrus** (`TypeChecker.Expressions.cs:1075-1095`). An Unknown slot is pushed from a declared binding, never from the context.
- **Spreads in a literal** (`TypeChecker.Expressions.Literals.cs:63-68`, `:116-120`, `:170-175`, `:211-223`). For a source they do not know, a list and a set take its type as the element, a dict drops it, a tuple reports it. A dict literal wants exactly two type arguments, a comprehension two or more (`:610`).

**Statements and operators**

- **The `else` of a loop** (`TypeChecker.Statements.cs:1574-1580`, `:1697-1703`) does not raise `_controlFlowDepth`; the bodies do.
- **An exception filter** (`:2011`) asks for exactly `bool`, not for a truth value.
- **"Must be an exception"** at a `raise` (`:1884`) and in an `except` (`:2179`): another code, another text, and the first is silent for a type parameter.
- **`ClampToExceptionBase`** (`:2197`) replaces an answer that is no exception. Reading: the fallback of `FindCommonExceptionBase` only fills in for a missing one.
- **`yield from` and `RecordIterationSourceFacts`** (`:1440-1455`, `TypeChecker.Utilities.cs:101`). The first keeps "no iterable" apart and reports it; the second answers Unknown and records an iteration.
- **`match` as a statement and as an expression.** P7.5 joined the subject. Reading: after it, the two ask different questions about a missing arm.
- **A pipe and a call** (`TypeChecker.Expressions.Operators.cs:1003-1106`, `Access.Calls.cs:3268` and on). Other texts, no refusal of a keyword-only parameter, `IsAssignable` for `CheckStore`. Joining them changes behaviour (#1999, #2000, #2944). Reading: "Pipe target must be callable" and "is not callable" stand at two positions each.
- **Constant integers** (`:547-597`, `:654-702`). `**` widens to `long` before it refuses; `+`, `-` and `*` do not.
- **`ResolveMembershipElementType` and `ResolveMembershipSlots`.** Reading: one slot that is pushed, and a set that is not.
- **`PromotionRefusalSteer` and `MembershipNeedleSteer`; `EffectiveOperandTypes` and `EffectiveMinMaxArgumentTypes`.** Reading: the first pair names two casts and one; of the second pair only the first records a fact.
- **The two narrowed branches of a conditional** (`:2244-2258`). One helper costs a pinned row and a frame for each nested conditional (D10).
- **The use of an open generic** (`TypeChecker.Expressions.cs:104-115`) has no test for an index argument; `IsConstructorReferenceValueOrArgument` (`Access.Calls.Overloads.cs:1851`) has one.

**Calls and receivers**

- **SPY0203 and SPY0290 through a type name** (`TypeChecker.TypeDenotingReceiver.cs:183`, `:325`). One asks whether any type on the chain has the member, the other for the member's kind.
- **The two arms of `ClassifyTypeDenotingReceiver`** (`:35-66`). Only the alias arm overwrites the receiver's type.
- **The two reports of SPY0234** (`Access.Calls.cs:3493-3515`). One searches the nearest spelling, one is told the exact one.
- **The spread refusal of an initializer.** Reading: the route with one `__init__` tests the parameters after the first, the overload route all of them; `def __init__(*args)` tells them apart.
- **`min` and `max` on three routes** (`Access.Calls.cs:315-329` bare, `:1509-1523` through `builtins`, `:2463-2476` among the overloads of a module). The third does not call `ValidateMinMaxValueFormKey`.
- **The escape gate** (below) **and `TypeResolver.cs:459-464`.** There, a bare read of an escape-declared type is null, not the registry's type.

## Seen for slice 4 and the rest of Semantic/

Not candidates yet: no skeptic has read them for that purpose. "Checked": the cited lines were read at the base for this file. "Reading": a reviewer's or a builder's. The numbers are estimates.

**One rule in several files**

- Checked: five loops define a type's parameters with the same nine members, `NameResolver.Declarations.cs:160-175`, `:223-238`, `:286-301`, `:346-361`, `:548-563`. P3.1's `DefineTypeParameter` is the same symbol in the type checker. A factory beside `TypeAliasSymbol.CreateFrom` could serve all.
- Checked: one parameter list, member for member, at `NameResolver.Members.cs:15-27`, `:124-136` and `NameResolver.Declarations.cs:364-376`. `ModuleLoader.cs:277`, `:1001`, `:1093` resolve the type and leave out `IsLateBound`: ask first whether that is meant.
- Checked: the escape gate (#1325) at `TypeResolver.cs:994-1000`, `NameResolver.cs:639-645`, `TypeChecker.Utilities.cs:520-526`, `Access.Calls.cs:853-859`, about 15 lines beside `BuiltinRegistry.IsBuiltinSymbol`. PX.3 belongs here. `TypeResolver.cs:459-464` is not one of them.
- Checked: `TypeInferenceService.OperatorReceiverSymbol` (`:602`), a type to its symbol, is written again at `:1384`, `:1833`, `:1868`, `CoercionPossibility.cs:153`, `ExceptHandlerReachability.cs:253`, `GenericTypeInferenceService.cs:876`, `AsyncGuardedUseAnalyzer.cs:195`, `Validation/InitializerCycleValidator.cs:743`, `TypeChecker.Expressions.Operators.cs:2999`, `Access.cs:3234`, and outside `Semantic/` at `CodeGen/RoslynEmitter.Statements.Assignments.cs:597`. P8.7 (f9aae4ae1) replaced two such switches. One more was found at the verification: `TryResolveDestructuringHead` (`TypeChecker.Statements.Patterns.cs:955-963` @ cee9eaa5f).
- Checked: the map from type parameters to arguments at `TypeResolver.cs:1220`, `:1291`, `GenericInstantiationWalker.cs:443-456`, `TypeInferenceService.cs:884-898` and `Validation/StructRulesValidator.cs:122`. Unequal counts truncate at `TypeResolver.cs:1220` and in the validator, answer null in the walker and leave the type open in `CloseOverReceiver`.
- Checked at the verification, lines @ cee9eaa5f: `dict(a=1)` reads the type arguments of the expected dict by hand (`TypeChecker.Expressions.Access.Calls.Construction.cs:440-441`) beside `ExpectedElementTypes` (P8.4); `ReportOptionalProtocol` (`Validation/ProtocolValidator.cs:119-130`) has the text and code of `ReportStrictOptional` (`TypeChecker.Expressions.Access.cs:54`, P8.6).
- Checked: `TypeUtils.UnwrapAllNullable` (`TypeUtils.cs:150`) and `TypeInferenceService.UnwrapNullable` (`:2096`) are one rule, a loop and a recursion.
- Checked: `SemanticType.cs:815-823` is the loop of `GetVariadicIndex` (`TypeChecker.Utilities.cs:22`), 8 lines.
- Checked: the three refusals of a type alias at `NameResolver.Members.cs:680`, `:688`, `:695`. `RegisterScopedTypeAlias` (`TypeChecker.Utilities.cs:3239`) has the same texts in another order, and reports only where `NameResolver` does not.
- Checked: the parts of a store target once more at `FunctionBlockBindings.cs:151-173` and, names only, `Services/ReplSession.cs:540-563`. `StoreTargetParts` is internal since P2.5 (69ae68c86).
- Checked: `EnumSymbolOf` (`TypeInferenceService.cs:177`) is `IntBackedEnumOf` (`TypeChecker.Expressions.Operators.cs:2719`) without the nullable layer and the test for a string enum. 5 lines and a row of the N6 census.
- Checked: the synthetic module of a .NET namespace, `TypeChecker.Expressions.cs:1521-1532` and `Access.cs:3564-3575`. 5 lines with both.
- Checked: "Did you mean" is appended by hand at `GenericReferenceResolver.cs:472`, `:1066`, `TypeResolver.cs:535`, `:1043`, `ImportResolver.ModuleLoading.cs:542`, `TypeChecker.Expressions.cs:780`, `Access.cs:148`, `Access.Calls.cs:3499`.
- Checked: `Pretty/UnparseVisitor.cs:853`, `ComparisonOperatorText`, spells ten rows of `BinaryOperatorText`, which is internal since PX.6 (069edeb21). `:871`, `AssignmentOperatorText`, is the type checker's table (`TypeChecker.Expressions.Operators.cs:3253`) and `=`.
- Checked: `Pretty/UnparseVisitor.cs:177-190` against `LoweringPass.DecoratorsOf` (`Lowering/LoweringPass.cs:659`); `NameResolver.Declarations.cs:670-686` lists the type kinds.
- Checked: `CodeGen/RoslynEmitter.Patterns.cs:857-862` is the loop of `IsNestedUnderGeneric` (`TypeChecker.TypeDenotingReceiver.cs:230`), in another directory.
- Reading: `SynthesisAnalyzer.cs:179-213` and `IterationMembershipElement` (`TypeChecker.Expressions.Operators.cs:1732`) state one rule about `__iter__` and `__next__`, one over annotations, one over types. `GenericReferenceResolver.cs` may want `NamesSameDeclaration` (`TypeChecker.Utilities.cs:1490`).

**One file**

- Checked: `GenericReferenceResolver.cs:192`, `:216`, `:286`, `:349`, `:429` store a type before a return, the question of G1.12; `:319-325` is a third PascalCase rule, `:1273-1283` a membership loop, `:470-480` and `:1063-1074` are two absent-member reports.
- Checked: `ConstEligibility.cs:307-311` and `:342-346` make one call; `:812-813` is an overload that passes null; `:864-868` is a rule that `ConstantPositionValidator` spells too.
- Checked: `SemanticInfo.cs:1885-1887`, an arm for a type that no expression has (G5.12).
- Checked, P1.8: nothing in `src/` sets `TypeChecker.ContinueAfterError` (`TypeChecker.cs:335`). Reading: with it go `SemanticAnalysisException` and its catches in `FileCompilationPipeline.cs:173-193`, `:344-358` and `Project/ProjectCompiler.Phases.cs:962-982`, about 45 lines. It is a public property, so a question for the owner.

**Questions of behaviour, no simplification**

- Checked, not run: `TypeInferenceService.cs:645` walks the bases without the `SemanticBinding`; `TypeSubstitution.cs:64-74` drops a function's flag and a tuple's element names.
- Checked, not run: `_bclGenericMethodMemo` (`TypeChecker.cs:224`) is keyed by symbol and member, but the value depends on the closed receiver and on the number of type arguments (`Access.cs:2010-2032`).
- Checked: walks over `BaseType` without a visited set at `ProtocolMembership.cs:95`, `:112`, `TypeBodyMembership.cs:205`, `SemanticType.cs:554-559`, `Access.Calls.cs:2590-2601`, `TypeChecker.Utilities.cs:3127-3134`. Not run on a circular base. P13.5 (e32783e2d) took one such walk away.
- Checked: `Access.cs:262` and `:2483` compare the qualifier without taking parentheses off. No visible difference was looked for.

**Left in the 27 `TypeChecker` files.** Looked up again in the slice's last tree; lines are those of the base.

- Two sites for `RefuseExpression` at `Access.cs:131-137` and `:355-359`, about 2 lines each.
- Reports at a keyword argument, `kwarg.Span ?? kwarg.Value.Span`: `Access.Calls.cs:3503`, `:3512`, `:3520`, `:3528`, `:4406` and `TypeChecker.Expressions.Operators.cs:1099`. A `KeywordArgument` is no `Node`; one overload of `AddError` could serve the first five. The last is a `ReportValueTypeMismatch`.
- Saved and restored by hand: `TypeChecker.cs:761-782`, `Access.Lambdas.cs:60-67` with `:172-173`, and `CheckFunction` (P3.6: measure the stack first).
- `ClearExpectation` (`TypeChecker.StoreConversion.cs:806`) never reads its argument; dropping it saves no line.
- `ValidateCallArguments` asks for the variadic parameter twice (`Access.Calls.cs:3287`, `:3307`).
- Not reached from source as far as the readers found: the last arms of a multi-axis index, the keyword loop of P7.4. Each needs a dead claim by D7.
- Reading: `allowConstantConversion` (`TypeChecker.StoreConversion.cs:156`) may have no effect left; a skeptic of P14.3 asked it and did not prove it.
- For the owner, beyond D3: one binder for the captures of a pattern; one for `assert_raises` and `with ... as`.

**Comments that stay false or on the wrong member.** Read at the base and looked up again in the slice's last tree.

- `TypeChecker.cs:171-174` ("No consumer yet": `_storeContext` has readers), `:289-291` ("Names of" a set of symbols).
- `TypeChecker.Expressions.Operators.cs:3319` ("no caller yet": the builtin routes call it).
- Two summaries on one member: `Access.Calls.cs:2823-2824`, `Access.Calls.Construction.cs:396-397`, `TypeChecker.Utilities.cs:937-943`, `TypeChecker.Statements.Patterns.cs:1571-1582`, `:1880-1887`, `SemanticInfo.cs:1677-1683`, `:2500-2501`, `TypeChecker.Expressions.Operators.cs:618-619`, and the others of slice 2's list: `Access.cs:2352-2353`, `Access.Calls.cs:3560-3561`, `:3955-3956`, `Access.Calls.Overloads.cs:1040-1041`, `:1614-1615`, `:2433-2434`, `:2926-2927`. `TypeChecker.Utilities.cs:787-797` stands over `HasRemoveNoneFact` and describes the next method.
- `Access.Calls.cs:833-834` tells of a type-erased test. Reading: #912's erasure is retired.
- Stale comments in tests and fixtures: corrected by C2 and C3, see "Stale comments".

## What became of the leads

Every lead of the two lists the owner named, in their order. Places are as those lists cite them, at 79f3e3d0e, 8da15b3c0 or 025d763b8. "Slice 4" means: left, and listed above.

**`notes-plan-961087-candidates.md`: copies of a rule of slice 2**

| Lead | What became of it |
|---|---|
| `GenericReferenceResolver.cs:319-325`, the PascalCase rule | slice 4 |
| `GenericReferenceResolver.cs:1273-1283`, the membership loop | slice 4 |
| `GenericReferenceResolver.cs:470-481`, `:1064-1077`, two absent-member reports | slice 4 |
| `TypeInferenceService.cs:884-899`, a receiver's type arguments | slice 4 |
| `TypeChecker.Expressions.Literals.cs:858-864`, a static format spec | dropped: about one line is left after W5 (c2d66d91f), and the other two sites are in an access file |
| `TypeChecker.Expressions.cs:1514-1532`, the module of a .NET namespace | dropped: 5 lines with both sites |

**`notes-plan-961087-candidates.md`: left by slice 2 in its own six files**

| Lead | What became of it |
|---|---|
| `Access.Calls.cs:6560-6567`, a copy of `UnwrapOneNullableLayer` | P6.6 (0493a8b2a) |
| `Access.Lambdas.cs:544-571`, the leading `self` by hand | P14.6 (73e85b43c); `LookupBySpelling(funcId)` stays |
| `Access.cs:1822-1826`, a copy of `ReferenceSignatureOf` | P14.5 (6f4ed8154) |
| `Access.Calls.cs:2134-2170`, `position` and `derived` | P14.4 (17f4d4214); its body says why the repeated keyword is no trap |
| `Access.Calls.cs:2636-2684`, `:2781-2784`, `FinalizeCallReturnType` | P14.6 (73e85b43c) |
| `Access.Calls.Construction.cs:97`, `Access.Calls.cs:2611`, the spread refusal asked in two arms | dropped: the two routes test different parameters |
| `Access.Calls.Clr.cs:850-854`, `:915`, `Access.Calls.Construction.cs:446`, leftover locals | P14.6 (73e85b43c) |
| `Access.Calls.cs:3280`, `:3300`, the variadic question asked twice | dropped: no line saved |
| `Access.Calls.Overloads.cs:2722`, the flag `openMatchesAny` | dropped: no line saved |
| `Access.Calls.cs:1427`, the flag `leaveConversionsToOverloads` | dropped: no line saved. Two callers use the default (`:1499`, `:2381`), not one |
| `Access.Calls.cs:3485`, `:3503`, two reports of SPY0234 | dropped: nearest spelling against exact spelling, under 8 lines |
| `Access.Calls.Construction.cs:123`, `Access.Calls.cs:1111`, `:5887`, three copies of `InitializerOverloadsOf` | P14.6 (73e85b43c) |
| `Access.cs:1034-1038` against `InstantiatedInterfaceType` | P14.5 (6f4ed8154) |
| `TypeChecker.Expressions.cs:468`, `TypeChecker.Expressions.Operators.cs:2464-2469`, copies of `UnwrapOneNullableLayer` | P6.6 (0493a8b2a) |
| `TypeChecker.Expressions.Literals.cs:993-997`, a copy of `ReportStrictOptional` | P8.6 (3190fa00d) |

**`notes-plan-961087-candidates.md`: the other `TypeChecker*.cs` files**

| Lead | What became of it |
|---|---|
| more calls for the overload of W0 | W1 to W6 (df82d1008, feaadfb41, 1d6030f89, 6514a8600, c2d66d91f, 15b5f0bdd), and inside the candidates that rewrite a report |
| `TypeChecker.Expressions.Operators.cs:1037-1051`, `:1003-1034`, `:1100-1103`, the pipe's parameter and reports | P5.3 (ee372cb0e); the count texts stay the pipe's own |
| the three predicates `IsCurrent...` and the fourth in the overloads | dropped (P7.6): 9 lines |
| `TypeChecker.GenericHost.cs:91-107`, the static twin of `SubstituteTypeParameters` | P1.4 (dcf031d34); the test for no parameters stays at the caller |
| `IsTruthTestable`, without a caller | P12.3 (c5f8cb065) |
| `GetTypeAncestorChain`, `SetErrorRecoveryType`, without a caller | P13.3 (d99d9ae6e), with two more |
| `TypeChecker.TypeDenotingReceiver.cs:143`, `:159`, a type stored twice | P1.5 (96ad222dd) |
| a type's own parameters as arguments | dropped: about 4 lines, and one of the sites is another rule |
| `TypeChecker.Definitions.cs:315`, `:382`, `_currentFunctionIsAsync` by hand | P3.6: built, dropped by D10 |
| three more pairs in the same file | P4.1 (7a469a893), P4.11 (2bf201ea0) |
| `TypeChecker.Utilities.cs:924`, `ContainsTypeParameter` lacks three arms | left: a question of behaviour |
| `TypeChecker.Expressions.cs:967`, `:994`, two readings of an alias | P7.2 (5d5851a46); the two names it asks for stay apart, by `exported` |
| `CollectAllInterfaces` | P10.8 (22e9dffd3) |
| the two `IsComparisonOperator` | gone before this slice: the base has one, `TypeInferenceService.cs:700` |
| the parts of a store target | P2.5 (69ae68c86); `FunctionBlockBindings.cs` is slice 4 |
| the operator symbols | PX.6 (069edeb21) |
| "implement it with the same spelling" | dropped: nouns, codes and report forms differ. The base has it four times, not five |

**`notes-plan-961087-candidates.md`: the rest of `Semantic/`**

| Lead | What became of it |
|---|---|
| `GenericReferenceResolver.cs:192`, `:216`, `:286`, `:349`, `:429`, a type stored before a return; `:319-325` again | slice 4 |
| the "Did you mean" tail, six places | slice 4; `TypeChecker.Expressions.cs:780` is one of them and stays with them |
| a map from type parameters to arguments, six places | `TypeChecker.Definitions.cs:1391` dropped: it truncates; the other five are slice 4 |
| `TypeSubstitution.cs:64-70`, a function type without its flag | slice 4, a question of behaviour |
| `TypeInferenceService.cs:645`, bases without the binding | slice 4, a question of behaviour. Still not run |
| `SemanticInfo.cs:1885`, an arm for `ConstructorReferenceType` | slice 4 |
| `_bclGenericMethodMemo` | left: a suspected defect. Still not run |

**`notes-plan-961087-candidates.md`: for every later slice**

| Lead | What became of it |
|---|---|
| write the mutants with the candidates | done: each proposal came with its mutants, and the programs `r363` to `r892` were written for lines and mutants the recorder did not reach |
| a plant behind another failing assertion is no proof | followed: the message of each plant was read; the one of P7.4 was planted again |
| `emit csharp` writes beside the source | followed: the comparisons pass `-o` |
| nested walrus arguments double the compile time per level | left, not looked at in this slice |

**`notes-plan-961087-candidates.md`: stale comments that stay**

| Lead | What became of it |
|---|---|
| `non_constructible_reference.spy:82-85` names the wrong gate | corrected by C2 (fc2e08ad1), lines 84-85 |
| `StoreSeamConformanceTests.cs:79` names a method that does not exist | left: the row is still there after the slice |
| `TypeChecker.Expressions.cs:954-961`, a summary above the wrong method | P7.2 (5d5851a46) |
| the summary of `CheckNoneLiteral` | P7.3 (092c90804): the method is gone |
| `TypeChecker.Expressions.Operators.cs:3319`, "no caller yet" | left |
| nine summaries on the wrong member and the summary of `CheckFunctoolsPartialCall`, all in the access files | left: all ten are still there |

**`notes-plan-607bbb-candidates.md`: slices 2 and 3**

| Lead | What became of it |
|---|---|
| `CollectAllInterfaces` | P10.8 (22e9dffd3) |
| `IsComparisonOperator` twice, and the list spelled at `TypeInferenceService.cs:247` | gone before this slice: the base has one method, and `:245` calls it |
| the parts of a store target, `TypeChecker.N6Declarations.cs` and `FunctionBlockBindings.cs` | P2.5 (69ae68c86) for the first; the second is slice 4 |
| `BinaryOperatorText` and `GetOperatorSymbol` | PX.6 (069edeb21) |
| "implement it with the same spelling" | dropped, as above |
| `Access.Calls.cs:2912`, a walk of `BaseType` | left: `IsClrPropertyOnType`, `:2588` at the base, asks for a property by any case |
| `TypeChecker.Utilities.cs:3121`, a walk of `BaseType` | left: no other walk knows events. P13.2 (f9f8b16a4) removed the method in front of it |

**`notes-plan-607bbb-candidates.md`: slice 4**

| Lead | What became of it |
|---|---|
| `Pretty/UnparseVisitor.cs:177-190` and `LoweringPass.DecoratorsOf`; `NameResolver.Declarations.cs:670-686` | slice 4 |
| `ConstEligibility.cs:307-311`, `:342-346`, `:812-813`, `:864` | slice 4 |
| the six prefixes in `CodeGen/RoslynEmitter.CompilationUnit.cs:490-505` and `DecoratorValidator.BracketAttributes.cs` | left: a shared home would silence three scans (B2.9), and neither file is the type checker's |
| `ProtocolMembership.cs`, a walk without a visited set | slice 4, a question of behaviour |
| two shift operators missing in `OverloadIndexBuilder.ClrOperatorToDunder` | left: behaviour, outside `Semantic/` |

**`notes-plan-607bbb-candidates.md`: for every later slice**

| Lead | What became of it |
|---|---|
| a renamed store shows in every input | no case here: no commit edits `SemanticInfo.cs` or `SemanticBinding.cs` |
| plant a caller before walks are merged | followed: the plants found nine pairs of a scan and a moved piece of code that are red at the base and silent after; the entries name them |
| `ReadPositionRoster_StatementSubclasses_MatchModuleLevelValidator` does not read a default arm (#2457) | left: a test's matter |
| moving a switch means re-pointing a fact | no switch was moved under its row; the rows of two switches that went, went with them by D3 (c): P2.5 (69ae68c86), P6.2 (d788a282e) |
| new wrong programs for the reports of the type checker | slice 2 wrote `r110` to `r362`, this slice `r363` to `r892` |
