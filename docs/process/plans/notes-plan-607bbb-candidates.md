# Notes for plan-607bbb — Lowering and Validation simplification: the work list

**Changed while implementing:** B1.1, B1.5, B2.5, B7.2, B7.3, B8.3, B9.4 and the recorder; the list in the plan's "Implementation Checklist" holds where this file differs.

NOT a plan. This is the work list `docs/process/plans/plan-607bbb.md` decides over: 67 candidates in 80 commits, 2,323 product lines net. Each was proposed by a read-only reviewer, attacked by two skeptics who did not propose it (one for behaviour, one for tests that pin the source), built as one commit on a scratch branch, and compared with the base 025d763b8 by the recorder. The gate and the line coverage of every commit are in `docs/process/plans/coverage-plan-607bbb.md`.

The trial commits are pushed and can be cherry-picked; the plan's D2 says what the implementer still adds. Everything needed is here or on those branches:

| Branch | Holds |
|---|---|
| `claude/slv-recorder` (c9a810ac2) | the recorder, T1: 11 commits on the base, tests and probes only |
| `claude/slv-h1` (71e3975b1) | W0 and LOW |
| `claude/slv-h2` (a34af7eee) | W0 and DECO |
| `claude/slv-l3` (dd57b8354) | W0 and MEMB |
| `claude/slv-k4` (efb16810d) | W0 and CONST |
| `claude/slv-h5` (f78b18820) | W0 and SIGA |
| `claude/slv-h6` (01be19c75) | W0 and SIGB |
| `claude/slv-h7` (4eef0c1a3) | W0 and FLOW |
| `claude/slv-h8` (5b9020ea5) | W0 and NAME |
| `claude/slv-h9` (f196ef8d5) | W0 and TYPE |
| `claude/slv-l` (0d9107156) | the merges of the nine and the two JOIN commits: the tree that lands |

Fields. **Form**: what the commit does. **Sites**: line ranges @ 025d763b8 that it replaces, by script from the commit; a bare file name is in `Semantic/Validation/`, any other path is relative to `src/Sharpy.Compiler/`; "+n of this stack" counts lines that an earlier commit of the same branch wrote. **Net**: lines removed less lines added under `src/Sharpy.Compiler/`. **Differs**: what the copies did differently. **Trap**: the input or the order for which a careless form changes something. **Census**: each edit with its D3 letter. **Dead (D7)**: why nothing is lost. **Allocation (D8)**, **Stack (D10)**: the named exceptions. **After**: what lands first. A field that is absent has nothing to say: no census edit, no exception, no scan that needs care. **Probe** is given where a reviewer's program matters; the recorder's own inputs and probes run the replaced statements, and the coverage file accounts for the rest.

## Order

W0 first (`44380d56d`, net −9: it adds the overloads). Then nine groups, in parallel: they share no product file, and one test file, `src/Sharpy.Compiler.Tests/Infrastructure/DispatchSiteInventoryTests.cs`, in which MEMB and CONST change different rows. Then JOIN. Within a group the order is binding, because later commits edit lines of earlier ones.

- **LOW** (net 307): B1.2 `293c07172`, B1.1 `8ae7d8bfc`, B1.3 `6b0905053`, B1.4 `52fb4f714`, B1.5 `4255ff759`, B1.7 `0eb0e7611`, B1.8 `46b46ed1e`, B1.11 `5738fe2cb`, B1.10 `71e3975b1`.
- **DECO** (net 349): B10.2 `3d7742959`, B2.3 `a377a64df`, B2.4 `f0dc82696`, B2.1 `f354d2d27`, B2.2 `d2addea8a`, B2.6 `a07590060`, B2.7 `d2d700458`, B2.8 `603dd172c`, B10.1 `a34af7eee`.
- **MEMB** (net 246): B10.2 `48a239bb0`, B3.1 `15caf73ab`, B3.4 `1678fc16c`, B3.3 `23809510e`, B3.2 `9ad8bb0ec`, B3.5 `2084b73f7`, B3.6 `0d4eeae6c`, B3.7 `547ab45ce`, B10.1 `b7f1e286d`, B3.9 `dd57b8354`.
- **CONST** (net 111): B10.2 `9097e8b67`, B4.7 `ad9cc94fa`, B4.4 `070420fef`, B4.8 `951632c91`, B4.1 `65a66a73a`, B4.2 `ae8f54ae2`, B4.5 `97bb810ef`, B10.1 `efb16810d`.
- **SIGA** (net 250): B10.2 `08a57a264`, B5.1 `b87709729`, B5.2 `2bbc53f46`, B5.3 `e16c12062`, B5.4 `6c6b9d35d`, B5.5 `dca15ca01`, B10.1 `f78b18820`.
- **SIGB** (net 341): B10.2 `8af07b2c0`, B6.5 `6de2f40e2`, B6.1 `bd022c7e6`, B6.2 `d1f191a4b`, B6.3 `ae6488a02`, B6.4 `ea1601add`, B6.6 `02b044fc1`, B6.7 `82ae38e0f`, B6.8 `d02a5d66d`, B10.1 `01be19c75`.
- **FLOW** (net 263): B7.1 `041366eaf`, B7.2 `da66339d7`, B7.3 `2b4e93f56`, B7.4 `917d4712c`, B7.5 `398460073`, B10.1 `4eef0c1a3`.
- **NAME** (net 270): B8.1 `992b7864f`, B8.2 `aeca34b85`, B8.3 `679b727bd`, B8.4 `dfaeb4660`, B8.5 `41523c140`, B8.6 `f9beb9fd5`, B8.7 `624ced143`, B8.8 `35bddd05c`, B10.1 `5b9020ea5`.
- **TYPE** (net 163): B10.2 `2f0297129`, B9.1 `c485bec9c`, B9.2 `7b45265e5`, B9.3 `cde241bf2`, B9.4 `75ba61efa`, B9.5 `e62cc191a`, B9.7 `6745e826c`, B9.8 `7d7fcfcbd`, B10.1 `f196ef8d5`.
- **JOIN** (net 32): B2.5 `f9ee60a81`, B7.1b `e40913436`.

## Census edits

Every edit of a test file or a pinned document, with its letter. Test paths are below `src/Sharpy.Compiler.Tests/`; lines @ 025d763b8. Nothing else outside `src/Sharpy.Compiler/` changes.

| Commit | File | Edit | Letter |
|---|---|---|---|
| B2.3 | `Diagnostics/StaticStateConformanceTests.cs:108-109` | the entry of the deleted static `UnsupportedDecorators` | (c) |
| B3.1 | `Infrastructure/DispatchSiteInventoryTests.cs:206` | the row of the deleted `FrozenDataclassValidator.GetChildStatements`; its construct is in `FinalFieldValidator.GetChildStatements`, listed already | (c) |
| B3.5 | `Infrastructure/DispatchSiteInventoryTests.cs:202` | the row of the deleted `EventValidator.TypeStatementName` | (c) |
| B3.9 | `Infrastructure/DispatchSiteInventoryTests.cs:457` | the row of `NestedTypeIndex.TypeDeclarationOf` | (c) |
| B3.9 | `Semantic/DeclarationKindDispatchTotalityTests.cs:195,200-206` | the fact on the deleted copy scans `StatementExtensions.TryGetNestedDeclaration` | the owner's ruling, not D3 |
| B3.9 | `Parser/Ast/StatementExtensionsTests.cs:59-60` | a comment that names the deleted copy | (f) |
| B4.4 | `Infrastructure/DispatchSiteInventoryTests.cs:193,197` | two rows become one, `StoreTargetParts` | (d) |
| B4.1 | `Conformance/ScopeMeaningDifferentialTests.Axes.cs:988,993-995` | two reader rows become one with both hosts, `attribute` and `attribute-keyword` | (d), (f) |
| B5.2 | `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs:256,445,456-457` | the row of `OperatorValidator.IsEnumType`; the total 303 becomes 302, in the value and in the text | (c), (a), (f) |
| B6.5 | `Semantic/ExplicitInterfaceKeyCensusTests.cs:77` | `InterfaceImplementationValidator.cs:125` becomes `:107`, the same `FindMember` call | (b) |
| B9.4 | `Conformance/DeclarationStatementDispatchTests.cs:64` | the row of `ModuleLevelValidator.Validate`, which no longer names `PassStatement` | (c) |
| B1.2, B1.8 | `docs/design/lowering-ir.md:420`, `:465` | one sentence each that names a deleted member | text |

B4.1 and B3.9 have the owner's "yes" (https://github.com/antonsynd/sharpy/pull/2935#issuecomment-8049990499). For B3.9 the ruling allows deleting the fact; the commit needs less: it keeps the fact and re-points it. Predicate, with `BASE` the merge base with `origin/dev`:

```bash
git diff --name-status --no-renames "$BASE"...HEAD -- . ':!src/Sharpy.Compiler/*.cs' ':!docs/process/plans'
```

prints only `M` on the files of this table and on `src/Sharpy.Compiler/Semantic/Validation/README.md` (one line, B6.7), and `A` or `M` on T1's class, its helper files and its two probe directories, all in `src/Sharpy.Compiler.Tests/CodeGen/`. Every other line is a failure.

## Scans: old place, new place

Last time two scans stopped seeing code that had moved into a helper, and only the final verification noticed. So each scan's own scanner was run over both trees and the two sets compared, and constructs were planted in copies: in the helper, and in a new caller of it. Taken from the trial measurement at an earlier join of the same candidates (3cd82f317, before B3.9): 45 scan filters green on the clean copy.

Scans whose set changed:

