# Coverage, gate, mutants, depth and allocation for plan-961087

NOT a plan. For every trial commit of `docs/process/plans/plan-961087.md`: what the inputs run of the statements it replaces, what its gate said, which mutants the recorder sees, and what the change costs in stack and memory. The work list is `docs/process/plans/notes-plan-961087-candidates.md`. The tables are written by script from the records; the accounts and the prose by hand.

**Closed.** Every run named here is finished and read. Ci-5 recorded the base under line coverage with the final recorder, ci-6 the recorder against itself and each commit against the base, ci-7 and ci-8 the mutants, ci-9 to ci-11 the commit W10; all on throwaway branches `claude/sxa-ci-5` to `-11`.

## How it was measured

- **Coverage.** One full record of the base 79f3e3d0e under line coverage with the recorder at c9be478a9: 41,418 inputs, 15,552 units, `problems=0` (run 51948662254, `claude/sxa-ci-5`). A *statement* is a range of the coverage tool that touches a base line which the commit deletes or changes. *New* counts replaced lines that an earlier commit of the lane wrote: they have no base line, and the row of that commit accounts for them.
- **Gate.** One job per commit compares a full record with that of the base, `differing/missing/problems`. All 71 commits up to W9, and the recorder against itself, read `inputs=41418 units=15552 differing=0 missing=0 problems=0` (run 51948672994, `claude/sxa-ci-6`). W10 reads the same against `claude/sxa-q4-base` (ba1375b55), the recorder with the two fixture files of W10 (run 52002357061, `claude/sxa-ci-11`); against the plain base `differing=3`, all three on its own fixture: the hash of the file in the cache (`warm`, `edited`) and the text in the server's formatting answer (`lsp`) (run 52002353843, `claude/sxa-ci-10`).
- **Scans.** The source-scanning classes and the unit tests of `Lowering/` and `Semantic/Validation/`, in the same job: tests passed, 1,717 of 1,717 for each of the 72 jobs of ci-6, and for W10 (ci-10). The filter leaves out `ScopeMeaningDifferentialTests` and `InitializerDependencyDifferentialTests`; the whole-solution runs below hold them.
- **Mutants.** Locally each patch was built on its commit and the leg `wrong` (325 inputs) compared with the base. On CI each is its own commit on a commit of `claude/sxa-lane2`; it records five legs (`wrong`, `probes`, `a`, `c`, `d`: 4,885 inputs) and, if they are equal, all legs (run 51948720555, `claude/sxa-ci-7`). Three ran a second time (run 51959968704, `claude/sxa-ci-8`).
- **Shas.** `claude/sxa-lane2` has the trees of `claude/sxa-lane` (25cb8daf3) and five corrected commit bodies. What ran on the older branch is said so; every sha in a table is of `claude/sxa-lane2`, but W10, which is one commit on top of it (`claude/sxa-q4b`).

## Per commit

Net: product lines removed less lines added. Statements: covered / partly covered / unreached. A brace on a line of its own is a range too: it counts here, and the table of single statements below leaves it out, so its totals are smaller.

| Id | Commit | Net | Base lines | Statements | New | Gate | Scans |
|---|---|---|---|---|---|---|---|
| W0 | `ada533ded` | -4 | 0 | 0 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G1.1 | `b331db38e` | 37 | 46 | 14 / 0 / 9 | 0 | 0/0/0 | 1717 |
| G1.2 | `1d6e31846` | 27 | 38 | 14 / 1 / 0 | 0 | 0/0/0 | 1717 |
| G1.3 | `8ef4b9d7c` | 37 | 61 | 32 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G1.4 | `2228e2a04` | 26 | 59 | 25 / 2 / 0 | 0 | 0/0/0 | 1717 |
| G1.5 | `ef44ed78c` | 9 | 28 | 13 / 0 / 0 | 4 | 0/0/0 | 1717 |
| G1.6 | `4b5744d19` | 20 | 31 | 11 / 1 / 0 | 0 | 0/0/0 | 1717 |
| G1.7 | `b8d968a08` | 14 | 16 | 6 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G1.8 | `fee205f8d` | 12 | 34 | 15 / 0 / 3 | 0 | 0/0/0 | 1717 |
| G1.9 | `bb55117f5` | 11 | 24 | 13 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G1.10 | `56a42e05f` | 14 | 18 | 12 / 0 / 2 | 0 | 0/0/0 | 1717 |
| G1.11 | `06dcdc628` | 8 | 11 | 13 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G1.12 | `0234dd3b9` | 13 | 18 | 17 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G2.1 | `7722a5792` | 79 | 145 | 84 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G2.2 | `2bdf3c008` | 7 | 21 | 14 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G2.3 | `86c461146` | 13 | 18 | 15 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G2.4 | `37041c782` | 23 | 26 | 5 / 0 / 8 | 0 | 0/0/0 | 1717 |
| G2.5 | `29110cd32` | 20 | 21 | 18 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G2.6 | `3d7772309` | 15 | 42 | 20 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G2.7 | `8078dc883` | 39 | 59 | 14 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G2.8 | `d10579957` | 19 | 53 | 38 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G2.9 | `dbaa27464` | 9 | 20 | 16 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G2.10 | `371850f65` | 7 | 9 | 1 / 2 / 1 | 0 | 0/0/0 | 1717 |
| G2.11 | `f4f3b6c6e` | 8 | 23 | 4 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G2.12 | `084a8f565` | 13 | 21 | 10 / 0 / 1 | 0 | 0/0/0 | 1717 |
| G3.1 | `2e6837c4d` | 50 | 54 | 21 / 1 / 0 | 0 | 0/0/0 | 1717 |
| G3.2 | `e920b1ddf` | 25 | 34 | 26 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G3.3 | `c58bd6317` | 20 | 49 | 29 / 0 / 0 | 4 | 0/0/0 | 1717 |
| G3.4 | `c00d3b4aa` | 27 | 41 | 22 / 2 / 1 | 0 | 0/0/0 | 1717 |
| G3.5 | `c5a7df899` | 30 | 50 | 23 / 0 / 9 | 0 | 0/0/0 | 1717 |
| G3.6 | `3adac240d` | 6 | 31 | 5 / 0 / 0 | 10 | 0/0/0 | 1717 |
| G3.7 | `43bc1a4ab` | 22 | 33 | 26 / 0 / 1 | 0 | 0/0/0 | 1717 |
| G3.8 | `127dc2e16` | 21 | 34 | 17 / 2 / 1 | 0 | 0/0/0 | 1717 |
| G3.9 | `5f392dc80` | 12 | 19 | 11 / 1 / 0 | 0 | 0/0/0 | 1717 |
| G3.10 | `109699a69` | 47 | 86 | 62 / 0 / 4 | 0 | 0/0/0 | 1717 |
| G4.1 | `fa30e7949` | 47 | 47 | 0 / 0 / 25 | 0 | 0/0/0 | 1717 |
| G4.2 | `f32ef9fdc` | 29 | 65 | 47 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G4.3 | `5878a65e0` | 26 | 32 | 18 / 0 / 4 | 0 | 0/0/0 | 1717 |
| G4.4 | `d20d6e935` | 18 | 33 | 20 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G4.5 | `0caefb420` | 16 | 34 | 6 / 7 / 1 | 0 | 0/0/0 | 1717 |
| G4.6 | `046c49679` | 14 | 17 | 4 / 0 / 1 | 1 | 0/0/0 | 1717 |
| G4.7 | `e1b1a114c` | 8 | 14 | 12 / 0 / 1 | 0 | 0/0/0 | 1717 |
| G4.9 | `456f900cd` | 62 | 93 | 71 / 1 / 1 | 0 | 0/0/0 | 1717 |
| G4.10 | `3fb0b6259` | 10 | 12 | 10 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G5.1 | `378de3701` | 18 | 58 | 15 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G5.2 | `f7911bcce` | 13 | 16 | 8 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G5.3 | `9d9b0eabb` | 13 | 28 | 9 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G5.4 | `ee37e7fde` | 13 | 21 | 16 / 1 / 0 | 0 | 0/0/0 | 1717 |
| G5.5 | `747e81ee0` | 9 | 14 | 4 / 3 / 1 | 0 | 0/0/0 | 1717 |
| G5.6 | `aad8c411f` | 24 | 34 | 23 / 0 / 1 | 0 | 0/0/0 | 1717 |
| G5.7 | `c111ce9ab` | 9 | 27 | 8 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G5.8 | `08d15cfea` | 6 | 22 | 10 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G5.9 | `18232d96f` | 11 | 20 | 14 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G5.10 | `8a1435a7c` | 10 | 12 | 7 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G5.11 | `b2875f8bc` | 15 | 22 | 11 / 1 / 2 | 1 | 0/0/0 | 1717 |
| G5.12 | `85f101468` | 17 | 28 | 6 / 3 / 2 | 0 | 0/0/0 | 1717 |
| G5.13 | `5a7e2dd3c` | 11 | 30 | 23 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G6.1 | `5e9b5a7a6` | 25 | 33 | 7 / 1 / 12 | 0 | 0/0/0 | 1717 |
| G6.2 | `30e128678` | 83 | 144 | 86 / 5 / 9 | 2 | 0/0/0 | 1717 |
| G6.3 | `05b145742` | 30 | 61 | 23 / 3 / 1 | 0 | 0/0/0 | 1717 |
| G6.4 | `1209b6aeb` | 14 | 25 | 7 / 1 / 0 | 0 | 0/0/0 | 1717 |
| G6.5 | `06c2b93da` | 29 | 48 | 27 / 4 / 0 | 4 | 0/0/0 | 1717 |
| G6.6 | `29e6faf35` | 7 | 23 | 23 / 0 / 2 | 0 | 0/0/0 | 1717 |
| G6.7 | `d507bf205` | 22 | 43 | 19 / 2 / 0 | 1 | 0/0/0 | 1717 |
| G7.1 | `b0c874bfa` | 78 | 137 | 138 / 3 / 1 | 0 | 0/0/0 | 1717 |
| G7.2 | `dc69cc699` | 19 | 45 | 25 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G7.3a | `90aca3cfb` | 14 | 20 | 10 / 0 / 1 | 0 | 0/0/0 | 1717 |
| G7.3b | `772840bba` | 16 | 25 | 21 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G7.4 | `60b134211` | 24 | 29 | 20 / 0 / 0 | 0 | 0/0/0 | 1717 |
| G7.5 | `49524b7ef` | 11 | 20 | 10 / 1 / 0 | 0 | 0/0/0 | 1717 |
| W9 | `d46ef610f` | 120 | 194 | 72 / 1 / 0 | 0 | 0/0/0 | 1717 |
| W10 | `2b7534880` | 0 | 0 | 0 / 0 / 0 | 0 | 0/0/0, base with its fixture text | 1717 |
| all | | 1627 | 2799 | 1496 / 49 / 105 | 27 | | |

## Whole trees

| Tree | What | Result |
|---|---|---|
| `claude/sxa-lane` 25cb8daf3, the tree of `claude/sxa-lane2` d46ef610f | whole solution | 89,730 passed, 0 failed, 10 skipped (run 51931399450); Python tests green (run 51931401490) |
| `claude/sxa-recorder` c9be478a9 | A/A of the base, all 41,418 inputs | 0/0/0 (run 51948672994) |
| `claude/sxa-join` 0e6c903b7, the recorder and the lane joined | whole solution | 89,730 passed, 0 failed, 10 skipped (run 51959995779) |
| `claude/sxa-q4b` 2b7534880 | the tests W10 edits: the fixture `decorators/deprecated_overload_imported_1438`, `CompilerAnalyzeTests`, `ModuleMemberResolutionFactTests` | 28 passed, 0 failed (local). The tree differs from d46ef610f in comments of tests only |
| `claude/sxa-join2` bc9a2edf6, the recorder and the lane with W10 joined | whole solution | 89,730 passed, 0 failed, 10 skipped (run 52003414031); Python tests green (run 52003416854) |

