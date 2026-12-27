# Notes for plan-961087 — member access and calls in the type checker: the work list

NOT a plan. This is the work list `docs/process/plans/plan-961087.md` decides over: 69 candidates and three shared commits (W0, W9, W10), 72 commits, 1,627 product lines net; b551018dc then narrows G1.1, G4.3 and G4.4, which leaves 1,612. Each was proposed by a read-only reviewer (108 proposals), attacked by two skeptics who did not propose it (216 verdicts; one for behaviour, one for tests that pin the source), built as one commit, and joined into one lane on the base 79f3e3d0e. W10 is no candidate: it corrects comments in tests, on the owner's ruling. What the inputs run, the gate of every commit, the mutants, the depth and the allocations are in `docs/process/plans/coverage-plan-961087.md`.

| Branch | Holds |
|---|---|
| `claude/sxa-recorder` (c9be478a9) | the recorder's programs, T1: 3 commits on the base, tests only |
| `claude/sxa-q4b` (2b7534880) | the lane: `claude/sxa-lane2` and W10; the tree that lands |
| `claude/sxa-q4-base` (ba1375b55) | the recorder's tip with the two fixture files of W10: the base that W10 and the tip are compared with |
| `claude/sxa-lane2` (d46ef610f) | W0, 69 candidates, W9: what the gates, the mutants and the coverage were measured on; the product tree that lands |
| `claude/sxa-lane` (25cb8daf3) | the same trees with five commit bodies that were wrong; what was measured there holds |
| `claude/sxa-g1` to `claude/sxa-g7` | the trial, one branch per group; history, superseded by the lane |
| `claude/sxa-join` (0e6c903b7) | the recorder and the lane merged, for the whole-solution run |
| `claude/sxa-ci-1` to `-11` | throwaway: recordings, gates, mutants |

Fields. **Form**: what the commit does. **Sites**: line ranges @ 79f3e3d0e that it replaces, by script from the commit; a bare name `Access.cs` is `src/Sharpy.Compiler/Semantic/TypeChecker.Expressions.Access.cs` and so on for the other five files, any other name is in the same directory; "+n of this lane" counts lines that an earlier commit of the lane wrote. **Net**: product lines removed less lines added. **Differs**: what the copies did differently. **Trap**: the input or the order for which a careless form changes something. **Facts (D9)**: what a commit does near a write to `SemanticInfo`. **Census**: each edit with its D3 letter; "the line key" is the row of `ExplicitInterfaceKeyCensusTests` that is keyed by a line of `Access.Calls.cs`. **Dead (D7)**: why nothing is lost. **Allocation (D8)**, **Stack (D10)**: what a commit adds. A field that is absent has nothing to say. The mutants of each candidate, with the program that shows each, are in the coverage file.

## Order

One lane, and its order is binding: W0, then the groups G1 to G7 in the order below, then W9, then W10. 39 of the 72 commits edit `Access.Calls.cs` and 21 edit `Access.cs`, so the groups cannot run side by side as those of slice 1 did. Later commits edit lines of earlier ones, across groups too: G4.6 the report of G2.11, G6.2 the calls of G6.1, W9 what is left everywhere.

- **W0** (net -4): `ada533ded`, the overload that takes a node.
- **G1**, member access (net 228): G1.1 `b331db38e`, G1.2 `1d6e31846`, G1.3 `8ef4b9d7c`, G1.4 `2228e2a04`, G1.5 `ef44ed78c`, G1.6 `4b5744d19`, G1.7 `b8d968a08`, G1.8 `fee205f8d`, G1.9 `bb55117f5`, G1.10 `56a42e05f`, G1.11 `06dcdc628`, G1.12 `0234dd3b9`.
- **G2**, `Some`, `Ok`, `Err`; the head of a call (net 252): G2.1 `7722a5792`, G2.2 `2bdf3c008`, G2.3 `86c461146`, G2.4 `37041c782`, G2.5 `29110cd32`, G2.6 `3d7772309`, G2.7 `8078dc883`, G2.8 `d10579957`, G2.9 `dbaa27464`, G2.10 `371850f65`, G2.11 `f4f3b6c6e`, G2.12 `084a8f565`.
- **G3**, a user function's overloads, inference (net 260): G3.1 `2e6837c4d`, G3.2 `e920b1ddf`, G3.3 `c58bd6317`, G3.4 `c00d3b4aa`, G3.5 `c5a7df899`, G3.6 `3adac240d`, G3.7 `43bc1a4ab`, G3.8 `127dc2e16`, G3.9 `5f392dc80`, G3.10 `109699a69`.
- **G4**, argument checks, `functools.partial` (net 230): G4.1 `fa30e7949`, G4.2 `f32ef9fdc`, G4.3 `5878a65e0`, G4.4 `d20d6e935`, G4.5 `0caefb420`, G4.6 `046c49679`, G4.7 `e1b1a114c`, G4.9 `456f900cd`, G4.10 `3fb0b6259`.
- **G5**, overload resolution, constructor references (net 169): G5.1 `378de3701`, G5.2 `f7911bcce`, G5.3 `9d9b0eabb`, G5.4 `ee37e7fde`, G5.5 `747e81ee0`, G5.6 `aad8c411f`, G5.7 `c111ce9ab`, G5.8 `08d15cfea`, G5.9 `18232d96f`, G5.10 `8a1435a7c`, G5.11 `b2875f8bc`, G5.12 `85f101468`, G5.13 `5a7e2dd3c`.
- **G6**, calls of .NET methods (net 210): G6.1 `5e9b5a7a6`, G6.2 `30e128678`, G6.3 `05b145742`, G6.4 `1209b6aeb`, G6.5 `06c2b93da`, G6.6 `29e6faf35`, G6.7 `d507bf205`.
- **G7**, lambdas (net 162): G7.1 `b0c874bfa`, G7.2 `dc69cc699`, G7.3a `90aca3cfb`, G7.3b `772840bba`, G7.4 `60b134211`, G7.5 `49524b7ef`.
- **W9** (net 120): `d46ef610f`, the remaining reports at a node.
- **W10** (net 0): `2b7534880`, comments in tests that name removed code.

## Census edits

Every edit of a census, with its letter; five files, +19 −13. Paths are below `src/Sharpy.Compiler.Tests/`, lines @ 79f3e3d0e. Nothing else outside `src/Sharpy.Compiler/` changes but the four files of W10. Read against the text of D3 in `docs/process/plans/plan-fc5ee1.md` and the owner's words for this slice (https://github.com/antonsynd/sharpy/pull/2977#issuecomment-8097697701): every edit fits (a), (b), (c) or (f); none needs (d) or (e), and none goes beyond.

| Commit | File | Edit | Letter |
|---|---|---|---|
| G1.6 | `Infrastructure/DispatchSiteInventoryTests.cs:1282` | the row of `CheckMemberAccessCore` in `BareCalleeLookupRoster` goes with its lookup | (c) |
| G1.9 | `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs:324,444,457` | `CheckMemberAccessCore` 2 to 1, both totals 302 to 301 | (a) |
| G1.9 | the same, `:456` | a clause of the count's history | (f) |
| G2.1 | the same, `:327,444,457` | `TryCheckTaggedUnionConstructor` 6 to 1, both totals 301 to 296 | (a) |
| G2.1 | the same, `:456` | a clause of the count's history | (f) |
| G2.1, G7.1, G7.2 | `Semantic/StoreSeamConformanceTests.cs:347` | 62 to 57, to 55, to 54 | (a) |
| G2.1, G7.1, G7.2 | the same, after `:345` | a sentence of the count's history each | (f) |
| G2.8 | `CodeGen/EmittedOptionalConstructionConformanceTests.cs:48` | a comment that named the six blocks | (f) |
| G2.10 | `Infrastructure/DispatchSiteInventoryTests.cs:421` | the row of `ValidateClosedExtensionArguments` goes with its switch | (c) |
| G4.6 | the same, `:361` | the row of the deleted `IterableArgumentOperationNoun` | (c) |
| G5.12 | the same, `:1277` | `ConstructorReferenceFamilyOf` 2 to 1 | (a) |
| G7.3a | the same, `:428` | the row of `TryInferLambdaParamTypesFromBody` goes with its switch | (c) |
| G1.4, G2.4 to G2.12, G3.1 to G3.4, G3.7, G3.9, G3.10, G7.5, W9 | `Semantic/ExplicitInterfaceKeyCensusTests.cs:76` | `Access.Calls.cs:2917` becomes `:2593` step by step, the same token | (b) |

**W10 is no census edit.** It changes comments in four more files, +11 −17: `CompilerAnalyzeTests.cs`, `Semantic/ModuleMemberResolutionFactTests.cs`, and `main.spy` and `lib.spy` of `Integration/TestFixtures/decorators/deprecated_overload_imported_1438/`. It rests on the owner's ruling on Q4 (https://github.com/antonsynd/sharpy/pull/2977#issuecomment-8101248066), not on a letter of D3.

Predicate, with `BASE` the merge base with `origin/dev`:

```bash
git diff --name-status --no-renames "$BASE"...HEAD -- . ':!src/Sharpy.Compiler/*.cs' ':!docs/process/plans'
```

prints `M` on the five files of this table, `M` on the four files of W10, `M` on `EmittedCodeIdentityTests.cs` and `EmittedCodeIdentityTests.Inputs.cs`, and `A` below `src/Sharpy.Compiler.Tests/CodeGen/ReportProbes/`. Every other line is a failure.

## Scans: old place, new place

For each scan the defect it looks for was planted at the base in the old place, and at the tip in the helper and in a new caller of it. The plants were read from the source tree or a copy of it; each group planted its own candidates at its own tip. T7 repeats the table on the final tree.

Measured by the first pass @ ac0190a34, on the joined tree 0e6c903b7 and on the base: plants of nine kinds in six scan classes (type name, display key, interpolation, dispatch switch, bare callee, store seam, interface key). Every one was red but the four pairs of helper and scan below, all green; at the base the three of those pairs that were planted were red. Control without a plant: 65 of 65 passed.

The second pass @ 797a2d749 planted what was open here, at 2b7534880 and, for the binder roster, at the base: a display name as a key in two callers of G3 and four of G5, a look-up by name, `IsArgumentAssignable`, `IsAssignableTo` and a raw write in callers of G4's helpers, one more `EnterStore` in such a caller and in the helper, and a `TryDefine` in the old place of G2.2. Every one was red, each named by file and line or by the count. Control: 84 of 84 passed.