| Scan | Base | Trial | Why |
|---|---|---|---|
| `DispatchSiteInventoryTests` | 217 | 214; 213 with B3.9 (counted from its row, not scanned) | B3.5 and B3.9 delete a switch, B3.1 and B4.4 merge one into a listed one |
| `NameResolutionDifferentialTests`, lookup census | 303 | 302 | B5.2 merges a lookup into a counted one |
| `NameResolutionDifferentialTests`, `ReadPositionRoster_StatementSubclasses_MatchModuleLevelValidator` | 30 labels | 17 | B9.4 folds 13 labels into `default`, which the scan never reads: it infers those kinds from "not admitted", as it already did for `match`, `yield` and `defer`. It sees less than before; the module-level error fixtures cover the kinds. The gap is recorded on #2457 |
| `DeclarationStatementDispatchTests` | 16 | 15 | B9.4; its `global` and `nonlocal` arms are still held by the roster above |
| `ScopeMeaningDifferentialTests`, constant readers | 10 | 9 | B4.1; dropping the keyword half is still red in the sweep and in a fixture, no longer in the census |
| `ExplicitInterfaceKeyCensusTests` | 6 | 6 | the same six; one line moved, B6.5 |
| `DiagnosticCodeEmissionSiteTests` | 397 codes | 397 | the same codes; for a few the last site is now in a helper, and the scan does not ask whether the helper is called |
| `StaticStateConformanceTests` | 167 | 164 | B2.3, B2.8 and B1.8 delete one static each |

Unchanged sets: `WithItemReader`, `WrapperNodeUnwrap`, `EllipsisStubAuthority`, `DiagnosticInterpolation`, `BuiltinTypeNameComparison`, `LiteralValueClassifier`, `DecoratorCoverage` (it now covers `SuppressionCollector` too), `EmitterCarrierOnly`, `StoreSeam`, `N6StoreSeamInventory`, `ScopeKindRoster`, `SemanticDisplayKey`, `ModuleExportsMirror`, `OperatorLoweringCorpusCensus`, `ProcessWideResolution`, `AstConstructionCensus`, `MasterRegistryImmutability`, `SourceGlobConformance`, the totality tests and the SPY0336 count of `ClrMemberFidelityMatrixTests`.

A new caller of a helper, planted:

| Helper | Planted in a new caller | Seen by |
|---|---|---|
| `Node.FindDescendants` (B7.1) | with-item reader; import test; ellipsis test; statement switch | `WithItemReader`, `WrapperNodeUnwrap`, `EllipsisStubAuthority`, `DispatchSiteInventory`: each red |
| node overloads (W0) | a raw semantic type in the text; a code taken out | `DiagnosticInterpolation`, `DiagnosticCodeEmissionSite`: red |
| node overloads, SPY0336 | the code by name; the code by position | by name red; **by position not seen**, and at the base neither: hence `code:` by name everywhere |
| `StoreTargetParts` (B4.4) | a switch in a caller; the helper as an `if` chain | `DispatchSiteInventory`: red |
| `CollectFromStatements` (B8.3), `VisitTypeBody` (B8.7), `CollectReferencesFromParameters` (B8.8) | a switch, a with-item reader, an import test | the scan of each: red |
| `ReportAtName`, `RefuseMember`, `RefusePosition` (TYPE) | a raw type; an import test | `DiagnosticInterpolation`, `WrapperNodeUnwrap`: red |
| `FinalFieldValidator.GetChildStatements` (B3.1) | a third caller | **not seen**; no scan counted its callers before either |
| property groups (B3.7) | `propertyDefs.GroupBy(p => p.Name)` | **not seen**, as at the base: the scan knows the name `properties` |
| `TryGetNestedDeclaration` (B3.9) | a caller that switches on `declared.Kind`; a loop that compares names over nested types | **not seen**; the scan of the deleted copy read its own arms only |

## The gate of a commit

There is one job per commit on GitHub, on a throwaway branch `claude/slv-ci-<n>`, never merged. Its only file is a workflow; read one with `git show origin/claude/slv-ci-51:.github/workflows/slv-recorder.yml`, which also names the scan classes. It records the base once, records every commit, compares each with the base, and, where the run says "scans", runs the source-scanning classes and the unit tests of `Lowering/` and `Semantic/Validation/` (2,485 tests). Its filter leaves out `ScopeMeaningDifferentialTests` and `InitializerDependencyDifferentialTests`; B4.1 and B4.4 need them, and in the trial only the whole-solution runs held them. A commit that does not hold the recorder is first joined with the recorder's tip by `git merge-tree --write-tree` and `git commit-tree`; no working tree is touched. On the lane the recorder is an ancestor and no join is needed. Recording takes about 14 minutes on a 4-core runner; up to 17 jobs ran at once. The trial runs held no mutant: the mutants ran on branches of their own (below). On the lane each run also holds one mutant of the compiler, which must differ.

Green is all of: `EMIT-IDENTITY … differing=0 missing=0 problems=0` over the full input set, the scans `rc=0`, and the coverage row of the commit accounted for. A partial comparison (one leg, one filter) proves nothing about the inputs left out and gates nothing.

## The recorder (T1)

`EmittedCodeIdentityTests`, extended; its class comment is the reference. It writes one directory per compiler and compares it with an earlier one. Without `SHARPY_EMIT_IDENTITY_OUT` its record test does nothing, so the normal suites pay only for its small totality facts.

| Variable (`SHARPY_EMIT_IDENTITY_…`) | Meaning |
|---|---|
| `OUT` | the directory to record into |
| `BASE` | an earlier record to compare with |
| `LEGS`, `PROBES`, `FILTER` | a subset of the legs; of the probes; a regular expression over input ids |
| `COMPARE` | `base\|new`: compare two existing records, record nothing |
| `PARTIAL=1` | allow comparing two partial records of one subset |
| `AA=1` | both records come from one source |
| `JOBS` | degree of parallelism |

```bash
SHARPY_EMIT_IDENTITY_OUT=/abs/new SHARPY_EMIT_IDENTITY_BASE=/abs/base \
  .claude/scripts/dotnet-serialized test src/Sharpy.Compiler.Tests --no-build --filter "FullyQualifiedName~.EmittedCodeIdentityTests.Record_"
```

Build first. `/abs/new/summary.txt` holds the result line and `/abs/new/compare.txt` the counts per channel, every differing input and the first 40 differences with store, key and both values.

**Inputs** (40,936 at c9a810ac2; the split is that of c63ae7fa4, 40,934): legs a 4,115 (every fixture and two projects), b 4,113 (as the CLI compiles), c 244 (REPL), d 2, probes 199, wrong 83 (programs that must be refused), limits 1,475 (a small error limit, warnings as errors), warm 634 and edited 141 (a second incremental compile, unchanged or after an edit), lsp 1,151, registry 1, crowded 4,000 (several rules broken at one place), variants 24,776 (one edit to a valid program).

**Channels:** the emitted C# and the emitter's calls; every diagnostic as reported and as kept, with all its fields, in order; every field of `SemanticInfo`, `SemanticBinding` and `CodeGenInfo` and every symbol, found by reflection, also for refused programs; the lowered IR; the debug log without timings; the server's answers; the incremental cache and what it replays; the public surface of the namespaces `CodeGen`, `Lowering` and `Semantic`. A store field it cannot read, and a server request it does not ask, fail a test.