Local comparisons of the lane with the base, claims of the reviewers' log, not repeated here: 213 fixtures and 252 probe files through the CLI, 0 differ; 4,074 programs in one process, 2 differ, and both alternate between the same two outputs at the base too.

Random programs, measured by the first pass @ ac0190a34, base against d46ef610f: 420 files with 42,000 random calls through `emit diagnostics`: the same diagnostics; three files end on both sides in the same internal error, a known defect. The 4,492 functions without an error again through `emit csharp`: the same C# for 239 files with 2,336 of them, the same refusal for the others. Hover at 130 positions: the same text.

Programs written against the accounts below and against the ten commits with the riskiest orders, by the second pass @ 797a2d749, base against 2b7534880: 24 programs and 17 cut down until the base accepts them or nearly so, through `emit diagnostics`, `emit csharp` and `run`: the same output, but for the random names of temporary files. Hover at 65 positions: the same text.

## Partial and unreached statements

46 partly covered and 80 unreached statements, over all commits. Neighbours with one account share a row. **DEAD** by proof is a reading of the code, not a measurement. **NOT FOUND** is live code that no program of the recorder reaches. The first pass @ ac0190a34 read each account against the source at the base and refuted none. The second pass @ 797a2d749 put a mark at every unreached DEAD statement, and at the arms of ten partial ones, in a copy of the base and ran its 41 files against it, among them user classes under .NET classes, open and closed generics two levels deep, exceptions and a refused enum base for the two walks of the base classes in G1.1: no mark was hit, while three marks on live statements beside them were. So "dead" is a reading that programs written against it did not refute. The verification of the implementation refuted three accounts with warm builds: `Access.Calls.cs:3627` and `Access.cs:1077-1079` in this table, and the operand `ft.OptionalParameterCount > 0` at `Access.Calls.cs:3596`, which the body of G4.4 calls implied. All three are back (b551018dc). Files are relative to `src/Sharpy.Compiler/Semantic/TypeChecker.Expressions.`, lines @ 79f3e3d0e.