| Scan | Base, old place | Helper or merged method | New caller |
|---|---|---|---|
| `DiagnosticInterpolationScanTests` (goes by the ending of a name) | red | red: `TryRefuseBuiltinExceptionMember`, `ReportAbsentMember`, `InstanceMethodType`, `LeadingSelfCount`, `ValueMemberOf`, the four type locals of G2.1, `ResolveTypeTestOperand`, `WrapNullConditionalCall`, `ReportStrictOptional`, the helpers of G3, G4, G5, G6 and `Record` of G7.1 | red |
| `BuiltinTypeNameComparisonScanTests` | red | **not seen** in `TryRefuseBuiltinExceptionMember` (G1.2) and `ReportAbsentMember` (G1.3); red in the helpers of G3, G5 and G6 | red |
| `SemanticDisplayKeyScanTests` | red | **not seen** in `ReportAbsentMember` (G1.3) and the refusal of G1.2; red in the helpers of G3, G5 and G6 | red (in G5 at four sites, not at every one) |
| `NameResolutionDifferentialTests`, the lookup census | red | red | red |
| `DispatchSiteInventoryTests`, switches and bare callees | red | red | red |
| `StoreSeamConformanceTests`: `IsArgumentAssignable`, `IsAssignableTo`, a raw write of `_expectedType` | red; the raw write in G2.1 was planted at the tip only | red | red |
| `StoreSeamConformanceTests`, the count of `EnterStore` | not shown for G4: the raw-write assertion of the same test fails first | red (G4) | red (G4) |
| `ExplicitInterfaceKeyCensusTests` | red | red | red |
| `EllipsisStubAuthorityConformanceTests` | red | red (G5, G6) | red |
| `ClrNullabilityConsumerTotalityTests` | red | red: `ValueMemberOf` | red |
| `MasterRegistryImmutabilityTests` | red | red: `LeadingSelfCount` | red |
| `LogicalResultSteerMatrixTests` | green with one of two arms planted | red: one arm is left, it sees more | red (G6) |
| the binder roster of the name-resolution tests (`TryDefine`, G2.2) | red | red | - |

**On the final tree (T7, @ f7cb6584a), by an agent that wrote none of it.** One plant of each kind in 53 helper and merged-method sites of G1 to G7, in 62 existing methods that call them and in 53 new callers; 69 old places at the base. Control 197 of 197. The four pairs below are silent, one by one, and their callers red. **A fifth pair is silent, and the passes before missed it:** `RefuseConstructorReference` (G5.3) under `SemanticDisplayKeyScanTests`. It receives a finished message that holds display names, as `ReportAbsentMember` does. Planted again by the lead: `Add(message)` in the helper green (11 of 11), `Add($"'{target.GetDisplayName()}'")` at its call red and named by line, restored green. Every other new helper with a string gets the name of a function, a member or a type symbol, not a type's display name. All five are silent for the finished string only; a display name written inside the helper is red.

Silent at the tip and at the base alike, so nothing is lost: `EllipsisStubAuthorityConformanceTests` in `ResolveTypeTestOperand` and `ProbeClrExtensionCall` (both name `UnwrapParenthesized`, which exempts a method), and a second switch in `CalleeDisplayName` and `InferParamTypesFromSubExpression`, which have a row in the roster of `DispatchSiteInventoryTests`. Seen at the tip and not at the base: `ClrCallCannotAdjudicate` (ellipsis), `TryInferLambdaParamTypesFromBody` (switches).

**Two helpers out of sight of two scans, accepted.** `TryRefuseBuiltinExceptionMember` and `ReportAbsentMember` receive only a finished string, which D4 allows, so neither a comparison of a type's name nor a display name as a key is seen inside either: four silent pairs. The scans still see every caller. Another gap is older: a display name that is a key only inside `TryAdd` (G5.10) is not seen, and never was. The interpolation scan sees `{first.Type}` in G6.2 and `{returnType}` in G7.5, which it did not see under their old names; `{actual}` and `{expectedReturn}` in G7 it sees at neither.

## The gate of a commit

One job per commit on GitHub, on a throwaway branch `claude/sxa-ci-<n>`, never merged; its only file is a workflow (`git show origin/claude/sxa-ci-6:.github/workflows/sxa-recorder.yml`). It records the base once, records every commit, compares each with the base, and runs the source-scanning classes and the unit tests of `Lowering/` and `Semantic/Validation/`. Base and tip are recorded at the same checkout path, because the records contain it; on GitHub every job has the same one. `claude/sxa-lane2` starts at the base and does not hold the recorder, so ci-6 joins each of its commits with the recorder's tip by `git merge-tree --write-tree` and `git commit-tree`. On the lane that lands, T1 comes first and no join is needed; its tree is the joined one. The filter leaves out `ScopeMeaningDifferentialTests` and `InitializerDependencyDifferentialTests` (20 of 25 minutes): the whole-solution run holds them, and no candidate edits their tables. A recording takes about 14 minutes on a 4-core runner, a gated commit about 20.

On ci-6 all 71 commits are green: 41,418 inputs, 0/0/0, and 1,717 of 1,717 tests in the scans. W10 is green on ci-11 (run 52002357061): 41,418 inputs, 0/0/0, against `claude/sxa-q4-base`, the base with the fixture text of W10; so is W9 joined with that text. Its scans: 1,717 of 1,717 (ci-10, run 52002353843). On the lane that lands, W10 and the tip need such a base: the merge base, T1 and the two fixture files of W10, nothing else. A commit up to W9 needs the plain one.

Green is all of: `EMIT-IDENTITY ... differing=0 missing=0 problems=0` over the full input set, the scans `rc=0`, and the coverage row of the commit accounted for. A partial comparison gates nothing.

## The recorder (T1)

`EmittedCodeIdentityTests` is on `dev` since slice 1. Its variables, inputs, channels and what is unstable at the base are in `docs/process/plans/notes-plan-607bbb-candidates.md`, "The recorder (T1)"; they bind here too. This slice adds programs only, no channel and no leg: 223 programs `r110` to `r362` below `CodeGen/ReportProbes/`, 208 files and 15 directories (260 files added; two doc comments edited). The legs `wrong` and `limits` read them, two inputs each.

- **3d441a917**, 128 programs: for the report sites and branches of the six files that no input ran, 45 of 208 sites and 767 ranges. Each was run under line coverage before it was taken in.
- **238cbd0cd**, 94 programs: for rules that no program told apart. They come from the mutants: each mutant of a candidate has an input that shows it (ci-7 and ci-8: 209 of 209).
- **c9be478a9**, 1 program and one changed: the order of repeated keywords, .NET properties that are called.

A/A: the new programs recorded twice in two processes, 0/0/0 (commit bodies). The full set: 41,418 inputs and 15,552 units, 0/0/0 (ci-6, run 51948672994).

**No store moves.** No candidate renames, moves or removes a table of `SemanticInfo`, `SemanticBinding` or `CodeGenInfo`, so every commit is compared table by table under one set of names. The one deleted field, `PendingOverloadSelection.ConstructorName` (G5.9), belongs to a private list of the type checker that the recorder does not name. Eight commits change a line that calls a writer of `SemanticInfo` and leave the recorded facts the same: G1.6, G1.8, G1.12, G2.2, G2.6, G3.1, G3.5, G3.6. Their **Facts** lines say what changes.

## What cannot be seen

What no run of this slice shows. For these the evidence is reading, or a measurement of its own, and T7 repeats the reading.