**Unstable at the base, and how each is handled.** Sibling modules are enumerated by path inside the recorder (#2914). SPY0450 reports that stand next to each other come out of a hash set of blocks and are written by position (#2914). The server's references, highlights, rename edits and incoming calls are sorted, and an answer picked by hash is a placeholder. A table whose merge stopped at a conflict is written without its content. A package whose `__init__` imports its own submodule has no stable text (#2752) and must not be a probe. With that an A/A of the base is 0, each time twice and in processes of their own: over 40,934 inputs (run 51668152087) and over 40,936 (run 51690454975).

**What it cannot see.**

- What only a Release build does. An empty name in backticks stops a Debug build at an assertion (#2916); 320 such programs were compared through Release builds of the base and of the trial tree 3cd82f317: equal.
- The order of two reports of one validator that no input draws together. `crowded` and the probes r69 to r83 narrow this; they do not close it.
- What a statement does that no input runs: the coverage file lists 51 unreached and 20 partly reached ones, each with an account.
- The final assembly: it stops after emission, so SPY0908, what a program does when it runs, what the CLI prints around a result, and what the REPL executes are no channels. `/ci-gate` covers them.
- The order of the files in one list of diagnostics: the text is grouped by file and sorted by path.
- A duplicate inside a validator's own bag before the bags are merged; and the `SemanticBinding` of a single file when type checking aborts.
- Facts and IR in leg b: it holds units, emitter calls and diagnostics only. Leg a compiles the same fixtures with facts.
- Public or internal API that only unit tests call; and whether a lowering pass returns the same instance when it runs again.
- Time, memory and the depth at which the stack overflows. D8 and D10 are checked by reading and by measuring.
- 4 of the 230 report sites of `Semantic/Validation/`: `ModuleLevelValidator.cs:134`, `PropertyValidator.cs:338`, `SourceGeneratorValidator.cs:246`, `ValidationPipeline.cs:136` (run 51669257604).
- The project `src/Sharpy.Stdlib.Tests/Spy/tests.spyproj` is an input; the test-framework project of the CLI's end-to-end tests and the seeds of the name-resolution sweep are not.

**Mutants.** 29 mutants on GitHub, all seen; none of those by the variants alone. Two more close that gap and the one of `CodeGenInfo`; they ran locally at c9a810ac2, each against an equal partial record of 6,836 inputs (legs c, probes, wrong, crowded, limits, warm and the variants 076):

- `DeclarationPositionValidator.MemberMessage`, `"inside a block"` becomes `"within a block"`: 52 inputs differ, all of them variants. No input of another leg draws that text, and B9.5 replaces the report that carries it.
- `LocalNameAllocator`, `OriginalName = varSym.Name` becomes `varSym.Name + "_"`: 5,602 inputs differ, in the channel `SemanticBinding._codeGenInfo` and nowhere else.

So the variants earn their place. In a full base record (quoted names and numbers taken out of the texts) they alone draw 501 of 1,784 diagnostic texts, 8 of 349 codes and 2,273 of 12,386 orders of two neighbouring reports. 32 of the 501 are a validator's; 263 are the type checker's, which slices 2 and 3 change, and 140 the parser's.

Of the 29, the first round missed five (two checks swapped, children visited first, two missing base calls, a late stop): the leg `crowded` and the probes r69 to r84 come from them. The recorder of the last plan would have seen 7, and not 19; for 2 the log does not say, and the 29th was not tried on it.

| Channel | Mutants (branches `claude/slv-ci-38`, `-48`, `-49`, `-55`) |
|---|---|
| diagnostics | a check of a merged list left out; the guard against a second report left out; a missing span; another column; another code; one word of a text; the kind word of a twin; the producer; two checks swapped; children visited before the report; `base` not called for `try`, for a union; the pipeline stops one validator later; a validator's order; a nested type looked up by its bare name; a type in a method of a union |
| facts | a mark never set; another value; a dictionary left out of the merge; a symbol's column |
| IR | operands lowered right to left; an index access without its type; every `try` gets a plan; decorator arguments after the children |
| other | one debug line; hover text; the cache loses a column; the cache loses `final`; a new public method |

## LOW — `Lowering/`

### B1.2 — Delete the dead `IrCall` and `IrWithItem.AsVar`
Trial `293c07172` · **Net:** 49 · **Sites:** `Lowering/IrExpressions.cs`:79-119,125-126; `Lowering/IrStatements.cs`:60-62,68-69,78; `Lowering/LoweringPass.cs`:288-291

- **Form:** the record `IrCall` goes with its doc and the one cref to it; `IrWithItem` loses the parameter `AsVar`, its doc and the comment that explains the `null`.
- **Dead (D7):** nothing constructs, tests or reads `IrCall` (three hits in the repository: the declaration, the cref, one sentence of `docs/design/lowering-ir.md` that stays true). The only `new IrWithItem` passes `null`; no reader of `AsVar`.
- **Trap:** B1.9's other half (the parameter `symbolTable` of `LoweringPass.Lower`) is not in this commit: owner decision Q1.
- **Reach:** no program reaches `IrCall`; the build is its proof. A `with` with an `as` name reaches the other half.

### B1.1 — Hold the children once in `IrNode`
Trial `8ae7d8bfc` · **Net:** 142 · **Sites:** `Lowering/IrExpressions.cs`:13,37,63,140,163-167,215,225-227,246-250,278-282,298-302,329-333,351-355,374-378,397-401,420-424; `Lowering/IrNode.cs`:33,41; `Lowering/IrStatements.cs`:12,26-30,52-56,79,101-105,129-133,152-156,176-180; `Lowering/IrTreeRewriter.cs`:54-139; `Lowering/Passes/ComprehensionFusionPass.cs`:49-52; `Lowering/Passes/ConstFoldPass.cs`:56-58

- **Form:** `IrNode(Type, Span, Children)` with `public virtual ImmutableArray<IrNode> Children { get; init; } = Children;`. Fourteen records pass their array to the base and lose their own override. `IrTreeRewriter.RewriteNode` has one arm over the nine kinds it descended into, `node with { Children = children }`; two passes use the same `with`.
- **Differs:** the nine arms differed in the record type and in the fields each copied unchanged; `with` copies every field.
- **Trap:** the records that compute their children on read (`IrEqualityComparison`, `IrIndexAccess`, `IrMemberAccess`, `IrWithItem`) keep the override and pass an empty array: otherwise every `==`, index and member access allocates (D8), and `with { Children }` on them would do nothing, so none may join the arm. The arm's list must not grow: descending into `IrLoweredLoop` or `IrStackArray` would fold more. An unchanged node must stay the same instance: the manager compares references.
- **Scans:** `DispatchSiteInventoryTests` still wants a switch over an `IrNode` in each `RewriteNode`: it is there. `OperatorLoweringTransportTests` reads the constructor parameter `NarrowTo` by reflection: unchanged.
- **Probe:** the three `__future__` optimisation flags on, with `(2+3)//n`, `n //= 2+3`, `xs += [2+3]`, a payload store, `p, q = 2+3, 4`, `(c := 2+3)`, a planned `try`, nested comprehensions and nested `for`.

### B1.3 — Collect the pass results in one walk
Trial `6b0905053` · **Net:** 28 · **Sites:** `Lowering/IrPassManager.cs`:37-96; `Project/ProjectCompiler.CodeGen.cs`:288-292

- **Form:** `IrPassManager.CollectResults(module, folds, loops, stackLiterals)` with one local recursion replaces three walkers and their three entry points.
- **Differs:** the node test and the destination. The tests are on three sealed records, so `else if` loses nothing, and each destination is written in the same preorder.
- **Trap:** `if`, not `switch`: a new switch on an `IrNode` is a new roster row, which D3 does not allow.
- **Probe:** one module with all three results; two modules of which one has the flags.

### B1.4 — `IrIndex` derives from `ReadOnlyDictionary`
Trial `52fb4f714` · **Net:** 29 · **Sites:** `Lowering/LoweringPass.cs`:1-3,848-876

- **Form:** `internal sealed class IrIndex(IDictionary<Node, IrNode> map) : ReadOnlyDictionary<Node, IrNode>(map);`
- **Trap:** the map is passed as it is. A copy without `ReferenceEqualityComparer` would compare AST records by value.
- **Reach:** the generic members the emitter never calls are the framework's now.

### B1.5 — Drop the copied children walk of `StackCollectionsPass`
Trial `4255ff759` · **Net:** 20 · **Sites:** `Lowering/Passes/StackCollectionsPass.cs`:1,48-53,61-85

- **Form:** the arm matches a `for` whose iterator is an eligible list literal, puts the `IrStackArray` in a builder and calls `base.RewriteNode`; `RewriteForChildren` goes. Everything else takes the shared walk.
- **Differs:** `RewriteForChildren` was `RewriteChildren` plus the replacement of one child.
- **Trap:** a loop, not a lambda: a capture of the pattern variable allocates on every visited node (D8). Match the child by reference on `Ast`, never with `==`, which is value equality on records. The children of the replaced literal are still not rewritten (`for s in [[z for z in [1, 2]]]`). `for v in ([1, 2])` stays a wrapper.
- **Stack (D10):** one frame more per nested `for`, which now goes through `base.RewriteNode`. With `opt_stack_collections` on, base and trial both pass 2,757 nested loops, the deepest tried (taken from the trial measurement).

### B1.7 — Compare folded constants with one `Compare<T>`
Trial `0eb0e7611` · **Net:** 13 · **Sites:** `Lowering/Passes/ConstFoldPass.cs`:160,164-167,188-189,219-228

- **Form:** `Compare<T>(BinaryOperator op, T a, T b) where T : IComparisonOperators<T, T, bool>`; `CompareLong`, `CompareDouble` and `IsNumeric` go.
- **Differs:** only the operand type. `IsNumeric` was true exactly when `TryDouble` succeeds, so the inner test could not fail.
- **Trap:** two `long` still compare as `long` (`9007199254740993 < 9007199254740992`). Comparison operators, not `CompareTo`: `NaN` differs.

### B1.8 — One table of the generators
Trial `46b46ed1e` · **Net:** 11 · **Sites:** `Lowering/LoweringPass.cs`:65-68,96,745,762-763,769,777-779,787,820-828

- **Form:** `IrCompilation` takes `IReadOnlyDictionary<FunctionDef, string> GeneratorQualifiedNames`; `IsGenerator` is `ContainsKey`. The set `GeneratorFunctions` goes.
- **Differs:** the set and the map were written side by side at the only writer, with one key and one comparer.
- **Trap:** keep the reference comparer: two generators with equal text are equal records. The name is computed before the function's own prefix is pushed.

### B1.11 — One predicate for a payload store
Trial `5738fe2cb` · **Net:** 7 · **Sites:** `Lowering/LoweringPass.cs`:364,396-402,420,463,473-483

- **Form:** `PayloadStoreWrapOf(Symbol? stored, Expression recorded, …)`; `OptionalWalrusWrapOf` goes.
- **Differs:** which symbol table is read and which node holds the recorded type; both are arguments.
- **Trap:** the walrus passes the walrus node as `recorded`, not its target. The augmented and `??=` arms do not join: they do not test the recorded type.

### B1.10 — One method writes a lowered node's index entry
Trial `71e3975b1` · **Net:** 8 · **Sites:** `Lowering/LoweringPass.cs`:107-111,135-138,154-158,163-166,209-216,298-300,377-378

- **Form:** `LoweringState.Indexed(ast, ir)` stores the entry and returns the node; eight sites use it.
- **Trap:** `LowerChildren` stays inside the argument, so children are still entered before their parent. The write in `Splice` replaces an entry and does not go through it. `LowerStatement` keeps its name: a roster names it.

## DECO — `DecoratorValidator*.cs`

### B2.3 — The `@staticmethod`/`@classmethod` refusal once
Trial `a377a64df` · **Net:** 8 · **Sites:** `DecoratorValidator.cs`:32-46,341-344

- **Form:** `decorator.Name is DecoratorNames.StaticMethod or DecoratorNames.ClassMethod` with one interpolated text; the dictionary `UnsupportedDecorators` goes.
- **Differs:** the two texts differed in the decorator's name, which was the key.
- **Trap:** the check stays before the modifier-argument check. Both names stay in the set of known decorators: the steer for `@[staticmethod]` reads it.
- **Census:** (c) `StaticStateConformanceTests`, the row of the deleted field.

### B2.4 — `@must_use` shares the no-arguments check
Trial `f0dc82696` · **Net:** 15 · **Sites:** `DecoratorValidator.cs`:349-350,375-389

- **Form:** `MustUse` is named beside `KnownModifierDecorators.Contains` in the condition; its own block goes.
- **Differs:** nothing: the text is the modifier text with the name filled in. The block ended in `continue`; without it nothing further reports, because `must_use` is in the set of known decorators.
- **Trap:** do not add it to `KnownModifierDecorators`: other code reads that set.

### B2.1 — One argument rule for the `@test` family
Trial `f354d2d27` · **Net:** 71 · **Sites:** `DecoratorValidator.Tests.cs`:77-85,137-145,249,258-267,273-274,279,285,293,298,304-325,446-476,517-547

- **Form:** `ValidateSingleStringArgument(decorator, definitionName, example, meaning)` for `@test.skip`, `@test.mark`, `@test.collection`; `WarnOnKeywordArguments` for all six decorators.
- **Differs:** the name in the text (each site is guarded by it); the example and the meaning are arguments. `@test` passes the bare function name, not `Type.name`. `skip_if` keeps its own count and texts.
- **Trap:** order per decorator stays: `@test` checks its count before its keywords, `parametrize` the other way round. After a wrong count `mark` skips the SPY0449 check (the `bool` result); after a non-string argument it does not.

### B2.2 — One `@final`-requires-`@override` check
Trial `d2addea8a` · **Net:** 23 · **Sites:** `DecoratorValidator.Modifiers.cs`:145-184; `DecoratorValidator.cs`:75,188

- **Form:** `ValidateFinalRequiresOverride(decorators, memberKind, memberName, typeName)`; the event copy goes.
- **Differs:** the first word of the message.
- **Trap:** with two `@final` the first is reported. Bracket attributes count, as today. The name stays: `Properties/Generators/Typed/GenDecorators.cs` cites it.
- **Allocation (D8):** boxes the decorator array once for a method or an event in a type.

### B2.6 — Ask for a test marker where it matters
Trial `a07590060` · **Net:** 18 · **Sites:** `DecoratorValidator.Tests.cs`:413-430,439,478; `DecoratorValidator.cs`:69

- **Form:** `decorators.Any(d => d.Name is Test or TestParametrize)` at the one place that reads the answer; `HasAnyTestMarker` and the parameter go.
- **Trap:** not `DecoratorNames.IsTestDecorator`: `skip` and `fixture` would silence SPY0449.

### B2.7 — Count a fixture's yields with `Count`
Trial `d2d700458` · **Net:** 16 · **Sites:** `DecoratorValidator.Tests.cs`:399-400,550-567

- **Form:** `function.Body.Count(stmt => stmt is YieldStatement)`; the helper goes with its doc, which wrongly says it descends into blocks.
- **Trap:** top level only: the emitter splits the body at the yield's index.

### B2.8 — Dead branches of `DecoratorValidator`
Trial `603dd172c` · **Net:** 23 · **Sites:** `DecoratorValidator.DataStructures.cs`:12-16,58; `DecoratorValidator.Modifiers.cs`:109,131-133; `DecoratorValidator.Tests.cs`:357-359; `DecoratorValidator.cs`:58-60,162-164,177-179,393-395,400,405-409

- **Form:** (a) three copies of `NestedDefinitionName` call it; (b) `SuggestBracketSyntax` and a last `continue` go; (c) the alias `DataclassKnownOptions` goes; (d) the second search for `@virtual` and its null test go; (e) the skip of `@test.fixture` goes.
- **Dead (D7):** (d) the first search found it in the same immutable array; (e) the rest of the loop tests four names, none of them `test.fixture`.
- **Trap:** (a) the name is computed before the children are visited, while `_containingType` is still the parent.

## MEMB — events, properties, `@final` and frozen fields, `NestedTypeIndex`

### B3.1 — One list of nested bodies for two walks
Trial `15caf73ab` · **Net:** 46 · **Sites:** `FinalFieldValidator.cs`:217,250; `FrozenDataclassValidator.cs`:130,136-185

- **Form:** `FinalFieldValidator.GetChildStatements` becomes `internal` and `FrozenDataclassValidator` calls it; its copy goes. The comment that called the copy deliberate goes with it: the two rules, codes and field sets stay apart, only the list of nested bodies is shared.
- **Differs:** one word of a comment.
- **Trap:** not `PropertyValidator`'s walk and not `StatementWalker`: they enter `match` and `defer` and no nested `def`, which would add and remove SPY0440 and SPY0706. The `finally` body comes before the `else` body, and that is the report order.
- **Census:** (c) `DispatchSiteInventoryTests`, the row of the deleted method.
- **Scans:** a new caller of the helper is seen by no scan ("Scans" above).

### B3.4 — One per-member step for `@final` fields
Trial `1678fc16c` · **Net:** 20 · **Sites:** `FinalFieldValidator.cs`:106-140,205-215

- **Form:** `ValidateMemberBody(body, forbiddenFields, typeName, context)` for the method, property and event arms; the union of the field sets is computed once per type; `Union` goes.
- **Differs:** the forbidden set: the inherited fields in `__init__`, all fields elsewhere.
- **Trap:** per member all SPY0440 come before all SPY0441. The arms stay: `MemberKindValidatorTotalityTests` names them.
- **Allocation (D8):** one `HashSet` per class or struct body, where the old code made one per member when both sets had entries and none otherwise.

### B3.3 — SPY0410 once for both member kinds
Trial `23809510e` · **Net:** 41 · **Sites:** `EventValidator.cs`:200,331-361; `ISemanticValidator.cs` (only added, at 2); `PropertyValidator.cs`:267,548-578

- **Form:** `SemanticValidatorBase.ValidateFinalNotWithAbstractOrVirtual(context, kind, name, typeName, declaration, decorators)`.
- **Differs:** the first word of the message.
- **Trap:** `@abstract` is reported before `@virtual`. Both have one position and one code, so the bag keeps the first: a swap changes the text. `@final` and `@virtual` compare the name alone, `@abstract` leaves bracket attributes out; that asymmetry stays.

### B3.2 — Group event accessors with `GroupBy`
Trial `9ad8bb0ec` · **Net:** 19 · **Sites:** `EventValidator.cs`:184-195,205-208,248,256-261,271-273

- **Form:** `eventDefs.GroupBy(e => e.Name).Select(g => g.ToList())` in both hosts.
- **Trap:** two loops: every per-event report comes before every per-group report. The two `switch (member)` with one arm stay, because two totality facts name them: owner decision Q2.

### B3.5 — Drop the filter before the type dispatch
Trial `2084b73f7` · **Net:** 14 · **Sites:** `EventValidator.cs`:155-168; `PropertyValidator.cs`:100-103

- **Form:** `ValidateNestedTypes` hands every member to `ValidateTypeStatement`, which ignores what is no class, struct or interface; `TypeStatementName` goes.
- **Trap:** the event side does not unwrap a decorated statement and the property side does: no change to either. The larger form (one enumerator for `EnumerateAllEvents` and `EnumerateAllProperties`) is Q3.
- **Census:** (c) `DispatchSiteInventoryTests`, the row of the deleted method.

### B3.6 — Report a bad property override one way
Trial `0d4eeae6c` · **Net:** 17 · **Sites:** `PropertyValidator.cs`:268,283,583-584,593-597,604-608,614-618,629,633-636,646-650,882,897,901,917

- **Form:** a local function `Report(message)` for the five SPY0411; two dead parameters go.
- **Trap:** each early return stays: the reports exclude each other.

### B3.7 — Group property halves with `GroupBy`
Trial `547ab45ce` · **Net:** 21 · **Sites:** `PropertyValidator.cs`:246-261,272-273,368-379

- **Form:** `GroupBy(p => p.MemberKey())` in a type body and at module level.
- **Differs:** a type body leaves refused halves out before it groups; module level groups all, because `AdmittedModuleHalves` needs the first half in source. Each keeps its own.
- **Trap:** the grouped local is named `properties`: `ExplicitInterfaceKeyCensusTests` finds the grouping by that name (a comment says so).

### B3.9 — Index nested types by the shared classifier
Trial `dd57b8354` · **Net:** 18 · **Sites:** `Parser/Ast/StatementExtensions.cs`:32-34; `NestedTypeIndex.cs`:2,71-72,85-86,93-113

- **Form:** `NestedTypeIndex.Add` asks `StatementExtensions.TryGetNestedDeclaration`; the private `TypeDeclarationOf` goes. A union stays a leaf: `if (declared.Kind != NestedDeclarationKind.Union)`.
- **Differs:** the classifier gives a union its body, the copy gave it an empty one. The copy's arm for a missing name is gone: the parser names every declaration.
- **Trap:** without the union test a class in a method of a union is indexed with the union as its parent. The recorder's probe r84 and one more mutant see that (Recorder).
- **Census:** (c) `DispatchSiteInventoryTests`, the row of the deleted method. By the owner's ruling, the fact of `DeclarationKindDispatchTotalityTests` that scanned it now scans the classifier, with the same seven kinds. Mutation: with the classifier's union arm dropped it is red ("Missing: UnionDef"), restored it is green (taken from the commit body). The owner's ruling allows deleting that fact; it is not needed. A comment in `StatementExtensionsTests` no longer names the method.
- **Allocation (D8):** one `NestedDeclaration` record per type declaration, once per module.

## CONST — constant positions, initializer cycles, walrus positions

### B4.7 — The field table is the parameter table plus two kinds
Trial `ad9cc94fa` · **Net:** 10 · **Sites:** `ConstantDefaultClassifier.cs`:271-282

- **Form:** `IsAdmitted(kind, AdmissionTable.ParameterDefault) || kind is Collection or Comprehension`.
- **Differs:** nothing: the nine repeated kinds are the nine of the other arm, as the enum's doc says.
- **Trap:** the call stays unqualified: the reader census counts the text `ConstantDefaultClassifier.IsAdmitted`.

### B4.4 — One list of a store target's parts
Trial `070420fef` · **Net:** 12 · **Sites:** `InitializerCycleValidator.cs`:623,642-668,816-837

- **Form:** `StoreTargetParts(Expression target)` gives the parts of a tuple, list, star or parentheses, or `null` for a leaf; `WalkStoreTarget` and `StoreLeaves` keep their own recursion and their own act on a leaf.
- **Differs:** the act on a leaf. `case Identifier: break` is not needed: `SlotsOf` of an identifier is empty.
- **Trap:** the list and parenthesis arms look dead and are not: an `out` operand is not canonical (`o(out [C.a])`, refused with SPY0389), and without them SPY0278 comes too. One level at a time, so no frame more per nesting level (D10).
- **Census:** (d) `DispatchSiteInventoryTests`, two rows become one with the same category.
- **Allocation (D8):** an array of one for a star or parentheses.

### B4.8 — Find a walrus with `ContainsDescendant`
Trial `951632c91` · **Net:** 10 · **Sites:** `WalrusPositionValidator.cs`:25,78-90

- **Form:** `AstHelper.ContainsDescendant(forClause.Iterator, n => n is WalrusExpression, stopAt: n => n is not Expression)`.
- **Trap:** without `stopAt` the walk enters a nested comprehension's clause and SPY0704 is reported at one place more. A lambda is no boundary here, whatever the helper's doc suggests.

### B4.1 — One loop over an attribute's arguments
Trial `65a66a73a` · **Net:** 32 · **Sites:** `ConstantPositionValidator.cs`:820,829-841,845-870

- **Form:** positional values, then the values of the named arguments, in one loop with one `refusal` and one report.
- **Differs:** `arg` against `kwArg.Value`.
- **Trap:** all positional before all named, as before; the position is the value's, not the argument node's. The filter stays lazy.
- **Census:** (d) `ScopeMeaningDifferentialTests.Axes.cs`: the row of the second loop goes and its host `attribute-keyword` joins the first row; (f) the comment above. Allowed by the owner, 2026-12-24 (https://github.com/antonsynd/sharpy/pull/2935#issuecomment-8049990499).
- **Allocation (D8):** a `Concat` and a `Select` per attribute checked.

### B4.2 — One slot producer for field defaults
Trial `ae8f54ae2` · **Net:** 19 · **Sites:** `ConstantPositionValidator.cs`:191,199-227,269-278,290-299

- **Form:** `FieldSlot(field, host, bodySteer)` and `FieldSlots(body, host, bodySteer)`; `ValidateDataclassFieldDefaults` and `ValidateStructFieldDefaults` stay and pass the table, where the reader census looks.
- **Differs:** the host text and the steer (`__post_init__` or `__init__`).
- **Trap:** a class is judged only when it is a dataclass; that test stays in its method. The place of the call in each visitor stays: SPY0400/SPY0401 before SPY0425.

### B4.5 — Dead and copied members of `ConstantPositionValidator`
Trial `97bb810ef` · **Net:** 19 · **Sites:** `ConstantPositionValidator.cs`:164,178,192,234,333-334,623-624,688,695,703,715-716,747,786-791,930,957-968

- **Form:** `DefaultSlot.Name`, `IsStringTimesInt` and two null tests go; two descendant walks are `AstHelper.ContainsDescendant`.
- **Dead (D7):** `Name` has no reader; `DescribeConstReason` never returns null; every caller of `DescribeRefusalReason` passes a noun.
- **Trap:** the last arm `_ => null` of the operator switch stays. The space before the parenthesis in SPY0605 stays.

## SIGA — operators, protocols, the equality contract

### B5.1 — One set of operator tables
Trial `b87709729` · **Net:** 113 · **Sites:** `Semantic/TypeChecker.Expressions.Operators.cs`:93,1549,1808-1812,3214,3249; `Semantic/TypeInferenceService.cs`:705,2166,2177,2201; `OperatorValidator.cs`:132,137,153,160,165,188,198,240,244,249,269,344,351-353,366-389,420-502

- **Form:** `OperatorValidator` uses `TypeInferenceService.BinaryOperatorToDunder`, `UnaryOperatorToDunder`, `BinaryOperatorToClrMethod`, `UnaryOperatorToClrMethod`, `IsComparisonOperator` and `TypeChecker.GetOperatorSymbol` (they become `internal`). Its five copies and the second `IsComparisonOperator` of `TypeChecker` go.
- **Differs:** `GetOperatorSymbol` also spells `and`, `is`, `??` and `|>`; those have no dunder and return before the text is built.
- **Trap:** not `OverloadIndexBuilder.ClrOperatorToDunder`: it has no shift operators. The CLR name is computed before `SupportsOperator`; it is a pure switch.
- **Outside the two folders:** `TypeChecker.Expressions.Operators.cs` and `TypeInferenceService.cs` change visibility and two calls only.

### B5.2 — One `IsEnumType`
Trial `2bbc53f46` · **Net:** 26 · **Sites:** `Semantic/TypeInferenceService.cs`:245,2221,2235; `OperatorValidator.cs`:394-419 and +1 of this stack

- **Form:** `internal static bool TypeInferenceService.IsEnumType(SemanticType, IGlobalSymbolTable)`; each caller passes its own table.
- **Trap:** not through `Context.TypeInference`: it is null in a context built without a checker, as `OperatorValidatorTests` does, and the answer would change.
- **Census:** `NameResolutionDifferentialTests.N6LookupCensus.cs`: (c) the row `OperatorValidator.cs`; (a) 303 becomes 302, twice; (f) one clause that cites this plan.

### B5.3 — Dead code in `OperatorValidator`
Trial `e16c12062` · **Net:** 24 · **Sites:** `OperatorValidator.cs`:56-60,76,102-105,115,187-201,311-324,365,390-393 and +2 of this stack

- **Dead (D7):** an override that only calls its base; a test for null on two `int`; an unread parameter; the guard `!IsComparisonOperator || !IsPrimitiveType`, always true there, because `SupportsOperator` answers every comparison of a builtin type or `str` with true; a doubled arm for generic types.
- **Trap:** the test for type parameters stays before `HasErrorAtPosition`. A builtin symbol still decides alone: `GetType(name) ?? GenericDefinition`, not a second question after a `false`.

### B5.4 — One `RequireProtocol`, one `ValidateIteration`
Trial `6c6b9d35d` · **Net:** 59 · **Sites:** `ProtocolValidator.cs`:42,48,134-155,165,176-192,196-214,219-224,230-238,268-283

- **Form:** `RequireProtocol(type, dunderName, operation, line, column, span, hint)` for indexing, item assignment, membership and `len()`; one `ValidateIteration(iterator, isAsync)`.
- **Differs:** the noun, the dunder, the place, the sentence after `len()`.
- **Trap:** membership reports SPY0326 for a `T?` container before it reads the iteration record: hence `containerType is not OptionalType &&`. Iteration stays out of `RequireProtocol`: its text and code come from `NotIterableDiagnostic`.

### B5.5 — One ancestor walk in `EqualityContractValidator`
Trial `dca15ca01` · **Net:** 11 · **Sites:** `EqualityContractValidator.cs`:113-127,134-145

- **Form:** a private `BaseChain(typeSymbol)`; both walks are `Any` over it.
- **Trap:** not `TypeHierarchyService.GetAllBaseTypes`: it never yields the type itself, and with a base edge closed by an imported module the walk does reach it, so SPY0455 would be new. Not `ProtocolMembership.HasDunderInChain`: it has no visited set.

## SIGB — signatures, access, interface implementation, `SemanticContext`

### B6.5 — One mixed-escape report
Trial `6de2f40e2` · **Net:** 28 · **Sites:** `InterfaceImplementationValidator.cs`:2-4,20-27,52,56-58,81-92,151,157,169-180

- **Form:** the method arm of `InterfaceImplementationValidator` calls `ReportMixedEscapeImplementation`, which now returns whether it reported; two wrappers around `TypeHierarchyService` go. The commit holds this file's share of B10.2.
- **Differs:** the noun ("method"), and which of two equal names is spelled second.
- **Trap:** `iface.ClrType == null` stays before the call and the `continue` stays, or SPY0282 follows SPY0325. The set is enumerated in insertion order either way; that is the report order.
- **Census:** (b) `ExplicitInterfaceKeyCensusTests`, line 125 becomes 107, the same `FindMember` call.

### B6.1 — One walk over a type's method signatures
Trial `bd022c7e6` · **Net:** 18 · **Sites:** `SignatureValidator.cs`:47,51,72-74,81-99 and +2 of this stack

- **Form:** `ValidateDeclaredMethods(declaration, kind, name, body)`.
- **Differs:** the node type and one word of a debug line, which is an argument.
- **Trap:** the word stays in the log line: the recorder compares the log.

### B6.2 — One check for the `__exit__` parameters
Trial `d1f191a4b` · **Net:** 47 · **Sites:** `SignatureValidator.cs`:431-462,466-495

- **Form:** a local function `RequireOptional(param, expected, params string[] typeNames)` and three calls.
- **Differs:** the accepted names and the quoted expectation (the first text quotes two names, so the quotes travel in the argument).
- **Trap:** the order type, value, traceback; the span falls back to the function's.

### B6.3 — Guards that cannot fail in `SignatureValidator`
Trial `ae6488a02` · **Net:** 26 · **Sites:** `SignatureValidator.cs`:215-220,224-236,250-252,331-335,369-376

- **Form:** `ProtocolRegistry.GetProtocol(name) is { } protocol` instead of two questions; two hand-written loops become `Any`.
- **Dead (D7):** `IsProtocolDunder` and `GetProtocol` read one dictionary; `ValidateOperatorReturnType` returns on a missing annotation itself; the argument of `AnnotationMentionsSelf` is never null.
- **Stack (D10):** `Any` on an array puts one framework frame between two recursions. Base and trial both pass 1,767 levels of a nested annotation and overflow at 1,859 in `TypeResolver` (taken from the trial measurement).

### B6.4 — `GroupBy` for the overload groups
Trial `ea1601add` · **Net:** 22 · **Sites:** `DunderSignatureValidator.cs`:28-41,46-71,81

- **Form:** methods without `__init__`, then the constructors, grouped by name.
- **Trap:** the filter stays: `__init__` is also among the methods and would be counted twice. The constructors are the last group. Classes, then structs, then module functions.

### B6.6 — The access level is one expression
Trial `02b044fc1` · **Net:** 23 · **Sites:** `AccessValidator.cs`:130-133,166-175,190-207

- **Form:** `memberSymbol?.ExplicitAccessLevel ?? AccessLevelConventions.FromName(…)`; `FindMemberSymbol` is one coalescing lookup.
- **Trap:** not `Symbol.AccessLevel`: it is mapped to the host, and the symbol is null for properties, events and inherited members.

### B6.7 — Delete `AstTraversalContext`
Trial `82ae38e0f` · **Net:** 87 · **Sites:** `AccessValidator.cs`:36,40-44,49-53,57,61-65,70-74,138-139,149-151; `AstTraversalContext.cs`:1-80; `README.md`:17; `SemanticContext.cs`:159-165

- **Form:** `AccessValidator` keeps the enclosing type in a field and restores it after each of four type bodies. The file, `SemanticContext.Traversal` and one line of `README.md` go (86 lines of C#, one of text).
- **Dead (D7):** the function and loop stacks have no caller in `src/`; only the class stack was used, by this validator.
- **Trap:** the field is reset at the start of `Validate`: a visitor that threw does not restore it, the pipeline goes on after SPY0909 and reuses the validator for the next module.

### B6.8 — One symbol-table constructor of `SemanticContext`
Trial `d02a5d66d` · **Net:** 35 · **Sites:** `SemanticContext.cs`:171-188,219-238

- **Dead (D7):** `CreateForFile` has no caller; without it the internal constructor had one, the public constructor, and is folded into it.

### B6.9 — Dead `SemanticValidatorBase.AddHint`
In W0 (`44380d56d`), counted there.
- **Dead (D7):** every `AddHint` call stands in a class derived from `ValidatingAstWalker`, which has its own.

## FLOW — `match`, `try` order, generators, control flow

### B7.1 — One descendant collector
Trial `041366eaf` · **Net:** 49 · **Sites:** `Parser/Ast/Node.cs` (only added, at 98); `ControlFlowValidator.cs`:43-46,50,68-78; `ExceptHandlerOrderValidator.cs`:27-30,101-111; `ExhaustivenessValidator.cs`:27-30,35,166-186; `MatchArmOrderValidator.cs`:14-17,24,208-225

- **Form:** `Node.FindDescendants(predicate)` in `Parser/Ast/Node.cs`, beside `GetChildNodes`, replaces four private `AstVisitor` classes. `DunderSignatureValidator` holds a fifth: B7.1b, in JOIN.
- **Differs:** three collectors keep two lists, one keeps a subset. Every typed `VisitXxx` of `AstVisitor` ends in `DefaultVisit`, which walks `GetChildNodes`, so both are the same pre-order.
- **Trap:** all statements are reported before all expressions: two `OfType` loops over one list, never one interleaved loop. The home is not `AstHelper.cs`: `EllipsisStubAuthorityConformanceTests` exempts that file by name, so a stub test written into the helper would be unseen there.
- **Scans:** `WithItemReaderConformanceTests`, `WrapperNodeUnwrapConformanceTests`, `EllipsisStubAuthorityConformanceTests` and `DispatchSiteInventoryTests` see a plant in the helper and one in a new caller. **Stack (D10):** fewer frames per tree level than before.

### B7.2 — One rule for the missing cases of a `match`
Trial `da66339d7` · **Net:** 86 · **Sites:** `ExhaustivenessValidator.cs`:2,18-26,31-146,150-164 and +2 of this stack; `Shared/ExhaustivenessHelper.cs`:224-230

- **Form:** `DescribeGap` gives the text or null, the two callers keep severity and code; the missing cases come from a new overload `ExhaustivenessHelper.MissingCases`, which `IsExhaustiveMatch` asks too. The commit holds this file's share of B10.2.
- **Differs:** the noun, the verb phrase for a non-finite type, the severity and the code.
- **Trap:** the total-arm question comes before the finite-type question; names go through `DescribeCase`, or `T | None` prints a sentinel; the hole keeps `GetDisplayName()` (`DiagnosticInterpolationScanTests`).
- **Allocation (D8):** a finite match with an unguarded total arm gains one delegate and loses the case list, the covered set and an empty list.

### B7.3 — One report, one `FindYield`, one member loop in `GeneratorValidator`
Trial `2b4e93f56` · **Net:** 72 · **Sites:** `GeneratorValidator.cs`:36-39,46-51,55-74,85-95,112-172,180-190,200-202,211-221,231-247

- **Form:** `ReportFound(context, found, message, code)`, `FindYield(body)`, `ValidateGeneratorFunctions(body)`; SPY0269 in its own method.
- **Differs:** finder, text and code, which are the arguments.
- **Trap:** SPY0269 follows all member reports of its class, and the last `__iter__` decides. `FindYieldInSuppressingWith` keeps its name and its comment: `WithItemReaderConformanceTests` reads the comment.
- **Census:** none; the default arm of `Validate` stays for its `DispatchSiteInventoryTests` row.

### B7.4 — The set of exhaustive matches is one query
Trial `917d4712c` · **Net:** 21 · **Sites:** `ControlFlowValidator.cs`:4,25-26,30-32,40-42,47-66,88,141 and +3 of this stack

- **Form:** one query to a set; the two null returns go, because the only reader treats an empty set like null. The commit holds this file's share of B10.2.
- **Trap:** reference equality stays (`MatchStatement` is a record). The set is computed before the start line is logged, and that line uses the `context` parameter.

### B7.5 — The return type is asked of the resolver only
Trial `398460073` · **Net:** 12 · **Sites:** `ControlFlowValidator.cs`:112,145-158

- **Dead (D7):** the resolver's first step is the same read of the same `SemanticInfo`.
- **Trap:** the null test stays: the resolver answers `Unknown`, not `Void`, for no annotation.

## NAME — names, unused variables and imports, suppression, transition hints

### B8.1 — One `CheckName` for both naming rules
Trial `992b7864f` · **Net:** 56 · **Sites:** `NamingConventionValidator.cs`:21,48-49,56-57,63-64,70-71,77-78,82-83,91-92,96-97,101-105,114-115,122,126,132-133,139-140,156-157,170-171,182-183,192-193,232-280,312-315,319-326

- **Form:** `CheckName` and `CheckConvention`, called in pairs with equal guards, become one method over `WarnWithSuggestion`. The class summary now says that a name which fails both gets one warning.
- **Differs:** only `CheckConvention` exempted `self` and `cls`; neither holds an underscore, so the other test never fired for them.
- **Trap:** both reports stand at one position with one code and the bag keeps the first, so the underscore report comes first. No `return` after it: the second reaches the raw record, which warm builds replay. The with-target site passes the item's span with the identifier's line.

### B8.2 — `Regex.Replace` for the run of underscores
Trial `aeca34b85` · **Net:** 24 · **Sites:** `NamingConventionValidator.cs`:206-230 and +1 of this stack

- **Form:** `Regex.Replace(name, "_+", "_")` at the only caller, reached only when the report fires.
- **Trap:** leading and trailing runs collapse too. The value travels in the diagnostic's `Data`, which only the recorder and the server show.

### B8.3 — The parameter exemption once
Trial `679b727bd` · **Net:** 58 · **Sites:** `UnusedVariableValidator.cs`:16-19,29-41,46,60-86,126,131-135,154,172-174,199-200,204-208,213-216,222-226,230-231,240-246,263-264,289-293,307-308,319,341-342,357-361,366,371,376,381,386,391,395-396,400-405,409,418-424,429,480,486-491,499-503

- **Form:** seven tests at the defining sites and two saved fields of `UnusedVariableValidator` go; `ReadCollector` receives the dictionary; the body loops are one `CollectFromStatements`.
- **Differs:** the handler and with-target sites never had the test and relied on the final loop.
- **Trap:** nothing leaves the dictionary, so a parameter's entry does not move the others. A `for` target still overwrites an earlier entry with `IsLoopVariable`. A nested function is reported before the outer one.
- **Scans:** `CollectFromStatement` and `CollectDefinitionsFromPattern` keep names and arms: three censuses key them. **Stack (D10):** one frame per nested block. Base and trial both pass 2,775 nested `if`; at 2,850 the parser overflows first (taken from the trial measurement).

### B8.4 — `SuppressionCollector` reads `DecoratorsOf`
Trial `dfaeb4660` · **Net:** 49 · **Sites:** `SuppressionCollector.cs`:105-164

- **Form:** ten overrides become one `VisitStatement` over `LoweringPass.DecoratorsOf`, whose ten arms are the same ten kinds. `DecoratorCoverageTests` holds that list to the AST, so it now covers this walk as well.
- **Trap:** the region is added before the children are visited: region order decides which of two nested suppressors counts as used and the order of SPY0481.
- **Dependency:** the first use of the `Lowering` namespace in `Semantic/`; at the base only Lowering reads Semantic. See the plan's owner decision Q4. The other home, `Parser/Ast/StatementExtensions.cs`, moves the roster row one for one and the scan's file constant, which D3 (d) does not cover.
- **Stack (D10):** measured with B8.3.

### B8.5 — `_enclosingBody` is written and never read
Trial `41523c140` · **Net:** 10 · **Sites:** `TransitionWarningValidator.cs`:93-98,104-108

- **Dead (D7):** private field, three writes and no read in `TransitionWarningValidator`.

### B8.6 — Library calls for surrogates
Trial `f9beb9fd5` · **Net:** 32 · **Sites:** `TransitionWarningValidator.cs`:134,138,185-216

- **Form:** `ContainsAnyInRange('\uD800', '\uDBFF')` and `EnumerateRunes().Count()`.
- **Trap:** not `char.IsSurrogate`: a lone low surrogate stays silent. A lone surrogate counts as one in both forms.
- **Allocation (D8):** one boxed enumerator, only where SPY0470 is reported.

### B8.7 — One walk for a type body
Trial `624ced143` · **Net:** 25 · **Sites:** `BuiltinNameShadowingValidator.cs`:58-74,219-220,230; `TransitionWarningValidator.cs`:57-78

- **Form:** `VisitTypeBody` in `TransitionWarningValidator`; `VisitTypeDeclaration` in `BuiltinNameShadowingValidator` without its closure.
- **Differs:** `base.VisitXDef(node)` is `VisitStatement(node)` for all six kinds.
- **Trap:** the `finally` blocks had no effect: `Validate` resets the depth. Twelve of the lines are layout only.

### B8.8 — Null test, decorator loop, parameter loop once
Trial `35bddd05c` · **Net:** 10 · **Sites:** `UnusedImportValidator.cs`:45,55,107-115,122-125,132-135,143,156-157,164-168,174-175,181-182,188-198,204-212,218,224,232-233,242,260,265,275,280,284

- **Form:** three helpers in `UnusedImportValidator`; the never-read `ImportInfo.LocalName` goes.
- **Differs:** interface, enum, union and variable declarations collect no decorator names, and keep not doing so.
- **Trap:** folding the decorator loop into `VisitStatement` would remove SPY0452 warnings.

## TYPE — variance, enums, module level, declaration position, source generators

### B9.1 — One "variance not allowed" report
Trial `c485bec9c` · **Net:** 20 · **Sites:** `VarianceValidator.cs`:46,50,91,117-140,147

- **Differs:** the host words, now an argument.
- **Trap:** the two walks stay two. Kind and name are separate arguments, or every function builds a string.

### B9.2 — One signature rule
Trial `7b45265e5` · **Net:** 21 · **Sites:** `VarianceValidator.cs`:54,161-183,187-209

- **Form:** `CheckSignature`: parameters contravariant, return covariant.
- **Trap:** the `self` filter stays with the interface caller: a delegate's parameter named `self` is reported today. Parameters before the return type.
- **Allocation (D8):** one iterator and one boxed parameter array, only for an interface or delegate that declares a variant parameter.

### B9.3 — `LookupTypeParameterVariances` goes
Trial `cde241bf2` · **Net:** 28 · **Sites:** `VarianceValidator.cs`:333-338,346,350,358-359,372-396

- **Form:** the loop reads the symbol's own `TypeParameters`; the copied array and one test that cannot fail go.
- **Dead (D7):** the only caller of `RecurseIntoGenericTypeArguments` has tested that there are type arguments.
- **Scans:** `N6LookupCensus` still counts one `LookupType` in the file; a second one planted is red.

### B9.4 — `ModuleLevelValidator`: thirteen labels that repeat the default arm
Trial `75ba61efa` · **Net:** 20 · **Sites:** `ModuleLevelValidator.cs`:101-117,125,152-160

- **Differs:** nothing: both arms add the statement; `match`, `yield` and `defer` were already in the default arm.
- **Trap:** the empty arms for events, `global` and `nonlocal` stay, or they become SPY0340.
- **Census:** (c) the row of `ModuleLevelValidator.Validate` leaves `DeclarationStatementDispatchTests.Sites`: it no longer names `PassStatement`. `ReadPositionRoster` reads fewer labels here ("Scans" above).

### B9.5 — One SPY0708 report
Trial `e62cc191a` · **Net:** 13 · **Sites:** `DeclarationPositionValidator.cs`:280-295,299-304,329-332,385-399

- **Form:** `RefusePosition(stmt, message)`.
- **Trap:** the reports with SPY0212 and SPY0204 stay out: they point at the name token and carry no span.

### B9.7 — The name-token position from `DeclarationPosition.Of`
Trial `6745e826c` · **Net:** 11 · **Sites:** `SourceGeneratorValidator.cs`:55,67-69,99-106,125-132,140-148,169-176,206-213

- **Form:** `ReportAtName(context, declaration, message, code)` for five reports of `SourceGeneratorValidator`.
- **Differs:** the copies tested line and column one by one; the parser sets both from one token, so they agree on every parsed tree. A tree built by hand without a position would report null instead of 0; none reaches this helper.
- **Trap:** the two parameter reports keep their own position.

### B9.8 — One SPY0253 report
Trial `7d7fcfcbd` · **Net:** 10 · **Sites:** `EnumRulesValidator.cs`:43-48,56-63,73-78,83

- **Form:** `RefuseMember(member, message)`; `EnumMember` is no `Node`, so the W0 overload does not fit.
- **Trap:** both `continue`s stay: an invalid member must not become the reference type.

## JOIN — commits that need two groups

### B2.5 — One spelling of a CLR import's namespace
Trial `f9ee60a81` · **Net:** 12 · **Sites:** `DecoratorValidator.BracketAttributes.cs`:61,95-107; `UnusedImportValidator.cs`:71,83

- **Form:** `DecoratorValidator.ConvertModuleNameToNamespace` goes; `CollectImportedClrNamespaces` and `UnusedImportValidator` call `ModuleIdentifiers.DottedModulePath`. **After:** DECO and NAME.
- **Differs:** nothing: the two bodies are one expression.
- **Trap:** both callers in one commit: they are the two sides of the bracket-attribute import match (#1429).
- **To fix:** the reworded comment at `UnusedImportValidator.cs:73` of the trial tree ("an import with the same is used") does not say what is the same. Say: an import is used when its namespace, spelled by `DottedModulePath`, is one a bracket attribute resolved through (#1429). A comment only.

### B7.1b — The fifth descendant collector
Trial `e40913436` · **Net:** 20 · **Sites:** `DunderSignatureValidator.cs`:24-27,35,127-145

- **Form:** the private `ClassCollector` of `DunderSignatureValidator` becomes `Node.FindDescendants`. **After:** SIGB (B6.4 and B10.1 edit the file) and B7.1.
- **Trap:** all classes before all structs, each in pre-order.

## WIDE — one form over the directory, one commit per group

### B10.1 — Report overloads that take the node
- **Form:** W0 (`44380d56d`) adds `AddError` and `AddWarning` with `(context, message, Node at, string code)` to `SemanticValidatorBase` and `(message, Node at, string code)`, with `AddHint`, to `ValidatingAstWalker`. Each group then converts its calls, last in its stack. `Decorator` is no `Node`: `DecoratorValidator` has a private pair of its own.
- **Sites:** only calls whose line, column and span come from one expression. A report at a name token, a parameter, an enum member, an observer or with a fallback span stays as it is.
- **Trap:** `code:` is written by name in every call: `ClrMethodGroupSpy0336` in `ClrMemberFidelityMatrixTests` counts that text, and a positional code would hide a site from it. The overload reads `LineStart` and `ColumnStart`, never `ILocatable.StartLine`, which turns 0 into null.
- **Scans:** `DiagnosticInterpolationScanTests` and `DiagnosticCodeEmissionSiteTests` see a plant in the arguments of a node-overload call.
- **Commits:**
  - DECO `a34af7eee`, net 171: `DecoratorValidator.BracketAttributes.cs`:196-201; `DecoratorValidator.Caching.cs`:29-32,50-53,66-69,105-108,114-117,133-136; `DecoratorValidator.DataStructures.cs`:27-30,49-52,63-66,72-75,89-92,99-102,121-124,132-135,144-147,157-160,168-171,179-182,199-202; `DecoratorValidator.Modifiers.cs`:35-38,48-51,79-82,96-99,137-140,198-201,213-216 and +4 of this stack; `DecoratorValidator.Tests.cs`:32-35,49-52,62-65,71-74,102-105,130-133,153-156,173-176,186-189,213-216,227-230,266,275-278,286-289,299-302,348-351,368-371,381-384,393-396,406-409,483-486,510-513 and +7 of this stack; `DecoratorValidator.cs`:237-240,259-262,288-291,345,355-358,396-399,435-438,467-470 and +3 of this stack
  - MEMB `b7f1e286d`, net 36: `EventValidator.cs`:237-239,294-296,303-305,325-327,391-393; `FinalFieldValidator.cs`:165-167; `FrozenDataclassValidator.cs`:125-127; `PropertyValidator.cs`:217-219,310-312,324-326,340-342,407-409,505-507,519-521,542-544,749-751,767-769,910-912
  - CONST `efb16810d`, net 5: `ConstantPositionValidator.cs`:830,842-843 and +5 of this stack
  - SIGA `f78b18820`, net 10: `EqualityContractValidator.cs`:71-73,84-86,96-98; `OperatorValidator.cs`:250-251; `ProtocolValidator.cs`:169-172
  - SIGB `01be19c75`, net 39: `AccessValidator.cs`:104-105; `ConversionOperatorValidator.cs`:44-46,55-57,69-71,81-83; `DunderInvocationValidator.cs`:56-58,65-67,97-99; `SignatureValidator.cs`:125-127,187-189,260-262,303-305,327-328,351-352,360-361,523-524,585-586,600-601,612-613; `StructRulesValidator.cs`:66-69,105-108,233-236
  - FLOW `4eef0c1a3`, net 23: `ControlFlowValidator.cs`:106-108,120-121,132-134; `DefiniteAssignmentValidator.cs`:70-72; `ExceptHandlerOrderValidator.cs`:86-88; `ExhaustivenessValidator.cs`:86,92,131-134 and +4 of this stack; `GeneratorValidator.cs`:79-81,106-108 and +1 of this stack; `MatchArmOrderValidator.cs`:70-72,115-117
  - NAME `5b9020ea5`, net 6: `TransitionWarningValidator.cs`:147-149,246-248,378-380
  - TYPE `f196ef8d5`, net 24: `BodylessSyntaxValidator.cs`:56-59; `CircularImportUsageValidator.cs`:91-93; `DeclarationPositionValidator.cs`:394,398 and +4 of this stack; `ModuleLevelValidator.cs`:136-137,144-147,172-173 and +2 of this stack; `MustUseValidator.cs`:30-35; `TypeBodyStatementValidator.cs`:76-81; `VarianceValidator.cs`:267-271,277-279,285-287

### B10.2 — Read the logger from the context
- **Form:** 17 validators copied `context.Logger` into a field. The field goes, and the `Validate` overrides of `EnumRulesValidator`, `StructRulesValidator` and `InterfaceImplementationValidator` that only set it.
- **Trap:** inside `Validate` use the parameter: `Context` is set by `base.Validate`. The line, its text and its place stay: the recorder compares the log.
- **Commits:**
  - DECO `3d7742959`, net 4: `DecoratorValidator.cs`:4,24-25,49-50,343
  - MEMB `48a239bb0`, net 14: `EventValidator.cs`:3,25,31-32; `FinalFieldValidator.cs`:2,25-30; `FrozenDataclassValidator.cs`:2,36-41; `PropertyValidator.cs`:4,33,39-40
  - CONST `9097e8b67`, net 4: `ConstantPositionValidator.cs`:3,32-37
  - SIGA `08a57a264`, net 7: `OperatorValidator.cs`:3,23-28; `ProtocolValidator.cs`:3,26,35-36
  - SIGB `8af07b2c0`, net 16: `AccessValidator.cs`:3,24-29; `SignatureValidator.cs`:3,21,27-28,77,95; `StructRulesValidator.cs`:3,20-27,176
  - TYPE `2f0297129`, net 16: `EnumRulesValidator.cs`:2,19-26,35; `ModuleLevelValidator.cs`:3,29,35-36; `SourceGeneratorValidator.cs`:2,48-53
Also in B6.5, B7.2 and B7.4, for the file each edits.

## Dropped after a trial or a verdict

| Id | What | Why not |
|---|---|---|
| B1.6 | fold `IIrPass` into `IrTreeRewriter` | a design choice, not a repeated rule: the class says it is deliberately not the interface, and #2734 names it |
| B1.9 | the unread `symbolTable` parameter of `LoweringPass.Lower` | needs two edits in the test helper `EmitterTestPipeline.cs`: Q1. Its third part, `AsVar`, is in B1.2 |
| B2.9 | one ".NET framework module" prefix rule for the validator and the emitter | in `Shared/` it would silently leave three scans that read `CodeGen/` (`EmitterBannedTokenScanTests`, `EmitterCarrierOnlyConformanceTests`, `LayoutFactConsumerScanTests`) |
| B3.8 | one SPY0420 report for both directions | 8 lines |
| B4.3 | the operator rule of `ConstantDefaultClassifier.Classify` once | one stack frame more per nesting level: base passes 10,000 operands and overflows at 10,500, the trial passes 8,000 and overflows at 8,500 (class #2876) |
| B4.6 | one slot report in `ConstantPositionValidator` | 6 lines after the trial |
| B7.6 | half a condition in `MatchArmOrderValidator` | 2 lines |
| B9.6 | two guards in `DeclarationPositionValidator` that cannot fire | 3 lines |
| B9.9 | `MemberClassification.HasAbstractDecorator` in `AbstractMemberValidator` | 3 lines |
| larger B3.2 | `OfType<EventDef>()` for two switches with one arm | leaves two facts of `MemberKindValidatorTotalityTests` without a switch: Q2 |
| larger B3.5 | one enumerator for events and properties at any depth | two facts would become one: Q3 |

## Looked alike, and are not the same rule

Do not propose these again without new evidence. Each is a reviewer's reading at 025d763b8.

- **Body walks.** `PropertyValidator.GetChildStatements` has `match` and `defer` and no nested function; the one `FinalFieldValidator` and `FrozenDataclassValidator` share is the reverse. `StatementWalker` descends into other parts again. A merge changes which stores are reported.
- **Field assignment.** `PropertyValidator.CollectGuaranteedSelfAssignments` and `MustAssignDataflow.RunFixpoint` differ in three ways: a block reached only through a suppressing `with`, the scope of a `with` target, and an exit that is never reached. Possible only after the defects are ruled.
- **Target names.** The walks in `LocalNameCollisionValidator`, `NamingConventionValidator`, `UnusedVariableValidator`, `WalrusPositionValidator` and the emitter differ in star, list and parenthesised targets and in the position they report.
- **Dunder names.** `NamingConventionValidator` asks for more than 4 characters, `DunderDetector.IsDunderMethod` for more than 5.
- **Hierarchy.** `AccessValidator.IsInHierarchy` is not `TypeHierarchyService.InheritsFrom`, which also accepts interfaces. `FindMember` has no arm for events, so an event lookup through it finds nothing.
- **Admission tables.** `ConstantDefaultClassifier`'s parameter table and `IsAdmittedForFolding` list the same nine kinds today and answer two questions.
- **Const lookups.** `ResolveConstSymbol`, `ConstEligibility.ResolvesToCompileTimeConst` and `ClassifyBound` have different fallbacks. The two `DenotedType` helpers know different symbols.
- **Default names in a default value.** `CollectIdentifierNamesInto` as a full tree walk would refuse valid defaults.
- **`__format__` and `__exit__`.** One reads the resolved type (#2009), the other the annotation's text.
- **Decorator refusals.** `@deprecated` and `@suppress` report one error at the decorator, `@skip_if` counts two arguments, `@dataclass` reports only the first: different codes, texts and counts.
- **`with` lowering.** `LowerWithStatement` through `LowerChildren` would need a new exemption in `WithItemReaderConformanceTests`.
- **`match` arms.** The two loops of `MatchArmOrderValidator` cannot merge without moving reports.
- **Kept though unused in production.** `ValidationPipeline.AddValidators` and `RemoveValidator`, `ValidationPipelineFactory.CreateMinimal` and `CreateFast`, `SemanticContext.Services` and `ClrCache`: tests use them. `SemanticContext.Features`: its comment says why. `SourceGeneratorValidator`'s SPY0447: a unit test injects its case (#2287).
- **Left with three forms each.** "Report at something that is no node" is private in `DecoratorValidator`, `EnumRulesValidator` and `ConstantPositionValidator`: the types share no base.

## Stale comments that stay

False or outdated at 025d763b8 and still there in the trial tree, checked by text. Changing them is not a candidate; the slice that edits the member may. Paths as above.

- `Lowering/LoweringPass.cs:24-29` (the pass emits only wrappers), `:44-45` (later phases read `symbolTable`); `Lowering/IrExpressions.cs:147-148` and `Lowering/IrStatements.cs:59-63` (tables that do not exist); `Lowering/LoweringPass.Comprehensions.cs:103-106` (omits `frozenset`); `Project/ProjectCompiler.CodeGen.cs:260-268` (no pass registered: three are).
- `CodeGen/RoslynEmitter.Expressions.cs:994` (a line number), `CodeGen/RoslynEmitter.Expressions.Access.cs:2177-2182` (a null strategy); `Parser/Ast/Expression.cs:445` (single identifier only); `Semantic/SemanticInfo.cs:148-149` (the emitter reads `CrossesMatch`).
- Order numbers that speak of type checking as 300: `ConstantPositionValidator.cs:30`, `SignatureValidator.cs:13-19`, `ControlFlowValidator.cs:23`, `ISemanticValidator.cs:25`, `SourceGeneratorValidator.cs:26-28`. The whole pipeline runs after the type checker.
- `DecoratorValidator.cs:12-14`, `:246`, `:266-269`; `DecoratorValidator.Tests.cs:551-554`; `DecoratorValidator.DataStructures.cs:7-9`: incomplete or on the wrong member.
- `PropertyValidator.cs:49-55` (module properties are not visited: they are), `:189-191`, `:656` (rule 9); `EventValidator.cs:17`, `:106-126` (two summaries, one for a parameter that is gone).
- `ConstantDefaultClassifier.cs:68`, `:241-243`; `ConstantPositionValidator.cs:158`; `OperatorValidator.cs:12`, `:118` (SPY0403 for SPY0404); `GeneratorValidator.cs:8-22` (SPY0703 is missing from the list).
- `VarianceValidator.cs:309-310` (two labels swapped), `:352`; `AccessValidator.cs:15-17` (a "legacy version" that is gone), `:187`; `UnusedVariableValidator.cs:303`; `NamingConventionValidator.cs:22-23`; `TransitionWarningValidator.cs:43-48`; `SemanticContext.cs:32-33` (four consumers, not three); `ExhaustivenessValidator.cs:9`.
- `README.md` of the directory: `InterfaceConflictValidator.cs` does not exist, `OperatorValidator` has order 501, the sample validator has an old signature.

## Seen for the other slices

Not candidates yet: no skeptic has read them. "Checked" means that the cited lines were read at 025d763b8 for this file; the rest is a reviewer's reading.

**Slices 2 and 3 (`TypeChecker*.cs`)**

- Checked: `TypeChecker.Utilities.cs:2862-2869`, `CollectAllInterfaces` copies the set of `TypeHierarchyService.GetAllInterfaces`; its one caller is `TypeChecker.Statements.cs:2646`. About 15 lines. `InterfaceImplementationValidator` had the same copy (B6.5).
- Checked: `TypeChecker.Expressions.Operators.cs:1808-1811` and `TypeInferenceService.cs:705-708` are one private `IsComparisonOperator`; `TypeInferenceService.cs:247` spells the list again.
- Checked: `TypeChecker.N6Declarations.cs:780-806`, `:822-849` and `FunctionBlockBindings.cs:151-174` decompose a store target into the five kinds of B4.4's `StoreTargetParts`, in the same order. That method is private in a validator; a shared home is a question of its own.
- Checked: `Pretty/UnparseVisitor.cs:818` (`BinaryOperatorText`) and `TypeChecker.Expressions.Operators.cs:3214` (`GetOperatorSymbol`) are the same kind of table. After B5.1 `OperatorValidator` uses the latter.
- Reading: "implement it with the same spelling" is written five times over `TypeChecker.Definitions.cs`, `EventValidator.cs`, `PropertyValidator.cs` and `InterfaceImplementationValidator.cs`. `TypeChecker.Expressions.Access.Calls.cs:2912` and `TypeChecker.Utilities.cs:3121` walk `BaseType` by hand.

**Slice 4 (the rest of `Semantic/`)**

- Checked: `Pretty/UnparseVisitor.cs:177-190` lists the ten kinds of `LoweringPass.DecoratorsOf`, with `default` for the rest; its callers test `IsDefaultOrEmpty`. If the shared list then moves to `Parser/Ast/StatementExtensions.cs`, two roster rows become one, which D3 (d) allows, and the dependency of B8.4 on `Lowering` goes (Q4). `NameResolver.Declarations.cs:670-686` is a third list, of the type kinds only.
- Checked: `ConstEligibility.cs:307-311` and `:342-346` make one four-argument call twice; `:812-813` is an overload that only passes null; `GetVariableType` at `:864` is a rule `ConstantPositionValidator` spells too.
- Checked: `CodeGen/RoslynEmitter.CompilationUnit.cs:490-505` and `DecoratorValidator.BracketAttributes.cs` hold the same six prefixes (B2.9).
- Reading: `ProtocolMembership.cs` walks `BaseType` without the visited set that `TypeHierarchyService.GetAllBaseTypes` has. The gap of two shift operators in `OverloadIndexBuilder.ClrOperatorToDunder` is a question of behaviour.

**For every later slice**

- The recorder writes stores and fields under their own names. A slice that renames or moves one sees a difference in every input that fills it, and its plan must say how such a commit is compared.
- Two scans of a helper's callers do not exist (the table above). A slice that merges walks of nested bodies should plant a caller first.
- `ReadPositionRoster_StatementSubclasses_MatchModuleLevelValidator` does not read a default arm (#2457).
- `SwitchArmScan` reads arms by name and method: moving a switch means re-pointing a fact, which D3 does not cover.
- The recorder needs new wrong programs for the reports of the type checker; the reach list of T1 covers `Semantic/Validation/` only.