| Base statement | Text | Coverage | Commits | Account |
|---|---|---|---|---|
| `Access.Calls.Clr.cs:97` | `OptionalType optional => optional.UnderlyingType,` | unreached | G2.12 | NOT FOUND in the shipped libraries: no public constructor or method of the BCL, Sharpy.Core or Sharpy.Stdlib takes `Sharpy.Optional<T>` (scan by reflection), but for `Optional<T>.Equals`, whose receiver is unwrapped. A referenced assembly with such a method runs it (measured with `-r`); a probe cannot name a reference |
| `Access.Calls.Clr.cs:357` | `=> Call != null && ordinal < Call.Arguments.Length ? Call.Arguments[ordinal] : null;` | partial | G6.5 | DEAD half: the fallbacks for a missing node or call. `ClrCallArguments` is built only in `ClrCallArgumentsOf`, with the call, and its callers have made the counts equal |
| `Access.Calls.Clr.cs:611` | `return false;` | unreached | G6.6 | DEAD: both bindings are Bound, and BindClrCall binds every written ordinal and keyword or fails; so a counterpart exists |
| `Access.Calls.Clr.cs:772-773` | `return new ClrCallDecision(` | partial | G6.2 | NOT FOUND (rest): the `: applicable` arm needs a cycle in IsBetterClrBinding. Tried: a scan of all BCL groups with 3 or more overloads that differ in optional parameters (SymmetricAlgorithm.*Cfb, JsonSerializer.*Async, TarWriter, ActivitySource, VisualBasic FileGet); none gives a cycle |
| `Access.Calls.Clr.cs:796` | `if (args.NodeAt(ordinal) is { } node && UnwrapParenthesized(node) is NoneLiteral)` | partial | G6.5 | DEAD half: the fallbacks for a missing node or call. `ClrCallArguments` is built only in `ClrCallArgumentsOf`, with the call, and its callers have made the counts equal |
| `Access.Calls.Clr.cs:899-908` | `ReportValueTypeMismatch(` | partial | G6.5, G6.7 | DEAD half: the fallbacks for a missing node or call. `ClrCallArguments` is built only in `ClrCallArgumentsOf`, with the call, and its callers have made the counts equal |
| `Access.Calls.Clr.cs:922` | `if (decision.BoundCount == 0 \|\| decision.Refusals.Count != decision.BoundCount)` | partial | G6.2 | DEAD half: `BoundCount == 0`. A no-match has at least one bound candidate (`:695-711` answers zero) |
| `Access.Calls.Clr.cs:923` | `return false;` | unreached | G6.2 | DEAD: Refusals.Count is always BoundCount in a NoMatch with more than one tied candidate: ClrBindingIsApplicable stops at the first refusal and adds one (:740-744), and one bound candidate returned at :1106 |
| `Access.Calls.Clr.cs:926` | `if (decision.Refusals.Any(r => r.Ordinal != first.Ordinal \|\| r.Keyword != first.Keywo...` | partial | G6.2 | DEAD: true needs refusals of different arguments, and the tied candidates all stopped at the same index of the same argument order |
| `Access.Calls.Clr.cs:927` | `return false;` | unreached | G6.2 | DEAD: true needs refusals of different arguments, and the tied candidates all stopped at the same index of the same argument order |
| `Access.Calls.Clr.cs:929` | `return false;` | unreached | G6.2 | DEAD: an argument of type UnknownType is accepted at :235 and so never refused (a None literal has the type None, not UnknownType) |
| `Access.Calls.Clr.cs:954-958` | `CheckStoreAt(StorePosition.ArgumentKeyword, node, first.ArgumentType, expectedTypes[0],` | partial | G6.2 | DEAD half: the fallbacks for a missing node or call. `ClrCallArguments` is built only in `ClrCallArgumentsOf`, with the call, and its callers have made the counts equal |
| `Access.Calls.Clr.cs:962-963` | `CheckStore(StorePosition.ArgumentPositional, node, first.ArgumentType, expectedTypes[0],` | unreached | G6.2 | DEAD: a positional refusal whose formals all have a Sharpy spelling is reported by TryReportSameArgumentRefusal, called first at :1108, which returns true for it |
| `Access.Calls.Clr.cs:979-985` | `AddError(` | partial | G6.2, G6.5, G6.7 | DEAD half: the fallbacks for a missing node or call. `ClrCallArguments` is built only in `ClrCallArgumentsOf`, with the call, and its callers have made the counts equal |
| `Access.Calls.Clr.cs:1004` | `continue;` | unreached | G6.6 | DEAD: every binding of the pool holds every written argument (see 611) |
| `Access.Calls.Clr.cs:1040-1042` | `var type = kwargTypes.TryGetValue(kwarg.Name, out var known)` | partial | G5.5 | DEAD (rest): both producers of kwargTypes fill in every keyword of the call before this runs (Access.Calls.cs, Access.Lambdas.cs), so the GetExpressionType fallback never runs |
| `Access.Calls.Clr.cs:1077` | `charOrdinals.UnionWith(skipOrdinals);` | unreached | G6.1 | DEAD: no caller passes skipOrdinals (five calls of ReportClrCallDecision: Construction.cs:215, Access.Calls.cs:7316, 7326, 7417, Clr.cs:1385) |
| `Access.Calls.Clr.cs:1083-1090` | `return null;` and 1 more | unreached | G6.1 | DEAD: no caller passes `suppressRefusals` |
| `Access.Calls.Clr.cs:1097` | `if (suppressRefusals \|\| ClrCallCannotAdjudicate(args))` | partial | G6.1 | DEAD (rest): the operand suppressRefusals (see 1083); the other operand runs both ways |
| `Access.Calls.Clr.cs:1116` | `if (decision.BestFailing is { } bestFailing)` | unreached | G6.2 | DEAD: BestFailing is set only when one candidate got furthest (tied.Count == 1), and then maximalCount == 1 is BoundCount, so :1103 returned already |
| `Access.Calls.Clr.cs:1118` | `CheckClrBindingArguments(bestFailing, args, memberDisplay, skipOrdinals);` | unreached | G6.1 | DEAD: BestFailing is set only when one candidate got furthest (tied.Count == 1), and then maximalCount == 1 is BoundCount, so :1103 returned already |
| `Access.Calls.Clr.cs:1119` | `return null;` | unreached | G6.2 | DEAD: BestFailing is set only when one candidate got furthest (tied.Count == 1), and then maximalCount == 1 is BoundCount, so :1103 returned already |
| `Access.Calls.Clr.cs:1129-1135` | `throw new InvalidOperationException(` | unreached | G6.2 | DEAD: the deliberate throw of #1843; TryReportClrSameArgumentRefusal returns true for every NoMatch that arrives (see 923, 927, 929) |
| `Access.Calls.Clr.cs:1181` | `message += $". Did you mean '{suggestion}'?";` | unreached | G4.5 | DEAD: an UnknownKeyword decision always carries an empty Pool (:701-703), so there are no names and no suggestion. As written the did-you-mean never appears |
| `Access.Calls.Clr.cs:1183-1186` | `AddError(message, kwarg.LineStart, kwarg.ColumnStart,` | partial | G4.5 | DEAD half: the null half of `kwarg.Span ?? kwarg.Value.Span`. A `KeywordArgument` is built only at `Parser/Parser.cs:1634` with the combined span of its name and value; the copies are `with` and keep it |
| `Access.Calls.Clr.cs:1328` | `return ClrExtensionProbe.NoCandidates;` | unreached | G6.3 | DEAD: the resolver builds ParameterTypes from the parameters without the receiver, the same count as Skip(1) |
| `Access.Calls.Clr.cs:1343-1346` | `binding.Candidate.Origin is Discovery.ClrExtensionMethodResolver.PartialResolution` | partial | G6.3 | DEAD half: `Origin` is always a `PartialResolution` on this route (`:1320-1324`), so the type pattern never fails |
| `Access.Calls.Clr.cs:1358` | `if (decision.Outcome == ClrCallOutcome.Arity \|\| ClrCallCannotAdjudicate(args))` | partial | G6.3 | DEAD (rest): `Outcome == Arity`: the resolver returns only candidates of the written count, without params and keywords, so binding never fails |
| `Access.Calls.Clr.cs:1385-1391` | `return ReportClrCallDecision(` | partial | G6.3 | DEAD (rest): the `: Bound` arm: Selected returned at :1333, and every other outcome of ReportClrCallDecision returns null |
| `Access.Calls.Clr.cs:1455-1456` | `if (verdict.Kind == ClrAcceptance.RefusedByVocabulary` | partial | G6.4 | DEAD (rest): `Kind == RefusedByVocabulary` false: the enum has two kinds and Accepted returned at :1454 |
| `Access.Calls.Construction.cs:483-485` | `var type = kwargTypes.TryGetValue(kwarg.Name, out var recorded)` | partial | G5.5 | DEAD half: `CheckExpression(kwarg.Value)`. The keyword loop writes every name into `kwargTypes` before any dispatch (`Access.Calls.cs:4932-4974`; the deferred lambdas in `Access.Lambdas.cs:330-350`, `:395-410`), so the lookup always succeeds |
| `Access.Calls.Overloads.cs:406` | `continue;` | unreached | G5.5 | DEAD: kwargTypes holds every written keyword (Access.Calls.cs:4932-4974) |
| `Access.Calls.Overloads.cs:572` | `if (context.KwargTypes is { } kwargTypes && kwargTypes.TryGetValue(keyword, out _))` | partial | G5.5 | DEAD half: false. A bound keyword was read from `KwargTypes` at 405 |
| `Access.Calls.Overloads.cs:697` | `else if (firstFailure is { } failure)` | partial | G5.4 | DEAD half: `firstFailure` null. `typesMatch` becomes false only at 687, next to 688 |
| `Access.Calls.Overloads.cs:765` | `return null;` | unreached | G3.10 | DEAD: the only call (737) passes a list of at least two: matchingOverloads.Count > 1 (714), exactArityMatches.Count > 1 (736) |
| `Access.Calls.Overloads.cs:809` | `return null;` | unreached | G3.10 | DEAD: a beats b only by fewer type parameters or by not being expanded (783-800), and then b does not beat a, so two candidates cannot both beat all |
| `Access.Calls.Overloads.cs:1525` | `return new ConstructorReferenceClassification(carrier, null, null);` | unreached | G5.12 | DEAD: ConstructorReferenceType is made only at 1642 inside the classification; CheckConstructorReference returns the target, a shape or Unknown, never the carrier |
| `Access.Calls.Overloads.cs:1894-1895` | `if (PrimitiveCatalog.IsPrimitive(typeSymbol.Name)` | partial | G5.12 | DEAD half: no overloads. The registry registers a primitive only with its conversion function (`BuiltinRegistry.cs:191-205`); all 26 spellings, bare and through `builtins.`, answer with an overload set (measured) |
| `Access.Calls.Overloads.cs:1902-1903` | `if (typeSymbol.Name == BuiltinNames.Bytes` | partial | G5.12 | DEAD half: no overloads. The overloads of `bytes` are always registered |
| `Access.Calls.Overloads.cs:2067` | `return false;` | unreached | G5.11 | DEAD: the Conversion family is given only to a name with overloads (1894-1906); the qualified spelling keeps the alias as Name, and all 26 aliases have overloads (measured with a pin on each) |
| `Access.Calls.Overloads.cs:2394` | `if (overloads == null \|\| overloads.Count == 0)` | partial | G5.11 | DEAD half: true, as 2067 |
| `Access.Calls.Overloads.cs:2395` | `return string.Empty;` | unreached | G5.11 | DEAD, as 2067 |
| `Access.Calls.Overloads.cs:2617` | `_ => null` | unreached | G5.12 | DEAD: `:2609` has returned unless the owner has `MethodOverloads`. A generic without a definition and without a registry type gets a bridge symbol (`Access.cs:1527-1531`, `ClrTypeBridge.cs:889-926`), whose `MethodOverloads` nobody fills |
| `Access.Calls.Overloads.cs:2619` | `typeArgs ??= (receiverType as GenericType)?.TypeArguments;` | partial | G5.12 | DEAD half: `typeArgs` null for a `GenericType`. `ResolveBuiltinTypeInfo` returns its type arguments for every one (`Access.cs:1969`) |
| `Access.Calls.Overloads.cs:2857` | `return true;` | unreached | G5.6 | DEAD: `ClrType` of the base record is null but for `UserDefinedType` and `TaskType` (`SemanticType.cs:211`, `:494`, `:1385`). Two such types with one CLR type are assignable (`SemanticType.cs:537`), so `:2854` has returned |
| `Access.Calls.cs:1395` | `IndexAccess explicitCallee => (explicitCallee.Object as MemberAccess)?.Member,` | partial | G2.10 | DEAD: the callee is an index over a member, or a member. An extension reference is recorded on nothing else (`GenericReferenceResolver.cs`, member arm), and `IsClosedExtensionCallee` (`:1365`) admits only these two; so the name is there and the `_` arm never runs |
| `Access.Calls.cs:1397` | `_ => null` | unreached | G2.10 | DEAD: the callee is an index over a member, or a member. An extension reference is recorded on nothing else (`GenericReferenceResolver.cs`, member arm), and `IsClosedExtensionCallee` (`:1365`) admits only these two; so the name is there and the `_` arm never runs |
| `Access.Calls.cs:1399` | `var memberName = writtenName ?? reference.ClrMemberName ?? "extension method";` | partial | G2.10 | DEAD: the callee is an index over a member, or a member. An extension reference is recorded on nothing else (`GenericReferenceResolver.cs`, member arm), and `IsClosedExtensionCallee` (`:1365`) admits only these two; so the name is there and the `_` arm never runs |
| `Access.Calls.cs:1711-1715` | `var simpleName = Shared.ClrNameHelper.StripArity(clrOriginTypeName);` and 4 more | unreached | G2.4 | DEAD: `OriginSimpleNameMatches` (`:1709`) is private and has no caller |
| `Access.Calls.cs:1835` | `return null;` | unreached | G3.10 | DEAD: The one caller, Overloads.cs:716, stands inside `if (matchingOverloads.Count > 1)`. |
| `Access.Calls.cs:1854` | `return null; // Two candidates both beat all others — still ambiguous.` | unreached | G3.10 | DEAD: IsMoreSpecificOverload is antisymmetric over matching candidates: every binding holds one entry for each argument (BindCandidate, Overloads.cs:344-446), and each test in Overloads.cs:860-990 has its mirror that answers false. It assumes that no candidate stands twice in one list (NameResolver.Members.cs:76-98 and 184-190, Symbol.cs:643, ImportResolver.ModuleLoading.cs:723 and 791 were read, not proved). |
| `Access.Calls.cs:2014-2015` | `if (typeMatches.Count > 0` | partial | G7.5 | DEAD (arm): `typeMatches.Count > 0` cannot be false: the `if` at 2008 requires `arityCandidates.Count > 0`, and `o.ReturnType is not null` (2012) always holds, because `Symbol.cs:357` declares the non-nullable `ReturnType` with the default Unknown. r213 runs the other arms. |
| `Access.Calls.cs:2295-2297` | `if (TryReportSameArgumentRefusal(` | partial | G3.9 | DEAD (arm): `argTypes ??`: every caller of `ReportOverloadError` passes argTypes (Construction 38, 85; Calls 1483, 1490, 2157, 2755, 2812, 2854, 6204, 6600). |
| `Access.Calls.cs:2431` | `return false;` | unreached | G3.4 | DEAD: candidateFailures is not empty (2352-2355) and the loop 2420-2428 adds to expectedTypes on its first turn or returns. |
| `Access.Calls.cs:2459-2463` | `CheckStoreAt(position, argNode, failedArgType, expectedTypes[0],` | partial | G3.4 | DEAD (arms): This is the keyword branch: kwarg was found at 2378-2380 and argNode is its value (2398), so no `?.`/`??` meets a null. |
| `Access.Calls.cs:2479-2483` | `ReportValueTypeMismatch(message, argNode, expectedTypes[0],` | partial | G3.4 | DEAD (arms): as 2459-2463 |
| `Access.Calls.cs:2821-2822` | `return InferGenericReturnType(matchingOverload, argTypes, kwargTypes, totalArgCount, call,` | partial | G3.1 | DEAD half: `WinnerBinding?`. `Resolve` (`Overloads.cs:703-708`) finds the winner in `candidateBindings`, filled for every candidate at 618 or 635 |
| `Access.Calls.cs:2939` | `return false;` | unreached | G3.7 | DEAD: Callers 1211, 3074, Construction 118 and 154 pass a list that is never null. |
| `Access.Calls.cs:2986` | `break;` | unreached | G3.5 | DEAD: The three callers set no TypeSubstitution, so `BindCandidate` (`Overloads.cs:453-485`) infers for a generic candidate; a winner has every type parameter (`GenericTypeInferenceService.cs:165-206`). |
| `Access.Calls.cs:2990-3023` | `inferredTypes = null;` and 5 more | unreached | G3.5 | DEAD: as 2986 |
| `Access.Calls.cs:3167-3169` | `AddError(inferenceResult.ErrorMessage ?? "Type arguments cannot be inferred",` | partial | W9 | DEAD (arm): `ErrorMessage ??`: `Failed` takes a non-null text and a success carries InferredTypes (`GenericTypeInferenceService.cs:33-37`). |
| `Access.Calls.cs:3429` | `if (!funcSymbol.IsGeneric \|\| funcSymbol.TypeParameters.Count == 0)` | partial | G3.8 | DEAD (arms): The only caller (3090) is inside `if (funcSymbol.IsGeneric)`, and IsGeneric is `TypeParameters.Count > 0` (`Symbol.cs:386`). |
| `Access.Calls.cs:3430` | `return false;` | unreached | G3.8 | DEAD: as 3429 |
| `Access.Calls.cs:3486` | `if (type is null \|\| !ReferencesTypeParameterNamed(type, name))` | partial | G3.8 | DEAD (arm): `type is null`: `ParameterSymbol.Type` is not nullable, default Unknown (`Symbol.cs:833`). |
| `Access.Calls.cs:3627` | `break;` | unreached | G4.3 | LIVE, back since b551018dc: a variadic function type that the incremental cache split wrongly (#2123) has an index past its list. For every other type: not variadic and not tooMany (3577-3579) gives argTypes.Count <= totalArgCount <= paramTypes.Count. |
| `Access.Calls.cs:3753` | `break;` | unreached | G4.3 | DEAD: needs i >= parameters.Count without a variadic parameter; `tooManyPositional` (3712) is `argTypes.Count > positionalParamCount`, and positionalParamCount <= parameters.Count, so 3714 took the error branch before |
| `Access.Calls.cs:3861-3864` | `AddError($"Unknown keyword argument '{kwarg.Name}'. Did you mean '{canonicalSpelling}'?",` | partial | G4.5 | DEAD half: the null half of `kwarg.Span ?? kwarg.Value.Span`. A `KeywordArgument` is built only at `Parser/Parser.cs:1634` with the combined span of its name and value; the copies are `with` and keep it |
| `Access.Calls.cs:4023` | `if (CanonicalClrParameterSpelling(kwarg.Name) is not { } canonical \|\| canonical == kw...` | partial | G4.5 | DEAD half: the null half of `is { }`. `CanonicalClrParameterSpelling` (`:3988`) returns a non-null string |
| `Access.Calls.cs:4026-4029` | `AddError($"Unknown keyword argument '{kwarg.Name}'. Did you mean '{canonical}'?",` | partial | G4.5 | DEAD half: the null half of `kwarg.Span ?? kwarg.Value.Span`. A `KeywordArgument` is built only at `Parser/Parser.cs:1634` with the combined span of its name and value; the copies are `with` and keep it |
| `Access.Calls.cs:4048-4049` | `var suggestion = EditDistance.FindClosestMatch(kwarg.Name,` | partial | G4.5 | DEAD half: the null half of `kwarg.Span ?? kwarg.Value.Span`. A `KeywordArgument` is built only at `Parser/Parser.cs:1634` with the combined span of its name and value; the copies are `with` and keep it |
| `Access.Calls.cs:4053-4056` | `AddError(unknownMessage,` | partial | G4.5 | DEAD half: the null half of `kwarg.Span ?? kwarg.Value.Span`. A `KeywordArgument` is built only at `Parser/Parser.cs:1634` with the combined span of its name and value; the copies are `with` and keep it |
| `Access.Calls.cs:4061-4064` | `AddError($"Unknown keyword argument '{kwarg.Name}'. Did you mean '{canonicalSpelling}'?",` | partial | G4.5 | DEAD half: the null half of `kwarg.Span ?? kwarg.Value.Span`. A `KeywordArgument` is built only at `Parser/Parser.cs:1634` with the combined span of its name and value; the copies are `with` and keep it |
| `Access.Calls.cs:4114-4138` | `var variadicIndex = -1;` and 13 more | unreached | G4.1 | DEAD: `ApplyResolvedArgumentConversions` (`:4110`) is private and has no caller |
| `Access.Calls.cs:5198` | `_ => "this iterable position",` | unreached | G4.6 | DEAD: `RecordIterableArgumentMarks` (`:5077`) admits only an identifier, a member access and an index over an identifier (`default: return;`); all three have arms above |
| `Access.Calls.cs:6429` | `break;` | unreached | G4.7 | DEAD: `ClassifyKeywordBinding` (`:6448-6459`) returns one of the three kinds with an arm, or null, and null left at `:6407-6408` |
| `Access.Calls.cs:6980` | `break;` | unreached | G4.9 | DEAD: `ComputeResultTypeFromSymbol` (`:7073-7087`) builds the result type with the same start and the same skip rule as this loop, so the count is never exceeded |
| `Access.Calls.cs:7016` | `if (funcSymbol?.ClrMethodName != null)` | partial | G4.9 | DEAD half: the null half of `funcSymbol?`. `:6982` is inside `targetFunctionSymbol != null`, and `:6998` runs for keywords only, where a null symbol returned at 6946 |
| `Access.Calls.cs:7548-7554` | `var parameters = ctor.GetParameters();` and 4 more | unreached | G6.1 | DEAD: `ClrConstructorArityFits` (`:7546`) is private and has no caller |
| `Access.Lambdas.cs:386-388` | `using (EnterStore(StorePosition.LambdaBody,` | partial | G7.1 | DEAD (both `??`): SubstituteExpectedLambdaType never returns null, see 558. |
| `Access.Lambdas.cs:402-404` | `using (EnterStore(StorePosition.LambdaBody,` | partial | G7.1 | DEAD (both `??`): As 386. |
| `Access.Lambdas.cs:414` | `argTypes.Add(positionTypes[position] ?? SemanticType.Unknown);` | partial | G7.1 | DEAD (the `??`): Phase 1 (308-328) sets positionTypes for every position that is not deferred, phase 2 (382-394) for every deferred one. |
| `Access.Lambdas.cs:558` | `return null;` | unreached | G7.1 | DEAD: A deferred formal is a FunctionType (455), and TypeSubstitution.Apply maps FunctionType to `new FunctionType` (TypeSubstitution.cs:64). |
| `Access.Lambdas.cs:652` | `return;` | unreached | G7.3a | DEAD: The only caller (47-50) asks for an Unknown entry in paramTypes, which has one entry per parameter (20-41), so the loop at 645-649 adds at least one. |
| `Access.cs:393-395` | `if (registryFallback != null` | partial | G1.6 | DEAD (the part that is not run): TryResolveBuiltinsQualifiedType (356) has returned null for this callee without backticks. So GetType(memberName) is null, or the name is a primitive with overloads (Access.Calls.cs:1562-1584): with 393 true, 394 and 395 are true. |
| `Access.cs:513-515` | `var selfOffset = clrMethod.Parameters.Count > 0` | partial | G1.4 | NOT FOUND in the shipped libraries: the arm `1` needs a delegate whose first parameter is named `self`. None in Core, Stdlib or the platform assemblies (scanned); a referenced assembly with `public delegate int Op(int self, int n)` runs it (measured with `-r`) |
| `Access.cs:1044` | `return null;` | unreached | G1.1 | DEAD: one caller, Access.cs:751, inside the UserDefinedType block after `if (udt.Symbol.ClrType != null)` (500-584), every path of which returns (583). |
| `Access.cs:1062` | `return Substitute(inheritedProperty.Type);` | unreached | G1.1 | DEAD: the caller (751) runs only after FindPropertyInHierarchy (643) found nothing; it walks the same base chain with the same predicate (Symbol.cs FindOwnProperty) as EnumerateBaseChain. |
| `Access.cs:1067-1074` | `var selfOffset = inheritedMethod.Parameters.Count > 0` and 3 more | unreached | G1.1 | DEAD: `FindMethodInHierarchy` (`:714`) walks the same chain first; its hit returns at 740 |
| `Access.cs:1077-1079` | `var inheritedField = definition.Fields.FirstOrDefault(f => f.Name == member);` and 1 more | unreached | G1.1 | LIVE, back since b551018dc: of the ancestors with a CLR type only a CLR enum gets `Fields` (`ModuleRegistry.cs:551-579`). `NameResolver.cs:410-415` refuses an enum as a base where the class is compiled; `InheritanceResolver.cs:65-93` binds a class from the incremental cache, or from a module outside the project's sources, to it by its simple name |
| `Access.cs:1082-1083` | `if (definition.ClrType != null` | partial | G1.2 | DEAD half: `FindClrAncestor` answers only with a definition that has a CLR type. Both answers of `IsRefusedMember` run |
| `Access.cs:1456-1458` | `case Discovery.ClrMemberResolution.Field field when field.ClrName == memberAccess.Member:` and 2 more | unreached | G1.8 | DEAD: the wrappers that `:1269-1284` lets through (list, dict, set, frozenset, frozendict, bytes, str, array) have no public instance field (reflection over Sharpy.Core and System.Private.CoreLib) |
| `Access.cs:2011-2012` | `var selfOffset = method.Parameters.Count > 0 && method.Parameters[0].Name == PythonName...` | partial | G1.4 | NOT FOUND in the shipped libraries, as 513: a generic class of a referenced assembly with a method parameter named `self` runs it |
| `Access.cs:3229` | `return ListBackingKind.Unknown;` | unreached | G2.4 | DEAD: the only caller (3173-3175) needs a receiver typed `list`; a generator expression is typed `Iterator` (Literals.cs:365). |

## Report sites and branches of the six files

A *report site* is a line that calls `AddError`, a `Report...`, a `Refuse...` or a `Steer...` method; there are 208. Before this slice the record ran 148 in full, 15 in part and 45 not at all (run 51894705242); with the final recorder it runs 192 in full, 16 in part and none not at all (run 51948662254). A site that runs in part runs its report; what is left are the null halves accounted for above.

Of the 7,476 ranges of the six files the record ran 6,457 in full, 252 in part and 767 not at all before, and 7160 / 122 / 194 now:

| File | Full | In part | Not run | Live, and no program reaches it |
|---|---|---|---|---|
| `Access.cs` | 1450 | 13 | 42 | 129-133; 2400; 3863-3864, 3867-3872; 1827-1828, 1990-1992 in part |
| `Access.Calls.cs` | 3302 | 63 | 101 | 1414, 1784, 2422-2423, 2634, 7665-7666, 7669-7672 |
| `Access.Calls.Clr.cs` | 561 | 20 | 28 | 97, 772-773, 1210-1214 |
| `Access.Calls.Construction.cs` | 194 | 3 | 0 | - |
| `Access.Calls.Overloads.cs` | 1111 | 19 | 21 | - |
| `Access.Lambdas.cs` | 542 | 4 | 2 | - |

Every range that is left was read and has an account: 41 are braces of a block listed with it, the others are dead by proof or are in the last column. The list of all ranges with the program that reaches each is too long for this file (8 tables, about 600 rows); each program names what it reaches in its first comment. Live and not reached, in full:

| Range | What it needs | What was tried |
|---|---|---|
| `Access.Calls.Clr.cs:97` | a formal of type `Sharpy.Optional<T>` | in the table above; runs with a referenced assembly |
| `Access.Calls.Clr.cs:772-773`, the arm `: applicable` | a cycle in the betterness test | every BCL group of 3 or more overloads that differ in optional parameters |
| `Access.Calls.Clr.cs:1210-1214` | `GetMethods` throws | a referenced assembly whose method names a type of a missing one: the compile ends at load (SPY0306, SPY0909; #2182) |
| `Access.cs:129-133` | a member access without a name, `s.` at a line end | `emit diagnostics` on r158 runs it; the record stops at the parser's report |
| `Access.cs:513-515`, the arm `1`; `Access.cs:2011-2012`, in part | a delegate, or a method of a generic class, with a first parameter named `self` | reflection over Core, Stdlib and the platform; runs with a referenced assembly |
| `Access.cs:1827-1828`, `receiverType == null`; `Access.cs:1990-1992`, counts that differ | a receiver without a recorded type; a definition with another number of arguments | the object is checked and recorded first; SPY0224 or SPY0227 comes first |
| `Access.cs:2400` | reflection without an answer | runs with a referenced assembly that lacks a dependency, and ends in SPY0909 (#2182) |
| `Access.cs:3863-3864`, `:3867-3872` | a dotted submodule of a .NET module with types, with fields | no shipped module has one; runs with a referenced assembly |
| `Access.Calls.cs:1414`, a mismatch under the staged spelling | an argument whose type changes between two checks | sum, take, skip, zip, aggregate, select, where, default_if_empty, contains with overloaded functions, lambdas and wrong values |
| `Access.Calls.cs:1784` | a CLR name with a comma that does not resolve, on two matching overloads | np.array and other modules; two unit tests run it |
| `Access.Calls.cs:2422-2423` | a failed `Debug.Assert` | three programs do it, and the base then dies: none can be an input |
| `Access.Calls.cs:2634` | a user type without a symbol, unknown to `LookupType` | object receivers, undefined return types of an imported module, .NET enums and nested values, a cycle of two modules |
| `Access.Calls.cs:7665-7666` | a .NET type with a method and a property of one Sharpy name | 4,388 exported types: none |
| `Access.Calls.cs:7669-7672` | a referenced assembly with a dependency that cannot be loaded | needs a prepared assembly |

None of these is replaced without a reading: the ones a commit touches are in the table of the section before.

## Mutants

209 mutants, one set per candidate, each a way in which that candidate could plausibly have gone wrong. **On CI the recorder sees all 209:** 208 in the five legs, G1.3-m5 only in the full record. Locally, in the leg `wrong` alone, it saw 207; eight control runs without a mutant: 0. G3.8-m1 did not build in ci-7, because its patch used the name `UnwrapCallTarget`, which G2.12 had renamed; the corrected patch ran in ci-8.

"Program" is the first one that shows it in the leg `wrong`, and how many others do; "Channel" is what changes there; "+n" counts further stores. For G1.3-m5, G2.2-m1 and G5.4-m1 both columns are from CI. "CI" gives the number of inputs that differ. Patches: on `claude/sxa-ci-7`, one commit per mutant; G3.8-m1 on `claude/sxa-ci-8`.

**Eight more, by the first pass @ ac0190a34,** one switch each in the joined tree 0e6c903b7, leg `wrong` (325 inputs). Seven are seen; the 209 verdicts were read again from the annotations of both runs.

| Mutant | Candidate | What it breaks | Inputs that differ |
|---|---|---|---|
| V1 | G7.1 | a keyword no longer binds the first parameter that no position fills | 6 |
| V2 | G5.1 | a construction with a count that no initializer accepts is no longer refused when the resolver still names a winner | 1 |
| V3 | G5.11 | equal candidates of a constructor reference are listed twice | 1 |
| V4 | G6.7 | a refused .NET argument is no longer marked for materialization | 0, and 0 of 4,560 more (`probes`, `a`, `c`, `d`): no mark is ever made there (notes, "What cannot be seen") |
| V5 | G6.3 | an ambiguity among .NET extension methods is left open only if every candidate has an open type parameter, not if any has | 2 |
| V6 | W9 | the refusal of a spread points at its value, not at the spread | 10 |
| V7 | W9 | the refusal of a nullable .NET argument points at the call, not at the argument | 3 |
| V8 | G7.2 | a lambda whose body failed takes its slot's type as return type, not Unknown | 8 |

**Seen in facts, IR or the log only, seven:** G1.3-m5, G1.8-m3, G2.6-m1, G3.1-m1, G3.2-m2, G3.5-m2, G5.4-m1. "Only" speaks of the legs that were recorded. `sharpyc emit hover` shows two of them: G3.1-m1 on r302 and G3.2-m2 on r305. What the first pass tried in the CLI is in the notes, "What cannot be seen". Of two more is known:

- **G1.3-m5** differs in 8 inputs, all in the leg `limits`, which stops after two errors, and only in `_errorRecoveryNodes`. Reading: past the limit `AddError` drops the report, so the error count does not rise and `CheckExpression` does not mark the node. The mark that G1.3 leaves with its caller is therefore needed. None of 614 commands on the 8 programs shows it.
- **G5.4-m1** differs in 3 programs of the standard library's tests (`stdlib_heapq_merge_key`, `_reverse`, `_variadic_reverse`), in the binding ledger, the scopes and their ids. Reading: arguments are bound in another order, so their scopes open in another order. No input shows two reports in another order. The trial's log names one program outside the recorder for which `run` prints two SPY0202 the other way round; the base ends in SPY0909 on it too, but not with `--max-errors` 1 or 2. Both orders were run again: `HidA`, `HidB` at base and tip, `HidB`, `HidA` with the mutant.

| Mutant | What it breaks | Program | Channel | CI, inputs |
|---|---|---|---|---|
| G1.1-m1 | the ancestor is instantiated without the type resolver | r174 (and 2 more) | diagnostics (text, report lost, report added); facts (_errorRecoveryNodes, _expressionTypes) | seen, 6 |
| G1.1-m2 | no CLR ancestor answers Unknown, so the caller report of the absent member is lost | r268 (and 8 more) | diagnostics (report lost); C#; IR; facts (_codeGenInfo, _errorRecoveryNodes) | seen, 22 |
| G1.1-m3 | a member of an ancestor with a discovered surface is not reflected | r269 | diagnostics (report lost); facts (_expressionTypes, _resolvedClrMemberNames) | seen, 1 |
| G1.2-m1 | the refusal names the ancestor, not the receiver | r170 (and 1 more) | diagnostics (text, report lost) | seen, 2 |
| G1.2-m2 | the helper reports but answers false, so the callers go on and type the refused member | r270 (and 4 more) | diagnostics (report added); facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 8 |
| G1.3-m1 | the remedy stands before the suggestion | r271 | diagnostics (text) | seen, 1 |
| G1.3-m2 | the diagnostic loses its Data (the editor quick fix) | r154 (and 17 more) | diagnostics (Data) | seen, 21 |
| G1.3-m3 | the module is called a type | r271 (and 8 more) | diagnostics (text) | seen, 12 |
| G1.3-m4 | an absent member of an inherited .NET surface is reported under the ancestor's name | r174 (and 3 more) | diagnostics (text) | seen, 4 |
| G1.3-m5 | the mark of error recovery goes with the report of the absent module member (below the error limit `CheckExpression` marks the same node itself; past it the report is dropped and nothing else marks) | r160 in the leg `limits` (and 7 more) | facts (_errorRecoveryNodes) | seen, 8, full record only (ci-7, ci-8) |
| G1.4-m1 | a self anywhere counts as the receiver | r272 | diagnostics (report added); C#; IR; facts (_expressionTypes) | seen, 1 |
| G1.4-m2 | self is bound to the first argument of a call with written type arguments | r273 (and 1 more) | diagnostics (report added); C#; IR; facts (stores) | seen, 6 |
| G1.4-m3 | a bound method loses two leading parameters | r274 (and 34 more) | diagnostics (report added); C#; IR; facts (_expressionTypes) | seen, 324 |
| G1.4-m4 | self counts as an argument of a call of an object with __call__ | r275 (and 3 more) | diagnostics (text, report lost, report added) | seen, 13 |
| G1.4-m5 | self counts when an overload is asked whether it takes the number of arguments | r210, r257 (and 5 more) | diagnostics (text); facts (_callTargets, _errorRecoveryNodes, +1); diagnostics (report added) | seen, 17 |
| G1.4-m6 | a keyword argument may name self at a call of one method | r275 (and 1 more) | diagnostics (code) | seen, 2 |
| G1.5-m1 | a method of a generic receiver stays open | r274 (and 2 more) | diagnostics (report added); C#; IR; facts (_expressionTypes) | seen, 38 |
| G1.5-m2 | the method walk answers before the chaining set | r250 (and 4 more) | diagnostics (report added); facts (_expressionTypes) | seen, 22 |
| G1.6-m1 | an escaped name binds the builtin | r276 | diagnostics (code); facts (_errorRecoveryNodes, _expressionTypes, +2) | seen, 3 |
| G1.6-m2 | the call seam loses the carve-out as well | r276 (and 1 more) | diagnostics (report lost, report added); facts (_callTargets, _errorRecoveryNodes, +1) | seen, 5 |
| G1.6-m3 | a primitive in value position is no longer refused by the constructor-reference rule but looked up as a module export | r276 (and 4 more) | diagnostics (report added); facts (_callTargets, _errorRecoveryNodes, +3) | seen, 6 |
| G1.7-m1 | the unwrap above the dead test goes with it | r157 | diagnostics (text); facts (_expressionTypes) | seen, 1 |
| G1.7-m2 | the event mark goes with the dead test | r251 (and 1 more) | diagnostics (code, report added); facts (_errorRecoveryNodes, _eventAccessNodes, +2) | seen, 28 |
| G1.8-m1 | a callee that names a property is typed as the property instead of being left to the call seam | r277 (and 6 more) | diagnostics (report added); C#; IR; facts (_clrPropertyCallLowerings, _codeGenInfo, +2) | seen, 8 |
| G1.8-m2 | a field is no value member | r278 (and 4 more) | diagnostics (report lost); C#; IR; facts (_charMaterializations, _errorRecoveryNodes, +2) | seen, 28 |
| G1.8-m3 | the .NET name of a property that is called is no longer recorded, since the test for a callee comes first | r362 | IR; facts (_resolvedClrMemberNames) | seen, 1 |
| G1.9-m1 | the nested arm loses the qualifier guard: mk().Inner.w is read as a member of the type | r155 | diagnostics (report lost, report added); facts (_errorRecoveryNodes, _expressionTypes, +2) | seen, 1 |
| G1.9-m2 | the type-member path keeps the qualifier guard, as the nested arm does | r279 (and 1 more) | diagnostics (report added); facts (_errorRecoveryNodes, _expressionTypes, +2) | seen, 5 |
| G1.9-m3 | an instance is asked like a type reference | r155, r181 (and 8 more) | diagnostics (report lost, report added); facts (_errorRecoveryNodes, _expressionTypes, +2); diagnostics (text) | seen, 45 |
| G1.10-m1 | the generic arm asks the written type, not the one behind ?. | r280 (and 1 more) | diagnostics (report lost); C#; IR; facts (_errorRecoveryNodes, _expressionTypes) | seen, 6 |
| G1.10-m2 | the first call goes as if the second covered it | r159, r251 | diagnostics (report added) | seen, 31 |
| G1.11-m1 | extensions in the assembly of the receiver itself are not seen | r281 | diagnostics (report added); facts (_errorRecoveryNodes) | seen, 1 |
| G1.11-m2 | the extension question is dropped: a working extension call is refused | r113, r114 (and 11 more) | diagnostics (report lost, report added); facts (_errorRecoveryNodes); diagnostics (report added); facts (_errorRecoveryNodes) | seen, 47 |
| G1.11-m3 | the snake_case spelling no longer finds the method | r115 (and 16 more) | diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes, +2) | seen, 111 |
| G1.11-m4 | the extension question is asked first, with a null type for a member that was discovered | r283 (and 4 more) | diagnostics (report lost); internal error; facts (Name, _callTargets, +12) | seen, 17 |
| G1.12-m1 | a misspelled enum member is Unknown, not the enum | r282 (and 2 more) | diagnostics (report lost); C#; IR; facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 6 |
| G1.12-m2 | the type-reference mark goes with the dead store | r279 (and 4 more) | diagnostics (report added); facts (_argumentSlotCasts, _callTargets, +6) | seen, 49 |
| G1.12-m3 | a union case loses its symbol | r238, r240 (and 8 more) | diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes, +2); diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 58 |
| G2.1-m1 | the open-slot test asks the whole expected union, so a closed slot beside an open one is typed freely | r284 (and 1 more) | diagnostics (report lost); facts (_expressionTypes) | seen, 2 |
| G2.1-m2 | a closed Ok/Err returns the expected type itself, as Some does, and echoes an open other slot at inference | r284 (and 1 more) | diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 2 |
| G2.1-m3 | the lookup of a user's own Some/Ok/Err runs first, so it wins over the expected union | r285 | diagnostics (report added); C#; IR; facts (_errorRecoveryNodes, _expressionTypes) | seen, 1 |
| G2.1-m4 | Err echoes the open Ok slot of the expected Result at inference | r284 (and 1 more) | diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 2 |
| G2.1-m5 | the names of the two slots of a Result change places in the report | r286 (and 2 more) | diagnostics (text) | seen, 3 |
| G2.1-m6 | Some(None) is refused before the slot is looked at, so without an Optional target too | r286 | diagnostics (code, report lost, report added); facts (_expressionTypes) | seen, 1 |
| G2.1-m7 | without a target the value is checked before the report, so its own reports come first | r286 (and 1 more) | diagnostics (order) | seen, 2 |
| G2.2-m1 | the sub-module keeps the written path as its namespace instead of the mapped one | r287 (and 2 more; the C# in r288) | C#; facts (symbols) | seen, 3 |
| G2.2-m2 | half of the dead guard stays: a module without a .NET namespace answers null before its registered sub-modules are asked | r287 (and 1 more) | diagnostics (report lost, report added); facts (_callTargets, _codeGenInfo, +3) | seen, 3 |
| G2.2-m3 | a sub-namespace without public types of its own is no module any more | r288 (and 1 more) | diagnostics (report added); C#; IR; facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 2 |
| G2.3-m1 | the membership test is dropped as redundant with a non-null list | r289 (and 1 more) | diagnostics (report lost, report added); facts (_callTargets, _errorRecoveryNodes, +5) | seen, 2 |
| G2.3-m2 | the bound function's own overloads are asked too, so a user overload of the written arity replaces the bound one | r289 | diagnostics (code, report lost); facts (_callTargets, _errorRecoveryNodes, +4) | seen, 1 |
| G2.4-m1 | the test goes by the name of the type, so a class of the user spelled like a primitive is converted, not constructed | r290 (and 1 more) | diagnostics (report added); C#; IR; facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 7 |
| G2.4-m2 | one arm too many goes: a comprehension is no longer known to be a Sharpy list | r291 | C#; IR; facts (_indexAccessLowerings) | seen, 5 |
| G2.5-m1 | the catalog arm answers for numeric names only, so bool and str lose their answer | r292 (and 2 more) | C#; facts (_typeTestTypes) | seen, 56 |
| G2.5-m2 | object answers too, as in TypeResolver.TryResolveBuiltinType | r292 | C#; facts (_typeTestTypes) | seen, 4 |
| G2.5-m3 | the name is looked up without regard to case, so a class Str is taken for str | r292 | C#; facts (_typeTestTypes) | seen, 1 |
| G2.6-m1 | the resolver records the operand itself, so each tuple element gets a type-test fact | r292 (and 5 more) | facts (_typeTestTypes) | seen, 16 |
| G2.6-m2 | the failed-member test no longer unwraps, so a parenthesized element is reported twice | r293 | diagnostics (report added) | seen, 1 |
| G2.6-m3 | the tuple caller passes no subject, so an open generic element is never filled from it | r192 | diagnostics (report added); facts (_typeTestTypes) | seen, 1 |
| G2.7-m1 | after the refused spread into an initializer set the type is Unknown, not the closed type | r200 | diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 1 |
| G2.7-m2 | the head of the inference block forgets that a plain union has nothing to infer | r294 (and 6 more) | diagnostics (text, report added); facts (_errorRecoveryNodes, _expressionTypes) | seen, 46 |
| G2.7-m3 | the two tests of the head are joined, so a generic case without fields is never refused | r238 (and 1 more) | diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 2 |
| G2.8-m1 | a receiver that is None-able but no Optional counts as no null-conditional call | r295 (and 5 more) | diagnostics (text); facts (_expressionTypes) | seen, 27 |
| G2.8-m2 | the receiver's type is read before the callee is checked, so it is not there yet and every wrap is T | r295 (and 1 more) | diagnostics (text); facts (_expressionTypes, _nullConditionalOptionalWraps) | seen, 12 |
| G2.8-m3 | the wrap is left out after a refused spread | r296 (and 1 more) | diagnostics (text); facts (_expressionTypes) | seen, 2 |
| G2.9-m1 | the arguments are checked before the arity report, so their own reports come first | r297 | diagnostics (order) | seen, 1 |
| G2.9-m2 | only too many arguments are refused here, so Some() goes on to other reports | r297 (and 1 more) | diagnostics (report lost, report added); facts (_errorRecoveryNodes, _expressionTypes) | seen, 5 |
| G2.9-m3 | the choice of code tests Ok instead of Some, so Err takes the code of Some | r297 | diagnostics (code) | seen, 3 |
| G2.10-m1 | the CLR name wins over the written one | r202 (and 1 more) | diagnostics (text) | seen, 2 |
| G2.10-m2 | the written callee is named instead of the canonical one, so a parenthesized callee has no name | r298 | diagnostics (text) | seen, 1 |
| G2.11-m1 | the report spans the node, so a call route spans the whole call instead of its callee | r299 | diagnostics (position) | seen, 2 |
| G2.11-m2 | the iterable-argument caller returns after the report, as the call routes do | r299 (and 1 more) | diagnostics (report lost) | seen, 2 |
| G2.12-m1 | the helper strips every layer | r300 | diagnostics (report lost); C#; IR; facts (_callTargets, _errorRecoveryNodes, +2) | seen, 1 |
| G2.12-m2 | the CLR formal itself loses its nullable layer | r301 (and 7 more) | diagnostics (report added); C#; IR; facts (stores) | seen, 9 |
| G2.12-m3 | the isinstance subject is not stripped, so an Optional subject fills no type arguments | r190 | diagnostics (report added); facts (_typeTestTypes) | seen, 2 |
| G3.1-m1 | the identifier keeps the first overload's symbol | r302 (and 8 more) | facts (_identifierSymbols, _symbolReferences) | seen, 39 |
| G3.1-m2 | an aliased import is reported under the def's own name | r303 | diagnostics (text) | seen, 1 |
| G3.1-m3 | the same-file test stays, null-tolerant, so an imported set binds its first signature | r215 (and 2 more) | diagnostics (text, code, report lost, report added); facts (_callTargets, _errorRecoveryNodes, +4) | seen, 8 |
| G3.2-m1 | a call with ONE keyword no longer drops the overloads that lack its name | r304 | diagnostics (report lost, report added) | seen, 3 |
| G3.2-m2 | the early filter accepts the other spelling of a keyword | r305 | IR; facts (_errorRecoveryNodes, _expressionTypes) | seen, 1 |
| G3.2-m3 | the module route loses the call together with the names | r303 (and 4 more) | diagnostics (report lost, report added); facts (_callTargets, _errorRecoveryNodes, +1) | seen, 41 |
| G3.3-m1 | a winner that is not the pinned overload validates against the pinned one instead of giving null without a report | r306 (and 1 more) | diagnostics (report added); C#; IR; facts (stores) | seen, 2 |
| G3.3-m2 | an overloaded callable object is reported under its class's name instead of __call__ | r307 (and 2 more) | diagnostics (text) | seen, 3 |
| G3.3-m3 | an ambiguous set is taken for a resolved one, so the call is Unknown without a report | r307 (and 7 more) | diagnostics (report lost); facts (_errorRecoveryNodes) | seen, 13 |
| G3.3-m4 | the count of SPY0354 leaves out the keyword arguments | r307 (and 1 more) | diagnostics (text) | seen, 2 |
| G3.4-m1 | line and column stay at the keyword and only the span moves to its value | r308 (and 7 more) | diagnostics (position) | seen, 9 |
| G3.4-m2 | the None() refusal of a keyword points at the keyword like the others, not at the value | r308 (and 2 more) | diagnostics (position) | seen, 4 |
| G3.4-m3 | the store check of a keyword argument loses the slot's name | r308 (and 4 more) | diagnostics (text) | seen, 5 |
| G3.4-m4 | line and column of a refused keyword argument are those of its value | r308 (and 7 more) | diagnostics (position) | seen, 9 |
| G3.5-m1 | the closed return type skips FinalizeCallReturnType, so an unbound T is recorded | r309 | diagnostics (report added); C#; IR; facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 1 |
| G3.5-m2 | the open arguments are not re-checked on the route of a selected overload | r310 | facts (_expressionTypes) | seen, 1 |
| G3.6-m1 | the single-candidate route loses FinalizeCallReturnType, so an unbound T is recorded | r309 (and 2 more) | diagnostics (report added); C#; IR; facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 3 |
| G3.6-m2 | the arguments are validated before the open recordings are re-checked | r310 (and 2 more) | diagnostics (report added) | seen, 6 |
| G3.6-m3 | the single-candidate route validates the list built for inference (keywords in their slots) as the positional one | r310 (and 5 more) | diagnostics (report added) | seen, 9 |
| G3.7-m1 | a set with one variadic overload refuses a spread | r311 (and 1 more) | diagnostics (report added); facts (_callTargets, _errorRecoveryNodes, +1) | seen, 3 |
| G3.7-m2 | the refusal at a method names the class, as the constructor sites do | r311 (and 2 more) | diagnostics (text) | seen, 4 |
| G3.7-m3 | after the refusal the call has the first overload's type, as at a single candidate, instead of Unknown | r311 (and 2 more) | diagnostics (report added); facts (_errorRecoveryNodes, _expressionTypes) | seen, 4 |
| G3.8-m1 | an optional function parameter counts as a function type, so only its return position binds | r312 | diagnostics (report added); facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 1 (ci-8) |
| G3.8-m2 | the first type parameter that an argument binds ends the search | r312 (and 1 more) | diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 2 |
| G3.8-m3 | only the first parameter is asked | r312 (and 7 more) | diagnostics (report added); facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 15 |
| G3.9-m1 | only inference failures give a reason; the binding reasons vanish | r313 (and 1 more) | diagnostics (text) | seen, 2 |
| G3.9-m2 | two candidates with one reason repeat it | r313 | diagnostics (text) | seen, 1 |
| G3.10-m1 | the exit for MORE type parameters is forgotten: such a candidate still wins by not being expanded, and both win | r314 | diagnostics (report added); C#; IR; facts (_callTargets, _errorRecoveryNodes, +4) | seen, 1 |
| G3.10-m2 | the gated tie-break reads all matches, not the ones of exact arity | r314 | diagnostics (report added); C#; IR; facts (_callTargets, _errorRecoveryNodes, +1) | seen, 1 |
| G3.10-m3 | the second tournament asks the first one's question again, so every gated tie is ambiguous | r314 (and 12 more) | diagnostics (report added); C#; IR; facts (_callTargets, _errorRecoveryNodes, +4) | seen, 99 |
| G3.10-m4 | either of a variadic and a plain candidate beats the other, so both win | r314 (and 11 more) | diagnostics (report added); C#; IR; facts (_callTargets, _errorRecoveryNodes, +2) | seen, 98 |
| G3.10-m5 | the last tie-breaks also decide between candidates whose bound parameters differ | r315 | diagnostics (report lost); C#; IR; facts (_callTargets, _errorRecoveryNodes, +3) | seen, 1 |
| G4.1-m1 | the live twin in ValidateCallArguments goes with the dead method: an accepted positional argument records no conversion | r316 (and 1 more) | C#; IR; facts (_expressionTypes) | seen, 3 |
| G4.2-m1 | a positional argument with no formal no longer keeps the enclosing expectation | r317 (and 2 more) | diagnostics (report added); facts (_errorRecoveryNodes, _expressionTypes) | seen, 8 |
| G4.2-m2 | the two questions of the keyword loop swapped: a literal passed by keyword to an overload set is typed by the first candidate | r318 | C#; IR; facts (_callTargets, _expressionTypes, +2) | seen, 1 |
| G4.2-m3 | the keyword store forgets the callee's name | r319 | diagnostics (text) | seen, 1 |
| G4.2-m4 | the two questions of the positional loop swapped: a literal passed to an overload set is typed by the first candidate | r318 (and 1 more) | C#; IR; facts (_callTargets, _expressionTypes, +2) | seen, 5 |
| G4.3-m1 | the variadic index is counted without the keyword-only parameters | r320 (and 1 more) | diagnostics (report added) | seen, 2 |
| G4.3-m2 | CheckLambdaCall stops at the last parameter, not at the variadic one | r320 | diagnostics (report lost, report added) | seen, 1 |
| G4.3-m3 | ValidateCallArguments stops at the last parameter, not at the variadic one | r316 | diagnostics (report added); C#; IR; facts (stores) | seen, 9 |
| G4.4-m1 | ValidateCallArguments reports the positional count as the total | r321 | diagnostics (text) | seen, 4 |
| G4.4-m2 | CheckLambdaCall counts only the positional arguments | r321 (and 4 more) | diagnostics (text) | seen, 5 |
| G4.4-m3 | the report takes the callee's node: line and column stay, the span shrinks | r321 (and 26 more) | diagnostics (position) | seen, 36 |
| G4.5-m1 | a raw CLR spelling goes through the unknown-keyword report, which suggests only within an edit distance | r322 | diagnostics (text) | seen, 1 |
| G4.5-m2 | the CLR extension route suggests the raw CLR names | r322 (and 1 more) | diagnostics (text) | seen, 2 |
| G4.5-m3 | the raw-spelling report loses its Data: text, code and position stay | r322 (and 6 more) | diagnostics (Data) | seen, 7 |
| G4.6-m1 | the name is asked of the written callee, not of the unwrapped one | r323 | diagnostics (text) | seen, 1 |
| G4.6-m2 | an index access is taken for `list[T]` | r323 (and 1 more) | diagnostics (text) | seen, 2 |
| G4.7-m1 | `self` stays in the candidate's parameters: every position is one too high | r324 (and 2 more) | diagnostics (report lost) | seen, 4 |
| G4.7-m2 | a keyword the candidates disagree on ends the walk | r324 (and 1 more) | diagnostics (report lost) | seen, 2 |
| G4.7-m3 | a keyword that one overload binds and another refuses is reported | r324 (and 2 more) | diagnostics (report added) | seen, 6 |
| G4.9-m1 | a default that partial already fixed still counts as optional | r326 (and 1 more) | diagnostics (report lost); facts (_expressionTypes, _variableTypes) | seen, 2 |
| G4.9-m2 | the leading parameters are skipped after the named ones are removed | r326 | diagnostics (report lost); facts (_expressionTypes, _functoolsPartialSpecs, +1) | seen, 1 |
| G4.9-m3 | the obvious helper: it also records the variadic index | r326 | diagnostics (report lost); facts (_expressionTypes, _variableTypes) | seen, 1 |
| G4.9-m4 | a builtin of several shapes whose value was refused ends the check of functools.partial | r326 (and 1 more) | diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes, +3) | seen, 2 |
| G4.9-m5 | a keyword for a parameter that a position already fixed is reported as unknown | r326 | diagnostics (report added) | seen, 1 |
| G4.10-m1 | asked of the callee, not of its receiver: a static call goes on to the instance binder | r327 | diagnostics (report added); C#; IR; facts (stores) | seen, 1 |
| G4.10-m2 | keyword arguments are not counted: an overload that needs them drops out | r328 | diagnostics (report lost); C#; IR; facts (_errorRecoveryNodes, _expressionTypes) | seen, 5 |
| G5.1-m1 | the selected initializer is validated without the written type arguments | r329 | C#; IR; facts (_expressionTypes) | seen, 1 |
| G5.1-m2 | a repeated keyword that leaves no overload for the written count is no longer refused SPY0354 | r330 | diagnostics (report lost) | seen, 1 |
| G5.1-m3 | a struct call with arguments that no overload counts is accepted | r330 | diagnostics (report lost) | seen, 1 |
| G5.1-m4 | a struct built without arguments never asks its initializers | r330 | diagnostics (report lost) | seen, 3 |
| G5.2-m1 | a set that only LACKS a match is answered as ambiguous | r196 (and 16 more) | diagnostics (report lost); facts (_callTargets, _errorRecoveryNodes) | seen, 45 |
| G5.2-m2 | an operator call takes the first candidate of the right count | r68_operators_of_a_library_type (and 2 more) | diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes) | seen, 9 |
| G5.3-m1 | the refusal of a reference in a non-function parameter reports and answers nothing, so its caller goes on | r331 (and 3 more) | diagnostics (report added); facts (_callableReferenceLowerings, _errorRecoveryNodes, +1) | seen, 5 |
| G5.3-m2 | the candidates of a refused reference are not closed at the target's return type | r331 | diagnostics (text) | seen, 2 |
| G5.4-m1 | all overloads are bound before the first is checked, so reports can change order | `stdlib_heapq_merge_key` (and 2 more) | facts (binding ledger, scopes and their ids, symbols) | seen, 3 (ci-7, ci-8) |
| G5.4-m2 | a generic construction infers its type arguments with one argument only | r234 (and 2 more) | diagnostics (report added); facts (_errorRecoveryNodes, _expressionTypes, +2) | seen, 15 |
| G5.4-m3 | the winner's binding is read from the first candidate | r302 | diagnostics (report added); C#; IR; facts (_expressionTypes, _inferredTypeArguments) | seen, 18 |
| G5.5-m1 | the CLR argument list has one entry per keyword name, not per keyword written | r332 | diagnostics (text) | seen, 1 |
| G5.5-m2 | a dict value takes its type from the position in the keyword map, not from its own name | r332 | diagnostics (text, report lost) | seen, 1 |
| G5.6-m1 | a formal that only contains an open type parameter is no wildcard | r333 | diagnostics (text, report lost); facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 1 |
| G5.6-m2 | any open return type is a wildcard, also outside the deferred selection | r333 | diagnostics (report lost, report added); facts (_errorRecoveryNodes, _expressionTypes) | seen, 1 |
| G5.6-m3 | the wildcard test reads the candidate's formal instead of the target's | r334 (and 2 more) | diagnostics (report added); C#; IR; facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 3 |
| G5.7-m1 | a type name that is iterated is refused twice | r335 | diagnostics (code); facts (_errorRecoveryNodes, _expressionTypes) | seen, 19 |
| G5.7-m2 | a type name in a direct call argument counts as a value use | r335 (and 9 more) | diagnostics (report added); facts (_callTargets, _callableReferenceLowerings, +4) | seen, 34 |
| G5.7-m3 | a type argument written in an index counts as a value use | r335 (and 8 more) | diagnostics (report added); facts (_callableReferenceLowerings, _errorRecoveryNodes, +1) | seen, 18 |
| G5.8-m1 | only the first iterable formal binds from its elements | r336 | diagnostics (report lost, report added); facts (_callTargets, _errorRecoveryNodes, +3) | seen, 1 |
| G5.8-m2 | an element type never replaces a structural binding | r336 | diagnostics (report lost, report added); facts (_callTargets, _errorRecoveryNodes, +3) | seen, 1 |
| G5.9-m1 | the family is asked of what the name binds, not of the registry | r337 | C#; facts (_constructorReferenceLowerings) | seen, 1 |
| G5.9-m2 | an escaped name gets no lowering | r337 | C#; facts (_constructorReferenceLowerings) | seen, 1 |
| G5.10-m1 | two equal types must be one instance to unify | r338 | diagnostics (report added); C#; IR; facts (_constructorReferenceLowerings, _errorRecoveryNodes, +1) | seen, 1 |
| G5.10-m2 | a repeated type parameter accepts an assignable type | r339 | diagnostics (report lost); facts (_constructorReferenceLowerings, _errorRecoveryNodes, +1) | seen, 1 |
| G5.11-m1 | constructors that print alike are listed twice | r331 | diagnostics (text) | seen, 1 |
| G5.11-m2 | the overloads of a qualified name are asked under the type's own name | r331 | diagnostics (text) | seen, 1 |
| G5.12-m1 | bytes has no constructor-reference family | r340 (and 4 more) | diagnostics (report added); C#; IR; facts (_constructorReferenceLowerings, _errorRecoveryNodes, +1) | seen, 15 |
| G5.12-m2 | the receiver's own definition goes before the registry's | r341 | diagnostics (report lost); C#; IR; facts (_errorRecoveryNodes, _expressionTypes) | seen, 1 |
| G5.12-m3 | an unknown type ends the classification before the qualified arm | r342 (and 4 more) | diagnostics (report lost); C#; IR; facts (_constructorReferenceLowerings, _errorRecoveryNodes, +1) | seen, 8 |
| G5.13-m1 | the registry is asked under the resolved name, so an alias of an alias converts | r343 (and 2 more) | diagnostics (report lost); facts (_constructorReferenceLowerings, _expressionTypes) | seen, 3 |
| G5.13-m2 | the resolved alias is not handed on | r344 (and 2 more) | diagnostics (report added); C#; IR; facts (_calleeAliasTargetNames, _calleeRoutings, +2) | seen, 5 |
| G5.13-m3 | an alias of a closed generic is answered with the registry's open type | r343 (and 5 more) | diagnostics (report lost); facts (_constructorReferenceLowerings, _expressionTypes) | seen, 6 |
| G6.1-m1 | the char row runs after the general check, so the two reports of one call change places | r345 | diagnostics (order) | seen, 1 |
| G6.1-m2 | the char row also runs for the one candidate of a no-match | r345 | diagnostics (report added) | seen, 1 |
| G6.1-m3 | one condition too many goes with suppressRefusals in the ambiguous arm | r346 (and 2 more) | diagnostics (report added) | seen, 5 |
| G6.2-m1 | the refusals stay those of the strict pass, so the float literal is named and not the str | r347 (and 2 more) | diagnostics (report lost, report added); facts (_expressionTypes) | seen, 3 |
| G6.2-m2 | the count of all bound candidates in place of the furthest ones | r347 (and 2 more) | diagnostics (text) | seen, 3 |
| G6.2-m3 | the one-spelling case looks dead behind TryReportSameArgumentRefusal and goes | r347 (and 2 more) | diagnostics (text) | seen, 3 |
| G6.2-m4 | only the first refusal is asked for its spelling, so the other types are not named | r347 (and 2 more) | diagnostics (text) | seen, 3 |
| G6.2-m5 | a sole furthest candidate among several bound ones is not checked argument by argument | r347 (and 1 more) | diagnostics (text, code, report lost); facts (_expressionTypes) | seen, 4 |
| G6.2-m6 | the candidates that failed first speak for the call, not those that got furthest | r347 (and 3 more) | diagnostics (report lost, report added); facts (_expressionTypes) | seen, 6 |
| G6.3-m1 | a call the probe leaves to Roslyn (an instance method of that name exists) counts as not answered, so the instance refusal is reported | r348 (and 5 more) | diagnostics (report added); C#; IR; facts (stores) | seen, 6 |
| G6.3-m2 | Any becomes All in the test for open candidates, so an ambiguity between open and closed ones is reported | r348 (and 1 more) | diagnostics (report added); C#; IR; facts (stores) | seen, 2 |
| G6.4-m1 | the test for a display already listed goes with the enum test | r349 (and 1 more) | diagnostics (text) | seen, 2 |
| G6.4-m2 | the CLR name in place of the Sharpy one where None meets a value formal | r349 (and 4 more) | diagnostics (text) | seen, 5 |
| G6.5-m1 | keyword arguments no longer count as unadjudicable | r346 (and 2 more) | diagnostics (report added) | seen, 3 |
| G6.5-m2 | the span of the call wins over the span of the argument | r347 (and 12 more) | diagnostics (position, report lost) | seen, 20 |
| G6.5-m3 | the str test goes with the node test, so any argument to a char formal gets the char text | r345 | diagnostics (report added) | seen, 1 |
| G6.6-m1 | the cast steer names the nullable spelling | r350 (and 2 more) | diagnostics (text) | seen, 5 |
| G6.6-m2 | the steer prints the position of a keyword instead of its name | r350 (and 2 more) | diagnostics (text) | seen, 3 |
| G6.6-m3 | keyword arguments no longer take part in betterness | r350 (and 5 more) | diagnostics (text) | seen, 7 |
| G6.7-m1 | an unspellable formal no longer silences the and/or steer | r351 | diagnostics (text) | seen, 1 |
| G6.7-m2 | the two accepted arms are joined wrongly: an accepted argument at a formal the bridge cannot spell falls through to the report | r352 (and 5 more) | diagnostics (report added); C#; IR; facts (stores) | seen, 28 |
| G6.7-m3 | the slot is counted by parameter, not by written argument | r351 | diagnostics (text) | seen, 2 |
| G7.1-m1 | a keyword no longer binds a parameter below the offset (`self`) | r353 | diagnostics (code) | seen, 1 |
| G7.1-m2 | a keyword takes the formal of a parameter that a position already fills | r354 | diagnostics (report added); facts (_errorRecoveryNodes, _expressionTypes) | seen, 1 |
| G7.1-m3 | the second node of a repeated deferred keyword is never checked | r354 | diagnostics (position, report lost); facts (Id, Name, +14) | seen, 1 |
| G7.1-m4 | an argument of a call by bare name is given the parameter's type before the lambdas | r354 (and 1 more) | diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes) | seen, 2 |
| G7.1-m5 | whether an argument waits is asked of the node, not of its slot, so the first node of a repeated keyword is checked early | r354 | diagnostics (order, report lost); facts (_inferredTypeArguments) | seen, 1 |
| G7.1-m6 | the first of two parameters of one name gives a keyword its type, not the last | r354 | diagnostics (report added); facts (_errorRecoveryNodes, _expressionTypes) | seen, 1 |
| G7.2-m1 | a written return type is lost when the body failed, as a target's is | r356 | diagnostics (report lost); facts (_expressionTypes, _variableTypes) | seen, 1 |
| G7.2-m2 | a target that returns None becomes a slot, so its lambda must have a None body | r357 | diagnostics (report added); C#; IR; facts (_expressionTypes) | seen, 1 |
| G7.2-m3 | a written return type that failed to resolve no longer replaces the outer expectation | r356 | diagnostics (code); facts (_expressionTypes) | seen, 1 |
| G7.2-m4 | an open return type of the target is a slot for the body of the lambda | r355 (and 4 more) | diagnostics (report added); C#; IR; facts (_callTargets, _errorRecoveryNodes, +4) | seen, 44 |
| G7.3a-m1 | the call arm is shared, so a call under `and`/`or` types the parameter too | r358 | diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 1 |
| G7.3a-m2 | a parenthesized body is unwrapped and types the parameter | r358 | diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 1 |
| G7.3b-m1 | with two placeholders the left one takes the type of an outer variable called like the right one | r358 | diagnostics (text); facts (_errorRecoveryNodes, _expressionTypes) | seen, 1 |
| G7.3b-m2 | a parameter that the first half of an `and` typed keeps that type, the last half no longer wins | r358 | diagnostics (report lost, report added); facts (_errorRecoveryNodes, _expressionTypes, +2) | seen, 1 |
| G7.3b-m3 | an operand in parentheses types the parameter | r358 | diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 1 |
| G7.4-m1 | an inherited method types the parameter | r358 | diagnostics (report lost); facts (_errorRecoveryNodes, _expressionTypes, +1) | seen, 1 |
| G7.4-m2 | the last of several overloads types the parameter, not the first | r359 | diagnostics (report added); C#; IR; facts (_callTargets, _expressionTypes, +1) | seen, 1 |
| G7.5-m1 | one overload with the first return type is enough, so an ambiguous call is accepted | r360 (and 1 more) | diagnostics (report lost, report added); facts (_callTargets, _errorRecoveryNodes, +1) | seen, 2 |
| G7.5-m2 | the test of two arguments goes with the null test, so min of one list records type arguments | r361 (and 4 more) | C#; facts (_inferredTypeArguments) | seen, 21 |
| G7.5-m3 | no candidate has the right count: the list is indexed although it is empty | r360 | diagnostics (report lost); internal error; facts (Name, _callTargets, +12) | seen, 1 |
| W9-m1 | the refusal of a negative tuple index points at the whole access | r21_dunder_conversion_and_final_field_shapes (and 1 more) | diagnostics (position) | seen, 4 |
| W9-m2 | an ambiguous overload set spans the callee, not the call | r203 (and 9 more) | diagnostics (position) | seen, 18 |