- **Release only.** The recorder is a Debug build. An empty name in backticks stops a Debug build at an assertion (#2916). Three programs stop the base at the assertion of `Access.Calls.cs:2422`; none can be an input.
- **Stack depth and allocation.** No record holds them. They were measured apart, once, on the joined lane; the first pass repeated twelve kinds of nesting in Debug (coverage file). No test guards them.
- **Order.** The order of two reports that no input draws together. G5.4-m1 binds all overloads before it checks the first; the recorder sees that in the scopes and the binding ledger of three `heapq` programs, and no input shows two reports change places. The one program known to show it is no input: without an error limit it ends in an internal error, at the base too.
- **Unreached statements.** Those a commit replaces are in the coverage file with an account each: dead by proof, which is a reading, or not found.
- **Seen by the recorder, by few outputs.** Mutants G1.3-m5, G1.8-m3, G2.6-m1, G3.1-m1, G3.2-m2, G3.5-m2 and G5.4-m1 change facts, IR or the debug log only. Measured in the CLI, with a switch for each mutant in the final tree: `diagnostics`, `run` and `csharp`, each without a limit and with `--max-errors` 1, 2 and 3, the trace log (sorted, since files are analysed in parallel) and `emit hover`.
  - **Shown on an input:** G3.1-m1 (r302, hover on `over` in `over("a")`: the signature of the first overload) and G3.2-m2 (r305, hover on the lambda: `<?>`).
  - **Shown on a program that is no input:** G5.4-m1. `run` and `emit csharp` print SPY0202 for `HidB` before `HidA`, also with `--max-errors` 2; with 1, `HidB` alone in place of `HidA`. With either limit base and tip end without the internal error. Nothing on the three `heapq` programs (hover on two of them).
  - **Not shown:** G1.3-m5 on its 8 programs (614 commands; outside r160 hover only on the lines that hold a node without its mark); G3.5-m2 on r310 (538 commands, every name and sign hovered) and on two programs written for it; G1.8-m3 on r362 (hover on 34 names); G2.6-m1 on r292 (hover on 21 names).
  - **Not tried** for any of the seven: the other answers of the language server, and the REPL. All of this was measured by the first pass @ ac0190a34, on the lane's product tree.
- **A mark that is never made.** `RecordSequenceMaterialization` in `CheckClrBindingArguments` stays, but G6.7 rewrites the condition around it. A mutant of the first pass (V4, coverage file) that skips it for a refused argument is seen by none of 4,885 inputs (`wrong`, `probes`, `a`, `c`, `d`). Measured: these inputs run the statement 3,787 times, 43 of them for a refused argument, and no mark comes of it. Reading: `ClrTypeBridge.MapGenericType` stamps every generic formal with its .NET origin, and the method returns for a slot that has one. So the order that the comment there explains cannot be seen, and a change of the bridge would wake the statement unguarded. #1965 has a program where the missing copy ends in SPY0908.
- **Seen by few inputs.** All 209 mutants are seen, G1.3-m5 only by 8 programs of the leg `limits`: past the error limit the report is dropped, and then only the mark that G1.3 leaves with its caller is there. A partial recording without that leg misses it.
- **A referenced assembly.** A program of the recorder cannot name one. So the arms that need an F# library, a method with a parameter named `self`, a formal of type `Optional<T>` or an assembly with a missing dependency run on no input: the rows NOT FOUND of the coverage file.
- **A warm build with an overloaded import** (#2114): the legs `warm` and `edited` do not hold this shape as a program that works.
- **The final assembly.** The recorder stops after emission: SPY0908, what a program does when it runs, what the CLI prints around a result and what the REPL executes are no channels. `/ci-gate` covers them.
- **Lists.** The order of the files in one list of diagnostics; duplicates inside a bag before the bags are merged; the `SemanticBinding` of a single file when type checking aborts. Facts and IR in leg b, which holds units, emitter calls and diagnostics only.
- **API that only unit tests call.** The unit tests cover it, the record does not.
- **Other platforms.** Everything ran on Linux x64.
- **Two sets of programs that are no inputs:** the test-framework project of the CLI's end-to-end tests, and the seeds of the name-resolution sweep.

## W0 and G1 — a report that takes the node; member access

### W0 — `AddError` takes the node
Trial `ada533ded` · **Net:** -4 · **Sites:** none, an addition

- **Form:** an overload `AddError(string message, Node at, string code, IReadOnlyDictionary<string, string>? data = null)` in `TypeChecker.Utilities.cs`. It forwards line, column and span of the one node to the long form, so the error limit, the error-recovered slot and the de-duplication stay in one place.
- **Trap:** only for a call whose line, column and span come from one node. `KeywordArgument` is not a `Node`. The code is passed by name at every call.

### G1.1 — Dead lookups of the inherited CLR member
Trial `b331db38e` · **Net:** 37 · **Sites:** `Access.cs`:751-753,755,1023-1029,1039-1040,1042-1045,1047,1052-1057,1060-1080,1118

- **Form:** `TryResolveInheritedClrMember` keeps the refusal, the absence proof and the reflected type. The last return goes through `SubstituteMemberForReceiver`, which has the same count test and the same named-type substitution as the local it replaces.
- **Dead (D7):** the method has one caller, the arm for a user type without a CLR type. So `receiver.ClrType != null` never holds there; the type arguments are always empty; the ancestor's own property and method were looked up by the caller on the same base chain with the same tests; discovery fills the fields of a CLR type only for an enum, and an enum as a base is refused (SPY0281) where the class is compiled.
- **Narrowed (b551018dc):** the ancestor's own field is looked up again. `InheritanceResolver` binds a base by its simple name for a class from the incremental cache, and for one from a module outside the project's sources (SPY0313), so an enum of another namespace can be the ancestor; a nested type of the receiver stops the caller's field walk, and only this look-up answers. `WarmBuildMemberAndCallTests` holds the program. Net of the candidate with it: 29.
- **Reach:** r174, r268, r269.

### G1.2 — One refusal of a CLR member on an exception
Trial `1d6e31846` · **Net:** 27 · **Sites:** `Access.cs`:527-535,537,889,1082-1090,1092,1764-1767,1769,1771-1778,1784-1787

- **Form:** `TryRefuseBuiltinExceptionMember(memberAccess, clrType, receiverName)` reports SPY0215 for three receivers: one with its own CLR type, a builtin one, one with a CLR ancestor.
- **Differs:** the CLR type that is asked and the name that is shown; both are arguments. The three calls stay where they were.
- **Dead (D7):** the helper's old arm for a user type; the null test of the ancestor's CLR type.
- **Scans:** `BuiltinTypeNameComparisonScanTests` does not see `receiverName == "Exception"` planted in the helper: it holds only a string (D4). It sees the callers.

### G1.3 — One report of an absent member
Trial `8ef4b9d7c` · **Net:** 37 · **Sites:** `Access.cs`:482-489,551-560,757-768,936-940,945-952,1099-1107,2711-2719

- **Form:** `ReportAbsentMember(memberAccess, owner, suggestion, remedy = "")` writes SPY0203 for six sites: module, CLR type, Sharpy type, builtin type, inherited CLR surface, static CLR surface.
- **Differs:** the shown owner, the suggestion, the remedy for `object` after the suggestion; all arguments. What follows the report stays with the caller: the module marks error recovery (needed: past the error limit nothing else marks the node, G1.3-m5), the Sharpy type falls through, the others return Unknown.
- **Trap:** the order "suggestion, then remedy". The `Data` of the diagnostic feeds the editor's quick fix.
- **Allocation (D8):** the owner's text, once per report.
- **Scans:** `SemanticDisplayKeyScanTests` does not see `owner == ...` planted in the helper: it holds only a finished string (D4). It sees the callers.

### G1.4 — `self` is not one of the arguments, once
Trial `2228e2a04` · **Net:** 26 · **Sites:** `Access.Calls.Overloads.cs`:2083,2398,2823-2825,2828; `Access.Calls.cs`:573-576,1315-1320,5745-5751,6614-6622; `Access.cs`:512-518,719-729,2011-2012,2016,2084-2089

- **Form:** `LeadingSelfCount` says whether the first parameter is named `self`; `ParametersWithoutSelf` is the list a call's arguments bind to; `ReferenceSignatureOf` without a substitution is the signature a bound method denotes. Nine spellings go.
- **Trap:** `ReceiverOffsetOf`, the overload resolver's rule with an arm by shape, is another rule and stays. `ResolveGenericModuleClassMember` keeps its order: the return type first, the parameters only when it is not `object`.
- **Census:** `ExplicitInterfaceKeyCensusTests`, the line key, (b).
- **Reach:** r272 to r275. The arm for a .NET method whose first parameter is named `self` needs a referenced assembly: coverage file, `Access.cs:513` and `:2011`.

### G1.5 — One method arm for a plain and a generic receiver
Trial `ef44ed78c` · **Net:** 9 · **Sites:** `Access.cs`:710-718,730-741,2078-2079,2081-2083,2090,2092; +4 of this lane

- **Form:** `InstanceMethodType(memberAccess, receiver, receiverTypeArguments)`: the chaining set of `__init__`, else the method on the receiver, a base or an interface, else null.
- **Trap:** the chaining set is asked before the method. On null the plain caller goes on to the inherited CLR member; the generic one returns it.
- **After:** G1.4.

### G1.6 — One arm types a `builtins.X` callee
Trial `4b5744d19` · **Net:** 20 · **Sites:** `Access.Calls.Overloads.cs`:1622; `Access.Calls.cs`:1564,1573-1577; `Access.cs`:353,355,382-403

- **Form:** `CheckMemberAccessCore` asks `TryResolveBuiltinsQualifiedType` without the carve-out for a primitive's conversions, where it asked with it and undid it in a second arm. The parameter is now `leaveConversionsToOverloads`.
- **Trap:** the call seam needs the carve-out and gets it by default.
- **Facts (D9):** the second arm wrote the type reference and the module member itself; the helper writes the same two.
- **Census:** `DispatchSiteInventoryTests.BareCalleeLookupRoster`, the row of `CheckMemberAccessCore`, (c).
- **Left stale:** the summary of `BuiltinsQualifiedCallee_RecordsTheRegistryType` in `ModuleMemberResolutionFactTests.cs` tells of two arms; W10 corrects it.

### G1.7 — The empty `raise` test at an event access
Trial `b8d968a08` · **Net:** 14 · **Sites:** `Access.cs`:686-693; `TypeChecker.Utilities.cs`:3145-3152

- **Form:** the `if` goes, and `TypeHasEvent` in `TypeChecker.Utilities.cs` with it. A comment says what the old one admitted: nothing is refused at the access itself.
- **Dead (D7):** the body held no statement, the condition is a walk without effect, and `TypeHasEvent` had no other caller.

### G1.8 — Type and CLR name of a value member, once
Trial `fee205f8d` · **Net:** 12 · **Sites:** `Access.cs`:1450-1458,1460-1462,1634,1639,1643-1654,1753-1760

- **Form:** `ValueMemberOf(resolution)` answers for a property and for a field, in place of three pairs of twin arms.
- **Differs:** the escaped name records nothing on a mismatch; the plain name is recorded before the callee test; a `char` is shown as `str` at both.
- **Facts (D9):** four calls of `SetResolvedClrMemberName` become two; the same values. Mutant G1.8-m3 shows a lost one in facts and IR only.

### G1.9 — A computed qualifier's type, looked up once
Trial `bb55117f5` · **Net:** 11 · **Sites:** `Access.cs`:207-210,212-213,215-224,226-233

- **Form:** two neighbouring arms with the same three tests and one type lookup stand under one test.
- **Trap:** the order: a type reference first, without the qualifier guard; then a nested type of a class or struct, with it.
- **Census:** `N6LookupSites`, `CheckMemberAccessCore` 2 to 1 and both totals 302 to 301, (a); a clause of its history, (f).

### G1.10 — `.invoke` asks the delegate helper only
Trial `56a42e05f` · **Net:** 14 · **Sites:** `Access.cs`:700-708,791-799

- **Form:** the shape test before `TryGetDelegateInvokeMethod` and the null test after it go, at two callers.
- **Trap:** both calls stay: the first stands before the method walk, the second serves a generic delegate.
- **Dead (D7):** the helper answers only for a delegate.

### G1.11 — The absence proof asks the call seam's helpers
Trial `06dcdc628` · **Net:** 8 · **Sites:** `Access.cs`:1840-1841,2305,2308-2315

- **Form:** `ProveClrMemberAbsent` calls `ClrExtensionMethodNameIsReachable`; `BclCallTypeOnBuiltinReceiver` calls `ClrMethodAnswersToName`.
- **Trap:** the extension question stays second.

### G1.12 — Dead stores of a member access's type
Trial `0234dd3b9` · **Net:** 13 · **Sites:** `Access.cs`:244-245,247,2607,2609,2612,2620-2621,2623,2668-2670,2680-2681,2683,2696-2697,2699

- **Form:** six `SetExpressionType` calls before a return go.
- **Dead (D7):** `CheckExpression` records what the member seam returns, on the same node, last and on every path. Nothing between reads the type of the access itself.
- **Facts (D9):** this is a claim about `_expressionTypes`, so the recorder's fact table is its proof. G1.12-m1 and -m2 show that it sees the table. `MarkTypeReference` and `SetMemberAccessResolution` stay: they are the only writes of their facts.

## G2 — Some, Ok and Err; the head of a call

### G2.1 — One rule for `Some`, `Ok` and `Err`
Trial `7722a5792` · **Net:** 79 · **Sites:** `Access.cs`:3661,3663-3698,3700-3703,3705-3714,3716,3719,3722,3724-3764,3766-3770,3774,3776-3801,3803-3812,3814-3818,3820-3822

- **Form:** `TryCheckTaggedUnionConstructor` has one path: the slot of the expected union, a payload typed freely when that slot is open, the store check, the refusal without an expectation.
- **Differs:** SPY0245 for `Some(None)` only; three words of the mismatch text; three examples; a closed `Some` returns the expected type itself.
- **Trap:** a user's own `Some`, `Ok` or `Err` is looked up in the same cases as before. The expectation must be cleared for a freely typed payload.
- **Census:** `N6LookupSites`, the method 6 to 1 and the total 301 to 296, (a), history (f); `StoreSeamConformanceTests` 62 to 57, (a), history (f).

### G2.2 — Ask for the .NET sub-namespace once
Trial `2bdf3c008` · **Net:** 7 · **Sites:** `Access.cs`:3832-3834,3886,3888-3889,3891-3899,3901-3902,3904-3907

- **Form:** `GetNetNamespace(..) is { }` where `IsNetNamespace` stood before it; the guard at the head goes.
- **Dead (D7):** each block below the guard tests one of its two properties, and the method ends in the same `return null`.
- **Facts (D9):** a call of `SetModuleMemberResolution` is indented anew.
- **Narrowed:** the synthetic module of a namespace is built a second time in `TypeChecker.Expressions.cs:1514-1532`; one builder for both is Q2.

### G2.3 — Registry membership by `Contains`
Trial `86c461146` · **Net:** 13 · **Sites:** `Access.cs`:3276-3293

- **Form:** the loop over the registry's overloads was `List.Contains`.
- **Trap:** the membership test itself stays: the list is found by the written name, and an import alias may spell another builtin. Equality of `FunctionSymbol` is by reference, and no record derives from it.

### G2.4 — Dead code
Trial `37041c782` · **Net:** 23 · **Sites:** `Access.Calls.cs`:378-385,387,1704-1717; `Access.cs`:3228-3230

- **Form and proof (D7):** `OriginSimpleNameMatches` is private and has no caller. A branch of `CheckFunctionCallCore` held only a comment; the test stands in its other arm. The arm of `ClassifyListBacking` for a generator returned what the default returns.
- **Census:** the line key, (b).

### G2.5 — Read primitive names from the catalog
Trial `29110cd32` · **Net:** 20 · **Sites:** `Access.Calls.cs`:1045-1065

- **Form:** `ResolveBuiltinPrimitiveTypeName` reads `PrimitiveCatalog` only; the switch repeated eight of its rows with the same static objects.
- **Trap:** `object` still answers null here; `TryResolveBuiltinType` answers Object and is no substitute.
- **Census:** the line key, (b).

### G2.6 — One resolver for the operands of `isinstance`
Trial `3d7772309` · **Net:** 15 · **Sites:** `Access.Calls.cs`:779-781,783-802,831,836-837,840,846,850-856,864-867,880,882,885

- **Form:** `ResolveTypeTestOperand` for the operand and for each element of a tuple operand.
- **Differs:** the element is collected, the operand is recorded: both stay with the callers.
- **Trap:** SPY0344 stands at the call; the raw element is the node of the reports; a member that was already reported stays silent.
- **Facts (D9):** `SetTypeTestType` moves to the caller's branch; same node, same value. G2.6-m1 shows an extra record in facts only.
- **Census:** the line key, (b).

### G2.7 — One spelling of a closed generic type
Trial `8078dc883` · **Net:** 39 · **Sites:** `Access.Calls.Construction.cs`:403-408; `Access.Calls.cs`:1027-1032,1212-1217,1234-1239,1257-1263,4521,4525-4526,4528-4532,4610-4617; `Access.cs`:1191-1196,3453-3458

- **Form:** `ClosedTypeOf(definition, typeArguments)` for nine copies of `new GenericType { Name, TypeArguments, GenericDefinition }`. `CheckUnionCaseConstruction` asks for the annotation's slot once.
- **Trap:** the list is passed by reference; the two callers that copied it still do.
- **Census:** the line key, (b).

### G2.8 — One value for a null-conditional call
Trial `d10579957` · **Net:** 19 · **Sites:** `Access.Calls.cs`:129-132,151-156,497,519,529,634,643,652,1617,1666,2080,2171-2175,2709,2778-2780,3066,3075-3080,3154-3158,3186-3191,3537,3660-3661,3663-3666

- **Form:** a `bool?` in place of two flags, through seven calls, and `WrapNullConditionalCall` for six copies of the wrap.
- **Differs:** five sites close the return type first; the module-function route gets it closed and still does not.
- **Trap:** a plain `bool` converts to `bool?` in silence, so a new caller must pass this value.
- **Stack (D10):** 16 bytes more on two frames, over the base until G3.3 to G3.5; the bytes per level stay below the base at every commit.
- **Census:** a comment of `EmittedOptionalConstructionConformanceTests` that named the six blocks, (f); the line key, (b).

### G2.9 — One arity refusal for `Some`, `Ok` and `Err`
Trial `dbaa27464` · **Net:** 9 · **Sites:** `Access.Calls.cs`:79,83-85,87-102

- **Form:** no argument and too many arguments share one block; the two texts stay.
- **Census:** the line key, (b).

### G2.10 — Reuse `CalleeDisplayName`
Trial `371850f65` · **Net:** 7 · **Sites:** `Access.Calls.cs`:1391-1399

- **Form:** `ValidateClosedExtensionArguments` spelled it again.
- **Dead (D7):** the shapes on which the two differ, a bare name and a nested index, never carry the fact this method is called for.
- **Census:** the row of the method in `DispatchSiteInventoryTests` goes with its switch, (c); the line key, (b).

### G2.11 — One wording of SPY0326
Trial `f4f3b6c6e` · **Net:** 8 · **Sites:** `Access.Calls.cs`:431-436,677-681,5148-5153; `Access.cs`:306-311

- **Form:** `ReportStrictOptional(optionalType, operation, at, span)` for four sites.
- **Differs:** operation, node and span are the caller's: the two call routes point at the call's start and span the callee. The error-recovery marks stay with the callers that set them.
- **Allocation (D8):** the text of the operation, once per report.
- **Census:** the line key, (b).

### G2.12 — One rule for stripping one nullable layer
Trial `084a8f565` · **Net:** 13 · **Sites:** `Access.Calls.Clr.cs`:94-99; `Access.Calls.cs`:535,541,967-974,2085,2568-2569,2571,5638

- **Form:** two switches use `UnwrapCallTarget`, renamed `UnwrapOneNullableLayer`.
- **Trap:** one layer only: not `TypeUtils.UnwrapAllNullable`.
- **Census:** the line key, (b).
- **Reach:** the arm for an `Optional` formal of a CLR method needs a referenced assembly: coverage file, `Access.Calls.Clr.cs:97`.

## G3 — a user function's overloads, inference

### G3.1 — One route for a user function's overloads
Trial `2e6837c4d` · **Net:** 50 · **Sites:** `Access.Calls.cs`:460,467-474,2784-2785,2787-2788,2793-2833

- **Form:** `ResolveImportedFunctionOverload` and the same-file test go; one method and one call stay, and the note about a shadowed name (#1525) moves with the body.
- **Dead (D7):** the two bodies were equal token for token. The first returned null only before it resolved anything, and the second was called next with the same arguments.
- **Facts (D9):** one of two equal calls of `SetIdentifierSymbol` goes with its method. G3.1-m1 is seen in facts only.
- **Census:** the line key, (b).
- **Left stale:** `CompilerAnalyzeTests.cs:606-619` and two comments of the fixture `decorators/deprecated_overload_imported_1438`; W10 corrects them.

### G3.2 — An overload context has its call's keywords
Trial `e920b1ddf` · **Net:** 25 · **Sites:** `Access.Calls.Construction.cs`:107; `Access.Calls.Overloads.cs`:184-185,201,612; `Access.Calls.cs`:1476,1862-1872,1993,1999,2147,2151-2152,2746,2749-2750,2845,2848-2849,5924-5925,5928,6591,6595-6596

- **Form:** `OverloadResolutionContext.KeywordArgNames` and `ExtractKeywordArgNames` go; the one reader asks the call.
- **Corrected by T7:** this line, and the body of the commit, said that `KwargTypes` may lack a keyword whose value has no type. It never does: both producers write every keyword, which G5.5 relies on. The commit asks the call and is right either way.
- **Census:** the line key, (b).

### G3.3 — Resolve an overload, or report and give up
Trial `c58bd6317` · **Net:** 20 · **Sites:** `Access.Calls.cs`:1468,1480-1491,2148-2150,2153-2157,2159,2337,2747-2748,2751-2755,2757,2846-2847,2850-2854,2856,6592-6594,6597-6600,6602-6604; +4 of this lane

- **Form:** `ResolveOverloadOrReport(name, context)` for five sites.
- **Differs:** `ResolveBuiltinOverloadCore` has its own code and text, and the constructor routes resolve through `ResolveInitializerSet`: no sites. `ValidateSelectedGenericOverloadArguments` still gives null without a report when the winner is not the pinned overload.
- **Stack (D10):** a frame of 144 bytes between a call and the re-check of a slot-typed argument; the caller's frame shrinks by more.
- **Census:** the line key, (b).

### G3.4 — The same-argument refusal has one position
Trial `c00d3b4aa` · **Net:** 27 · **Sites:** `Access.Calls.cs`:2374,2378,2400,2430-2432,2450,2456-2469,2473-2492

- **Form:** `TryReportSameArgumentRefusal` finds its keyword once; line, column and span are chosen once: the keyword, else the argument, else the call.
- **Differs:** the refusal of `None()` above keeps its own position, the value.
- **Dead (D7):** the test for no expected type: at least one failure is there, and each turn of the loop returns or finds a type.
- **Census:** the line key, (b).

### G3.5 — A selected generic overload is closed
Trial `c5a7df899` · **Net:** 30 · **Sites:** `Access.Calls.cs`:2968,2975-3023

- **Form:** the second inference in `InferGenericReturnType` and the exit without a binding go.
- **Dead (D7):** `BindCandidate` gives a generic candidate either a reason, and then it is not selected, or a type for each type parameter; the winner's binding is always stored; no caller passes a type substitution, which alone turns the inference off.
- **Trap:** if this ever breaks, the call throws; it does not go on without its type arguments.
- **Facts (D9):** `SetInferredTypeArguments` is indented anew and no longer guarded. G3.5-m2 is seen in facts only.

### G3.6 — One closing of a generic call
Trial `3adac240d` · **Net:** 6 · **Sites:** `Access.Calls.cs`:3122-3152; +10 of this lane

- **Form:** `CloseGenericCall`: record the type arguments, re-check the open arguments, validate all, substitute the return type.
- **Differs:** the single-candidate route substituted the return type first; the substitution is pure and its inputs are not written between.
- **Facts (D9):** two calls of `SetInferredTypeArguments` become one, in the same place of the order.
- **Stack (D10):** a frame of 224 bytes; the caller's frame shrinks by more.

### G3.7 — One spread refusal for an overload set
Trial `43bc1a4ab` · **Net:** 22 · **Sites:** `Access.Calls.Construction.cs`:111,115-118,173; `Access.Calls.cs`:1233,2117-2137,2936,2938-2940,6208

- **Form:** `ResolveUserMethodOverload` calls the helper of the initializers, renamed `CheckSpreadIntoNonVariadicOverloads`.
- **Differs:** the helper takes the first overload's parameters whole, `self` included: they are only asked for a variadic one, and the set has none.
- **Dead (D7):** the null test of `CheckSpreadIntoNonVariadic`.
- **Allocation (D8):** 40 bytes more per call of an overloaded user method, 40 fewer per constructor call with such a set.
- **Census:** the line key, (b).

### G3.8 — One question for an uninferrable lambda
Trial `127dc2e16` · **Net:** 21 · **Sites:** `Access.Calls.cs`:3429-3431,3434,3468-3476,3478,3480-3482,3485-3500,3503

- **Form:** `IsTypeParameterUninferrableWithoutLambdaAnnotation` becomes `HasPositionBindingTypeParameter`: whether some parameter binds the type parameter without an annotation.
- **Dead (D7):** the first of its two questions is the condition of its one caller's own loop; that caller stands under `IsGeneric`; the type is not nullable.

### G3.9 — One "no matching overload" report
Trial `5f392dc80` · **Net:** 12 · **Sites:** `Access.Calls.cs`:2273,2275,2277,2296,2307,2312-2325

- **Form:** the reasons in parentheses are a suffix; the argument types are a required list.
- **Allocation (D8):** a short string, per report.
- **Census:** the line key, (b).

### G3.10 — One tournament for two betterness passes
Trial `109699a69` · **Net:** 47 · **Sites:** `Access.Calls.Overloads.cs`:716,737,748-758,760,762,764-766,768,771,773-776,781-803,809-810; `Access.Calls.cs`:1825-1861

- **Form:** `FindUniqueWinner(candidates, context, bindings, beats)`; the two questions are `IsMoreSpecificOverload` and `WinsGatedTieBreak`, passed as methods.
- **Trap:** the order inside the tie-break: equal sequences, then fewer type parameters, then not expanded over expanded.
- **Dead (D7):** both tests for fewer than two candidates.
- **Allocation (D8):** a delegate, 64 bytes, per resolution with two or more matches.
- **Census:** the line key, (b).

## G4 — argument checks, `functools.partial`

### G4.1 — Delete `ApplyResolvedArgumentConversions`
Trial `fa30e7949` · **Net:** 47 · **Sites:** `Access.Calls.cs`:4095-4141

- **Dead (D7):** private; its name occurs only at its definition. The helpers it called keep other callers.

### G4.2 — One scope per argument in `CheckCallArguments`
Trial `f32ef9fdc` · **Net:** 29 · **Sites:** `Access.Calls.cs`:209,4805,4808,4858-4860,4885-4889,4902-4924,4930-4931,4948-4950,4952-4972,5007-5011

- **Form:** the positional and the keyword loop choose one scope each (clear the expectation, enter the formal's store, or none) and check once. The callee's name is computed once; an unread parameter goes.
- **Trap:** the overload-set test comes first, the formal is asked only when it fails; the scope is declared after the argument's own scope, so it is disposed first, also on an exception.

### G4.3 — Pick a positional argument's parameter once
Trial `5878a65e0` · **Net:** 26 · **Sites:** `Access.Calls.cs`:3616-3629,3738-3739,3742-3755; `TypeChecker.Utilities.cs`:20-21

- **Form:** both loops index with `Min(i, variadic index)`; `GetVariadicIndex`, without a caller until now, finds the index and its summary is corrected.
- **Dead (D7):** the `break` of `ValidateCallArguments`: the loop runs only after the count was accepted, and a variadic index lies inside its list.
- **Limit:** a cached function type whose variadic index is past its type list, edited by hand or split wrongly, left the loop of `CheckLambdaCall` before and threw in the trial.
- **Narrowed (b551018dc):** the exit is back there. The cache splits a function type wrongly when the project's path holds `|n|m)->` (#2123), and the variadic index is then past the list. `WarmBuildMemberAndCallTests` holds the program. Net of the candidate with it: 21.
- **Allocation (D8):** an enumerator in place of a list and its array: 24 to 32 bytes fewer.

### G4.4 — One report of a wrong argument count
Trial `d20d6e935` · **Net:** 18 · **Sites:** `Access.Calls.cs`:3590-3601,3604-3606,3717-3734

- **Form:** `ReportWrongArgumentCount(call, requiredCount:, totalCount:, isVariadic:, argumentCount:)` for two times three reports.
- **Trap:** SPY0277, a default that is missing through a function value, stays with `CheckLambdaCall` and is asked first.
- **Narrowed (b551018dc):** the commit body calls the operand `ft.OptionalParameterCount > 0` implied, because the count is never negative. It can be after the wrong split of G4.3 (`|-|-1)->`), and the trial then reports "2 to 1 arguments". The range is shown only for a positive count again. `WarmBuildMemberAndCallTests` holds the program. Net of the candidate with it: 16.
- **Allocation (D8):** a short string per report.

### G4.5 — One report per kind of wrong keyword name
Trial `0caefb420` · **Net:** 16 · **Sites:** `Access.Calls.Clr.cs`:1178-1186; `Access.Calls.cs`:3861-3864,3936-3938,4023,4026-4029,4048-4056,4061-4064

- **Form:** the two CLR copies of the unknown keyword call `ReportUnknownKeywordArgument`; `ReportNonCanonicalKeywordSpelling` serves three sites.
- **Trap:** the two stay apart: the first suggests only within an edit distance, so the exact steer to a long name would be lost.
- **Dead (D7):** `is not { } canonical`.

### G4.6 — Name a refused iterable by the callee's name
Trial `046c49679` · **Net:** 14 · **Sites:** `Access.Calls.cs`:2554-2555,5186-5200; +1 of this lane

- **Form:** `IterableArgumentOperationNoun` was `CalleeDisplayName` with `()` behind it, for every callee that arrives.
- **Dead (D7):** the arm "this iterable position".
- **Census:** its row in `DispatchSiteInventoryTests`, (c).

### G4.7 — A chaining keyword's verdict as a set
Trial `e1b1a114c` · **Net:** 8 · **Sites:** `Access.Calls.cs`:6399,6401-6404,6406-6407,6410-6414,6428-6429

- **Form:** "one of them is null" and "two of them differ" are both "more than one kind".
- **Dead (D7):** the `default` arm.
- **Allocation (D8):** 104 bytes per keyword of a `super().__init__` or `self.__init__` call.

### G4.9 — `partial` walks its open parameters once
Trial `456f900cd` · **Net:** 62 · **Sites:** `Access.Calls.cs`:6864,6877,6887-6895,6903,6933,6965-6993,7016-7024,7028-7029,7031-7041,7053,7056-7060,7063,7073-7094

- **Form:** `RemainingParametersOf` returns the parameters; the result type and the recorded spec are projections of it. `ResolveCSharpParameterName` calls `FindKeywordParameter`.
- **Trap:** the two reports keep their order and still come before the type is recorded.
- **Dead (D7):** the function type built from the symbol was only tested for null, so `BuildFunctionTypeFromSymbol` goes; the `break` and the loop of synthetic names; the clamp of the count.
- **Allocation (D8):** 280 to 385 bytes per `functools.partial` call.

### G4.10 — Ask two questions through their predicates
Trial `3fb0b6259` · **Net:** 10 · **Sites:** `Access.Calls.cs`:7253-7256,7258; `Access.Lambdas.cs`:618-624

- **Form:** `CheckClrInstanceMethodCall` asks `ReceiverDenotesType`; `AcceptsCallShape` asks `AcceptsArgumentCount`.
- **Trap:** the second also skips a leading `self`. That cannot show: the one caller passes the overloads of a builtin, and no public function of Sharpy.Core has such a parameter.
- **Allocation (D8):** 40 bytes per call of a builtin with an overload of too few parameters.

## G5 — overload resolution and constructor references

### G5.1 — One resolution of an initializer set
Trial `378de3701` · **Net:** 18 · **Sites:** `Access.Calls.Construction.cs`:12-46,55,57-62,75-83,85-87,91-92; `Access.Calls.cs`:4146,5605

- **Form:** `SelectInitializerOverload` resolves the set once and refuses once; `SelectInitializerAmongArityPeers` goes.
- **Trap:** `noneAcceptsCount ||` is needed: a repeated keyword counts twice in the call and once in `totalArgCount`, so the resolver can name a winner for a count no overload accepts. A struct's construction without arguments leaves before the resolution.
- **Stack (D10):** one frame less.

### G5.2 — `OverloadResolution` without its own `Deconstruct`
Trial `f7911bcce` · **Net:** 13 · **Sites:** `Access.Calls.Overloads.cs`:140-143,165-172,239,254-255; `Access.Calls.cs`:1997

- **Form:** the generated four-member one gives the same three members first; one user reads `.Match`.

### G5.3 — One refusal of a constructor reference
Trial `9d9b0eabb` · **Net:** 13 · **Sites:** `Access.Calls.Overloads.cs`:1241,1243-1247,1298,1303-1306,1353,1358-1362,1459-1463,1844,1848-1852

- **Form:** `RefuseConstructorReference` reports SPY0342 at the reference and answers Unknown, for five callers; each builds its message, as before. 10 of the 13 lines come from W0's overload alone.

### G5.4 — A verdict and a fallback, said once each
Trial `ee37e7fde` · **Net:** 13 · **Sites:** `Access.Calls.Construction.cs`:349-359; `Access.Calls.Overloads.cs`:651,687,693-698,700,706

- **Form:** `firstFailure` alone is the verdict; the winner's binding is read without a test; `CheckConstructorCall` asks `TryInferConstructorTypeArgs` once, after the two arms.
- **Trap:** the candidates are bound and checked one after another, since both can report. G5.4-m1, which binds all first, is seen in the scopes and the binding ledger of three `heapq` programs. No input shows two reports in another order; the one program known to do so ends in an internal error without an error limit, at the base too.

### G5.5 — A keyword argument always has its type
Trial `747e81ee0` · **Net:** 9 · **Sites:** `Access.Calls.Clr.cs`:1040-1042; `Access.Calls.Construction.cs`:483-485; `Access.Calls.Overloads.cs`:405-407,572-576

- **Form:** four fallbacks for a keyword without a type go.
- **Dead (D7):** `CheckCallArguments` writes an entry for each keyword or throws; the deferred lambdas split the keywords by one set of names, and each half writes its own; nothing removes an entry.
- **Scans:** two loops keep their local `type`, so that `DiagnosticInterpolationScanTests` still sees a message written there with it.

### G5.6 — One test of a signature against a target
Trial `aad8c411f` · **Net:** 24 · **Sites:** `Access.Calls.Overloads.cs`:2831-2860,2867,2879,2953,2975

- **Form:** `SignatureSatisfiesTarget(.., openMatchesAny)` in place of `SignatureSatisfiesPartialTarget`; the deferred selection passes it by name.

### G5.7 — The positions of no value, said once
Trial `c111ce9ab` · **Net:** 9 · **Sites:** `Access.Calls.Overloads.cs`:1418-1419,1771,1783-1786,1838-1841,1931-1932,2486-2499

- **Form:** `IsConstructorReferenceValueOrArgument` holds the four positions; its two users differ only in `IsDirectCallArgument`. All the tests only read.

### G5.8 — One binding from formal and actual pairs
Trial `08d15cfea` · **Net:** 6 · **Sites:** `Access.Calls.Overloads.cs`:2909-2913; `Access.Lambdas.cs`:352-368

- **Form:** `UnifyArguments`, for the deferred references and the deferred lambdas: structural unification, then the iteration element of every formal with one argument.

### G5.9 — A deferred selection keeps no second name
Trial `18232d96f` · **Net:** 11 · **Sites:** `PendingOverloadSelection.cs`:19-22,27-28; `Access.Calls.Overloads.cs`:2716-2726,2729-2730,2992

- **Form:** `PendingOverloadSelection.ConstructorName` goes (`Semantic/PendingOverloadSelection.cs`); the reader takes the name of `Reference`.
- **Not a store:** the record lives in a private list of the type checker, `_pendingOverloadSelections`, and in no table the recorder names. So no fact is renamed and the commit is compared like the others.

### G5.10 — `UnifyAgainstTarget` binds in one line
Trial `8a1435a7c` · **Net:** 10 · **Sites:** `Access.Calls.Overloads.cs`:2279-2284,2294-2299

- **Form:** `TryAdd`, or `Equals` with the entry that is there.
- **Scans:** `SemanticDisplayKeyScanTests` does not see a key that is written only inside `TryAdd`; the same key in the indexer is seen.

### G5.11 — One list of a reference's candidates
Trial `b2875f8bc` · **Net:** 15 · **Sites:** `Access.Calls.Overloads.cs`:2065-2068,2082,2384-2397,2399-2401; +1 of this lane

- **Form:** `ConstructorReferenceShapes` chooses its source and prints once.
- **Dead (D7):** the two guards for a conversion without overloads: the family is granted only to a name that has them.

### G5.12 — Three arms that change nothing
Trial `85f101468` · **Net:** 17 · **Sites:** `Access.Calls.Overloads.cs`:1190-1191,1493-1497,1524-1526,1880,1893-1902,2613-2619

- **Form and proof (D7):** (P and O) or (B and O) is (P or B) and O. The owner taken from a `UserDefinedType` has no type arguments, so the next test answers Identity whatever it is. No expression has the type of the carrier: it is built in one place and never handed out.
- **Kept:** the assertion in the call checker and the emitter's guard.
- **Census:** `DispatchSiteInventoryTests`, `ConstructorReferenceFamilyOf` 2 to 1, (a).

### G5.13 — The type symbol an alias names, once
Trial `5a7e2dd3c` · **Net:** 11 · **Sites:** `Access.Calls.Overloads.cs`:1585-1598; `Access.Calls.cs`:2666,2668-2682

- **Form:** `ResolveAliasTargetSymbol` for `lib.A` and for `A`.
- **Trap:** the bare callee differs: it asks for the resolved name. Its summary says so.
- **Stack (D10):** one frame around the alias's resolution, not repeated by a chain of aliases; 2,883 aliases at base and tip.

## G6 — calls of .NET methods

### G6.1 — Dead code of the CLR call report
Trial `5e9b5a7a6` · **Net:** 25 · **Sites:** `Access.Calls.Clr.cs`:1056-1058,1063-1064,1075-1078,1082-1083,1089-1090,1097,1105,1118,1138; `Access.Calls.cs`:7538-7542,7546-7556

- **Dead (D7):** `suppressRefusals` and `skipOrdinals` of `ReportClrCallDecision`: none of its five calls passes one. `ClrConstructorArityFits` has no caller.
- **Kept apart:** `DescribeClrConstructorArities` and `DescribeClrArities` read a `params` mark differently: Q1, ruled no.

### G6.2 — A failing CLR candidate has one refusal
Trial `30e128678` · **Net:** 83 · **Sites:** `Access.Calls.Clr.cs`:474-480,482-485,489-501,504,509,511-512,654-656,658-659,661-662,665,670-671,673-677,703,708,718,720,729-745,747,753,769,773,913-916,919,922-923,925-929,932-935,937-965,981,986,1100,1103-1104,1106-1110,1112,1114-1116,1119,1121-1135,1155; +2 of this lane

- **Form:** `FirstClrRefusal` returns the first refused argument with its candidate and how many it accepted before; a no-match keeps the furthest. A list, a reach dictionary, a count, a best candidate and a second computation go.
- **Dead (D7):** in the commit body, one proof per test. The throw for an unexplained no-match (#1843) goes too: every way out now goes through a reporter. Told to the owner in the plan.
- **Trap:** a binding holds the written arguments in written order, so an equal reach is the same argument. The arm that uses the store seam relies on `ClassifyStore` refusing what the verdict refused, as at the base.

### G6.3 — The CLR extension probe answers yes or no
Trial `05b145742` · **Net:** 30 · **Sites:** `Access.Calls.Clr.cs`:1218-1232,1240,1245-1247,1253,1273,1313,1316,1328,1332-1334,1340-1343,1347-1356,1358-1359,1370,1382,1385-1391; `Access.Calls.cs`:7320-7321,7323-7329

- **Form:** `ProbeClrExtensionCall` returns a bool; SPY0601 is written in `ReportClrCallDecision` only.
- **Dead (D7):** the spread test, the null test and the arity message.
- **Trap:** only an open ambiguity still leaves early.

### G6.4 — A CLR verdict is accepted or refused
Trial `1209b6aeb` · **Net:** 14 · **Sites:** `Access.Calls.Clr.cs`:184-192,194-199,230,273-274,297,1455-1457,1459,1474-1475

- **Form:** `ClrArgumentVerdict(bool Accepted, string ExpectedDisplay)`; the enum `ClrAcceptance` goes.

### G6.5 — A CLR call has its call and argument nodes
Trial `06c2b93da` · **Net:** 29 · **Sites:** `Access.Calls.Clr.cs`:218-222,305-307,350,356-357,366,787,789-811,860,905-906,908,982-983,985,1066; `Access.Calls.cs`:7454-7456,7458; +4 of this lane

- **Form:** `Call`, `NodeAt` and `ClrBoundArgument.Node` are not nullable; the fallbacks to the call's line and to line 0 go. `ClrCallCannotAdjudicate` asks one question.
- **Dead (D7):** `ClrCallArguments` is built in one place, from a call, and its callers leave first on a spread or on unequal counts. A bare `None` is typed Void, which is not unadjudicable.
- **Trap:** the span keeps its fallback: `Node.Span` is nullable.
- **Allocation (D8):** none, measured by the verification of the implementation; 56 bytes fewer per `ClrCallCannotAdjudicate` call with a keyword. The commit body names an enumerator, which the runtime does not allocate.

### G6.6 — Bound candidates of a call pair by position
Trial `29e6faf35` · **Net:** 7 · **Sites:** `Access.Calls.Clr.cs`:536,601,605,607-612,614,763,993,995,1000-1004,1008-1010,1017,1143

- **Form:** entry i of one bound candidate and entry i of another are the same argument; two look-ups by keyword or ordinal and three unread parameters go.

### G6.7 — One name for a slot, one mapped formal
Trial `d507bf205` · **Net:** 22 · **Sites:** `Access.Calls.Clr.cs`:857-859,863-866,872-876,879,882-884,886,888-890,894-896,898,900,904,972-977,980,1477-1479; `Access.Calls.cs`:7483-7485,7487,7490-7492; +1 of this lane

- **Form:** `DescribeClrSlot` for "Argument 'k'" and "Argument n"; `CheckClrBindingArguments` maps its formal once; two joins lose their arm for one name.
- **Trap:** the materialization of a sequence stays before the acceptance question and is recorded for a refused argument too.
- **Allocation (D8):** an iterator on a refusal that names one type.

## G7 — lambdas

### G7.1 — One argument list for deferred lambdas
Trial `b0c874bfa` · **Net:** 78 · **Sites:** `Access.Lambdas.cs`:242-246,252-272,275-276,280-281,283,287,293-295,297,302-303,306,308,310,313-318,320,322-323,330-351,382-395,397,399-400,403-404,406,408-409,412-414,466-470,472-501,554-555,557-559

- **Form:** one list of (node, slot, formal) in source order; four pairs of loops become four loops. The slot is an `ArgumentRef`, so a repeated keyword is one slot.
- **Trap:** positional before keyword in both phases; deferred after all others; the last of two parameters with one name; the enclosing expectation where no expected type is supplied; the insertion order of `kwargTypes`.
- **Dead (D7):** a deferred slot has a function type as its formal, and a substitution gives one back; each position is written in one of the two phases.
- **Allocation (D8):** 120 to 157 bytes per call with one generic signature in view.
- **Census:** `StoreSeamConformanceTests` 57 to 55, (a), history (f).

### G7.2 — One slot for a lambda body
Trial `dc69cc699` · **Net:** 19 · **Sites:** `Access.Lambdas.cs`:122-124,126-127,129-130,132,134,137-164,183-187; `TypeChecker.StoreConversion.cs`:481-483

- **Form:** the slot is chosen first, the written return type or the target's, and the body is checked against it once. `_inLambdaBody` is a `ScopedValue`.
- **Trap:** the annotation is resolved inside the lambda's scope, after the parameter defaults; a written type stays the return type when the body failed, a target's does not; an open or None target gives no slot; the recovery arm stays apart.
- **Speculative check:** the quiet probe before the report goes. Both classified with the same arguments, applied the same verdict on acceptance, and only the second reported. So nothing is rolled back that was not before.
- **Census:** `StoreSeamConformanceTests` 55 to 54, (a), history (f). The summary of `CheckStoreQuietly` in `TypeChecker.StoreConversion.cs` named the lambda body as a caller: corrected.

### G7.3a — A lambda body dispatches like its parts
Trial `90aca3cfb` · **Net:** 14 · **Sites:** `Access.Lambdas.cs`:651-668,773-774

- **Form:** `TryInferLambdaParamTypesFromBody` keeps the call arm and hands the rest to `InferParamTypesFromSubExpression`.
- **Trap:** the call arm must not move into the shared method: a call under `and` or `or` types no parameter.
- **Census:** its row in `DispatchSiteInventoryTests`, (c).

### G7.3b — One arm for a placeholder operand
Trial `772840bba` · **Net:** 16 · **Sites:** `Access.Lambdas.cs`:745-769

- **Form:** the placeholder and the other operand are named once in `InferParamTypesFromBinaryOp`.
- **Trap:** with two placeholders, or none, it returns before any look-up: the look-up reads the scope around the lambda.

### G7.4 — Read a method's parameters where needed
Trial `60b134211` · **Net:** 24 · **Sites:** `Access.Lambdas.cs`:686-688,690,693-699,852-869

- **Form:** `TryResolveMember`, with one caller, becomes a pattern there: the class's own methods, the first of the name, without bases.
- **Trap:** the name is copied inside the block, so the closure is made only where a user type was found (D8).

### G7.5 — Drop tests that cannot fail
Trial `49524b7ef` · **Net:** 11 · **Sites:** `Access.Calls.Overloads.cs`:22-27; `Access.Calls.cs`:317,363,1953,2011-2018,2366; `Access.cs`:92,158

- **Dead (D7):** `FunctionSymbol.ReturnType` is never null; `_semanticInfo` is read-only and not nullable; `TryRefuseQualifiedBuiltinCase` did not read its second parameter; nothing produces `OverloadFailureKind.Variadic`.
- **Trap:** the test of two arguments stays; without it `min` of one list records type arguments (G7.5-m2, C# and facts only).
- **Census:** the line key, (b).

## W9 — the remaining reports

### W9 — Report at a node through the short `AddError`
Trial `d46ef610f` · **Net:** 120 · **Sites:** `Access.Calls.Clr.cs`:1084-1085,1144-1145,1311-1312,1380-1381,1468-1470,1483-1485; `Access.Calls.Construction.cs`:234-235,253-254,292,309-310,393-395,461-462,471-472,533-535; `Access.Calls.Overloads.cs`:1101-1103,1792-1794,2744-2746,2793-2795,3094-3096; `Access.Calls.cs`:124-125,820-822,1100-1102,1141-1142,1150-1151,1252-1253,1944-1946,2050-2051,2065-2066,2280-2281,2288-2289,2955-2957,3168-3169,3456-3458,3586-3588,4429-4431,4492-4494,4513-4515,4565-4567,4581-4583,6035-6037,6058-6060,6098-6100,6105-6107,6114-6116,6121-6123,6169-6171,6477-6478,6484-6485,6711-6712,6789-6790,6798-6799,6868-6869,6907-6909,6943-6945,6955-6957,7050-7052,7067-7069; `Access.cs`:114-116,274-275,343-344,785-786,978-980,1373-1376,1475-1477,1701-1703,2501-2503,2628-2630,2649-2651,2753-2755,2873-2876,2884-2887,2895-2898,3031-3033

- **Form:** 73 calls of the access files pass the node.
- **Differs:** not converted: a line and a span of two nodes (a call with the span of its callee, a keyword with the span of its value as fallback, the mismatch of `Some`, `Ok` or `Err`), a nullable or indexed receiver, and `KeywordArgument`.
- **Trap:** four calls gave the code by position; it is named there now (D5).
- **Census:** the line key, (b).

## W10 — comments in tests

### W10 — Comments that name removed code
Trial `2b7534880` · **Net:** 0 · **Sites:** none in the product; below `src/Sharpy.Compiler.Tests/`, @ 79f3e3d0e: `Semantic/ModuleMemberResolutionFactTests.cs`:244-247; `CompilerAnalyzeTests.cs`:609-618; `Integration/TestFixtures/decorators/deprecated_overload_imported_1438/main.spy`:3-4, `lib.spy`:2

- **Form:** the summary of `BuiltinsQualifiedCallee_RecordsTheRegistryType` tells of one arm (G1.6); the scope note of `Analyze_SameFileOverloads_ResolveAgainstThePathlessEntryFile` no longer argues from the same-file guard and the resolver that G3.1 removed; the fixture names the resolver that answers now, and two line numbers in it, false at the base already, are gone.
- **Rests on** the owner's ruling on Q4 (https://github.com/antonsynd/sharpy/pull/2977#issuecomment-8101248066), not on D3. Comments only: no code, no expected value, no line of the fixture moves or changes its length.
- **Trap:** the fixture is an input of the recorder, and a comment in it too: its edit must keep each line's length, or the record differs (measured with an earlier form of this commit, 87ebadeea: ci-9, run 51996625975, 8 inputs. In five of them every offset after the comments moved. The other three are of the leg `variants` (097/09778-0, 099/09902-0, 100/10085-0, job 160770934151), where another variant was drawn, because the draw goes by place: the first one's text names another file and line, and in all three the unit's own file path and module path differ, which they do in none of the five). With equal lengths three inputs still differ from the plain base (ci-10, run 52002353843): `warm` and `edited` hold the hash of the file in the cache, `lsp` the text itself in the answer to a formatting request. So the base must hold the same comments: with them 0/0/0 (ci-11, run 52002357061).
- **Census:** none.

## Dropped after a trial or a verdict

Ids are those of the proposals, A1 to A13. Q1 to Q3 are the plan's owner decisions, all three ruled no.

| Id | What | Why not |
|---|---|---|
| A1.11 | one PascalCase rule for the exports of a .NET module | net 11 only with the third copy in `GenericReferenceResolver.cs:319-325`, 3 without: Q2 |
| A2.1, two more sites | `ReportAbsentMember` in `GenericReferenceResolver.cs` | outside the six files: Q2 |
| A2.5 | one scan in the look-up of a generic instance method | 6 lines |
| A3.2, the full form | one builder of the synthetic module of a .NET namespace | 13 instead of 7, with `TypeChecker.Expressions.cs:1514-1532`: Q2 |
| A3.3, the second half | the same loop in `GenericReferenceResolver.cs:1273-1283` | net 10, outside: Q2 |
| A3.4 (b) | a shorter form of a test | 1 line, reads worse |
| A4.7, A5.11 | one dispatch for the builtins whose result type is read off the arguments | the flag hides a missing check, the class of #2812; about 4 lines without it |
| A4.10 | `LookupInstanceMethodOverloads` through `ResolveInstanceMemberOwnerSymbol` | 6 lines |
| A5.7 | a helper with four arguments for two calls | 7 lines, reads worse |
| A6.8 | one end of a resolved call: close the return type, then wrap it for `?.` | G2.8 does it; its form walked the type once more per call |
| G4.8 (A6.9) | one report of a keyword that binds no overload | built, 7 lines; a new closure on calls that are accepted |
| A7.4 | one refusal of a static format spec | net 9 with `TypeChecker.Expressions.Literals.cs:858-864`, 4 without: Q2 |
| A8.5, bind all first | one loop over the candidates | changes the order in which scopes open and can change the order of reports; it is mutant G5.4-m1, and the recorder sees it |
| A8.6 | a receiver's type arguments, read in one place | net 10, needs the twin at `TypeInferenceService.cs:884-899`: Q2 |
| A10.2, A13.5 | one phrase for the arity of a CLR method and a constructor | for an F# library with a `ParamArray` that is not last the text changes: Q1 |
| A12.2 | the overload walk through `EnumerateTypeAndHierarchy` | an iterator, one object for each method call that the checker resolves, and again when an argument is a lambda: 88 bytes in Debug, measured on the base's assembly, about 72 in Release, worked out from its fields. One verdict refuted it, the other left 2 of its 9 lines: Q3 (https://github.com/antonsynd/sharpy/pull/2977#issuecomment-8101557760) |

## Looked alike, and are not the same rule

Do not propose these again without new evidence. Each is a reviewer's reading at 79f3e3d0e.

- **Member access and index access.** The narrowing prologue of `CheckMemberAccess` records the narrowed type; that of `CheckIndexAccess` checks the object and the index again first.
- **Refusals of a method group.** `RefuseClrMethodGroup` and `RefuseSharpyReceiverMethodGroup` differ in text on purpose, and their counts are pinned.
- **Name surfaces for "did you mean".** `SharpyMemberNameSurface`, `TypeQualifierMemberNames` and `FindMemberSuggestion` hold own members, own members and nested types, the whole hierarchy.
- **Walks over a type.** `MentionsTypeParameter`, `ReferencesTypeParameterNamed`, `ContainsTypeParameter`, `ContainsTypeParameterType`, `ContainsUnboundTypeParameter`, `MentionsNoneType`, `CollectTypeParameterNames`: each lacks arms the others have. One walk for the three that agree costs as many lines or a closure per call.
- **Type parameter to argument maps.** Unequal counts mean refuse, truncate or leave open, by site.
- **Betterness.** `IsMoreSpecificDeclaredType` has a tuple arm, `IsMoreSpecificType` has none: with one, `tuple[int, int]` would beat `tuple[T, int]` where the base reports SPY0353. The ladder of `IsMoreSpecificOverload` is ordered; as one predicate asked twice, a later rung for A would outrank an earlier one for B.
- **What can hold a callable.** `CanHoldACallable` and `IsDelegateShapedOrOpenSlot` differ for a type parameter, Unknown, a nullable wrapper and `System.Type`.
- **Arity.** `ArityChosenCandidate` answers null for a spread, `ArityApplicableCount` the number of candidates. `ValidateSoleArityMatchingOverload` counts after a tuple spread, the other at the call site. `ReceiverOffsetOf` has an arm by shape, `LeadingSelfCount` has none.
- **`super().__init__` and `self.__init__`.** They record, order their reports and validate keywords differently.
- **Parentheses.** `CallHasLambdaArgument` strips one pair, `UnwrapParenthesized` all: `key=((lambda ...))` tells them apart.
- **.NET names.** `ClrInstanceMethodNameExists` and `BuildClrInstanceCallSurface` are opposite on special names, inherited interfaces, properties and a failed reflection. `DescribeClrArities` and `DescribeClrConstructorArities` read `params` differently: Q1.
- **Keyword look-ups.** One over symbols, one over names, one over an index; the order "written, then camel case" is all they share.
- **"Report, mark recovery, return Unknown".** Most sites that report and return Unknown do not mark. A shared tail would add facts.
- **Dotted names.** `TryFlattenDottedName`, `DescribeTypeOperand`, `DescribeMemberPath`, `DescribeReference`, `CalleeDisplayName`: the fallbacks are visible in messages.
- **Copies of a captured value** (`Access.Calls.cs:2142`, `:5916`, `:6573`). They look idle. They keep the closure in the inner block; without them every member call allocates one.
- **The arm of `DecideClrCall` for one candidate.** The filter below gives the same answer, with a list and closures per ordinary call.
- **The two `None` refusals of a CLR call.** Another subject, another default name, and a test pins four literals.
- **`ReportUnknownClrKeyword`'s suggestion.** Its pool is always empty, so it never appears. A missing wire, not dead code; it is a defect and stays.

## Stale comments that stay

False or on the wrong member at 79f3e3d0e and still there in the lane. Changing them is no candidate.

- `Access.cs:2531-2547`, `Access.Calls.Overloads.cs:1077-1083`, `:1667-1683`, `:2549-2550`, `:3055-3066`, `Access.Calls.Construction.cs:415-431`, `Access.Calls.cs:3194-3203`, `:3993-4006`, `:4453-4461`: a summary that belongs to the next or to a moved method.
- The summary of `CheckFunctoolsPartialCall` says that the fixed arguments are checked against the target's parameters; only the expressions are checked (a filed defect).
- `TypeChecker.Expressions.cs:954-961`, a summary above the wrong method; the summary of `CheckNoneLiteral` (`:623`) tells of an expected type that the method does not read; `TypeChecker.Expressions.Operators.cs:3319`, "this helper has no caller yet".
- Tests: W10 corrects the places named in Q4. Left for slice 3: `Integration/TestFixtures/builtins/non_constructible_reference.spy:82-85` names `IsConstructorReferenceCallArgument` as the gate that repeats the other exclusions; since G5.7 the refusals ask `IsConstructorReferenceValueOrArgument`. The fixture is an input of the recorder, so it is not edited here. `Semantic/StoreSeamConformanceTests.cs:79` names a method `TrySameArgumentOverloadRefusal` that does not exist, at the base too.

## Seen for the other slices

Not candidates yet: no skeptic has read them for that purpose. "Checked" means that the cited lines were read at 79f3e3d0e for this file; the rest is a reviewer's reading.

**Copies of a rule of this slice, left for slices 3 and 4** (Q2, https://github.com/antonsynd/sharpy/pull/2977#issuecomment-8101248066). Checked at 79f3e3d0e; the numbers are what each would add to the net of its candidate.

- `GenericReferenceResolver.cs:319-325`, the PascalCase rule for the exports of a .NET module (A1.11, net 11 with it, 3 without); `:1273-1283`, the membership loop (A3.3, 10); `:470-481` and `:1064-1077`, two absent-member reports (A2.1, not counted).
- `TypeInferenceService.cs:884-899`, a receiver's type arguments (A8.6, 10).
- `TypeChecker.Expressions.Literals.cs:858-864`, the refusal of a static format spec (A7.4, net 9 with it, 4 without).
- `TypeChecker.Expressions.cs:1514-1532`, the synthetic module of a .NET namespace (A3.2, 6).

**Left by this slice in its own six files.** Found by `/simplify` on the landed tree (four readers, by reading only, lines @ 8da15b3c0). None is a defect. Not applied: each would be a new candidate without skeptics, mutants and coverage (D2), and the tip would no longer be the tree that was measured. About 35 lines.

- `Access.Calls.cs:6560-6567`, a copy of `UnwrapOneNullableLayer` (G2.12), 3 lines; three readers named it.
- `Access.Lambdas.cs:544-571`, the leading `self` by hand (G1.4), 2 to 6 lines. Keep the `LookupBySpelling(funcId)` call: the N6 census names it.
- `Access.cs:1822-1826`, a copy of `ReferenceSignatureOf`; keep the return type first (the trap of G1.4).
- `Access.Calls.cs:2134-2170`, `position` and `derived` of `TryReportSameArgumentRefusal` can be derived, 9 lines. Trap: for a repeated keyword the dictionary keeps the last type that is not null, `kwarg` is the first match.
- `Access.Calls.cs:2636-2684`, `:2781-2784`: `FinalizeCallReturnType` could move into `CloseGenericCall`, 6 lines.
- `Access.Calls.Construction.cs:97` and `Access.Calls.cs:2611`: the spread refusal of an initializer set is asked in two arms on each route; once before the branch does.
- `Access.Calls.Clr.cs:850-854`, `:915`, `Access.Calls.Construction.cs:446`: locals left over from removed tests, 5 lines. `Access.Calls.cs:3280`, `:3300`: the variadic question asked twice, 1 line.
- `Access.Calls.Overloads.cs:2722`, the flag `openMatchesAny` of `SignatureSatisfiesTarget`, passed by one caller of four; `Access.Calls.cs:1427`, the flag `leaveConversionsToOverloads`, two questions in one method.
- `Access.Calls.cs:3485`, `:3503`, two reports of SPY0234 with one text; `Access.Calls.Construction.cs:123`, `Access.Calls.cs:1111`, `:5887`, three copies of `InitializerOverloadsOf`; `Access.cs:1034-1038` against `InstantiatedInterfaceType` (`TypeChecker.Definitions.cs:1462`).
- Outside the six files: `TypeChecker.Expressions.cs:468` and `TypeChecker.Expressions.Operators.cs:2464-2469`, copies of `UnwrapOneNullableLayer`; `TypeChecker.Expressions.Literals.cs:993-997`, a copy of `ReportStrictOptional`.

**The other `TypeChecker*.cs` files**

- Reading: the overload of W0 serves more calls whose line, column and span come from one node: about 36 to 39 in `TypeChecker.Statements*.cs`, 31 to 35 in `TypeChecker.Expressions.Operators.cs`, 24 to 27 in `TypeChecker.Definitions*.cs`, 25 in the patterns, 19 each in `TypeChecker.Expressions.cs` and `TypeChecker.Utilities.cs`, 12 in the literals.
- Checked: `TypeChecker.Expressions.Operators.cs:1037-1051` picks the parameter of a piped argument as G4.3's loops did, with the same last arm. `:1003-1034` and `:1100-1103` are the pipe's own count and keyword reports, with other sentences.
- Checked: `TypeChecker.Expressions.cs:169-201`, three predicates `IsCurrent...` of one shape, and a fourth in `Access.Calls.Overloads.cs:1938`.
- Checked: `TypeChecker.GenericHost.cs:91-107` is the static twin of `SubstituteTypeParameters` (`TypeChecker.Utilities.cs:2263`); the two differ for a definition without parameters and in the named user types.
- Checked: `IsTruthTestable` (`TypeChecker.Utilities.cs:270`), `GetTypeAncestorChain` (`:2877`) and `SetErrorRecoveryType` (`:2922`) have no caller in the compiler.
- Checked: `TypeChecker.TypeDenotingReceiver.cs:143` and `:159` store the type of a member access that `CheckExpression` stores again, as in G1.12.
- Checked: "a type's own parameters as arguments" is spelled at `TypeChecker.Definitions.cs:1352`, `:1378`, `:1489` and `InterfaceInstantiationGate.cs:99`, and twice in the access files.
- Checked: `TypeChecker.Definitions.cs:315` and `:382` save and restore `_currentFunctionIsAsync` by hand, where `ScopedValue` exists. Reading: three more pairs in the same file.
- Reading: `TypeChecker.Utilities.cs:924` (`ContainsTypeParameter`) lacks the arms for a result, a union and a task that `:2306` has. That is a question of behaviour.
- Reading: `ResolveAliasTarget` and a switch over the result, `TypeChecker.Expressions.cs:967` and `:994`: they ask the registry for different names.
- Open from slice 1: `CollectAllInterfaces` (`TypeChecker.Utilities.cs:2862-2869`), the two `IsComparisonOperator` (`TypeChecker.Expressions.Operators.cs:1808`, `TypeInferenceService.cs:705`), the parts of a store target (`TypeChecker.N6Declarations.cs:780-849`, `FunctionBlockBindings.cs:151-174`), the operator symbols (`Pretty/UnparseVisitor.cs:818`, `TypeChecker.Expressions.Operators.cs:3214`), "implement it with the same spelling" written five times.

**The rest of `Semantic/`**

- Checked: `GenericReferenceResolver.cs:192`, `:216`, `:286`, `:349`, `:429` store the type of an index access before a return, the question of G1.12; `:319-325` is the third copy of the PascalCase rule.
- Reading: the "Did you mean" tail at `GenericReferenceResolver.cs:472`, `:1066`, `TypeResolver.cs:535`, `:1043`, `TypeChecker.Expressions.cs:780`, `ImportResolver.ModuleLoading.cs:542`.
- Reading: a map from type parameters to arguments at `TypeResolver.cs:1220`, `:1291`, `TypeChecker.Definitions.cs:1391`, `GenericInstantiationWalker.cs:443-456`, `TypeInferenceService.cs:884-898`, `Validation/StructRulesValidator.cs:122`; unequal counts mean different things.
- Checked: `TypeSubstitution.cs:64-70` builds a function type without `SkipArgumentValidation`. Reading: its walker twin keeps it.
- Checked: `TypeInferenceService.cs:645` walks the base types without the `SemanticBinding` that the type checker passes. Not run.
- Checked: `SemanticInfo.cs:1885`, an arm for `ConstructorReferenceType` in the walk over recorded types; no expression has that type (G5.12).
- Suspected from the source only: `_bclGenericMethodMemo` is keyed on symbol and name, while its value also depends on the constructed receiver.

**For every later slice**

- The mutants came before the plan here, and most of the 95 programs `r268` to `r362` exist because of them. A slice that writes its candidates first and the mutants after should expect the first round to miss many.
- A plant is not a proof if another assertion of the same test fails first (the count of `EnterStore` sites, G4).
- `emit csharp f.spy` writes beside the source and prints a path; compare with `-o`, or nothing is compared.
- Nested walrus arguments, `f((x1 := f((x0 := 1))))`: compile time about doubles per level, 2.2 s at depth 14 and 4.0 s at depth 20, at the base too. Not filed.

## Defects found

All are at the base, none is fixed here. Eight new classes were filed, #2969 to #2976, and cells were posted to open trackers: #1881, #1925, #1931, #1941, #1999, #2021, #2051, #2075, #2114, #2146, #2147, #2175, #2182, #2196, #2202, #2212, #2277, #2317, #2365, #2394, #2397, #2427, #2526, #2675, #2676, #2787, #2800, #2801, #2943, #2944, #2945, #2957, #2959.