## Stack depth (D10)

A claim of one measuring run, on `claude/sxa-lane`. The first pass @ ac0190a34 repeated twelve kinds of nesting through `emit diagnostics` in Debug: the tip accepts the same depth or more (method chain 594 -> 708), and eleven of the twelve stop at the parser's own limit first. The second pass @ 797a2d749 measured 35 kinds again with tools of its own, in Debug and optimised Release: what it repeated of the tables below came out within 5 bytes per level in Debug and 20 in Release. No kind takes more per level beyond that noise (nested `.select(lambda ...)` in Release reads 1,907 -> 1,936 over 12 levels, with a lower peak). `emit diagnostics` with the compiler in Release accepts 1007 -> 1213 method calls, 500 -> 612 curried calls and 2021 = 2021 fields. It also read the frames of the 50 or so methods on a cycle with `CheckExpression`, from 8 programs. The stack of the compiling thread is painted first and the deepest changed word read afterwards, for 153 kinds of nesting, in Debug, in fully optimised Release and in tier-0 Release. Peaks repeat to 1.3 KB. **No kind overflows earlier at the tip.** Two recursive frames of the checker are larger, and the frames around them shrink by more: `SelectInitializerOverload` in Debug (table below), and `CheckLambda` in optimised Release, 336 -> 352, where a lambda passed as an argument takes 1,952 -> 1,936 bytes per level, and a lambda directly in a lambda 480 -> 496 (the verification of the implementation; at most 2 KB below the parser's limit). The parser refuses expressions nested deeper than 120 (SPY0119), so nested calls, lambdas and constructor references cannot overflow 8 MB; for those the bytes per level count.

The largest depth accepted by the CLI, Debug, 8 MB main thread; the search stops within about 1 %:

| Nesting | `emit diagnostics`, base -> tip | `run`, base -> tip |
|---|---|---|
| chain of fields `a.n.n` | 1027 -> 1309 | 1025 -> 1310 |
| chain of properties | 1019 -> 1297 | |
| chain of `?.` fields | 1027 -> 1299 | |
| chain of method calls `a.m().m()` | 595 -> 703 | 592 -> 707 |
| the same: generic, overloaded, `?.`, `str`, .NET instance, .NET extension | 592 -> 705 | 592 -> 707 (`?.` and .NET instance) |
| curried calls `f(1)(2)` | 296 -> 353 | 297 -> 353 |
| index, then method | 1619 -> 1699 | |
| pipe `x \|> f \|> g` | 1849 = 1849 | |
| pipe into calls | 1849 = 1849 | 1248 = 1248, overflow in the emitter |
| chain of type aliases, four uses | 2883 = 2883 | 2881 = 2881, overflow in `TypeResolver` |
| nested type annotations | 1768 = 1768 | overflow in `TypeResolver` |

Small threads, Debug, the largest depth accepted: nested calls 37 = 37 (512 KB) and 76 = 76 (1 MB); `Some(..) or` 16 -> 20, `Some` in a constructor 21 -> 25, nested `filter` 19 = 19 (512 KB).

Checker bytes per level, Debug:

| Nesting | Base | Tip | | Nesting | Base | Tip |
|---|---|---|---|---|---|---|
| field chain | 8,112 | 6,368 | | curried calls | 27,899 | 23,488 |
| method chain | 13,952 | 11,744 | | index, then method | 5,120 | 4,864 |
| nested calls | 7,552 | 6,944 | | `functools.partial` | 13,341 | 11,847 |
| nested `Some` | 15,632 | 13,088 | | comprehension | 19,824 | 18,608 |
| `Some(..) or` | 29,584 | 24,832 | | walrus | 10,240 | 9,632 |
| `Some` in a constructor | 23,744 | 19,456 | | pipe | 4,496 | 4,496 |
| lambda | 10,400 | 9,648 | | alias chain | 2,880 | 2,880 |
| `map`, `filter` | 15,696, 17,168 | 14,464, 15,366 | | nested types | 4,688 | 4,688 |

Release, fully optimised: field chain 1,296 -> 912, method chain 2,272 -> 1,872, nested calls 1,472 -> 1,440, curried calls 4,544 -> 3,739.

Frames of recursive methods that differ, Debug, bytes, base -> tip:

| Method | Bytes | | Method | Bytes |
|---|---|---|---|---|
| `BindArgumentsToSelectedOverload` | 544 -> 496 | | `ResolveBuiltinOverloadCore` | 848 -> 640 |
| `CheckCallArguments` | 1,712 -> 1,568 | | `ResolveImportedFunctionOverload` | 432 -> gone (G3.1) |
| `CheckConstructorCall` | 2,720 -> 2,304 | | `ResolveModuleFunctionOverload` | 736 -> 704 |
| `CheckConstructorReference` | 1,120 -> 1,008 | | `ResolveOverloadOrReport` | new, 144 (G3.3) |
| `CheckFunctionCallCore` | 4,384 -> 3,920 | | `ResolveUserDefinedFunctionOverload` | 464 -> 400 |
| `CheckFunctoolsPartialCall` | 1,664 -> 1,120 | | `ResolveUserMethodOverload` | 896 -> 560 |
| `CheckIndexAccessCore` | 1,552 -> 1,296 | | `TryCheckDeferredLambdaArguments` | 2,064 -> 1,472 |
| `CheckLambda` | 1,616 -> 1,472 | | `TryCheckMapLambdaArguments` | 592 -> 576 |
| `CheckMemberAccessCore` | 6,640 -> 4,896 | | `TryCheckTaggedUnionConstructor` | 2,240 -> 768 |
| `CheckValuePositionReference` | 304 -> 224 | | `TryRefuseQualifiedBuiltinCase` | 384 -> 288 |
| `ClassifyConstructorReference` | 1,040 -> 800 | | `TryResolveTypeSymbolFromMemberAccess` | 560 -> 432 |
| `SelectInitializerOverload` | 176 -> 288 | | `SelectInitializerAmongArityPeers` | 240 -> gone, taken in by the former (G5.1) |
| `CloseGenericCall` | new, 224 (G3.6) | | `ValidateFunctionSymbolCall` | 1,024 -> 816 |
| `InferGenericReturnType` | 560 -> 256 | | `ClassifyBuiltinKeywordConstruction` | 736 -> 544, no longer recursive |

In between, two frames were larger than at the base: G2.8 adds 16 bytes to `ResolveUserMethodOverload` and `ValidateFunctionSymbolCall`, until G3.3 to G3.5 shrink them. The bytes per level of every kind measured per commit were below the base there too.

Not measured: platforms other than Linux x64; optimised code after promotion with profile data; the threads of the language server and of `sharpyc project`; Release per commit.

## Allocations (D8)

From the same run. Bytes allocated by the thread around the checker and around the whole compile, after a warm-up. **Nothing new per expression.** Median of 11 fixtures with many calls: checker -0.69 % (Debug), whole compile -0.10 % (Debug) and -0.12 % (Release). All 4,122 fixtures, Debug: checker 1,171,397,456 -> 1,170,216,752 bytes (-0.10 %).

Every place that allocates what the base did not:

| Commit | What | When | Measured |
|---|---|---|---|
| G4.10 | a boxed enumerator: `AcceptsArgumentCount` counts the required parameters where the old test stopped earlier | per call of a builtin with an overload of too few parameters: `isinstance`, `min(a, b)`, `max(key=)`, `sorted(key=)`; not `abs`, `len`, `str`, `range`, `print`, `enumerate` | +40 bytes |
| G3.7 | a boxed enumerator: the shared helper asks for a variadic parameter once more | per call of an overloaded user method (a constructor: 40 bytes fewer) | +40 bytes |
| G3.10 | a delegate for `IsMoreSpecificOverload` | per resolution with two or more matches | +64 bytes |
| G7.1 | a list of tuples, a set, LINQ iterators, for an array, a dictionary and lists | per call with one generic signature in view | +120 to +157 bytes |
| G4.9 | closures and LINQ iterators | per `functools.partial` call | +280 to +385 bytes |
| G4.7 | a set for a list and a closure | per keyword of a `super().__init__` or `self.__init__` call | +104 bytes |
| G6.5 | nothing: the enumerator its body names is not allocated | per .NET call without a match, or ambiguous | 0; -56 bytes with a keyword |
| G4.3 | an enumerator for a list and its array | per validated call | -24 to -32 bytes |
| G1.3 | the shown owner | per report | +52 to +56 bytes |
| G2.11 | the text of the operation | per report | +64 bytes |
| G4.4, G3.9, G6.7 | a short string; a short string; an iterator | per report | +28 bytes (G4.4); below the noise |

At the tip, bytes per call and all commits together: `isinstance` +96, an overloaded method +31 to +96, a generic call +32 to +96, `sorted(x)` +152, `zip` +122, `sorted(key=)` and `max(key=)` +336, `functools.partial` +280 to +385. The largest savings: an ambiguous .NET call -60,600, a .NET instance call -8,300, a .NET static call -3,500.

Measured again by the second pass @ 797a2d749 with tools of its own, base and tip on the same sequence of hash codes, so that the difference is exact; bytes per call at the tip, the same in Debug and optimised Release: `isinstance` +96, `min(a, b)` +72, an overloaded method +32, two matching overloads +56, a generic call +96, `sorted(x)` +152, `sorted(key=)` +336, `functools.partial` +280, a keyword of `super().__init__` +104, a generic call with a lambda -40 and by keyword -304, a plain call -24, a method and a field 0. The share of each commit, the .NET calls and the 4,122 fixtures were not repeated.
