# Notes for plan-fc5ee1 — CodeGen simplification: the work list

NOT a plan. This is the work list `docs/process/plans/plan-fc5ee1.md` decides over: 98 candidates, each proposed by a read-only reviewer, attacked by a skeptic, and re-read against the plan's decisions D1 to D9 and the sources @ 36edef5c3 on 2026-12-23. The sections "The recorder (T1)" and "Reach (D2)" are rules of the plan, kept here for length. Every scheduled candidate was applied to a scratch copy, in groups, and compared with the base: 0 differing inputs (K3 and K6 as text only). The groups were never built together (T3b). The forms of EXPR-4, MEMBERS-16 and MEMBERS-22 written here are later than those copies: they were read and measured for allocation, not built in the compiler.

Status: `LAND` 49, `NARROW` 19 (do the form as written here), `IN` 22 (lands in the class or candidate named), `DROP` 8. Line figures are estimates, except the classes' (measured on those copies).

Fields. **Form**: what to implement. **Sites**: line ranges @ 36edef5c3; paths are relative to `src/Sharpy.Compiler/CodeGen/`, and "Assignments", "ControlFlow", "Unpacking", "Statements" are the `RoslynEmitter.Statements*.cs` partials. **Differs**: what the copies do differently and the commit body answers (D4); where the copies are not the same text (EXPR-6, EXPR-7, EXPR-24, MEMBERS-7, MEMBERS-11, MEMBERS-20) it argues from the source (D9). **Trap**: the input for which a careless form changes output. **Census**: each edit with its letter in D3. **Probe**: what the probe programs must reach, with the configuration: [exe], [host] test host, [library], [project], [stdlib] imports a stdlib module, [synthetic] trees only. **After**: what must land first.

## Order

One serial lane; each line is the order of its commits. It satisfies every **After** line below. A commit re-reads its Sites first: earlier commits move lines. A census value is measured at the commit, not copied from here, when two candidates touch one row.

1. **Phase 2, dead code (T4):** MEMBERS-1, DECL-12, DECL-2, MEMBERS-19, DECL-10, STMT-15, EXPR-8, EXPR-26, MEMBERS-18, MEMBERS-5, OPS-1, then the comment commit.
2. **Phase 3, classes (T6):** K2, K3, K4, K5, K6, K7.
3. **Phase 4, operators:** OPS-3, OPS-2, OPS-4, OPS-13.
4. **Phase 4, patterns:** OPS-8, OPS-11, OPS-9.
5. **Phase 4, statements:** STMT-2, STMT-3, STMT-8, STMT-9, STMT-10, STMT-11, EXPR-6, STMT-6, STMT-7, STMT-12, STMT-13, STMT-5, STMT-4, DECL-19.
6. **Phase 4, expressions:** EXPR-20, EXPR-21, EXPR-1, EXPR-11, EXPR-10, EXPR-3, EXPR-4, EXPR-22, EXPR-15, EXPR-16, EXPR-14, EXPR-7, EXPR-9, EXPR-24, EXPR-25.
7. **Phase 4, modules and types:** DECL-14, DECL-15, DECL-16, DECL-4, DECL-6, DECL-9, DECL-13, DECL-7.
8. **Phase 4, class members:** MEMBERS-2, MEMBERS-6, MEMBERS-7, MEMBERS-8, MEMBERS-10, MEMBERS-11, MEMBERS-12, MEMBERS-13, MEMBERS-20, MEMBERS-22.
9. **Phase 4, type mapper:** MEMBERS-17, MEMBERS-16.
10. **Phase 4, precedence:** OPS-12.

Dropped: DECL-11, DECL-18, MEMBERS-21, EXPR-13, EXPR-17, EXPR-18, EXPR-19, EXPR-23.

## Census list

A census is a test class that opens `src/Sharpy.Compiler/CodeGen/` source. The command below prints 98 files (95 classes); the 43 in the table are those that opened a `CodeGen/` file when run against a copy whose `CodeGen/` files could not be read. A class the command newly prints is on the list until shown to read something else.

```bash
git grep -lE '\*\.cs"|^[^/]*"[^"]*(CodeGen/|RoslynEmitter[A-Za-z.]*\.cs|TypeSyntaxMapper\.cs|CodeGenContext\.cs)|^[^/]*"CodeGen"|DispatchSiteScan\.|ScanDispatchSites' \
  -- 'src/*Tests*/*.cs' src/Sharpy.TestInfrastructure
```

"Both": an extra site and a vanished one are each red. "Up": only a new one is.

| # | Class | What it pins about CodeGen/ | Data | Both ways |
|---|---|---|---|---|
| 1 | CodeGen/EmitterAnnotationRederivationScan | no annotation re-derivation in ClassMembers.Iterators.cs, ClassMembers.cs; positive control: exactly 6 sites in Operators.cs (`ControlSiteCount`) | constants | both (count) |
| 2 | CodeGen/EmitterBannedTokenScan | 5 substrings and 2 chain walks in all *.cs; 14 same-file call walks from (file, method) roots | InlineData | up; a renamed or moved ROOT is red; a moved CALLEE is silent |
| 3 | CodeGen/EmitterCarrierOnlyConformance | (file, kind, name) inspection counts; type names; 4 catalogs still named; ForIr calls | `CodeGen/emitter-inspection-allowlist.txt` | both |
| 4 | CodeGen/EmitterConstEmissionSeamConformance | 3 `Token(SyntaxKind.ConstKeyword)` lines, each within 20 lines below `IsCompileTimeConstant` | constant | both |
| 5 | CodeGen/EmitterLocalStateScan | deleted state tokens stay deleted | in class | up |
| 6 | CodeGen/EmitterParameterDefaultSeamConformance | `WithDefault(` sites: 5 seam, 4 null-sentinel, 0 other; seam helper defined once | constants | both |
| 7 | CodeGen/EmitterTypeAnnotationConsumption | `MapType` calls in Expression/Pattern-returning methods of `RoslynEmitter.Expressions*`/`.Patterns*` per file | `src/Sharpy.Compiler/CodeGen/emitter-annotation-consumption-allowlist.txt` | both |
| 8 | CodeGen/GlobalQualifiedNameConformance | no raw `ParseName(`/`ParseTypeName(`/`"global::` outside the marked lines of the file named `RoslynEmitter.cs` | marker | up |
| 9 | CodeGen/IrWrappedElementLookThrough | the set of IR kinds read by `IrNodeFor<T>` | in class | both |
| 10 | CodeGen/LayoutFactConsumerScan | 17 layout-fact readers and 7 routes keyed (file, member, fact) | constants + roster | both |
| 11 | CodeGen/ModuleCalleeQualificationMatrix | every `NameCasing.ResolveMethod` and `QualifyModuleMember` family site keyed file::member | rosters | both |
| 12 | CodeGen/StructHostMemberMatrix | one `AccessLevelConventions.FromName(`, in RoslynEmitter.cs, inside a `private static SyntaxKind` helper | in class | both |
| 13 | Conformance/CompilerOptionsSeamConformance | whole compiler: options construction sites | rosters | both |
| 14 | Conformance/DeclarationStatementDispatch | members naming `PassStatement`, keyed file::member (3 emitter rows) | roster | both |
| 15 | Conformance/EmitterDiagnosticLocationRoster | 24 reporting sites; 5 helper definitions keyed file/method | constants | both |
| 16 | Conformance/InitializerDependencyDifferential (partial, .Locations.cs) | methods that call the store seam; `GenerateStore` arms | axes | both |
| 17 | Conformance/NameResolutionDifferential (partial, .N6LookupCensus.cs, .Rosters.cs) | symbol-lookup sites by file[:member][(arg)] with counts; binder sites | rosters | both |
| 18 | Conformance/OperandOrderEntryPointTotality | methods with 2+ `GenerateExpression` calls (or one in a loop), keyed by method name | ExemptSites | both |
| 19 | Conformance/ProcessWideResolutionScan | whole compiler: process-wide CLR lookups (10) | rosters | both |
| 20 | Conformance/QualifiedBareSpellingConformance | whole compiler: conversion-resolver call sites | in class | up |
| 21 | Conformance/ScopeMeaningDifferential (partial, .Readers.cs) | whole compiler: classifier callers | roster | both |
| 22 | Conformance/SinkPushingTotality | conditional-construct factory calls keyed method/kind | ExemptSites | both |
| 23 | Conformance/WithItemReaderConformance | whole compiler + LSP: `WithItem` readers | in class | up, with known-site controls |
| 24 | Diagnostics/DiagnosticCodeEmissionSite | whole compiler: every active code has an emission site | none | down (last mention deleted) |
| 25 | Infrastructure/AstConstructionCensus | semantic walk of the whole compiler: AST construction, 0 unresolved | rosters | both |
| 26 | Infrastructure/DispatchSiteInventory | every AST/IR type switch keyed file::Type.Member | roster | both |
| 27 | Infrastructure/DispatchSiteScan | semantic walk: 0 unresolved; named sites present | named keys | both |
| 28 | Infrastructure/SourceGlobConformance | no raw file enumeration | in class | up |
| 29 | Parser/EllipsisStubAuthorityConformance | `EllipsisLiteral` dispatch, keyed `file :: member` (2 emitter rows) | Allowlist | both |
| 30 | Parser/WrapperNodeUnwrapConformance | import dispatch, keyed `file :: member` (1 emitter row) | Allowlist | up |
| 31 | Project/DotnetLaunchSiteTotality | whole repo: the dotnet file name | in class | up |
| 32 | Project/MasterRegistryImmutability | whole compiler: parameter element writes | in class | up (a compiler-source count control) |
| 33 | Project/ModulePathAuthority | no module-path derivation in CodeGen; `TypeSyntaxMapper.cs` exists once | in class | up |
| 34 | Semantic/BestCommonTypeMatrix | whole compiler: named checks have callers | InlineData | down |
| 35 | Semantic/BuiltinTypeNameComparisonScan | string compares of builtin names keyed file::member (1 emitter row: Expressions.Access.Calls.cs::ApplyArrayBridge) | Allowlist | both |
| 36 | Semantic/CallTargetSeamConformance | whole compiler: `SetCallTarget` writers | in class | up |
| 37 | Semantic/ComprehensionClauseDispatchTotality | clause switches of `GenerateDictSpreadComprehension` and `GenerateImperativeComprehension` in Expressions.Comprehensions.cs; the latter exactly 2 switch statements | constants | both |
| 38 | Semantic/ExplicitInterfaceKeyCensus | by-name property lookups; one line-exact exemption `RoslynEmitter.ModuleClass.cs:135` | Exemptions | both |
| 39 | Semantic/ImportBindingSeamCensus | whole compiler: 4 `BindImportName` sites | constant | both |
| 40 | Semantic/ModuleExportsMirrorConformance | whole compiler + LSP: export lookups | allowlists | up |
| 41 | Semantic/N6StoreSeamInventory | whole compiler: store-seam askers | rosters | both |
| 42 | Semantic/SemanticDisplayKeyScan | no `GetDisplayName()` as a key in CodeGen | none | up |
| 43 | Shared/LiteralValueClassifier | no literal-kind switch arm in ClassMembers.LruCache.cs | InlineData | up |

`Conformance/CorpusPinInventoryTests` quotes integer pins of corpus-reading test files, `ReaderCount` of row 10 among them: changing that constant re-quotes its row.

### What a move can lose without a red

1. `EmitterBannedTokenScanTests` walks calls from 14 roots inside the root's own file. A body moved to any other file is no longer walked (measured: a planted banned decision is red in `RoslynEmitter.Operators.cs` and green in another file). Walked files: `Expressions.Access`, `Expressions.Operators`, `Operators`, `Statements`, `Statements.Assignments`, `Statements.ControlFlow`, `Expressions.Comprehensions`, `TypeDeclarations`. A moved body that holds none of the walk's tokens (its list at lines 291-304, `typeof`, `LookupSymbol`, `GetCallTarget`) loses nothing.
2. `SinkPushingTotalityTests` reads the literal kind in `BinaryExpression(SyntaxKind.X, ...)`. A helper that takes the kind as a parameter hides `LogicalAnd`, `LogicalOr` and `Coalesce` sites. Keep the literal at the call.
3. A helper that builds an `if`, a conditional or a lambda from finished syntax is a new key there. It is allowed only as a D3 (d) re-key.
4. The inspection scanner counts names: a parameter typed as a symbol or semantic type, `TaskType()`, `NullableType(...)`, or `x => x.Name == y` counts in the helper's file. The class-qualified `RoslynEmitter.TaskType()` is not counted, which is a hole, not a permit.

## Commands

**Per-commit filter** (74 classes; 1,401 passed, 0 failed, 0 skipped, 3 min 34 s @ 36edef5c3). Build `src/Sharpy.Compiler.Tests` first: the emitter tests run the DLL that was last built. T1's class joins the list when it lands. MEMBERS-16 and MEMBERS-18 also run `FullyQualifiedName~.TypeSyntaxMapperTests.` with their commit.

```
(FullyQualifiedName~.EmitterAnnotationRederivationScanTests.|FullyQualifiedName~.EmitterBannedTokenScanTests.|FullyQualifiedName~.EmitterCarrierOnlyConformanceTests.|FullyQualifiedName~.EmitterConstEmissionSeamConformanceTests.|FullyQualifiedName~.EmitterLocalStateScanTests.|FullyQualifiedName~.EmitterParameterDefaultSeamConformanceTests.|FullyQualifiedName~.EmitterTypeAnnotationConsumptionTests.|FullyQualifiedName~.GlobalQualifiedNameConformanceTests.|FullyQualifiedName~.IrWrappedElementLookThroughTests.|FullyQualifiedName~.LayoutFactConsumerScanTests.|FullyQualifiedName~.ModuleCalleeQualificationMatrixTests.|FullyQualifiedName~.StructHostMemberMatrixTests.|FullyQualifiedName~.CompilerOptionsSeamConformanceTests.|FullyQualifiedName~.DeclarationStatementDispatchTests.|FullyQualifiedName~.EmitterDiagnosticLocationRosterTests.|FullyQualifiedName~.InitializerDependencyDifferentialTests.|FullyQualifiedName~.NameResolutionDifferentialTests.|FullyQualifiedName~.OperandOrderEntryPointTotalityTests.|FullyQualifiedName~.ProcessWideResolutionScanTests.|FullyQualifiedName~.QualifiedBareSpellingConformanceTests.|FullyQualifiedName~.ScopeMeaningDifferentialTests.|FullyQualifiedName~.SinkPushingTotalityTests.|FullyQualifiedName~.WithItemReaderConformanceTests.|FullyQualifiedName~.DiagnosticCodeEmissionSiteTests.|FullyQualifiedName~.AstConstructionCensusTests.|FullyQualifiedName~.DispatchSiteInventoryTests.|FullyQualifiedName~.DispatchSiteScanTests.|FullyQualifiedName~.SourceGlobConformanceTests.|FullyQualifiedName~.EllipsisStubAuthorityConformanceTests.|FullyQualifiedName~.WrapperNodeUnwrapConformanceTests.|FullyQualifiedName~.DotnetLaunchSiteTotalityTests.|FullyQualifiedName~.MasterRegistryImmutabilityTests.|FullyQualifiedName~.ModulePathAuthorityTests.|FullyQualifiedName~.BestCommonTypeMatrixTests.|FullyQualifiedName~.BuiltinTypeNameComparisonScanTests.|FullyQualifiedName~.CallTargetSeamConformanceTests.|FullyQualifiedName~.ComprehensionClauseDispatchTotalityTests.|FullyQualifiedName~.ExplicitInterfaceKeyCensusTests.|FullyQualifiedName~.ImportBindingSeamCensusTests.|FullyQualifiedName~.ModuleExportsMirrorConformanceTests.|FullyQualifiedName~.N6StoreSeamInventoryTests.|FullyQualifiedName~.SemanticDisplayKeyScanTests.|FullyQualifiedName~.LiteralValueClassifierTests.|FullyQualifiedName~.EmitterTestPipelineConformanceTests.|FullyQualifiedName~.RoslynEmitterDefinitionTests.|FullyQualifiedName~.RoslynEmitterExpressionTests.|FullyQualifiedName~.RoslynEmitterFactSwitchTests.|FullyQualifiedName~.RoslynEmitterFactoryTests.|FullyQualifiedName~.RoslynEmitterIntegrationTests.|FullyQualifiedName~.RoslynEmitterInterfaceTests.|FullyQualifiedName~.RoslynEmitterModuleTests.|FullyQualifiedName~.RoslynEmitterNamespaceTests.|FullyQualifiedName~.RoslynEmitterOperatorLoweringTests.|FullyQualifiedName~.RoslynEmitterOperatorTests.|FullyQualifiedName~.RoslynEmitterStatementTests.|FullyQualifiedName~.UnrecognizedStatementDiagnosticTests.|FullyQualifiedName~.EmittedTreePrecedenceTests.|FullyQualifiedName~.EmittedTreePrecedenceSeamTests.|FullyQualifiedName~.CodeEmitterFactoryTests.|FullyQualifiedName~.ProjectCompilerCodeGenTests.|FullyQualifiedName~.EmitterMigrationTests.|FullyQualifiedName~.EventStubEmissionTests.|FullyQualifiedName~.LineDirectiveTests.|FullyQualifiedName~.MethodGroupArgumentTests.|FullyQualifiedName~.NamespaceLevelTypesTests.|FullyQualifiedName~.OptionalResultCodeGenTests.|FullyQualifiedName~.RequiredIrNodeReadTests.|FullyQualifiedName~.RoslynEmitterAbstractTests.|FullyQualifiedName~.RoslynEmitterPropertyTests.|FullyQualifiedName~.SharpyNameStampTests.|FullyQualifiedName~.TupleBoolEmitTests.|FullyQualifiedName~.AttributeDocTriviaTests.|FullyQualifiedName~.EmittedOptionalConstructionConformanceTests.|FullyQualifiedName~.StaticInitializerCensusTests.)&FullyQualifiedName!~_Sweep&Category!=Benchmark
```

**Phase filter** (77 classes; 1,431 passed, 0 failed, 0 skipped, 5 min 10 s @ 36edef5c3): the same with `FullyQualifiedName~.CorpusPinInventoryTests.|FullyQualifiedName~.GenerateExpressionReentryTests.|FullyQualifiedName~.ReparseEquivalenceConformanceTests.` added inside the parentheses. The three excluded sweeps run at the gate.

**Regeneration checks** (T5): `SHARPYC` names a freshly built `sharpyc`; unset, both scripts start an unserialised `dotnet run`.

**D3's predicate.** `BASE` is the merge base with `origin/dev`.

```bash
git diff --name-status --no-renames "$BASE"...HEAD -- . ':!src/Sharpy.Compiler/CodeGen/*.cs' ':!docs/process/plans'
```

prints only: `M` on a file of a census class, on the two allowlist files or on `corpus-pin-inventory.txt`; `M` on `CodeGen/TypeSyntaxMapperTests.cs` (one deletion-only hunk) and on `CodeGen/EmittedTreePrecedenceTests.cs` (added cases only); `A` for T1's class and its probe directory. Any other line is a failure: a `D`, a fixture, a root build file.

```bash
git diff --name-status --no-renames --diff-filter=AD "$BASE"...HEAD -- src/Sharpy.Compiler/CodeGen
```

prints nothing. Then, for each commit, the merge of `origin/dev` included:

```bash
git show --format= -U0 --remerge-diff <sha> -- 'src/*Tests*' src/Sharpy.TestInfrastructure src/Sharpy.Compiler/CodeGen/emitter-annotation-consumption-allowlist.txt
```

Every non-blank `+` and `-` line has its letter in the body; only the added lines of T1's class, its probes and OPS-12's new cases need none. Every `+` row of the inspection allowlist has a `-` row with the same key and a higher count. In the merge commit, a conflicted count is `origin/dev`'s value less what the lane removed. It is read per commit, because the lane's diff hides a rise that a later commit undoes.

## The recorder (T1)

These rules bind T1; the plan's T1 is their summary.

**Configurations.**

- (a) The suites' own, each input compiled the way its suite does: `FixtureRoots.All` through `FixtureDiscoveryHelper` (its entry rule, skips and features), the stdlib and spy-test projects, the probes.
- (b) The CLI's: every single-file fixture with the test host off, `#line` on, output type exe and no namespace; and every directory fixture compiled by its entry file with the test host off (root namespace `SharpyApp`).
- (c) The REPL's: every single-file fixture whose source contains `@test`, and every single-file probe, with the test host and `#line` both off.
- (d) Two programs committed with T1, because no corpus input has their configuration: one single file compiled as a library, and one project with a source generator, whose generator tree is captured through `ICodeEmitterFactory`.

Fixtures keep their suite's references. Each probe states its configuration as data (host, lines, output type, root namespace, features); the default is (b)'s single-file form with Sharpy.Core and Sharpy.Stdlib referenced. The recorder fails when a captured context differs from the configuration asked for: the probe's own, or in (c) the same with both switches off.

**Totality.** Always on: every settable property of `CodeGenContext`, read by reflection, is mapped to values or to a reason why not; `Features` is mapped to every CodeGen-scoped name in `FeatureFlags.KnownFeatures`. While recording, and again in compare on both sides, every mapped value is seen, and so is each of these, written (host, lines, entry, namespace): (off, on, yes, none), (off, on, no, none), (off, on, yes, simple), (off, on, no, simple), (off, on, yes, dotted), (off, on, no, dotted), (on, on, yes, none), (on, on, no, dotted), (off, off, yes, none); a package `__init__` with a simple and with a dotted namespace; and one call from `CompileGeneratorAssembly`. Not recorded: test host on together with an entry point and a namespace, because no emitter branch reads these together. The seen-values rule applies to a full record, (a) to (d) together; a run of one configuration or of one new probe for coverage is not a record that compare accepts, and only the property map is asserted in it.

**Record per input.** Every unit's text with `#line`; a digest of token kinds, texts and value texts, the CLR type of the value included; a digest of node kinds; the diagnostics grouped by file and in order within one (their order between files varies from run to run); the emitter's own log lines (`CodeGenContext.Logger`), through a capturing logger; paths normalised. The raw tree is captured through `ICodeEmitterFactory`, before any route prints and parses it again.

**Record once.** The hash of the compiler assembly; the checksums of the `CodeGen/` sources it was compiled from, read from its PDB, which must equal the files on disk (two builds of one source in two worktrees hash differently, and an unrebuilt lane would otherwise pass); and the public surface: the exported types of namespace `Sharpy.Compiler.CodeGen` with their base types, and their declared public and protected members with signatures and enum values.

**Compare** fails, naming each input:

- a differing input, or one missing on either side;
- two records of one assembly hash or of one set of source checksums, unless an A/A run is asked for;
- on either side: the driver throws; a diagnostic is SPY0900 to SPY0999, SPY0524, SPY0550 or SPY0599 (the base has none in (a), (b) or (c)); or an input that must emit does not. Every project must emit, and every fixture without a `.error`, a `.runtime-error` fixture and one with no `.expected` included (0 exceptions at the base in (a), (b) and (c));
- two different surface lists.

An environment variable turns recording on. Always on: the property map, compare's own cases (M3 to M6 and M8), and every probe emits at least one unit. The class holds no integer pin, and no line of it matches a hit pattern of `CorpusPinInventoryTests` (use collection expressions for the map, `ContainSingle` and `BeEmpty` for counts), so `corpus-pin-inventory.txt` needs no row: that test runs at T1's commit.

**Mutations.** Each goes red; the unchanged pair and the A/A pair stay green.

- **M1** (text): qualify `WrapInIEnumerable` with `global::`; the prototype showed 39 inputs.
- **M2** (tree): `EscapedIdentifier` to `Identifier` at the loop variable's declarator (`RoslynEmitter.Statements.ControlFlow.cs:735`); 1 input, equal text. The corpus reaches no escaped name at that file's four other user-named declarators.
- **M3:** one `#line` moved, one diagnostic's column changed, or one of a file's diagnostics reordered.
- **M4:** an input missing on one side; a flag that the source needs (`defer`) and one that only an emitter branch reads (`opt_const_fold`), each not passed on both sides alike.
- **M5:** a throw, SPY0909, or a project that emits nothing, on both sides alike.
- **M6:** one hash on both sides; an emitter file edited and not rebuilt.
- **M7** (`#line` on the CLI's route): in `AttachLineDirective`, move the start and the end line by one when `_isInTestFunction` and the test host is off. Red on 46 inputs in (b), 0 in (a); a pass with both switches off also shows 0.
- **M8:** one member removed from the surface list on one side.

**Cost, measured on the prototype** (4 jobs, 4 cores): (a) 41.2 s, (b) 27.5 s and 1.1 s, (c) 0.4 s without the probes, the generator program 0.7 s.

## Reach (D2)

These rules bind with D2. Where a Sites line gives one line, the whole statement or `if` that starts there counts. A line the collector marks partly covered (one arm of `? :`, `??`, `&&` or a switch expression) is settled by the emitted text of a named probe. A unit test that serves as an account runs the statement, asserts its result, and is green on the base and with the commit; a new one goes in T1's class. Code deleted because another path builds the same output counts as replaced (STMT-2, EXPR-8). Code deleted as unreachable is unreached in T3's list, and a whole member also meets D7. Reach does not show that the copies agree: every input on the candidate's **Trap** line that the compiler accepts is one of its probes. A moved statement keeps its account at T7's record.

**Commands.** The collector comes with `Microsoft.NET.Test.Sdk`. Each new probe is recorded on the base the same way, under coverage, before its candidate's commit. Record one configuration at a time:

```bash
.claude/scripts/dotnet-serialized test src/Sharpy.Compiler.Tests --no-build --filter "FullyQualifiedName~<T1's class>" --settings cov.runsettings --collect "Code Coverage" --results-directory <dir>
```

`cov.runsettings` (used as written @ 36edef5c3; it changed no record and added about 15 s):

```xml
<?xml version="1.0" encoding="utf-8"?>
<RunSettings>
  <DataCollectionRunSettings><DataCollectors>
    <DataCollector friendlyName="Code Coverage" uri="datacollector://Microsoft/CodeCoverage/2.0" assemblyQualifiedName="Microsoft.VisualStudio.Coverage.DynamicCoverageDataCollector, Microsoft.VisualStudio.TraceCollector">
      <Configuration>
        <Format>Xml</Format>
        <CodeCoverage>
          <ModulePaths><Include><ModulePath>.*Sharpy\.Compiler\.dll$</ModulePath></Include></ModulePaths>
          <UseVerifiableInstrumentation>True</UseVerifiableInstrumentation>
          <AllowLowIntegrityProcesses>True</AllowLowIntegrityProcesses>
          <CollectFromChildProcesses>False</CollectFromChildProcesses>
          <CollectAspDotNet>False</CollectAspDotNet>
          <EnableStaticManagedInstrumentation>False</EnableStaticManagedInstrumentation>
          <EnableDynamicManagedInstrumentation>True</EnableDynamicManagedInstrumentation>
        </CodeCoverage>
      </Configuration>
    </DataCollector>
  </DataCollectors></DataCollectionRunSettings>
</RunSettings>
```

The result is one XML file. This prints a source file's ranges that nothing ran (`no`) or that ran in part (`partial`); several files given together are merged, the best value of each range kept:

```python
import collections, sys, xml.etree.ElementTree as ET
want, files = sys.argv[1], sys.argv[2:]          # RoslynEmitter.Statements.Assignments.cs a.xml b.xml
rank, best = {"no": 0, "partial": 1, "yes": 2}, collections.defaultdict(int)
for f in files:
    for m in ET.parse(f).getroot().iter("module"):
        path = {s.get("id"): s.get("path") for s in m.iter("source_file")}
        for g in m.iter("range"):
            if path[g.get("source_id")].endswith("/CodeGen/" + want):
                k = tuple(int(g.get(a)) for a in ("start_line", "end_line", "start_column", "end_column"))
                best[k] = max(best[k], rank[g.get("covered")])
for k, v in sorted(best.items()):
    if v < 2:
        print(f"{want}:{k[0]}-{k[1]}", ("no", "partial")[v])
```

Control, from the corpus without probes: `RoslynEmitter.Statements.Assignments.cs:531` is reached and `:569` is not.

**What the base shows** (667 site ranges; the fixture inputs in the suites' configuration and with the test host off). In the suites' configuration nothing runs in 40 ranges. 14 are deleted code (K6 Operators 386-388, DECL-2, MEMBERS-18, EXPR-10 Calls 723-730, OPS-1, STMT-15). Of the 26 merged ones, 1 runs with the test host off (K5 ControlFlow 1035-1040), 11 by programs this file already writes out (K2 at Assignments 569, Calls 1524-1530 and five ExprOperators sites; STMT-3; STMT-11), and 14 need what follows (each program was run on the base under coverage and reaches its site):

| Candidate | Site | Runs with, or its account |
|---|---|---|
| K2 | ControlFlow 552 | P1, a `while ... else` whose condition hoists |
| K4 | TypeDeclarations 1772-1775, 1842-1845 | P2 [host], `@test.skip` alone and with `@test.parametrize` |
| K5 | Comprehensions 325-329 | P3 |
| K5 | Assignments 1450-1457 | P4 (prints `8 7`) |
| K6 | LruCache 97 | P5 |
| DECL-13 | TypeDeclarations 662-677 | P6 for the same-module arm; 670-676 needs imported interfaces [project] |
| EXPR-10 | Calls 947-955 | P7 |
| EXPR-20 | Comprehensions 433 | P8 |
| OPS-11 | Patterns 1241-1247 | P9 |
| OPS-13 | Operators 587-588 | P10; one arm of a conditional, settled by the text `right is not null` |
| DECL-19 | Statements 232-236 | account: `UnrecognizedStatementDiagnosticTests` runs it (in the per-commit filter) |
| MEMBERS-16 | TypeSyntaxMapper 880-908 | account: `TypeSyntaxMapperTests` runs it, and 407-443 |
| OPS-11 | Patterns 718-729 | no program reached it: three on .NET types were refused with SPY0369 or SPY0346. Without a full account the site stays out |

P1:

```python
def main():
    n = 3
    while len([k for k in range(n)]) > 0:
        n -= 1
    else:
        print(n)
```

P2:

```python
@test.skip("why")
def test_a():
    assert 1 == 1

@test.skip("why")
@test.parametrize([(1,), (2,)])
def test_b(x: int):
    assert x > 0

def main():
    print(1)
```

P3:

```python
def main():
    n = 1
    print({c: n for c in "ab"})
    print([c for c in "ab" if len([k for k in [n]]) > 0])
    ds = {"a": 1}
    print({**{c: 1} for c in "ab"})
```

P4:

```python
import system

def main():
    xs: array[int] = array[int](3)
    a = 0
    a, xs[1] = 7, 8
    print(xs[1], a)
```

P5:

```python
from functools import lru_cache

class C:
    @lru_cache
    def f(self, n: int) -> int:
        return n + 1

def main():
    print(C().f(1))
```

P6:

```python
interface A:
    def f(self) -> int
interface B(A):
    def g(self) -> int
@abstract
class C(B):
    pass
@abstract
class D(C, A):
    pass
def main():
    print(1)
```

P7:

```python
def eff(n: int) -> int:
    print("e", n)
    return n

def two() -> tuple[int, int]:
    return (1, 2)

def h(a: int, b: int, *, k: int, m: int => a + 1) -> int:
    return a + b + k + m

def main():
    print(h(*two(), m=eff(4), k=eff(3)))
```

P8:

```python
def main():
    ds = [{"a": 1}, {"b": 2}]
    print({**d for d in ds if len(d) > 0})
```

P9:

```python
def s(x: int?) -> int:
    match x:
        case Some():
            return 1
        case None:
            return 0

def main():
    print(s(Some(1)), s(None()))
```

P10:

```python
class C:
    v: int
    def __init__(self, v: int):
        self.v = v
    def __eq__(self, o: C) -> bool:
        return self.v == o.v
    def __ne__(self, o: C) -> bool:
        return self.v != o.v

def main():
    print(C(1) != C(2))
```

Inside ranges that are reached, 101 statements were still run by no program tried. T3's list names them; most need a better probe (attributes and `init` accessors on properties, variadic constructors, a multi-file project) or are throws. One needs a new unit test: the named-tuple arm at TypeSyntaxMapper 387-403 (MEMBERS-16's Probe line).

## Class forms K2 to K7

Each form was applied to a scratch copy @ 36edef5c3 and compared with the base: the copy builds, and no probe or corpus input that was compared gave another text or diagnostic, or, for K2, K4, K5 and K7, another tree (K3 and K6 were compared as text only). The comparisons ran in the suites' configuration, and K2 to K7 were not built together. **Lines** are net and were measured on that copy (`wc -l` over `CodeGen/`, doc comments included), against the base for K2 to K6 and on top of K5 for K7.

Names here drop `RoslynEmitter.`, the group prefix and `.cs`: `Emitter` is RoslynEmitter.cs itself, `Calls` is Expressions.Access.Calls, `ExprOperators` is Expressions.Operators, `Operators` is Operators, and `ClassMembers` is that file while `Methods`, `Properties` and the like are its partials. Lines are @ 36edef5c3; Phase 2 moves some and deletes a few sites, so find a site by its shape. No helper name below is in use today. "Corpus" means an input T1 records already.

### K2 — Initialised local declaration

- **Members:** STMT-1, EXPR-2, OPS-6, OPS-7. **Commits:** one. **Lines:** −235.
- **Helpers:** all in `Emitter`.

```csharp
// After HoistEvaluation (:164).
/// <summary>Re-hoists captured evaluation statements into the enclosing sink, in order.</summary>
private void HoistEvaluations(List<StatementSyntax> stmts)
{
    foreach (var stmt in stmts)
        HoistEvaluation(stmt);
}

/// <summary>
/// Hoists <c>var name = value;</c> as an evaluation and returns the read of it. The caller allocates
/// the name and generates the value first, in the order it needs.
/// </summary>
private IdentifierNameSyntax HoistToTemp(SyntaxToken name, ExpressionSyntax value)
{
    HoistEvaluation(DeclareVar(name, value));
    return IdentifierName(name);
}

// After EscapedIdentifier (:872-875).
/// <summary>
/// Builds <c>T name = initializer;</c>. The caller passes the name token it means: a name that may be
/// <c>@</c>-escaped goes through <see cref="EscapedIdentifier"/>, whose ValueText differs from
/// <see cref="Identifier(string)"/>'s while the printed text does not.
/// </summary>
private static LocalDeclarationStatementSyntax DeclareLocal(
    TypeSyntax type, SyntaxToken name, ExpressionSyntax initializer) =>
    LocalDeclarationStatement(VariableDeclaration(type, SingletonSeparatedList(
        VariableDeclarator(name, argumentList: null, EqualsValueClause(initializer)))));

private static LocalDeclarationStatementSyntax DeclareVar(SyntaxToken name, ExpressionSyntax initializer) =>
    DeclareLocal(IdentifierName("var"), name, initializer);

/// <summary>Builds <c>name = value;</c> for a generated temp that a manufactured sink assigns.</summary>
private static ExpressionStatementSyntax AssignTemp(string name, ExpressionSyntax value) =>
    ExpressionStatement(AssignmentExpression(
        SyntaxKind.SimpleAssignmentExpression, EscapedIdentifierName(name), value));
```

  Keep `DeclareLocal`'s body as written. The chain `VariableDeclaration(type).WithVariables(..)` builds the node twice and allocates more than TypeDeclarations 267 does today (D8).
  `DeclareComprehensionVar` (Comprehensions 832-840) is deleted; its one caller calls `DeclareVar`. `HoistBoundNeedle` stays a method. `HoistEvaluations` takes `List<>`, which all eleven callers hold: an interface parameter would box the enumerator.
- **In, declarations (55 of the 60 `LocalDeclarationStatement` calls):** each site passes the token constructor it uses today, 12 times `Identifier` (**I**) and 43 times `EscapedIdentifier` (**E**). `new T()` stands for the site's own `ObjectCreationExpression`. A star marks a name the user can spell with a backticked keyword.

| Call | Sites: name, initializer |
|---|---|
| `DeclareVar(Identifier(name), init)` (I, 5) | Dataclass 406: `"hc"`, `new HashCode()`. Calls 1203: `tempName`, `spreadExpr`. Expressions 1101: `tempName`, `operandExpr`. ControlFlow 1443: `tempVar`, `enterCall`. StaticValues 816: `spill`, the `GuardedMember` invocation |
| `DeclareVar(EscapedIdentifier(name), init)` (E, 18) | Properties 906: `oldValueLocal`, `IdentifierName(backingFieldName)`. Comprehensions 371 and 577: `tempName`, `new dictType()` and `new collectionType(capacityArgs)`. Comprehensions 791*: `GetMangledVariableName(id, isNewDeclaration: true)`, `IdentifierName(sourceVar)`; it replaces the call of the deleted helper. Literals 186: `tempName`, `spreadExpr`. Literals 818 and 896: `tempName`, `new collectionType()` and `new dictType()`. Literals 835: `tupTemp`, `GenerateExpression(spread.Value)`. Patterns 171 and 1157: `subjectName`, `scrutineeExpr`. ControlFlow 732*: `loopVar`, `loopVarValue`. ControlFlow 1411: `ctxVarName`, `contextExpr`. ControlFlow 1433*: `varName`, `enterCall`. ControlFlow 1534: `suppressVarName`, `exitCallInCatchExpr`. ControlFlow 1959: `matchedVar`, `toListCall`. ControlFlow 2014*: `asVar`, `egCreation`. ControlFlow 2064: `unmatchedVar`, `whereCall`. TypeDeclarations 267*: `paramName`, the `??` expression |
| `DeclareLocal(PredefinedType(Token(SyntaxKind.BoolKeyword)), EscapedIdentifier(name), init)` (E, 8) | ExprOperators 1222: `chainTmp`, `linkExprs[0]`. ExprOperators 1433: `tmpName`, `wrappedLeft`. Patterns 177 and 1175: `takenName`, `false`. ControlFlow 552, 590 and 658: `flagName`, `true`. ControlFlow 1684: `flagName`, `false` |
| the same with `Identifier(name)` (I, 2) | Assignments 1166: `RuntimeAssignedFlagName(flagInfo)`, `false`; the `HoistDeclaration` around it stays. ControlFlow 1201: `raisedFlag`, `false` |
| `DeclareLocal(LocalDeclarationType(target: null, T), EscapedIdentifier(name), init)` (E, 5) | Assignments 407: `starTupleType`, `starTempVar`, `value`. Assignments 508: `rhsType`, `mixedTempName`, `value`. Assignments 590: `complexTupleType`, `tempVarName`, `value`. Assignments 1480: `tupleTargetType`, `tempVarName`, `value`. Unpacking 113: `elemSourceType`, `tempVarName`, `valueExpr` |
| `DeclareLocal(LocalDeclarationType(DeclaredTargetSymbol(id), valueType: null), EscapedIdentifier(varName), init)` (E, 3) | Assignments 531*: `itemAccess`. Assignments 569*: `tempRef`. Assignments 1428*: `value` |
| `DeclareLocal(type, EscapedIdentifier(name), init)` (E, 7) | Assignments 159-164*: `declType`, `varName`, `value` (the local `declaration` goes). Comprehensions 558: `sourceDeclType`, `sourceTempName`, `sourceExpr`. Literals 784*: `declType`, `varName`, `default!`; the `HoistDeclaration` around it stays. Patterns 1166: `_typeMapper.MapSemanticType(resultType)`, `valueName`, `default!`. ControlFlow 1186*: `exceptionType`, `localName`, `null!`. ControlFlow 1506: `excTypeSyntax`, `excVarName`, `null`. ControlFlow 1926: `SystemExceptionListType()`, `allMatchedVar`, the new list |
| `DeclareLocal(binding, Identifier(name), needle)` (I, 1) | ExprOperators 512 |
| `HoistToTemp(Identifier(..), value)` (I, 4), for the whole "name, hoist, read" trio | Emitter 345-351: `results[i] = HoistToTemp(Identifier(GenerateTempVarName("arg")), results[i])`. Calls 1147-1153: `"tuple_iter"`, `generated`. Calls 1524-1530: `"partialArg"`, `generated`, returned. ExprOperators 1078-1084: `"cmpOrder"`, `operandExprs[0]` |
| `HoistToTemp(EscapedIdentifier(..), value)` (E, 2) | ExprOperators 1320-1326: `leftTmpName`, `left`; `leftTmpName` is still allocated at 1317. Assignments 797-804: `$"__aug{_tempVarCounter++}"`, `generated`, returned |

- **In, loops (11):** `foreach (var s in L) HoistEvaluation(s);` becomes `HoistEvaluations(L);` at Emitter 340-341; ExprOperators 434-435, 444-445, 540-541, 1066-1067, 1087-1088, 1117-1118, 1180-1181; Comprehensions 463-464, 729-730 (`sourceHoisted!`), 735-736.
- **In, stores (9):** `ExpressionStatement(AssignmentExpression(..))` becomes `AssignTemp(name, value)` at ExprOperators 1214 (`chainTmp`), 1364, 1368, 1442, 1502 and 1508 (`tmpName`); Patterns 186 and 1199 (`takenName`), 1208 (`valueName`). Replace only that statement: STMT-11 and OPS-8 own the body lists around it.
- **Out:**
  - Calls 1290, ExprOperators 1357, ExprOperators 1495: no initializer. Assignments 1174: optional initializer and `const` modifiers.
  - TestFixtures 318: plain `Identifier` on a name the user chose. A keyword-named fixture fails earlier (SPY0599), so the token never matters; it stays so that nobody changes it in passing.
  - ControlFlow 1336, 1350: a `using` takes the `VariableDeclarationSyntax`, not a statement (STMT-12).
  - Declarators of a field, an event field or a `const`, which are no local statement: Events 97; Iterators 69; LruCache 190; Properties 67, 428, 824, 881; ModuleClass 926, 958; Assignments 1134, 1139, 1146, 1333, 1338; StaticValues 225, 237, 336, 343; TestFixtures 169, 369; TypeDeclarations 1411, 1504.
  - Loops over all but the last statement: Assignments 415, 579, 598, 1488 and Statements 491 (STMT-8).
  - Not `HoistToTemp` but `DeclareVar` or `DeclareLocal` inside today's `HoistEvaluation`: Calls 1203, Literals 186, 818, 835 and 896, Expressions 1101, ExprOperators 1222 and 1433, Patterns 1157, 1166 and 1175 (the name string is read again); StaticValues 816 (returns a placeholder); ExprOperators 512 (typed).
  - Stores with the `AssignTemp` shape that write a user name or a field: ControlFlow 1224; StaticValues 350, 392, 609.
  - Stores to a plain `IdentifierName`: Iterators 99; Properties 512, 919; ModuleClass 936; Assignments 115; ControlFlow 52, 1210, 1541, 1693; StaticValues 241, 526; TestFixtures 151, 176, 382, 398; TypeDeclarations 1373, 1375, 2135, 2177. A discard: Statements 509. A `??=`: Methods 465, Assignments 1018. Stores to a member, an element or a tuple have another left side.
- **Differs:** the declared type and the name token are arguments. `VariableDeclarator("hc")` equals `VariableDeclarator(Identifier("hc"))`. Arguments run in today's order: type, name, initializer, so the inline `MapSemanticType` (Patterns 1166) and `GenerateExpression` (Literals 835) stay where they are. Name allocation and value generation stay at each site.
- **Trap:** a helper that rebuilds the token from a string. At the eleven starred sites `Identifier("@x")` prints the same text as `EscapedIdentifier("@x")` but is another token, so only T1's token digest is red. At the other sites the two constructors agree.
- **Census:** none. Keep `BinaryExpression(SyntaxKind.CoalesceExpression, ..)` at TypeDeclarations 267: `SinkPushingTotalityTests` reads it there.
- **Probe:** every site once. The corpus has no keyword name at most starred sites and no `__partialArg`, `__cmpOrder`, `__and`, `__or` or `__cond` temp. [exe] starred names, except the one in `assert_raises`:

```python
class Ctx:
    def __enter__(self) -> int:
        return 1

    def __exit__(self) -> None:
        print("exit")

def pair() -> tuple[int, int]:
    return (1, 2)

def nested() -> tuple[tuple[int, int], int]:
    return ((1, 2), 3)

def nums() -> list[int]:
    return [1, 2, 3]

def late(x: int, `class`: int => x + 1) -> int:
    return x + `class`

def targets() -> None:
    (`class`, q), `event` = nested()
    print(`class`, q, `event`)
    `lock`, *`params` = nums()
    print(`lock`, `params`)
    e = 0
    e, `base` = divmod(7, 2)
    print(e, `base`)
    if (`checked` := len(nums())) > 2:
        print(`checked`)
    print([`out` * 2 for `out` in nums() if `out` > 1])

def main():
    `class` = 1
    print(`class`, late(1))
    e = 0
    e, `lock` = pair()
    print(e, `lock`)
    e, `params` = ((1, 2))
    print(e, `params`)
    for `base` in nums():
        print(`base`)
    with Ctx() as `namespace`:
        print(`namespace`)
    try:
        errors: list[Exception] = [ValueError("v"), TypeError("t")]
        raise ExceptionGroup("errors", errors)
    except* ValueError as `checked`:
        print("ve")
    except* TypeError:
        print("te")
    targets()
```

  [exe] four of the temps, one program line each:

```python
def eff() -> int:
    print("eff")
    return 1

def main():
    xs = [1, 2, 3]
    flag = len(xs) > 1
    print(eff() < len([k for k in xs]) < 10)
    print(flag and len([k for k in xs]) > 0)
    print(flag or len([k for k in xs]) > 0)
    print(len([k for k in xs]) if flag else len([k + 1 for k in xs]))
```

  [stdlib] the fifth temp, and ControlFlow 1186 and 1201:

```python
import functools
from unittest import assert_raises

def add(a: int, b: int) -> int:
    return a + b

def eff() -> int:
    print("eff")
    return 5

def boom() -> None:
    raise ValueError("bad input")

def main():
    p = functools.partial(add, eff())
    print(p(1))
    with assert_raises(ValueError) as `event`:
        boom()
    print(str(`event`))
    with assert_raises(ValueError, "bad.*input"):
        boom()
```

  Properties 906 needs the `property_observers` feature and StaticValues 816 an async guarded `out` store; the corpus holds three inputs for each.
- **After:** none.

### K3 — Async and generator return type

- **Members:** DECL-3, MEMBERS-15 (its return-type half), STMT-14. **Commits:** one. **Lines:** −27.
- **Helpers:** in `TypeDeclarations`, directly after `GenerateFunctionDeclaration` (ends at 162).

```csharp
/// <summary>
/// The C# return type of a function whose mapped return type is <paramref name="returnType"/>:
/// <c>IEnumerable&lt;T&gt;</c> or <c>IAsyncEnumerable&lt;T&gt;</c> for a generator, <c>Task&lt;T&gt;</c> or bare
/// <c>Task</c> for another async function. An explicit <c>-&gt; None</c> maps to <c>void</c> and
/// becomes bare <c>Task</c>.
/// </summary>
private static TypeSyntax WrapAsyncOrGeneratorReturnType(
    TypeSyntax returnType, bool isAsync, bool isGenerator, bool hasReturnAnnotation)
{
    if (isGenerator)
    {
        return isAsync ? WrapInIAsyncEnumerable(returnType) : WrapInIEnumerable(returnType);
    }

    if (!isAsync)
    {
        return returnType;
    }

    return hasReturnAnnotation && !IsVoidType(returnType) ? WrapInTask(returnType) : TaskType();
}
```

  This file is the only home that lowers three rows and raises none: it already counts one `TaskType`.
- **In (4):** `returnType = WrapAsyncOrGeneratorReturnType(returnType, isAsync, isGenerator: G, hasReturnAnnotation: func.ReturnType != null);` with the last two arguments always named.

| Site | `G` |
|---|---|
| TypeDeclarations 69-88, ModuleClass 797-807, Statements 277-291 | `_isCurrentMethodGenerator` |
| Methods 86-103 | `_isCurrentMethodGenerator && !DunderMapping.IsDunderMethod(func.Name)` |

  `bool isAsync = func.IsAsync;` stays at each site: the `async` modifier reads it later.
- **Out:**
  - The mapping of `func.ReturnType` before each site, and the protocol return type at Methods 57-82: each is made before the call, and no form that moves them has been attacked (D2).
  - Methods 598-600 (`GenerateInterfaceMethod`), LruCache 112-114, TypeDeclarations 2200 (`GenerateDelegateDeclaration`): they map and never wrap.
  - Iterators 171, 240: `IEnumerator<T>` from a recorded element type. Iterators 300-305: DECL-4.
  - TestFixtures 415, 431, 439, 463: always bare `Task`.
  - Calls 589, TestFixtures 469, TypeSyntaxMapper.cs:111-113: the `global::` spelling (D5).
  - `WrapInIEnumerable`, `WrapInIAsyncEnumerable`, `WrapInTask`, `TaskType()` and `IsVoidType` are called as they are. The helper branches on finished syntax and reads no fact (D9).
- **Differs:** only `Methods` excludes dunders, by its argument. ModuleClass writes a conditional expression with the same meaning.
- **Trap:** two short cuts. Without the dunder test, a generator `__call__` becomes `IEnumerable<IEnumerator<T>>` and a correct program fails to compile. `hasReturnAnnotation` cannot be folded into `IsVoidType`: an un-annotated `async def __contains__` carries the protocol's `bool`, and would print `Task<bool>` in place of `Task`.
- **Census:** `emitter-inspection-allowlist.txt`, rows `RoslynEmitter.ClassMembers.Methods.cs | type-name | TaskType`, `RoslynEmitter.ModuleClass.cs | type-name | TaskType` and `RoslynEmitter.Statements.cs | type-name | TaskType` 1 -> 0, each row deleted (a). `RoslynEmitter.TypeDeclarations.cs | type-name | TaskType` stays 1.
- **Probe:** module function, nested def, method and static method [exe], each sync and async, generator and not, with no annotation, `None` and `T`. The corpus sees neither of the two short cuts. The dunder test (prints 2) [exe]:

```python
from system.collections.generic import IEnumerator

class C:
    def __call__(self, o: IEnumerator[object]) -> IEnumerator[object]:
        yield o
        yield o

def take(e: IEnumerator[object]) -> int:
    n = 0
    while e.move_next():
        n += 1
    return n

def main():
    c = C()
    xs: list[object] = [1, 2, 3]
    e: IEnumerator[object] = c(xs.get_enumerator())
    print(take(e))
```

  The annotation test, `Task Contains(int item)` [exe]:

```python
class C:
    async def __contains__(self, item: int):
        print("z")

async def main():
    c = C()
    print(c is not None)
```

  `GenerateClassMethod` reached through an operator's instance half (`_AddImpl`, `_SubImpl`, `_MulImpl`). Its C# does not compile at the base, so compare the emission only [exe]:

```python
class Base:
    def __str__(self) -> str:
        return "b"

class A(Base):
    def __add__(self, o: A) -> int:
        super().__str__()
        yield 1
    async def __sub__(self, o: A) -> int:
        super().__str__()
        return 2
    async def __mul__(self, o: A):
        super().__str__()

def main():
    print("ok")
```

  ModuleClass 797-807 runs only for a `@test` function on a test host, and the corpus has the bare `Task` form only [host]:

```python
import asyncio

@test
async def test_async_t() -> int:
    await asyncio.sleep(0.01)
    return 3

@test
def test_gen_t() -> int:
    yield 5

@test
async def test_agen_t() -> int:
    yield 6
```

- **After:** none.

### K4 — Declaration epilogue

- **Members:** DECL-5, MEMBERS-4 (commit a), MEMBERS-3 (commit b), DECL-8 (commit c). **Commits:** three. **Lines:** a −208, b −55, c −36, together −299.
- **Helpers:**

```csharp
// Commit a. TypeDeclarations, before GenerateXmlDocComment (:380), which becomes static.
/// <summary>
/// The declaration with its docstring as a leading <c>///</c> comment, unchanged when there is none.
/// Always the last step: leading trivia attaches to the first token, so attributes and modifiers must
/// already be in place.
/// </summary>
private static T WithDocComment<T>(T declaration, string? docString) where T : SyntaxNode
    => string.IsNullOrEmpty(docString)
        ? declaration
        : declaration.WithLeadingTrivia(GenerateXmlDocComment(docString));

// Commit a. TypeDeclarations, after GenerateMethodTypeParameterSyntax (:1066).
/// <summary>A type declaration's list, variance included; null when it is not generic.</summary>
private static TypeParameterListSyntax? GenerateTypeParameterList(ImmutableArray<TypeParameterDef> typeParameters)
    => typeParameters.IsEmpty
        ? null
        : TypeParameterList(SeparatedList(typeParameters.Select(GenerateTypeParameterSyntax)));

/// <summary>A method's or local function's list, never with variance; null when it is not generic.</summary>
private static TypeParameterListSyntax? GenerateMethodTypeParameterList(ImmutableArray<TypeParameterDef> typeParameters)
    => typeParameters.IsEmpty
        ? null
        : TypeParameterList(SeparatedList(typeParameters.Select(GenerateMethodTypeParameterSyntax)));

// Commit a. TypeDeclarations :1069, existing: the parameter was IReadOnlyList<TypeParameterDef>.
private SyntaxList<TypeParameterConstraintClauseSyntax> GenerateConstraintClauses(
    ImmutableArray<TypeParameterDef> typeParameters)
{
    if (typeParameters.IsEmpty)
        return default;
    // ... the body as it is
}

// Commit b. Properties, before GetWidestAccessModifier (its doc comment starts at :668).
private static PropertyDeclarationSyntax WithExplicitInterfaceOrModifiers(
    PropertyDeclarationSyntax property, string? explicitInterface, SyntaxTokenList modifiers)
    => explicitInterface != null
        ? property.WithExplicitInterfaceSpecifier(ExplicitInterfaceSpecifier(
            IdentifierName(NameCasing.ResolveType(explicitInterface, false))))
        : property.WithModifiers(modifiers);

// Commit c. Emitter, after GeneratorStampFor (:620-630).
private static AttributeListSyntax StringAttribute(NameSyntax name, string argument)
    => AttributeList(SingletonSeparatedList(Attribute(name,
        AttributeArgumentList(SingletonSeparatedList(AttributeArgument(MakeStringLiteral(argument)))))));

private static AttributeListSyntax StringAttribute(NameSyntax name, string first, string second)
    => AttributeList(SingletonSeparatedList(Attribute(name,
        AttributeArgumentList(SeparatedList(new[]
        {
            AttributeArgument(MakeStringLiteral(first)),
            AttributeArgument(MakeStringLiteral(second)),
        })))));

private static AttributeArgumentSyntax NamedStringArgument(string name, string value)
    => AttributeArgument(MakeStringLiteral(value)).WithNameEquals(NameEquals(name));
```

  There is no helper for attribute lists: without its redundant `Count > 0` guard the step is one statement. `MakeStringLiteral` stays at Literals 715.
- **In, a, doc comment (21):** `if (!string.IsNullOrEmpty(d)) { x = x.WithLeadingTrivia(..); }` becomes `WithDocComment(x, d)`, in the `return` or `Add` that follows.

| `d` | Sites |
|---|---|
| `func.DocString` | TypeDeclarations 154, Methods 339, 414, 516 and 653, Constructors 237, LruCache 374, ModuleClass 881, TestFixtures 231 and 450. TypeDeclarations 154 and Methods 339 keep the restore of `_isInTestFunction` before the return |
| `funcDef.DocString` | Iterators 200, 277 (inside `members.Add(..)`) |
| `primaryFunc.DocString` | Properties 244 |
| `classDef`, `structDef`, `interfaceDef` `.DocString` | TypeDeclarations 578, 971, 1033 |
| `enumDef.DocString` | TypeDeclarations 1306, 1517 |
| `unionDef.DocString`, `delegateDef.DocString` | TypeDeclarations 2067, 2232 (no program reaches 2232 with a docstring: a delegate cannot carry one) |
| `module.DocString` | CompilationUnit 66, around the `GenerateModuleMembers(..)` call |

- **In, a, type parameters (11):** `if (P.Length > 0) { .. }` becomes `x = x.WithTypeParameterList(L(P)).WithConstraintClauses(GenerateConstraintClauses(P));`

| `L` | Sites |
|---|---|
| `GenerateMethodTypeParameterList` | TypeDeclarations 142-151, Methods 326-336 and 641-650, LruCache 364-371, ModuleClass 863-872, Statements 318-327 (a local function) |
| `GenerateTypeParameterList` | TypeDeclarations 457-466 (class), 939-948 (struct), 999-1008 (interface), 2220-2229 (delegate) |
| `GenerateTypeParameterList`, no `WithConstraintClauses` | TypeDeclarations 2029-2037 (union) |

- **In, a, attribute lists:** `var a = E; if (a.Count > 0) x = x.WithAttributeLists(a);` becomes `x = x.WithAttributeLists(E);`

| `E` | Sites |
|---|---|
| `GenerateAttributeListsFromDecorators(o.Decorators)` | TypeDeclarations 126-130, Constructors 224-228, Methods 258-262, ModuleClass 875-879, Events 78-82, Properties 109-111, 524-528 and 938-940 |
| `WithPythonNameAttribute(GenerateAttributeListsFromDecorators(o.Decorators), symbol)` | TypeDeclarations 450-455, 932-937, 992-997, 2022-2027 |
| `funcEventAttributes`, generated at Events 137, which stays there | Events 163-165, 224-227 |

- **In, b (4):** `property = WithExplicitInterfaceOrModifiers(property, X, modifiers).WithAttributeLists(GenerateAttributeListsFromDecorators(D));`

| `X`, `D` | Sites |
|---|---|
| `first.ExplicitInterface`, `modifierSource.Decorators` | Properties 368-384 (split auto), 645-663 (combined) |
| `propDef.ExplicitInterface`, `propDef.Decorators` | Properties 798-816 (auto), 1089-1107 (function style) |

- **In, c:**

| Call | Sites |
|---|---|
| `StringAttribute(MakeGlobalQualifiedName("Sharpy", A), text)` | Emitter 625-629 (`SharpyGenerator`, `qualifiedName`), ModuleClass 365-370 (`SharpyModule`, `sharpyModuleName`), Assignments 1270-1275 (`SharpyFieldName`, `sourceName`), TypeDeclarations 1253-1258 (`SharpyName`, `originalName`) |
| `StringAttribute(MakeGlobalQualifiedName("Sharpy", "SharpyModuleType"), moduleName, pythonName)` | ModuleClass 381-391 |
| `StringAttribute(ParseQualifiedName("Xunit.CollectionAttribute"), collectionName.Value)` | TypeDeclarations 1647-1652 |
| `StringAttribute(ParseQualifiedName("Xunit.TraitAttribute"), CSharpTypeNames.XunitTraitCategory, markValue.Value)` | TypeDeclarations 1664-1674 |
| `NamedStringArgument("DisplayName", descLit.Value)`, `NamedStringArgument("Skip", skipReason)` | TypeDeclarations 1689-1692, 1697-1700 (inside the two `factArgs.Add` calls, in that order), 1772-1775 and 1842-1845 (`Skip` only) |
| `MakeStringLiteral(text)` | TypeDeclarations 1399, 1404 (`member.Name`), 1444 (`""`), 1468-1469 (the four calls of the local function `Str`, which is deleted at 1454), 1954 (`strLit.Value`); StaticValues 364, 373 (`sourceName`) |

- **Out:**
  - Doc comment: ModuleClass 401-408 (`PrependAttributeList`) moves existing trivia.
  - Type parameters: TypeDeclarations 2091-2104 (union case) builds type arguments; StaticValues 537 (`Cnt__commit<R>`) is a fixed list.
  - Attribute lists with no guard to drop: TypeDeclarations 1301, 1352, 2085, 2216, ModuleClass 406, and every `WithAttributeLists` in StaticValues. Properties 34 passes the lists as an argument.
  - Generator stamps, one nullable list that is appended: TypeDeclarations 132-135, Methods 264-267, Statements 313-316.
  - Explicit interface: Properties 519-528 (mixed) and 934-940 (observer) always take modifiers; Iterators 134 and 328, TypeDeclarations 859 and 1465 always take the specifier.
  - Attributes whose arguments are not string constants, or that have none: TypeDeclarations 1722-1763, 1878-1884, 1908-1927; StaticValues 194-214.
  - Raw string literals that DECL-8 does not list; leave them: Dataclass 522, Methods 468, Literals 132, Expressions 397 and 985, Operators 874, Patterns 242 and 360, ControlFlow 1245, 1276, 1279, 1734 and 2010, Statements 781.
- **Differs:** variance is the caller's choice of builder. A union calls no `WithConstraintClauses`. The steps of each host keep their order; ModuleClass sets type parameters, then attributes, the others attributes first. The four explicit-interface copies differ only in the source of the interface and of the decorators. Each caller passes the attribute name it spells today (D5).
- **Trap:** `WithAttributeLists(empty)`, `WithTypeParameterList(null)` and `WithConstraintClauses(default)` erase what the node already carries. At every site above the node carries none yet; the generator stamp is appended after the attribute step. Do not move a step. In commit b, attribute lists stay generated before the property's initializer (Properties 388, 819).
- **Census:** none in any of the three. The pinned line of `RoslynEmitter.ModuleClass.cs` (:135 at the base, :128 after DECL-2) does not move: the first edit in that file is below it.
- **Probe:** [exe], [library] and [project] a docstring, a bracket attribute and a constrained generic on each declaration kind (class, struct, interface with variance, function, method, local function, interface method, constructor, indexer, `__len__`, `__bool__`, `__iter__`, `__reversed__`, enums, union, delegate, `@lru_cache` method), each beside a bare twin, with quotes, a backslash and non-ASCII text; the four property forms of commit b with and without `IFace.`, attribute on the first and on the second half; an auto event, an abstract event pair and an accessor pair; `property_observers` for 938. [host] `@test` with a display name, a skip, both and neither; a skipped parametrized test; `@test.mark`, `@test.collection`; sync and async fixtures with docstrings. A generic `@lru_cache` module function emits but does not compile at the base. No corpus input puts an attribute on the auto half of a mixed property [exe]:

```python
class M:
    @[system.component_model.description("auto half")]
    @[system.obsolete("two")]
    property get mix: int = 5
    property set mix(self, v: int):
        self._mix = v

def main():
    m = M()
    m.mix = 4
    print(m.mix)
```

  or on a union [exe]:

```python
@[system.obsolete("u")]
@[system.component_model.description("d \"q\"")]
union my_u[T: struct]:
    """doc"""
    case A(x: T)

@[system.obsolete("n")]
union Plain:
    case B(x: int)

def main():
    print(1)
```

- **After:** b after a. a and c need nothing.

### K5 — Static helper calls

- **Members:** EXPR-5, OPS-5, OPS-14. **Commits:** one. **Lines:** −196.
- **Helpers:** in `Emitter`, beside `MakeGlobalQualifiedName` (:780). The first replaces the existing body; its signature stays.

```csharp
internal static NameSyntax MakeGlobalQualifiedName(params string[] parts)
{
    var name = MakeGlobalQualifiedName(parts[0]);
    for (int i = 1; i < parts.Length; i++)
        name = QualifiedName(name, EscapedIdentifierName(parts[i]));
    return name;
}

/// <summary><c>global::first</c>, without the <c>params</c> array.</summary>
internal static NameSyntax MakeGlobalQualifiedName(string first) =>
    AliasQualifiedName(IdentifierName(Token(SyntaxKind.GlobalKeyword)), EscapedIdentifierName(first));

/// <summary><c>global::first.second</c>, without the <c>params</c> array.</summary>
internal static NameSyntax MakeGlobalQualifiedName(string first, string second) =>
    QualifiedName(MakeGlobalQualifiedName(first), EscapedIdentifierName(second));

/// <summary>
/// <c>type.method(arguments)</c> over a type name. The caller passes the spelling of
/// <paramref name="type"/> (<c>global::</c> or plain), so the receiver is always primary and needs no
/// <see cref="EmittedTreePrecedence"/> operand. An argument with a name or a <c>ref</c> kind goes
/// through this overload; the others take plain values.
/// </summary>
private static InvocationExpressionSyntax StaticCall(
    TypeSyntax type, SimpleNameSyntax method, SeparatedSyntaxList<ArgumentSyntax> arguments) =>
    InvocationExpression(
        MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, type, method),
        ArgumentList(arguments));

private static InvocationExpressionSyntax StaticCall(
    TypeSyntax type, SimpleNameSyntax method, ExpressionSyntax argument) =>
    StaticCall(type, method, SingletonSeparatedList(Argument(argument)));

private static InvocationExpressionSyntax StaticCall(
    TypeSyntax type, SimpleNameSyntax method, ExpressionSyntax first, ExpressionSyntax second) =>
    StaticCall(type, method, SeparatedList(new[] { Argument(first), Argument(second) }));

private static InvocationExpressionSyntax StaticCall(
    TypeSyntax type, SimpleNameSyntax method,
    ExpressionSyntax first, ExpressionSyntax second, ExpressionSyntax third) =>
    StaticCall(type, method, SeparatedList(new[] { Argument(first), Argument(second), Argument(third) }));
```

  `type` is a `TypeSyntax`, not an `ExpressionSyntax`: no generated operand can then get past the precedence rules. Fixed arities keep D8: one argument allocates no array, two and three allocate the one array each copy allocates today.
- **In, calls (39 towers, 40 calls):** below, G(..) is `MakeGlobalQualifiedName(..)`, `B` is G("Sharpy", "Builtins"), `SH` is G("Sharpy", "StringHelpers"), `AH` is G("Sharpy", "ArrayHelpers"), and N(x) is `IdentifierName("x")`.

| Call | Sites |
|---|---|
| `StaticCall(SH, N(Iterate), x)` | Access 289-293 (`allArgs[0].Expression`), Comprehensions 325-329 (`iterExpr`), ControlFlow 630-634 (`iterator`) |
| `StaticCall(SH, N(Reversed), allArgs[0].Expression)` | Access 1619-1623 |
| `StaticCall(SH, N(GetItem), objExpr, index)` | Access 2366-2370 |
| `StaticCall(SH, N(Repeat), ..)` | ExprOperators 592-598 (`str, count`), 608-614 (`count, str`) |
| `StaticCall(AH, N(GetItem), objExpr, index)` | Access 2373-2377 |
| `StaticCall(arrayHelpers, ..)`, with `var arrayHelpers = AH;` in place of the shared `SetItem` prefix | Assignments 277-280 with 285-288 (`N(SetItem), obj, index, value`), 292-298 (`N(GetItem), obj, index`), 303-306 (`N(SetItem), obj, index, augmented`) |
| `StaticCall(AH, N(SetItem), obj, index, value)` | Assignments 1450-1457 |
| `StaticCall(B, N(EnumName), obj)` | Access 1807-1812 |
| `StaticCall(B, N(Sorted), GenerateExpression(arg))` | Statements 652-657 |
| `StaticCall(B, N(Repr), x)` | Dataclass 554-557 (`IdentifierName(propName)`; the parentheses around the call stay), TypeDeclarations 1460-1463 (`IdentifierName(StringEnumShape.ValueProperty)`) |
| `StaticCall(B, GenericName(Identifier("Iter"))<elementType>, chain)` | Comprehensions 46-52 |
| `StaticCall(B, N(M), left, right)` | Operators 1060-1066 (`FloorMod`), 1128-1134 (`DecimalMod`), 1244-1250 (`FloatPow`), 1305-1311 (`TrueDiv`), 1374-1380 (`DecimalFloorDiv`), 1414-1420 (`FloorDiv`) |
| `StaticCall(B, N(CheckedIntPow), cast, cast)` | Operators 1259-1265; both casts and their forced parentheses are built at the site |
| `StaticCall(G("System", "Math"), N(Pow), left, right)` | Operators 1226-1232 |
| `StaticCall(G("System", "Math"), N(Abs), difference)` | ControlFlow 1025-1031 (raw `BinaryExpression` over two casts), Statements 581-587 (`Binary(SyntaxKind.SubtractExpression, actual, expected)`) |
| `StaticCall(G("System", "Math"), N(Round), diff, cast)` | ControlFlow 1035-1040 |
| `StaticCall(G("System", "Linq", "Enumerable"), GenericName(Identifier("Contains"))<element type>, container, needle)` | ExprOperators 571-577 |
| `StaticCall(G("System", "Text", "RegularExpressions", "Regex"), N(IsMatch), messageAccess, GenerateExpression(matchExpr))` | ControlFlow 1259-1266 |
| `StaticCall(G("Sharpy", helperClass), IdentifierName(lowering.HelperMethod!), argument)` | ExprOperators 1663-1668 |
| `StaticCall(G("Sharpy", "Slice"), N(GetSlice), SeparatedList(new[] { Argument(obj), Argument(start), Argument(end), Argument(step) }))` | Access 2449-2457, the one use of the list overload |
| `StaticCall(G("Sharpy", "SliceSpec"), N(At), generated[cursor++])` | Access 2582-2587; `cursor` advances once, in place |
| `StaticCall(G("Sharpy", "PyFormat"), N(Apply), N(Value), coalesce)` | TypeDeclarations 1436-1445; the `CoalesceExpression` literal stays at the site |
| `StaticCall(G("Sharpy", "PyFormat"), N(PyTypeName), <GetType() call>)` | TypeDeclarations 1455-1459 |
| `StaticCall(G("Sharpy", "Result"), .., lambdaExpr)` | Operators 927-934 (`GenericName("Try")<ok, err>`), 940-945 (`N(Try)`) |
| `StaticCall(resultTypeSyntax, .., ..)` | Operators 975-980 (`N(Ok), operandExpr`), 992-998 (`N(Err), IdentifierName(CatchVarName)`) |
| `StaticCall(optionalT, N(Some), value)` | ControlFlow 1633-1638 |

  No method is deleted. `GenerateStringRepeat`, `GenerateCountFirstStringRepeat` and the arithmetic methods of `Operators` become `=> StaticCall(..)` and keep their name and file, because banned-token roots walk into them.
- **In, names (10):**

| Becomes | Sites |
|---|---|
| G("Sharpy", "Interpolation") | Literals 658-663, 685-690 |
| G("Sharpy", "Template") | Literals 699-704 |
| G("System", "Exception") | ControlFlow 1502-1505, 1556-1559 |
| G("Sharpy") as the left of the site's own `QualifiedName(.., GenericName)` | Access 1645-1646, Operators 969, ControlFlow 1626 |
| G("System"), the same | TestFixtures 461 |
| G("Sharpy") as the receiver of the site's own member access | Operators 1039 |

- **Out:**
  - The callee is one qualified name, not a member access, so the tree is another: Literals 526, 534; ExprOperators 392; Expressions 392, 730; Access 1779; Calls 1123; Assignments 1216.
  - The arguments are a list that carries labels or `ref`: Access 325-328, 1096-1098, 1668-1670; ModuleClass 694-699.
  - The receiver is a member access: Operators 1034-1042 (`maybe`); ExprOperators 894-902; Literals 218-234 and 274-290 and Access 2472-2476 (`ValueTuple.Create`, EXPR-4).
  - Owned elsewhere: Expressions 190-207 and 210-229 (EXPR-15); every `Xunit.Assert` call, Statements 589-807 and ControlFlow 196-439 (STMT-4, which calls `StaticCall`).
  - A plain or parsed type name that no candidate lists: Dataclass 391-396 (`HashCode.Combine`), Literals 346-352 (`FormattableString.Invariant`), ExprOperators 910-914 and 930-942 (`object.Equals`, `string.Compare`), ModuleClass 605-615 (LINQ `Select`), TypeDeclarations 1163-1169 and StaticValues 286-289 (no arguments). Four static calls whose type name is held in a local: Calls 592-632 (`asyncio.gather`, two in `asyncio.sleep`) and Access 810-820 (static extension; its list can carry labels). Every other call on a local, a field or another expression is an instance call.
  - Reversed operands: the call at Assignments 903 is not edited.
  - Names. Access 2063 uses plain `IdentifierName(ns)`, and the helper escapes. In Access 1922 and 2755, TypeSyntaxMapper.cs:1107 and Emitter 826 the segment is or may be a `GenericName`. Calls 1379-1381 and TypeSyntaxMapper.cs:1112-1114 would give the same tree, but each is one arm of a conditional whose other arm stays: the call buys only uniformity.
- **Differs:** `AddArgumentListArguments`, `WithArgumentList(Singleton..)` and the fixed arities give equal trees, trivia included. No fixed-arity site has a label or `ref`: each wraps a bare expression, and `allArgs[0].Expression` drops a label today already. For every literal used, `EscapedIdentifierName` equals `IdentifierName`.
- **Trap:** the operand order of the two `Repeat` helpers; the casts of `CheckedIntPow`; `maybe`, which keeps its member access. A `string[]` argument must still bind to `params`.
- **Census:** none. The moved construction holds no token that `EmitterBannedTokenScanTests` walks for.
- **Probe:** [exe] string and array indexing, stores and `+=`, slices, `for` and comprehension over a string, `iter` and `reversed` of a string, `reversed` of a class with `__reversed__`, enum `.name`, a generator expression, `in` over `__iter__`, repeat in both orders, every arithmetic operator on int, float and decimal, `as?` and `as!`, `try` in its three forms, `maybe`, a t-string with a hole, a dataclass repr, a string enum, a `with` whose `__exit__` takes three arguments. [stdlib] multi-axis indexing. [host] a `yield` fixture that is async, `assert_almost_equal(delta=)`, `assert_count_equal`, `assert_raises(match=)`; the `unittest` fixtures of `src/Sharpy.Stdlib.Tests/Integration/TestFixtures` hold the last three. `Math.Round` is in no corpus input with the test host on. An `approx` assert outside a `@test` function reaches it, with the host on or off [exe]:

```python
from unittest import approx

def helper(a: float, b: float) -> None:
    assert a == approx(b)
    assert a == approx(b, places=3)
    assert a == approx(b, abs=0.5)

def main():
    helper(1.0, 1.0)
```

- **After:** K4 commit c (it rewrites TypeDeclarations 1444 inside, and deletes 1454 beside, two sites; pass what stands there).

### K6 — Receiver parameter

- **Members:** MEMBERS-9, MEMBERS-14, OPS-16. **Commits:** one. **Lines:** −8 (36 sites shorter, four documented helpers).
- **Helpers:** the first three in `ClassMembers`, above the doc comment of `IsEqualsObjectOverload` (:645); the last in `Methods`, above the doc comment of `ResolveModifierConflicts` (:560).

```csharp
/// <summary>
/// Whether <paramref name="name"/> spells the instance receiver, <c>self</c>, ignoring case. The
/// interface-method, protocol-stub and call-resolution readers compare the exact case and do not call this.
/// </summary>
private static bool IsSelfName(string name)
    => string.Equals(name, PythonNames.Self, StringComparison.OrdinalIgnoreCase);

/// <summary>Whether <paramref name="name"/> spells either receiver, <c>self</c> or <c>cls</c>, ignoring case.</summary>
private static bool IsReceiverName(string name)
    => IsSelfName(name) || string.Equals(name, PythonNames.Cls, StringComparison.OrdinalIgnoreCase);

/// <summary>
/// The first parameter that is not <c>self</c>: a binary dunder's other operand, an event accessor's
/// handler, a setter's value. Null when there is none.
/// </summary>
private static Parameter? FirstNonSelfParameter(ImmutableArray<Parameter> parameters)
    => parameters.FirstOrDefault(p => !IsSelfName(p.Name));

/// <summary>
/// The static rule of a member written with accessors: one that declares <c>self</c> is an instance
/// member, one that does not is static, whatever its decorators say.
/// </summary>
private static SyntaxTokenList NormalizeStaticForSelf(SyntaxTokenList modifiers, bool hasSelfParameter)
{
    if (hasSelfParameter && modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword)))
    {
        modifiers = TokenList(modifiers.Where(m => !m.IsKind(SyntaxKind.StaticKeyword)));
    }
    if (!hasSelfParameter && !modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword)))
    {
        modifiers = modifiers.Add(Token(SyntaxKind.StaticKeyword));
    }

    return modifiers;
}
```

  `FirstNonSelfParameter` replaces the name `OperandParameter` in OPS-4 and OPS-16. It takes `ImmutableArray<Parameter>`, since `IEnumerable` would box the array at eleven sites.
- **In (36):**

| Helper | Sites |
|---|---|
| `IsSelfName` (14) | `!IsSelfName(p.Name)` in a `Where`: Constructors 39, 47 and 610 (over `ParameterSymbol`), LruCache 103, Iterators 190 and 268. `IsSelfName(p.Name)` in an `Any`: LruCache 97, Methods 203, Events 126, Properties 558 (`param.Name`) and 1034. `IsSelfName(param.Name)` before a `continue`: Events 182. On an `Identifier`: Constructors 151 (`id.Name`), Expressions 266 (`name.Name`) |
| `IsReceiverName` (7) | `!IsReceiverName(p.Name)`: ClassMembers 437-438 and Properties 143-144 (`FirstOrDefault`), Methods 214-215 and Properties 162-163 (`Where`; the second keeps its `.Skip(1)`), Properties 979-980 (`LastOrDefault`). `IsReceiverName(p.Name)` before a `continue`: TestFixtures 266-267, 294-295 |
| `FirstNonSelfParameter` (12) | `(funcDef.Parameters)`: Operators 205-206, 273-274, 386-388 (gone if OPS-1 has landed), 441-443. `(neMethod.Parameters)`: Operators 769-770. `(eqMethod.Parameters)`: Operators 808-809. `(definedDunder.Parameters)`: Operators 864-865. `(func.Parameters)`: ClassMembers 651-652, Methods 295-296. `(first.Parameters)`: Events 114-115. `(eventDef.Parameters)`: Events 252-253. Properties 963-965: `AccessorValueParamName` takes `ImmutableArray<Parameter>` and returns `FirstNonSelfParameter(parameters)?.Name` |
| `NormalizeStaticForSelf` (3) | `modifiers = NormalizeStaticForSelf(modifiers, hasSelfParameter);`: Properties 559-566 and 1035-1042, Events 127-134. The flag is still computed at the site, over all accessors of a group or over the one |

- **Out:**
  - Exact case: Methods 605, TypeDeclarations 881; Calls 662, 701, 890 and 1181 (EXPR-10).
  - The dead loops that MEMBERS-1 deletes: Constructors 55; Iterators 79, 179, 248; Methods 224, 630; Properties 217, 472, 606, 1020. Never convert one.
  - Operators 160, 471, 822: a lookup by member name decides whose facts are read, and no form for it has been attacked (D2).
  - Methods 205-208 adds `static` and never strips it. LruCache 260-263 works on a token list with another flag.
- **Differs:** each site keeps its LINQ verb and its null handling after the call (a throw at Operators 205, 273, 386 and 441, `?.` elsewhere). `System.StringComparison` in LruCache and TestFixtures is the same enum.
- **Trap:** three rules look alike: self, self or cls, and exact case. Use the one the site has today. An interface method keeps a parameter named `` `Self` `` that a class method drops, and an `@lru_cache` wrapper keeps a parameter named `cls` that the method body drops.
- **Census:** none.
- **Probe:** each host once: constructor and exception forwarder, method, indexer, `__iter__`, `__reversed__`, binary, comparison and mirrored operators, `__eq__` overloads, property and event accessors on a class and an interface, `@lru_cache` [exe], [library]. The corpus has no cased or misplaced receiver. Refused programs cannot be probes, and a binary dunder whose only operand is `` `Self` `` crashes at the base (SPY0909), so leave it out. Class methods drop the name, interfaces keep it [exe]:

```python
class A:
    b: int = 1
    def m(self, `Self`: int, n: int) -> int:
        return n
    def k(self, `CLS`: int, n: int) -> int:
        return n
    def q(SELF: A, n: int) -> int:
        return n
    def nostatic(cls: int, n: int) -> int:
        return n

interface I:
    def m(self, `Self`: int, n: int) -> int
    def d(self, `SELF`: int) -> int:
        return 4

def main():
    print(1)
```

  Constructor, setter and event handler with a backticked `Self`. The base drops the handler's type (a ledger seed), so its C# does not compile: compare the emission only [exe]:

```python
delegate H(data: str) -> None

class A:
    b: int
    def __init__(self, `Self`: int, n: int):
        self.b = n

class E1(A):
    pass

class P:
    _v: int = 1
    property get v(SELF) -> int:
        return 3
    property set w(self, `Self`: int):
        pass
    event add e(self, `Self`: H):
        pass
    event remove e(self, `Self`: H):
        pass

def main():
    print(1)
```

  `SELF` as the receiver of a `@static` property strips the modifier, in the single and in the combined form; without a receiver it is added [exe]:

```python
class Zed:
    property get b() -> int:
        return 2
    @static
    property get c(SELF) -> int:
        return 3
    @static
    property get d(SELF) -> int:
        return 3
    @static
    property set d(SELF, v: int):
        pass
    property get g() -> int:
        return 3
    property set g(v: int):
        pass

def main():
    print(1)
```

  The same through an event, with `self` on the other accessor only (`e`) and with `self` not first (`f`) [exe]:

```python
delegate H(data: str) -> None

class A:
    @static
    event add e(h: H):
        pass
    event remove e(self, h: H):
        pass
    @static
    event add f(h: H, self):
        pass
    @static
    event remove f(h: H, self):
        pass

def main():
    print(1)
```

  `cls` as an ordinary parameter beside `self` in a constructor, `__add__`, `__lt__`, a property setter and an exception subclass's constructor: red if a site takes `IsReceiverName` for `IsSelfName` [exe].
  A fixture named `cls`, which a parameter of that name must not consume (TestFixtures 294) [host]:

```python
@test.fixture
def cls() -> int:
    return 5

@test.parametrize([(1,)])
def test_cls(cls: int):
    assert cls == 1
```

- **After:** MEMBERS-1.

### K7 — Optional and Result construction

- **Members:** EXPR-12, OPS-15. **Commits:** one. **Lines:** −54.
- **Helpers:** the first three in `Calls`, after `WrapInOptionalSome` (:347-358). They name no counted type, so no row moves there.

```csharp
/// <summary>
/// <c>Optional&lt;payload&gt;</c> in the plain spelling. The <c>global::Sharpy.Optional&lt;T&gt;</c> sites
/// build their own type name.
/// </summary>
private static GenericNameSyntax OptionalOf(TypeSyntax payload)
    => GenericName("Optional").WithTypeArgumentList(TypeArgumentList(SingletonSeparatedList(payload)));

/// <summary><c>Optional&lt;payload&gt;.Some(value)</c> over finished syntax.</summary>
private static ExpressionSyntax OptionalSome(TypeSyntax payload, ExpressionSyntax value)
    => StaticCall(OptionalOf(payload), IdentifierName("Some"), value);

/// <summary><c>Result&lt;ok, err&gt;.factory(value)</c> (<c>Ok</c> or <c>Err</c>) over finished syntax.</summary>
private static ExpressionSyntax ResultFactory(
    TypeSyntax ok, TypeSyntax err, string factory, ExpressionSyntax value)
    => StaticCall(
        GenericName("Result").WithTypeArgumentList(TypeArgumentList(SeparatedList(new[] { ok, err }))),
        IdentifierName(factory), value);

// Operators: a local function at the end of GenerateTryExpression (:895), called directly only.
(TypeSyntax Ok, TypeSyntax Err) MapResultTypes() => resultType != null
    ? (_typeMapper.MapSemanticType(resultType.OkType), _typeMapper.MapSemanticType(resultType.ErrorType))
    : (PredefinedType(Token(SyntaxKind.ObjectKeyword)), IdentifierName("Exception"));

// Operators (:955): same name and file, new parameters.
private ExpressionSyntax GenerateMultiExceptionTryExpression(
    TryExpression tryExpr, ExpressionSyntax operandExpr, TypeSyntax okTypeSyntax, TypeSyntax errTypeSyntax)
```

- **In:**

| Site | Becomes |
|---|---|
| Calls 331-340 (`GenerateOptionalNone`) | `=> MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, OptionalOf(_typeMapper.MapSemanticType(opt.UnderlyingType)), IdentifierName("None"));` |
| Calls 347-358 (`WrapInOptionalSome`) | `=> OptionalSome(_typeMapper.MapSemanticType(optType.UnderlyingType), value);` |
| Calls 533-539, 551-557 | `ResultFactory(okType, errType, "Ok", arg)`, `ResultFactory(okType, errType, "Err", arg)`; the two type maps, then `GenerateExpression`, stay above in that order |
| Expressions 1115-1118 and 1128-1133 | `ResultFactory(retOkTypeSyntax, retErrTypeSyntax, "Err", unwrapErrCall)` |
| Expressions 1149-1155 and 1157-1160 | `GenerateOptionalNone(returnOptionalType!)` |
| ExprOperators 1583-1584 and 1596-1602 | `OptionalSome(baseTypeSyntax, CastExpression(baseTypeSyntax, castOperand))` |
| ExprOperators 1610-1617 | `OptionalSome(baseTypeSyntax, IdentifierName(tempName))` |
| Operators 904-908, 920-925 | `GenerateExpression(tryExpr.Operand)` once, before the test for several exceptions; the multi branch and the typed branch each take `var (okTypeSyntax, errTypeSyntax) = MapResultTypes();` |
| Operators 955-965 | the operand and the two types come in as parameters |

- **Out:**
  - `global::` type names (D5), of which only the call uses K5's `StaticCall`: ControlFlow 1625-1628 and 1642-1645, Operators 968-971, Operators 1039-1040.
  - ExprOperators 1586-1591: the range-checked arm calls a helper and builds no `Optional`. ExprOperators 1595 and 1619-1626: their parentheses and the conditional stay.
  - TypeSyntaxMapper.cs:51, 56, 339, 480: type names in another class.
- **Differs:** the coercion sites pass a payload they already hold; the others map it in the call. `__coerce_temp_N` is still drawn at ExprOperators 1608, after the value and before `OptionalSome`. Both `try` forms generated the operand first already, so moving it above the branch reorders nothing.
- **Trap:** the untyped `try` (Operators 936-946) maps no type today; do not call `MapResultTypes` before the branches. A `ResultType` parameter on any helper raises a counted row (D3).
- **Census:** `emitter-inspection-allowlist.txt`, `RoslynEmitter.Operators.cs | type-name | ResultType` 2 -> 1 (a).
- **Probe:** [exe] `Some`, `None()`, `Ok` and `Err` as returns; `?` on an Optional and on a Result; `?.` on an Optional; `as?` from `object`, from a wider number and to a wider number; `try` untyped, `try[E]` and `try[E1 | E2]`, each with an operand that hoists; `maybe`. [project] an async function with `try`, and a construction from another module. The program under K5 is the only addition the pair needs beyond the corpus; it runs again here.
- **After:** K5 (`StaticCall`).

## DECL — Emitter core, compilation unit, module class, type declarations, static values, test fixtures

### DECL-1 — Delete the dead 'track parameters as declared variables' loops

`IN MEMBERS-1`

Facts the class form needs: besides MEMBERS-1's ranges, delete RoslynEmitter.ModuleClass.cs:234-238 (comment and empty `if (stmt is ClassDef or ...) { }`) and the comment line RoslynEmitter.TypeDeclarations.cs:101. The probe needs a [host] program with a test function that consumes a fixture (ModuleClass.cs:826-843 is inside `GenerateModuleTestClass`).

### DECL-2 — Delete three uncalled predicates and the write-only _memberDataVariables set

`LAND` · about −35 lines

- **Form:** Delete `IsModuleLevelConstant`, `IsModuleLevelVariable`, `IsFromImportSymbol`, the field `_memberDataVariables` with its comment, its `Clear()` and both `Add` calls. Delete the comment above the `Clear()` and the blank line below it too. In the doc comment of `GenerateMemberDataAttribute`, delete the sentence "Also records the variable name so ..." (TypeDeclarations.cs:1892-1893). Keep `HasExecutionOrderIssues` (RoslynEmitter.cs:1161-1167): it is called at Statements.Assignments.cs:1255 and 1324.
- **Sites:** RoslynEmitter.cs:470-474, 1143-1150, 1152-1159, 1169-1177; RoslynEmitter.ModuleClass.cs:115-121, 535; RoslynEmitter.TypeDeclarations.cs:1897.
- **Differs:** not a merge. The `Add` results are unused and the arguments have no side effect.
- **Census:** `emitter-inspection-allowlist.txt`, `RoslynEmitter.cs | type-name | Symbol` 11 -> 8 (a). `ExplicitInterfaceKeyCensusTests.cs:74`, `RoslynEmitter.ModuleClass.cs:135` -> `:128` (b); the token is `new Dictionary<string, List<PropertyDef>>()`. If only line 120 is deleted, the new value is `:134`.
- **Probe:** `@test.parametrize` over a module variable, on a module function and on a method of a test class [host].

### DECL-3 — One helper for the async/generator return-type wrap

`IN K3`

### DECL-4 — Build the IEnumerable/IAsyncEnumerable/IEnumerator/Task wrappers through QualifiedGenericName

`NARROW` · about −20 lines

- **Form:** `private static NameSyntax WrapInCollectionsGeneric(string name, TypeSyntax elementType)` in RoslynEmitter.cs, beside the three wrappers. It builds `System.Collections.Generic.<name><elementType>` with the `QualifiedName` / `GenericName` calls that stand there now. `WrapInIEnumerable`, `WrapInIAsyncEnumerable` and `WrapInIEnumerator` keep their signatures and become one-line calls. Iterators.cs calls `WrapInIEnumerator(elementType)`. Do not call `TypeSyntaxMapper.QualifiedGenericName`: it takes a `params` array and splits a string (D8). Leave `WrapInTask`, `TaskType()` and `ConvertSynthesizedInterfaceToBaseType` as they are.
- **Sites:** RoslynEmitter.cs:684-692, 698-706, 712-720; RoslynEmitter.ClassMembers.Iterators.cs:300-305.
- **Differs:** the generic name only.
- **Trap:** the names are plain `System...`, not `global::System...`. A global-qualified builder changes every wrapped return type (D5).
- **Census:** none.
- **Probe:** a generator, an async generator, a class with a generator `__iter__` and one with a generator `__reversed__`, and a class with `__next__` that reaches `GenerateEnumerableBridgeMembers` [exe].

### DECL-5 — Shared epilogue helpers for doc comments, type parameters and constraints

`IN K4`

### DECL-6 — One ParameterSymbol -> ParameterSyntax builder

`NARROW` · about −15 lines

- **Form:** `private static ParameterSyntax MappedParameter(string csharpName, TypeSyntax type, bool isVariadic)` in RoslynEmitter.cs, after `VariadicArrayType`. It wraps the type with `VariadicArrayType` when variadic, builds `Parameter(EscapedIdentifier(csharpName)).WithType(type)`, and adds the `params` modifier when variadic. Each caller keeps `ParameterCSharpName(p)` and its own `UnknownType` or null test that gives `object`.
- **Sites:** RoslynEmitter.TypeDeclarations.cs:832-837 (bridge), 891-902 (abstract stub); RoslynEmitter.ClassMembers.Constructors.cs:631-643 (constructor forwarder).
- **Differs:** only the forwarder has a default. It keeps its own `.WithDefault(GenerateParameterDefault(...))` at Constructors.cs:646-651, after the call. The bridge and the stub stay without a default. The re-export method (ModuleClass.cs:670-718) has other rules and is not a site.
- **Trap:** a backtick or keyword parameter name: use `EscapedIdentifier`, not `Identifier`.
- **Census:** none. `SeamSiteCount` stays 5 and `NullSentinelCount` stays 4 in this commit, because the `WithDefault` call does not move.
- **Probe:** a `Self` bridge, an abstract stub and an exception-subclass constructor forwarder, each with a variadic, a default, a keyword-only and a backtick-named parameter [exe] (an unresolved type is refused, SPY0202); an abstract class with an interface from another module [project].

### DECL-7 — Share the common parts of the sync and async fixture classes

`LAND` · about −20 lines

- **Form:** three helpers in RoslynEmitter.TestFixtures.cs, each over finished syntax:
  - `private static PropertyDeclarationSyntax FixtureValueProperty(TypeSyntax type)`, with `ClrDefaultInitializer()` (StaticValues.cs:56-58) as the initializer.
  - `private static StatementSyntax FixtureValueAssignment(ExpressionSyntax value)`
  - `private static FieldDeclarationSyntax FixtureTeardownField(TypeSyntax delegateType)`, which applies `NullableType(...)`.
- **Sites:** RoslynEmitter.TestFixtures.cs:191-206 and 347-361 (property), 151-154 and 382-385 (assignment), 167-170 and 367-370 (teardown field).
- **Differs:** the teardown type is `System.Action` in the sync class and `FuncOfTaskType()` in the async class; the caller passes it. The async assignment is generated under `SetAsyncScope(true)`: the `GenerateExpression` call stays at the caller, in that scope.
- **Trap:** a value expression that hoists (walrus, comprehension). Generate setup, then value, then teardown, as now; another order renumbers the temporaries.
- **Census:** `emitter-inspection-allowlist.txt`, `RoslynEmitter.TestFixtures.cs | type-name | NullableType` 2 -> 1 (a). The `TaskType` row stays 4. The lambdas, the conditional access and the `if` stay in `GenerateFixtureClass` and `GenerateAsyncFixtureClass`, so their `SinkPushingTotalityTests` rows stay.
- **Probe:** sync and async, each with return, yield and no value, with and without a docstring, and with a value expression holding a walrus or a comprehension [host].

### DECL-8 — Helpers for string-argument attributes

`IN K4`

### DECL-9 — Use DeclaredTypeSymbol(name) at its open-coded copies

`LAND` · about −8 lines

- **Form:** call the existing `DeclaredTypeSymbol(string name)` (TypeDeclarations.cs:1233-1235). `DeclaredEnumSymbol` keeps its `TypeKind.Enum` test on the result.
- **Sites:** RoslynEmitter.TypeDeclarations.cs:1020-1022, 1265-1269, 2011-2013; RoslynEmitter.ClassMembers.cs:44-46.
- **Differs:** only the enum site filters by kind.
- **Trap:** a nested type with the name of a top-level type. Call it before `_currentTypeSymbol` is replaced, as now. TypeDeclarations.cs:535, 736 and 1184 use the global lookup alone and stay out.
- **Census:** all (a), except the because-string (f). Each row states its count against the commit's own base.
  - `emitter-inspection-allowlist.txt`: `RoslynEmitter.TypeDeclarations.cs | type-name | TypeSymbol` 17 -> 14; `RoslynEmitter.TypeDeclarations.cs | name-lookup | predicate` 10 -> 7; `RoslynEmitter.ClassMembers.cs | type-name | TypeSymbol` 1 -> row deleted; `RoslynEmitter.ClassMembers.cs | name-lookup | predicate` 3 -> 2 (2 -> 1 after MEMBERS-20).
  - `NameResolutionDifferentialTests.N6LookupCensus.cs`: `RoslynEmitter.TypeDeclarations.cs` 11 -> 8; `RoslynEmitter.ClassMembers.cs` 1 -> row deleted; the total falls by 4 in both literals (:447 and :456), 308 -> 304 in this Order, after EXPR-24, with the step added to the because-string.
- **Probe:** a nested type that shares its name with a top-level type, for class, struct, interface, enum, string enum and union [exe].

### DECL-10 — Remove unreachable fallbacks in CodeGenInfo name resolution

`NARROW` · about −5 lines

- **Form:** MEMBERS-19 removes the two dead fallbacks (RoslynEmitter.cs:949-951 and 1125-1129). This candidate does the rest. Drop the parameter `isNewDeclaration` of `GetCSharpNameForSymbol` and the argument at its three callers; inside, pass `isNewDeclaration: false` to `TryResolveFromCodeGenInfo`, which ignores it. Drop `&& GetCodeGenInfo(symbol) == null` in `GetMangledVariableName`, which is always true there. Add no wrapper method: a `Symbol` parameter raises a counted row.
- **Sites:** RoslynEmitter.cs:1118, 1126, 1007-1008; RoslynEmitter.Statements.ControlFlow.cs:1077, 1333, 1431.
- **Differs:** `isNewDeclaration` stays on `GetMangledVariableName`, `ResolveViaNodeKeyedSymbol` and `TryGetCSharpNameFromCodeGenInfo`: it gates the parameter overrides and the type and function arms.
- **Census:** none. The `RoslynEmitter.cs | type-name | Symbol` row and the N6 rows `RoslynEmitter.cs:TryGetCSharpNameFromCodeGenInfo` and `RoslynEmitter.cs:GetMangledVariableName` do not move.
- **Probe:** `with ... as`, `with assert_raises(...) as`, a `with` over dunder context managers, an inlined operator body, a redeclared local (`x`, `x_1`), a module variable with an execution-order issue [exe].
- **After:** MEMBERS-19 (it edits the same call in `GetCSharpNameForSymbol`).

### DECL-11 — Merge the enum and union symbol-shell pre-scans

`DROP`

The merged local function would hold the act of defining enum and union symbols during emission, which is a Rule 2 site; nothing over finished syntax is shared (D9).

### DECL-12 — Drop unused parameters of CollectSynthesizedInterfaces and a one-caller overload

`LAND` · about −12 lines

- **Form:** `private List<BaseTypeSyntax> CollectSynthesizedInterfaces(string originalTypeName)`; drop the parameters `body`, `explicitBaseClasses` and `className` with their arguments. Delete the overload `GenerateModifiersFromDecorators(IReadOnlyList<Decorator>, string?, bool)`; its one caller becomes `GenerateModifiersFromDecorators(func.Decorators, ModifierContext.Member, func.Name, func.IsNameBacktickEscaped)`.
- **Sites:** RoslynEmitter.TypeDeclarations.cs:728-732, 481, 957; 279-289 and its caller at 91.
- **Differs:** not a merge. The dropped arguments are property reads and locals, with no side effect.
- **Census:** none.
- **Probe:** a class and a struct with protocol dunders, a decorated function, a `_name` function and a `__name` function [exe].

### DECL-13 — One dispatch for walking a named base interface

`LAND` · about −10 lines

- **Form:** a local function `void CollectNamed(string name)` in the method that holds the two copies. If `_interfaceDefinitions` contains the name, it calls `CollectFromInterfaceAst(name)`. Otherwise it calls `SymbolTable.LookupType(name)` and, for an interface, `CollectFromInterfaceSymbol`. Call it directly; never convert it to a delegate (D8).
- **Sites:** RoslynEmitter.TypeDeclarations.cs:662-677, 683-700.
- **Differs:** where the name comes from. Each caller keeps its own null-or-empty test.
- **Trap:** the order of the stubs is the traversal order; keep both loops and the AST walk before the symbol walk. Keep the `AddError` tripwire in `CollectFromInterfaceAst`.
- **Census:** `NameResolutionDifferentialTests.N6LookupCensus.cs`: `RoslynEmitter.TypeDeclarations.cs` 11 -> 10 (8 -> 7 after DECL-9) (a); the total falls by 1 in both literals, 304 -> 303 in this Order (a), with the step added to the because-string (f). `ReportingSiteCount` does not move.
- **Probe:** an abstract class over same-module interfaces that have base interfaces [exe]; the same with imported interfaces, checking the stub order [project].

### DECL-14 — Use ModuleLayout.NamespaceParts for the from-import container path

`LAND` · about −10 lines

- **Form:** `FromImportMembersClassPath` keeps its name and return type and returns `layout.NamespaceParts(_context.ProjectNamespace).Append(layout.MembersClassName)`. Both callers drop their split of the project namespace and call `.ToArray()` on the result. Update its doc comment: the path now starts at the project namespace. `NamespaceParts` (Semantic/SemanticInfo.cs:3565-3572) is not edited.
- **Sites:** RoslynEmitter.CompilationUnit.cs:364-368, 389-399; RoslynEmitter.ModuleClass.cs:640-644.
- **Differs:** none. Both callers skip a null or empty root and split on `.`, as `NamespaceParts` does. Keep the missing-layout exception (CompilationUnit.cs:401-404) unchanged.
- **Census:** none. The call of `GetModuleLayout` stays in `FromImportMembersClassPath`, so `ReaderCount` stays 17.
- **Probe:** a project with no root namespace, a simple one and a dotted one, each with a from-import of a module, of a package, and a package `__init__` re-export [project]; a directory fixture under root `Sharpy.Test` [project], because that route runs with the test host off. The project with no root namespace is built in process with `ProjectConfig`.

### DECL-15 — Extract the module field name rule

`LAND` · about −7 lines

- **Form:** `private static string ModuleFieldName(VariableDeclaration varDecl)` in RoslynEmitter.Statements.Assignments.cs, directly before `ModuleFieldNameAndType`: `NameCasing.ResolveConstant` when `varDecl.IsConst` or `NameFormDetector.IsConstantCaseName(varDecl.Name)`, else `NameCasing.ResolveField`. `ModuleFieldNameAndType` and `GenerateMemberDataProperty` call it. Do not call `ModuleFieldNameAndType` for the name alone: it also maps the type.
- **Sites:** RoslynEmitter.Statements.Assignments.cs:1280-1284; RoslynEmitter.ModuleClass.cs:564-572.
- **Differs:** ModuleClass.cs reads `variableName`, which equals `varDecl.Name` by the lookup at 556-558. `GenerateReExportProperty` (ModuleClass.cs:726-732) has another rule and is not a site.
- **Census:** none. The lambda of `GenerateMemberDataProperty` stays in its method (a `SinkPushingTotalityTests` row).
- **Probe:** parametrize over a const, an upper-case non-const, a lower-case and a backtick-named variable [host].

### DECL-16 — One lookup for a stdlib module's C# class path

`LAND` · about −5 lines

- **Form:** `private string? NetModuleClassPath(string moduleName)` in RoslynEmitter.CompilationUnit.cs, beside `ConvertNetModuleToFullyQualified`. It reads the class name from `SemanticBinding`, returns null when that is null, and otherwise returns `ConvertNetModuleToFullyQualified(moduleName, <namespace>, <class name>)`, which is not changed. The three sites in CompilationUnit.cs `continue` on null. The site in Expressions.Access.cs calls it under its own `IsStdlibModule` test. Keep the comment about modules with no class name (#898).
- **Sites:** RoslynEmitter.CompilationUnit.cs:267-271, 292-301, 355-359; RoslynEmitter.Expressions.Access.cs:2073-2085.
- **Differs:** what each site does with the path. The two alias arms build `NameEquals` in different ways, and the other two sites cut `global::` and split on `.`; all of that stays at the site.
- **Trap:** a module with a class name and no recorded namespace. It must still give `global::Sharpy.<class>`; return null only for a null class name. An empty class name still takes the PascalCase fallback.
- **Census:** none.
- **Probe:** `import math`, `import math as m`, `import os.path`, `import fractions`, `from math import sqrt`, with a member used through each, and the Stdlib sources [stdlib]. The Expressions.Access.cs site runs only for a stdlib module whose `ModuleSymbol` has no C# class name; if no probe reaches it, leave that site as it is.

### DECL-17 — Use VariadicArrayType for one-dimensional T[]

`IN EXPR-3`

Facts the class form needs: two sites outside EXPR-3's list call the same helper: RoslynEmitter.ModuleClass.cs:596-602 (element type `object`, elements `rowElements`) and RoslynEmitter.TypeDeclarations.cs:1496-1500 (element type `classType`, elements `memberFieldNames.Select(EscapedIdentifierName)`). Neither has an explicit size. No census edit. Probe: parametrize over a module variable of tuples [host] and a string enum [exe].

### DECL-18 — Express FlushIntoStatement through WithScopeSink

`DROP`

The form adds a closure and an `Action` per constructor statement where the replaced body allocated neither (D8), and no delegate-free form removes the duplicate.

### DECL-19 — Reuse EmitUnrecognizedStatementDiagnostic in GenerateBodyStatement's switch

`LAND` · about −4 lines

- **Form:** keep the switch and the `if` after it in `GenerateBodyStatements`. Inside that `if`, call `EmitUnrecognizedStatementDiagnostic(stmt);` in place of the hand-written `AddError`, and ignore the result.
- **Sites:** RoslynEmitter.Statements.cs:232-236. The helper is at RoslynEmitter.cs:1343-1351.
- **Differs:** none: same message, code, line and column.
- **Trap:** a type alias in a function body (`type Num = int`). The switch's default arm must stay `_ => null`; if it reported, the alias would give SPY0510.
- **Census:** `EmitterDiagnosticLocationRosterTests.cs:49`, `ReportingSiteCount` 24 -> 23 (a), with the comment above it updated (f).
- **Probe:** the two tests of `UnrecognizedStatementDiagnosticTests` [synthetic]; a type alias in a function body, at module level and in a class body [exe].

## MEMBERS — Class members, type syntax mapper, context, name resolution, registries

### MEMBERS-1 — Delete the no-op 'track parameters' loops left by the removed slot tracking

`LAND` · about −100 lines

- **Form:** Delete the loops, the empty `if`/`else` blocks and their comments. Keep every `ResetMethodScope()` call, every `AccessorParamRewrite` using, and the locals `writesValue`, `valueParamName`, `indexParam`, `paramsExcludingFixtures` and `consumedForFunc`: later code reads them. One commit with DECL-1.
- **Sites:** RoslynEmitter.ClassMembers.Constructors.cs:29-31,52-60; RoslynEmitter.ClassMembers.Iterators.cs:76-83,176-183,245-252; RoslynEmitter.ClassMembers.Methods.cs:43-45,221-237,627-634; RoslynEmitter.ClassMembers.Properties.cs:182-187,215-222,470-476,596-609,1015-1023,1073-1076; RoslynEmitter.ModuleClass.cs:234-238,827-837,839-843; RoslynEmitter.TypeDeclarations.cs:101-114
- **Differs:** Some loops skip `self`, some skip `self` and `cls`, some branch on `IsLateBound` with empty arms, one walks consumed fixtures. None writes a field or a local that is read.
- **Census:** none
- **Probe:** Method, static method, constructor, generator and plain `__iter__`, `__next__`, `__reversed__`, indexer, property accessors (single, combined, mixed), interface default method and module function, each with a keyword-named and a backtick parameter [exe]. A `@test` function with a late-bound parameter and one that consumes a fixture [host].

### MEMBERS-2 — One generator for the __len__ and __bool__ properties

`LAND` · about −45 lines

- **Form:** `private PropertyDeclarationSyntax GenerateProtocolProperty(FunctionDef func, SyntaxKind returnKeyword, string propertyName)` in RoslynEmitter.ClassMembers.Methods.cs. The two registry handlers pass (`BoolKeyword`, `ProtocolConstants.IsTrue`) and (`IntKeyword`, `ProtocolConstants.Count`). Delete `GenerateBoolProperty` and `GenerateLenProperty`. Put one doc comment on the new method and delete the orphan one.
- **Sites:** RoslynEmitter.ClassMembers.Methods.cs:376-420,475-522 (the two generators), 422-425 (orphan comment); RoslynEmitter.ClassMembers.cs:666,672 (callers)
- **Differs:** Only the return keyword and the property name.
- **Trap:** Keep the `PropertyDeclaration(TypeSyntax, string)` overload, which makes a plain identifier.
- **Census:** emitter-inspection-allowlist.txt, `RoslynEmitter.ClassMembers.Methods.cs | name-lookup | predicate` 5 -> 4 (a)
- **Probe:** `__len__` and `__bool__` on a class and a struct: plain, docstring, `@abstract`, `@virtual`, `@override`, `@final` [exe]
- **After:** MEMBERS-4 (class K4 edits the doc-comment blocks at 414 and 516)

### MEMBERS-3 — Shared epilogue for class properties: explicit interface or modifiers, then attributes

`IN K4`

### MEMBERS-4 — Helpers for the attribute-list, doc-comment and type-parameter guards

`IN K4`

### MEMBERS-5 — Remove the unused fieldTypeMapping dictionary and the doubled GenerateExpression arm

`LAND` · about −15 lines

- **Form:** `assignValue = GenerateExpression(assign.Value);`, followed by the unchanged `ApplyOptionalDelegateConversion` call. Drop the `fieldTypeMapping` parameter of `GenerateConstructor`, the dictionary, its two fills, the argument at the call, and the comments about it. `GenerateConstructor` keeps its name and file.
- **Sites:** RoslynEmitter.ClassMembers.Constructors.cs:24,180-185; RoslynEmitter.ClassMembers.cs:29,108-112,122-125,334
- **Differs:** Nothing. Exactly one `GenerateExpression` call runs on either path today.
- **Census:** none. The `GenerateConstructor` row of OperandOrderEntryPointTotalityTests.cs stays valid.
- **Probe:** Explicit `__init__` that stores typed, untyped, nullable and Optional fields, an auto-property, and an expression that hoists, on a class, a struct and a generic class [exe]

### MEMBERS-6 — Shared parameter and assignment builders for the synthesized dataclass and struct constructors

`LAND` · about −45 lines

- **Form:** Two helpers.
  - `private ParameterSyntax SynthesizedConstructorParameter(string name, TypeSyntax type, Expression? defaultValue, bool isOptional, bool perInstanceDefault)` in RoslynEmitter.ClassMembers.Constructors.cs. It keeps both spellings: `.WithDefault(GenerateParameterDefault(...))` and the null sentinel `.WithDefault(EqualsValueClause(LiteralExpression(SyntaxKind.NullLiteralExpression)))`. The home is fixed: any file other than Constructors.cs or Dataclass.cs needs a new allowlist row.
  - `private static ExpressionStatementSyntax AssignThisMember(string csharpName, ExpressionSyntax value)` in the static helper block of RoslynEmitter.cs.
- **Sites:** parameters: RoslynEmitter.ClassMembers.Dataclass.cs:181-210, RoslynEmitter.ClassMembers.Constructors.cs:485-508. Stores: RoslynEmitter.ClassMembers.Constructors.cs:297-305,457-464,529-536, RoslynEmitter.ClassMembers.Dataclass.cs:237-244
- **Differs:** Callers compute these and pass them.
  - Name: the dataclass uses `DataclassConstructorParameterName`, the struct uses the source name.
  - Type: the dataclass maps the recorded semantic type, the struct maps the annotation.
  - Optional test: the dataclass reads `GetVariableType(field) is Semantic.OptionalType`, the struct reads `fieldDecl.Type is { IsOptional: true }`.
  - Default: the dataclass looks it up in `classBody` only when `HasDefaultValue`.
- **Trap:** The explicit constructor's store at Constructors.cs:167-170 uses `EscapedIdentifierName`; the four sites use plain `IdentifierName`. Leave that store out, or a keyword-named field changes output.
- **Census:**
  - EmitterParameterDefaultSeamConformanceTests.cs:84 `SeamSiteCount` 5 -> 4 (a); :95 `NullSentinelCount` 4 -> 3 (a)
  - same file, the class doc at 40-45 and the constants' docs at 81-82 and 87-93: site lists and totals follow the counts (f)
  - emitter-inspection-allowlist.txt, `RoslynEmitter.ClassMembers.Dataclass.cs | type-name | NullableType` 6 -> 5 (a). MEMBERS-7 lowers the same row; the later commit subtracts from the value it finds.
- **Probe:** Struct auto-constructor and dataclass with a required field, literal default, null default, Optional default, mutable-collection default, inherited dataclass fields and a keyword-named field [exe]

### MEMBERS-7 — Dataclass value members: one emission block, one operator generator, one field-name lookup

`NARROW` · about −45 lines

- **Form:** Three edits. The field-name lookup is not shared: a helper that takes a `VariableSymbol` raises a pinned row.
  1. `private void AddDataclassValueMembers(List<MemberDeclarationSyntax> members, string className)` in RoslynEmitter.ClassMembers.cs. It reads `_currentTypeSymbol`, computes the options and fields itself, and adds the Eq group, then the Repr member. Both hosts call it.
  2. Delete the empty-fields branch in `GenerateDataclassEquals`; `GenerateFieldEqualsChain` returns the same `true` literal. Keep the method name and its `IfStatement` at 300.
  3. `private static OperatorDeclarationSyntax GenerateDataclassEqualityOperator(TypeSyntax selfType, SyntaxKind operatorToken)` in RoslynEmitter.ClassMembers.Dataclass.cs replaces the two operator generators.
- **Sites:** RoslynEmitter.ClassMembers.Dataclass.cs:112-125,310-318,448-506; RoslynEmitter.ClassMembers.cs:353-372
- **Differs:** `!=` uses `ExclamationEqualsToken` and wraps the call in `LogicalNotExpression`. The two emission blocks agree in order, options and self type.
- **Trap:** The home and the parameter types of item 1 are fixed. In Dataclass.cs, a `TypeSymbol` parameter raises 3 -> 4 and a `VariableSymbol` parameter raises 12 -> 13.
- **Census:** emitter-inspection-allowlist.txt, `RoslynEmitter.ClassMembers.Dataclass.cs | type-name | NullableType` 6 -> 4 (a). MEMBERS-6 lowers the same row; the later commit subtracts from the value it finds.
- **Probe:** Dataclass with and without `__init__`, `eq=False`, `repr=False`, frozen, zero fields, inherited, generic, more than 8 fields [exe]

### MEMBERS-8 — Collapse the property access-modifier helpers

`LAND` · about −30 lines

- **Form:** `private static AccessorDeclarationSyntax WithAccessorAccess(AccessorDeclarationSyntax accessor, SyntaxKind accessorAccess, SyntaxKind propertyAccess)` in RoslynEmitter.ClassMembers.Properties.cs. Every caller passes `MemberAccessKeyword(...)` directly. Where the property or event keyword is already fetched for `GenerateMethodModifiers`, hold it in a local and pass that. Delete `GetAccessModifier` and the orphan comment. `GetWidestAccessModifier` stays for the split-auto form only and returns `SyntaxKind`, so the `??` at 357 goes.
- **Sites:** RoslynEmitter.ClassMembers.Properties.cs:356-357,359-363,448-449,479-481,504-506,554,568-569,630-637,672-683,685-687,694-714; RoslynEmitter.ClassMembers.Events.cs:122,168-169,208-215
- **Differs:** The event accessor takes its keyword from `MemberAccessKeyword(eventDef, accessorLevel: true)`, the property accessors from `MemberAccessKeyword(PropertyDef)`.
- **Trap:** `MemberAccessKeyword` reports a diagnostic when the symbol is missing. Keep the number of calls per accessor, and keep each call after its accessor's `GenerateSuite`.
- **Census:** none
- **Probe:** Split-auto, combined and mixed properties over the pairs of public, protected, internal and private on getter and setter, by decorator and by underscore name; an explicit-interface property; a function-style event whose add and remove differ in access [exe]

### MEMBERS-9 — One rule for 'self means instance, no self means static'

`IN K6`

### MEMBERS-10 — Use one accessor-kind map and one accessor-body builder

`NARROW` · about −28 lines

- **Form:** Rename `InterfaceAccessorKind` to `AccessorKindOf` (same file, RoslynEmitter.ClassMembers.Properties.cs) and call it in both class generators in place of their switches. Compute `writesValue` as `IsWritingAccessor(accessorKind)`, using the existing predicate at 1125. No accessor-body builder: it would merge three sites that RewriteScopeShadowingConformanceTests documents one by one.
- **Sites:** RoslynEmitter.ClassMembers.Properties.cs:578-594,1013,1050-1063,1206 (converted); 1150,1179,1192 (renamed)
- **Differs:** Nothing in the map: `Set` and `Init` have their own kinds, everything else is `Get`. The class forms take the semicolon arm when the property is abstract and the interface form when the body is a stub; both conditions stay where they are.
- **Census:** none
- **Probe:** Get, set and init accessors in the combined, single, mixed and interface-default forms, with a setter parameter not named `value` [exe]
- **After:** MEMBERS-1 (it deletes the empty blocks at 596-609, 1015-1023 and 1073-1076 that read `writesValue`)

### MEMBERS-11 — Fold the single interface property generator into the grouped one

`LAND` · about −25 lines

- **Form:** Delete `GenerateInterfacePropertyFromDef` and the `Count == 1` early return. Rewrite the doc comment at 1128-1137, whose `<see cref>` names the deleted method. The comment in TestFixtures/properties/accessor_param_interface_default.spy:1 also names it; leave the fixture unedited.
- **Sites:** RoslynEmitter.ClassMembers.Properties.cs:1128-1137 (doc), 1140-1141, 1214-1238
- **Differs:** The single form reads `propDef.Type` first, the grouped form reads `DeclaredTypeAnnotation()`. They agree: the parser sets `Type` only on the auto form, where `DeclaredTypeAnnotation()` returns it. With one auto half `customKinds` is empty, so every accessor kind is emitted in the same order.
- **Census:** ModuleCalleeQualificationMatrixTests.cs:433, row `RoslynEmitter.ClassMembers.Properties.cs::GenerateInterfacePropertyFromDef` -> removed (c)
- **Probe:** Interface with one auto property (get, set, init), one function-style get, set and init as stub and as default, and an unannotated setter [exe]

### MEMBERS-12 — One builder for a property's private backing field

`LAND` · about −20 lines

- **Form:** `private static FieldDeclarationSyntax BackingField(TypeSyntax type, string name, bool isStatic, ExpressionSyntax? initializer)` in the static helper block of RoslynEmitter.cs, with `EscapedIdentifier(name)` for the declarator.
- **Sites:** RoslynEmitter.ClassMembers.Properties.cs:427-440,821-835,880-890
- **Differs:** Only the auto form (821-835) adds `static`.
- **Trap:** Each caller generates the initializer at its present point and passes the finished expression. In the auto form that is line 819, after the property and its attributes; moving it can renumber fresh names.
- **Census:** none
- **Probe:** Mixed auto and custom property, and a lone `property set`, with literal, None, Optional and hoisting initializers, instance and `@static`, on a class and a struct [exe]. For the hoisting initializer use a chained comparison (`f() < 3 < 5`): a comprehension or a walrus there is SPY0909 at the base (#2817) and a list spread is SPY0908 after emission. An observer property with an initializer, feature `property_observers` enabled [exe].

### MEMBERS-13 — Drop 'annotation == null ? object' tests that MapType already performs

`LAND` · about −45 lines

- **Form:** `_typeMapper.MapType(x.Type)` at each site, with a null-conditional where the owner can be null: `handlerParam?.Type`, `valueParam?.Type`. `MapType(null)` already returns `object` (TypeSyntaxMapper.cs:305-311).
- **Sites:** 18 sites: RoslynEmitter.ClassMembers.Constructors.cs:479-481; RoslynEmitter.ClassMembers.Dataclass.cs:25-33; RoslynEmitter.ClassMembers.Events.cs:50-52,113-119,254-256; RoslynEmitter.ClassMembers.LruCache.cs:125-127,131-133; RoslynEmitter.ClassMembers.Properties.cs:166-168,349-351,417-425,548-550,733-741,876-878,996-999,1145-1147; RoslynEmitter.TestFixtures.cs:63-65; RoslynEmitter.TypeDeclarations.cs:173-175,189-191
- **Differs:** Nothing: all 18 fall back to `object`.
- **Trap:** Sites that fall back to `void` or to the class type, or that have a const arm (`ClassFieldType`), are not in the list and must stay.
- **Census:** none
- **Probe:** Unannotated property setter on a class and an interface; unannotated event accessor [exe]. An unannotated parameter anywhere else is refused (SPY0226), so those sites rest on `MapType(null)`. A fixture with no return annotation [host].

### MEMBERS-14 — Name the self/cls receiver test

`IN K6`

### MEMBERS-15 — One wrapper for async and generator return types

`IN K3`

- Facts the class form needs: K3 takes only the return-type wrapper. The shared `System.Collections.Generic` builder and RoslynEmitter.ClassMembers.Iterators.cs:300-305 belong to DECL-4.

### MEMBERS-16 — One Func/Action builder in TypeSyntaxMapper

`LAND` · about −45 lines

- **Form:** Two private static helpers in TypeSyntaxMapper.cs, over finished syntax only.
  - `TypeSyntax DelegateTypeName(TypeSyntax[] parameters, TypeSyntax? returnType)`, where null means void. It returns `System.Action` without type arguments, `System.Action<...>` or `System.Func<...>`.
  - `private static TupleElementSyntax NamedTupleElement(TypeSyntax type, string? name) => name == null ? TupleElement(type) : TupleElement(type).WithIdentifier(RoslynEmitter.EscapedIdentifier(name));`. Each caller keeps its own `Select` and its own `SyntaxFactory.TupleType(SeparatedList(..))`, so no array is added (D8): `elementTypes.Select((t, i) => NamedTupleElement(t, tupleType.ElementNames!.Value[i]))` and `type.TypeArguments.Select((ta, i) => NamedTupleElement(MapType(ta), type.TupleElementNames[i]))`.
- **Sites:** TypeSyntaxMapper.cs:206-234,407-443,880-908 (delegates); 255-269,387-403 (named tuples)
- **Differs:** The void test reads `VoidType` at 215 and `IsVoidType(annotation)` at 416 and 889; it stays in each caller. The annotation forms wrap the result in `WrapOptionalOrNullable`; that also stays.
- **Trap:** Each caller maps the parameters first and then the return type, void included, as today. The one-element tuple test at 249-252 stays ahead of the named arm. Keep the spelling `SyntaxFactory.TupleType(`: an unqualified `TupleType(` raises a pinned row.
- **Census:** none
- **Probe:** Function types with 0, 1 and 3 parameters, void and valued return, and a nested function type, as a parameter, a field, an alias and an inferred local; named tuples (all names; some names is SPY0118), as an annotation and as an inferred type [exe]. TypeSyntaxMapper.cs:387-403 runs only for an annotation with no recorded type (the return at 325-330 comes first), and no program is known to reach it. Its account is a new unit test in T1's class that calls `MapType` on a named-tuple annotation without `SemanticInfo` and asserts the text; without that test the arm stays as it is.

### MEMBERS-17 — Name the 'defined in another file' test in TypeSyntaxMapper

`NARROW` · about −14 lines

- **Form:** `private bool IsFromAnotherFile(string? definingFilePath)` in TypeSyntaxMapper.cs. Callers pass `symbol.DefiningFilePath`. Merge the two arms at 851-863, which return the same call, into one condition.
- **Sites:** TypeSyntaxMapper.cs:181-183,600-602,725-727,851-863
- **Differs:** At 725-727 the test is joined to `position == NamePosition.Construction`, which stays at the site.
- **Trap:** A `TypeSymbol` parameter raises the pinned row `TypeSyntaxMapper.cs | type-name | TypeSymbol` 12 -> 13. RoslynEmitter.Expressions.Access.cs:575-577 omits the `SourceFilePath` test; leave it out.
- **Census:** none
- **Probe:** Local, imported, alias-imported, nested, generic and .NET types, each as an annotation and as a recorded expression type, plus a type whose name equals its namespace, over at least two files [project]

### MEMBERS-18 — Dead members and arms in the mapper, context and registries

`NARROW` · about −58 lines, plus about 39 lines of tests

- **Form:** Delete the following.
  - TypeSyntaxMapper: the `Self` arm of `MapType`, `CreateCollectionType`, `CreateDictType`, `MakeNullable`.
  - CodeGenContext: `IsBuiltinType`.
  - CollectionTypeRegistry: `IsCollection`, and the record fields `SharpyName`, `CSharpTypeName` and `ExpectedTypeArgCount` with their arguments in the three entries.
  - DunderCodeGenRegistry: the `Body` field of `DunderCodeGenContext`, its doc line, and its argument at the constructor call.
- **Sites:** TypeSyntaxMapper.cs:373-379,953-969,979-985; CodeGenContext.cs:174-177; CollectionTypeRegistry.cs:10,11,14,24-43,46-49; DunderCodeGenRegistry.cs:36,40; RoslynEmitter.ClassMembers.cs:194-195; src/Sharpy.Compiler.Tests/CodeGen/TypeSyntaxMapperTests.cs:452-490
- **Differs:** nothing is merged; every edit is a deletion.
- **Trap:** These are live and stay: `IsVoidType` (974), `MakeArrayType` (990) and its test, `AddMethodName`, `SpreadMethodName`, `ClassName`, `DundersPresent`, and the generic-alias arm at 349-354, which still returns for a recorded `UnknownType`. `IsCollection` and `SharpyName` have living namesakes (`TypeUtils.IsCollection`, the `[SharpyName]` attribute and its string literal): those do not name the deleted members, so D7 holds.
- **Census:**
  - emitter-inspection-allowlist.txt, `TypeSyntaxMapper.cs | type-read | GetTypeAnnotation` 3 -> 2 (a)
  - same file, `TypeSyntaxMapper.cs | type-name | SelfType` 3 -> 2 (a)
  - same file, `TypeSyntaxMapper.cs | type-name | NullableType` 4 -> 3 (a)
  - TypeSyntaxMapperTests.cs: the `CreateCollectionType`, `CreateDictType` and `MakeNullable` tests -> deleted (e)
- **Probe:** `Self` as a return type, a parameter and a nested generic argument, on a class, a generic class and an interface; spread and comprehension literals of list, dict and set; a class with `__len__`, `__iter__` and `__next__` [exe]

### MEMBERS-19 — Trim NameResolutionService to what it decides

`LAND` · about −25 lines

- **Form:** Three edits.
  1. Move the body of `TryResolveFromCodeGenInfoInternal` into the public `TryResolveFromCodeGenInfo` and delete the twin. The public method keeps its name, signature and `string?` return and gains `[return: NotNullIfNotNull(nameof(codeGenInfo))]`, as Semantic/SymbolMemberCollections.cs:50 does. Its doc says it returns null only when `codeGenInfo` is null. `ResolveName` calls it and keeps its own signature.
  2. Drop the two dead fallbacks to `info.GetVersionedCSharpName()` in RoslynEmitter.cs. Both callers hold a non-null `info`; the attribute lets them compile without `!`.
  3. Delete the private `EscapeCSharpKeyword` wrapper in RoslynEmitter.CompilationUnit.cs. Its one caller uses `NameResolutionService.EscapeCSharpKeyword`.
- **Sites:** NameResolutionService.cs:54,102-156; RoslynEmitter.cs:949-951,1125-1129; RoslynEmitter.CompilationUnit.cs:291,572-575
- **Differs:** Nothing: the public method only forwards, and both `EscapeCSharpKeyword` bodies call `Shared.CSharpKeywords.EscapeIfNeeded`.
- **Trap:** Add no non-null wrapper in RoslynEmitter.cs: its `Symbol` parameter raises `RoslynEmitter.cs | type-name | Symbol`. DECL-10 owns the `isNewDeclaration` argument of `GetCSharpNameForSymbol`.
- **Census:** emitter-inspection-allowlist.txt, `NameResolutionService.cs | type-name | Symbol` 4 -> 3 (a)
- **Probe:** Redeclared local, module-level variable read from a function, a module variable with an execution-order issue, keyword-named and backtick locals, loop and `with` variables [exe]. A stdlib module import [stdlib]. An imported user module under a keyword-named alias [project].

### MEMBERS-20 — Stop re-reading a field's name from the generated declaration

`LAND` · about −18 lines

- **Form:** Drop the two reassignments of `fieldName`; line 72 already holds the same text. Store the result of `GenerateField(...)` directly. `guardedFields[varDecl] = codeGenInfo` then needs the `!` that line 87 carried. Rename `InterfaceFieldInfo` to `DeclaredFieldInfo(VariableDeclaration)`, still in RoslynEmitter.ClassMembers.cs, and call it at the three lookups that want only the `CodeGenInfo`. Do not name it `FieldInfo`, which reads as the reflection type.
- **Sites:** RoslynEmitter.ClassMembers.cs:70-71,87,99-103 (converted), 530,572 (renamed); RoslynEmitter.ClassMembers.Properties.cs:85-86; RoslynEmitter.ClassMembers.Constructors.cs:382-383
- **Differs:** RoslynEmitter.ClassMembers.cs:70 reads the local `typeSymbol`, the others `_currentTypeSymbol`; line 48 makes them the same object. `IsSynthesizedConstructorField` (Constructors.cs:260) needs the symbol itself and stays.
- **Census:** emitter-inspection-allowlist.txt, `name-lookup | predicate` rows, all (a):
  - `RoslynEmitter.ClassMembers.cs` 3 -> 2. DECL-9 lowers the same row; the later commit subtracts from the value it finds.
  - `RoslynEmitter.ClassMembers.Properties.cs` 1 -> 0, row deleted
  - `RoslynEmitter.ClassMembers.Constructors.cs` 2 -> 1
- **Probe:** Keyword-named and backtick fields read in a constructor and a method, on a class, struct, nested type and dataclass; a static field with a guarded initializer; a `const` field [exe]

### MEMBERS-21 — One generator call for a nested type declaration

`DROP`

- A merged generator adds a third statement-kind switch, which needs a new DispatchSiteInventoryTests row with none removed; a helper around `ReplaceAccessModifier` only renames one expression and saves no logic.

### MEMBERS-22 — Small repeated blocks in the dunder, LRU and grouping code

`NARROW` · about −20 lines

- **Form:** Two edits.
  1. `private static MethodDeclarationSyntax LruCacheAccessor(TypeSyntax returnType, string publicName, string cacheFieldName, string cacheMember, SyntaxTokenList modifiers)` in the static helper block of RoslynEmitter.cs. It names the method `publicName + cacheMember` and calls `cacheMember` on the cache field.
  2. In `GenerateClassMethod`, build the body once: compute an optional null guard, use `preamble.Concat(userStatements)` when there is none and `preamble.Append(nullGuard).Concat(userStatements)` when there is, then make one `AttachLineDirectiveToBlock(Block(...), func.LineStart)` call.

  Out: the Eq and Ne handlers (OPS-1 owns them), the property and event group-by loops, the LRU refusals, and the `_ => returnType` arm.
- **Sites:** RoslynEmitter.ClassMembers.LruCache.cs:402-424; RoslynEmitter.ClassMembers.Methods.cs:289-323
- **Differs:** The LRU accessors differ in return type (`CacheInfo`, `void`) and member name. The guard is added only for `__eq__` on a class, not the object overload, with an operand whose shape is not `ValueOrOptional`.
- **Trap:** `preamble` is lazy. Enumerate it once, after `GenerateSuite`, or a late-bound default beside a body that allocates temps renumbers them.
- **Census:** none
- **Probe:** `__eq__` with an object, own-type, Optional and generic parameter, on a class and a struct; a method body with a comprehension and a late-bound default; `lru_cache` with 0, 1 and 3 parameters on a method, a static method and a module function [exe]
- **After:** OPS-16 (class K6 edits Methods.cs:295-296)

## EXPR — Expressions: access, calls, literals, comprehensions

### EXPR-1 — One lambda-syntax builder for untyped, typed and partial lambdas

`NARROW` · about −45 lines

- **Form:** (a) one instance method in RoslynEmitter.Expressions.Access.Calls.cs, `private ExpressionSyntax GenerateUserLambda(LambdaExpression lambda, IReadOnlyList<ParameterSyntax> parameters, bool simpleWhenSingle)`. It holds the elided-None test, the `WithScopeSink` body generation inside `SuspendAccessorParamRewriteIfShadowed`, and the building of the lambda node. `GenerateLambdaExpression` and `GenerateTypedLambdaExpression` build their parameters first and then call it. (b) In the `functools.partial` generator, delete the one-parameter branch (1500-1505); the general return below it builds the same tree. Do not touch `GenerateConstructorReference` or `GenerateCallableReferenceLambda`.
- **Sites:** RoslynEmitter.Expressions.Access.Calls.cs:56-104 (untyped), 121-157 (typed), 1500-1508 (partial).
- **Differs:** an untyped lambda with exactly one parameter is a `SimpleLambdaExpression`; a typed one is always parenthesized. The caller passes this as `simpleWhenSingle`. With no parameters, no parameter list is attached.
- **Trap:** `lambda x: x + 1` must stay `x => x + 1`, and `lambda x: int: x + 1` must stay `(int x) => x + 1`. Do not split the body generation from the node building: a helper that builds a lambda and pushes no sink needs new `SinkPushingTotalityTests` rows.
- **Census:** `OperandOrderEntryPointTotalityTests.cs:94-95`, rows `GenerateLambdaExpression` and `GenerateTypedLambdaExpression` -> one row `GenerateUserLambda` with the same reason (d). `SinkPushingTotalityTests`: none.
- **Probe:** untyped, typed and arrow lambdas with 0, 1 and 2 parameters, each with an expression body, a hoisting body (a nested comprehension) and a None body; the same inside a property setter whose value parameter is shadowed; `functools.partial` with 0, 1 and 2 remaining parameters [stdlib].

### EXPR-2 — One `var name = value;` builder and a hoist-to-temp helper

`IN K2`

### EXPR-3 — One builder for `new T[] { ... }`

`LAND` · about −40 lines

- **Form:** `private static ArrayCreationExpressionSyntax NewArray(TypeSyntax elementType, IEnumerable<ExpressionSyntax> elements)` in RoslynEmitter.cs, after `VariadicArrayType` (846-849), built on `VariadicArrayType` and `SeparatedList(elements)`. This commit also converts the two DECL-17 sites.
- **Sites:** RoslynEmitter.Expressions.Access.Calls.cs:1047-1054, 1163-1170; RoslynEmitter.Expressions.Literals.cs:45-51, 674-681, 684-696; RoslynEmitter.Expressions.cs:994-1002; RoslynEmitter.ModuleClass.cs:596-602; RoslynEmitter.TypeDeclarations.cs:1496-1500. Not sites: Access.cs:1008-1012 (`new T[size]`) and Access.Calls.cs:772-774 (implicit array).
- **Differs:** the element type only. The caller generates the elements first and passes finished syntax.
- **Trap:** `f(1, *xs, 9)`: Access.Calls.cs clears `positionalBuffer` after it builds the array. The helper must enumerate the elements during the call, not later.
- **Census:** none. `TypeSyntaxMapper.MakeArrayType` stays (it is tested).
- **Probe:** `f(1, *xs, 9)`, a tuple spread into `*args`, a t-string with 0, 1 and n parts, a bytes literal, a string enum [exe]; a list literal with the `opt_stack_collections` feature on [exe]; a parametrize over a module variable [host].
- **After:** EXPR-5 (K5 rewrites the element type at Literals.cs:685-690).

### EXPR-4 — One builder for `System.ValueTuple.Create(...)` and the short-tuple rule

`LAND` · about −25 lines

- **Form:** two static helpers in RoslynEmitter.cs: `private static ExpressionSyntax ValueTupleCreate(SeparatedSyntaxList<ArgumentSyntax> args)`, which invokes `Create` on `ValueTupleTypeAccess()`, and `private static ExpressionSyntax TupleOf(SeparatedSyntaxList<ArgumentSyntax> args) => args.Count < 2 ? ValueTupleCreate(args) : TupleExpression(args);`. The spread path calls `TupleOf(SeparatedList(expandedArgs))`. The plain path calls `TupleOf(elements.Length == 1 ? SingletonSeparatedList(Argument(elements[0])) : SeparatedList(elements.Select(e => Argument(e))))`, so a tuple literal allocates no array it does not allocate today (D8). The slice calls `ValueTupleCreate(SeparatedList(..))` over its existing `Select`, without `.ToArray()`. Do not use K5's `StaticCall`: `ValueTupleTypeAccess()` is a member access, not a `TypeSyntax`.
- **Sites:** RoslynEmitter.Expressions.Literals.cs:213-239 (spread path), 270-295 (plain path); RoslynEmitter.Expressions.Access.cs:2472-2476 (slice).
- **Differs:** the spread path holds a `List<ArgumentSyntax>`, the plain path an `ExpressionSyntax[]`; each caller builds its own separated list. The named-tuple branch (Literals.cs:253-268) stays first.
- **Trap:** a tuple slice of two or more elements stays `System.ValueTuple.Create(a, b)`. `TupleOf` would print `(a, b)`.
- **Census:** none. `GenerateTupleLiteral` keeps its name and its `GenerateExpressionsInOrder` call.
- **Probe:** tuple literals of arity 0, 1, 2 and 8, a named tuple, `(*t,)` and `(*t, 5)`, and tuple slices of length 0, 1 and 2 [exe]. Compare trees as well as text.

### EXPR-5 — One builder for `global::Sharpy.<Helper>.<Method>(args)`

`IN K5`

### EXPR-6 — `for` and comprehensions share one iteration-source lowering

`LAND` · about −24 lines

- **Form:** `GenerateFor` calls the existing `GenerateComprehensionIterator(forStmt.Iterator)` in place of its own copy. That method keeps its name, signature and file (a test calls it by reflection). Update its doc comment: it serves both `for` and comprehensions. Add no new method.
- **Sites:** RoslynEmitter.Statements.ControlFlow.cs:621-645 (deleted copy); RoslynEmitter.Expressions.Comprehensions.cs:314-343 (kept).
- **Differs:** `GenerateFor` reads the iterator's type first (line 620), which is a pure lookup. The generation order, the projection order and the exception text are the same.
- **Census:** none while line 620 stays. After both this entry and STMT-7, `iteratorType` at ControlFlow.cs:620 has no reader. The later of the two commits deletes the line and lowers `emitter-inspection-allowlist.txt`, `RoslynEmitter.Statements.ControlFlow.cs | type-read | GetExpressionSemanticType` by one, from its value at that point: 3 -> 2, or 2 -> 1 if STMT-2 has landed (a).
- **Probe:** a `for` loop and a comprehension, each over a string, an enum, a string enum, a tuple, a dict, a list and a narrowed Optional [exe].
- **After:** EXPR-5 (K5 rewrites ControlFlow.cs:630-634 and Comprehensions.cs:325-329).

### EXPR-7 — Construction type arguments and type names go through the existing helpers

`NARROW` · about −18 lines

- **Form:** in `GenerateTypeInstantiation` only: delete the inline expression-type block, because the call to `ResolvedConstructionTypeArguments(call)` below it makes the same test and the same mapping first. Replace the non-generic tail with `ObjectCreationExpression(BuildTypeNameFromFqn(baseCSharpName))` and the same argument list. Move the #1067/#1209 comment to the block that remains, and reword that block's "Fallback" comment.
- **Sites:** RoslynEmitter.Expressions.Access.cs:1257-1277 (deleted), 1279-1281 (comment), 1290-1296 (tail). Not sites: 374-377 and the union case 531-550. Sharing those needs a new member, and no form for one has been attacked (D2).
- **Differs:** nothing between the deleted block and `ResolvedConstructionTypeArguments` (1305-1318). `genericBaseName ?? baseCSharpName` stays in the generic branch; the non-generic tail uses `baseCSharpName` alone.
- **Census:** `emitter-inspection-allowlist.txt`, `RoslynEmitter.Expressions.Access.cs`: `type-name | GenericType` 9 -> 8, `type-name | UnknownType` 8 -> 7, `type-read | GetExpressionType` 6 -> 5 (all a).
- **Probe:** explicit and inferred type arguments on a generic class and a builtin collection, `list("abc")`, and a non-generic class [exe]; the same with imported types and a root namespace [project].

### EXPR-8 — Two identical arms in nested-type construction

`LAND` · about −10 lines

- **Form:** `qualifiedName = mappedType as NameSyntax ?? BuildNestedTypeName(nestedSym, typeArgsSyntax);`
- **Sites:** RoslynEmitter.Expressions.Access.cs:581-592.
- **Differs:** nothing. Both arms return the mapped name.
- **Trap:** an imported nested generic loses its type arguments today. Keep that output. The first arm is the only trace of the intent in the source, so the ledger entry for this defect must be filed before the commit.
- **Census:** none.
- **Probe:** construction of a nested generic with explicit and inferred type arguments, same-file [exe] and imported [project].

### EXPR-9 — Explicit-type-argument member calls are one method

`LAND` · about −25 lines

- **Form:** in RoslynEmitter.Expressions.Access.cs, `private ExpressionSyntax GenerateGenericMemberCall(IndexAccess indexAccess, GenericReference reference, MemberAccess memberAccess, FunctionSymbol target, FunctionCall call)` replaces `GenerateModuleGenericFunctionCall` and `GenerateInstanceGenericMethodCall` and holds their one `NameCasing.ResolveMethod` call. It and `GenerateBclExtensionMethodCall` end in `private ExpressionSyntax InvokeGenericMember(MemberAccess memberAccess, GenericNameSyntax methodName, FunctionSymbol? target, FunctionCall call)`, which generates the receiver, then the arguments, then the invocation. Join the two deleted doc comments on the merged method.
- **Sites:** RoslynEmitter.Expressions.Access.cs:1137-1158, 1160-1183, 1202-1210; dispatch arms 925 and 938.
- **Differs:** the first two bodies are identical. The extension form takes the CLR name and the lowered type arguments from the fact, and passes a null function symbol.
- **Trap:** an extension call with keyword arguments: pass `target: null` through, because a symbol would reorder and label the arguments. A complex receiver: keep raw `MemberAccessExpression`, not `Member()`. Keep the order type arguments, name, receiver, arguments. Do not move the method to another file, and do not call `LookupSymbol` or `GetCallTarget` in it.
- **Census:** `ModuleCalleeQualificationMatrixTests.cs:413-414`, rows `RoslynEmitter.Expressions.Access.cs::GenerateModuleGenericFunctionCall` and `::GenerateInstanceGenericMethodCall` -> one row `RoslynEmitter.Expressions.Access.cs::GenerateGenericMemberCall` with `{ SpellingRole.ReceiverMember }` (d). The allowlist does not change: `FunctionSymbol` stays 17 and `SemanticType` stays 7.
- **Probe:** `mod.f[int](x)`, `obj.m[int](x)` and a .NET extension generic call, each with keyword arguments, defaults, a backtick-escaped name and a complex receiver [exe]; an imported user module [project].

### EXPR-10 — Shared argument adaptation, keyword tail and self/cls filter; drop the uncalled pre-built-argument overload

`NARROW` · about −30 lines

- **Form:** all in RoslynEmitter.Expressions.Access.Calls.cs, in one commit.
  1. `private ExpressionSyntax AdaptArgument(Expression source, ExpressionSyntax generated, ParameterSymbol param, FunctionSymbol? callee)` runs `ApplyOptionalDelegateConversion`, `ApplyNullabilityDelegateAdaptation` and `ApplyArrayBridge` in that order, on `param.Type`.
  2. Delete the `GenerateReorderedCallArguments` overload that takes an `ArgumentSyntax`, and the `prependedArgument` parameter of `GenerateReorderedCallArgumentsCore`. `prependedArgument` becomes a local in the reordering path; `head` starts as null in the other path. Fix the doc comments that name the overload or the parameter (716-719, 732-737, 810-817).
  3. A local function in `GenerateReorderedCallArgumentsCore` adds the remaining keyword arguments to the list it is given.
  4. `private static List<ParameterSymbol> NonReceiverParameters(IEnumerable<ParameterSymbol> parameters)`, with the exact-case `self` / `cls` test.
  5. `NeedsParameterReordering` ends in `return hasVariadic || hasKeywordOnly;`.
- **Sites:** triple: 862-864, 926-931, 959-964, 1334-1339. Overload: 723-730. Core: 718-721, 738-740, 818-820, 829, 885-886. Keyword tail: 947-955, 987-995. Filter: 661-663, 889-891, 1180-1182. Tail of `NeedsParameterReordering`: 709-713.
- **Differs:** `ApplyIterableProjection` runs only before the fourth triple (1328) and stays outside the helper. The keyword lambda at 850-877 also looks a parameter up by its C# name and has the null-callee `!` arm (867-874); both stay there. At 1180 the parameter list can be null. Line 701 is a `continue` in a loop and stays: a filtered list would be a new allocation.
- **Trap:** keep every `GenerateExpression` call where it is. The keyword tail must be a local function: a method with a `GenerateExpression` in a loop needs an ordering row. Do not take a `SemanticType` parameter in `AdaptArgument` (count 3 -> 4 is barred). Do not split items 1 and 2: item 2 removes the `FunctionSymbol` mention that item 1 adds. Do not use K6's `self` / `cls` test, which ignores case.
- **Census:** `emitter-inspection-allowlist.txt`, `RoslynEmitter.Expressions.Access.Calls.cs | name-lookup | predicate` 6 -> 5 (a). `type-name | FunctionSymbol` does not change.
- **Probe:** positional, keyword, out-of-order keyword, default, variadic, spread, keyword-only, `ref` and `out` arguments on a function, a method, a constructor, a delegate and a pipe, with operands that have side effects [exe]. The two keyword tails are reached by no corpus input: `h(*two(), m=eff(4), k=eff(3))` with a late-bound `m`, and `g(1, rest=3)` with `*rest: int`.

### EXPR-11 — IsMethodGroupOrLambda is IsMethodGroup plus one arm

`LAND` · about −11 lines

- **Form:** `private bool IsMethodGroupOrLambda(Expression expr) => Shared.AstHelper.UnwrapParenthesized(expr) is LambdaExpression || IsMethodGroup(expr);`. `IsMethodGroup` does not change.
- **Sites:** RoslynEmitter.Expressions.Access.Calls.cs:450-463.
- **Differs:** the lambda arm only.
- **Trap:** `(lambda x: x)`: remove the parentheses before the lambda test.
- **Census:** `DispatchSiteInventoryTests.cs:247`, row `CodeGen/RoslynEmitter.Expressions.Access.Calls.cs::RoslynEmitter.IsMethodGroupOrLambda` removed: `IsMethodGroupOrLambda` stays, its switch is merged into the one row 246 lists (c). `emitter-inspection-allowlist.txt`, `RoslynEmitter.Expressions.Access.Calls.cs | type-name | FunctionSymbol` 13 -> 12 (a).
- **Probe:** a function, a nested function, a bound method and a lambda, each with and without parentheses [exe]. A direct store to an Optional delegate slot is refused (SPY0604). What reaches the true arms is a store under a narrowing guard, one guard per store, to a local that shadows a module variable of the same type: module `f: ((int) -> int)? = Some(dbl)`, then in `main` the same declaration and `if f is not None: f = dbl` (or `(dbl)`, `lambda x: x + 1`, `(lambda x: x + 7)`, a nested function).

### EXPR-12 — Optional/Result factory construction in one place

`IN K7`

### EXPR-13 — Null-conditional access on Optional: one ternary builder

`DROP`

Only a four-line condition at three sites is shared, so the helper saves about two lines, needs a census re-key, and mixes the raw and the precedence-aware node builders.

### EXPR-14 — Slice-bound spelling in one helper

`LAND` · about −12 lines

- **Form:** two static helpers in RoslynEmitter.Expressions.Access.cs: `private static ExpressionSyntax OrNull(ExpressionSyntax? bound)` returns the bound or a null literal; `private static ExpressionSyntax NullableIntOrNull(ExpressionSyntax? bound)` returns `Cast(int?, bound)` or a null literal. They stay in this file because the scanner counts `NullableType(...)` per file.
- **Sites:** RoslynEmitter.Expressions.Access.cs:2445-2447 (`GenerateGetSliceCall`, `OrNull`); 2484-2495 (`GenerateNewSlice`, `NullableIntOrNull`); 2626-2640 (`BuildSliceSpecSyntax`, `NullableIntOrNull`). Not a site: RoslynEmitter.Statements.Unpacking.cs:159-172, which has no cast.
- **Differs:** `GetSlice` takes the bounds without a cast. `SliceSpec` omits an absent step and does not pass null: the `if (step != null)` stays at the site, and the call inside it uses `NullableIntOrNull(step)`.
- **Trap:** `xs[a:b]` on a list must not gain `(int?)`.
- **Census:** `emitter-inspection-allowlist.txt`, `RoslynEmitter.Expressions.Access.cs | type-name | NullableType` 2 -> 1 (a). Both `nullableInt` locals must go.
- **Probe:** `xs[a:b]`, `xs[a:b:c]`, `xs[:]`, `xs[::-1]`, the same on a user type with the slice protocol [exe]; `src/Sharpy.Stdlib.Tests/Integration/TestFixtures/single_evaluation_ndarray_subscript.spy`, which reaches the `SliceSpec` forms with 2 and 3 arguments and `SliceSpec.All` [exe].

### EXPR-15 — MaterializeChar: sequence and array arms are one builder

`LAND` · about −16 lines

- **Form:** `private static InvocationExpressionSyntax CharToStringProjection(NameSyntax type, string method, ExpressionSyntax source)` in RoslynEmitter.cs. It returns `StaticCall(type, <method><char, string>, source, char.ToString)`. Each arm passes its own type name and method name.
- **Sites:** RoslynEmitter.Expressions.cs:188-208 (sequence), 210-228 (array).
- **Differs:** the called method only: `System.Linq.Enumerable.Select` against `System.Array.ConvertAll`. The array arm stays the default at the end of the method.
- **Census:** none.
- **Probe:** `src/Sharpy.Compiler.Tests/Integration/TestFixtures/interop/clr_char_array_is_str_1291.spy` (array) and `clr_char_sequence_is_str_1401.spy` in the same directory (sequence) [exe]. An f-string does not reach these arms.
- **After:** EXPR-5 (K5 adds `StaticCall`).

### EXPR-16 — Real-literal text rule in one helper

`LAND` · about −6 lines

- **Form:** `private static string WithRealSuffix(string value, string suffix)` in RoslynEmitter.Expressions.cs, beside `GenerateFloatLiteral`: `value + suffix` if the text holds `.`, `e` or `E` (ordinal), else `value + ".0" + suffix`. Each arm keeps its own `Literal(text, value)` call.
- **Sites:** RoslynEmitter.Expressions.cs:952-956 (`f`), 963-967 (`m`), 975-978 (`d`).
- **Differs:** the suffix and the type of the token value (float, decimal, double). The arm for an explicit suffix (931-943) uses the suffix as written and is not a site.
- **Census:** none.
- **Probe:** `1.0`, `1e10`, `1E10`, `1_000.5`, a very large and a very small value; the same annotated `float32` and `decimal`; each explicit suffix [exe]. Probe programs do not reach the `.0` branch: `1.` and `.5` are not Sharpy literals.

### EXPR-17 — Identifier emission: merge the two qualification arms and the builtin-name expression

`DROP`
Saves about 3 lines and re-keys four roster rows for it.

### EXPR-18 — Same-file type qualification step

`DROP`

It saves about eight lines at two sites and adds one more near-synonym of the existing type-name helpers; the third site passes a name that was already cased.

### EXPR-19 — Comprehension loop assembly shared by imperative and dict-spread forms

`DROP`

It saves about ten lines through helpers with five or six parameters, and the two copies build their clauses in opposite orders.

### EXPR-20 — CaptureHoisted is an alias of WithScopeSink

`LAND` · about −12 lines

- **Form:** delete `CaptureHoisted` and call `WithScopeSink` (RoslynEmitter.cs:201-215) at its ten call sites. Move the #1000 rationale into the doc comment of `WithScopeSink`. Replace the name in the two crefs and in the comment in RoslynEmitter.Statements.cs, which must then point to RoslynEmitter.cs. The build does not report a dangling cref.
- **Sites:** RoslynEmitter.Expressions.Comprehensions.cs:19-32 (declaration), 113, 124, 133, 411, 433, 440, 548, 627, 642, 654 (calls), 147, 311 (crefs); RoslynEmitter.Statements.cs:162 (comment).
- **Differs:** nothing. It is a pure forwarder.
- **Census:** `SinkPushingTotalityTests.cs:76`, entry `"CaptureHoisted"` removed from `SinkPushingCalls` (c). `OperandOrderEntryPointTotalityTests.cs:84-85`, the reason strings of `GenerateNestedLinqChain` and `GenerateDictSpreadComprehension`: `CaptureHoisted` -> `WithScopeSink` (f).
- **Probe:** list, set, dict, dict-spread and generator comprehensions whose condition, element or inner iterator hoists a temporary [exe].

### EXPR-21 — Generator-expression chain: constant clauseIndex and repeated LINQ call tower

`LAND` · about −6 lines

- **Form:** drop the `clauseIndex` parameter of `GenerateGeneratorLinqChain`; the loop starts at 0. Add `private static InvocationExpressionSyntax LinqCall(ExpressionSyntax chain, string method, LambdaExpressionSyntax lambda)` in RoslynEmitter.cs. It takes the finished lambda.
- **Sites:** RoslynEmitter.Expressions.Comprehensions.cs:43 (caller), 55-61 (parameter and loop), 115-118, 126-129, 135-138 (the three calls).
- **Differs:** the method name (`Where`, `SelectMany`, `Select`) and the lambda.
- **Trap:** keep raw `MemberAccessExpression` on the chain, not `Member()`. Build each lambda in `GenerateNestedLinqChain`, not in `LinqCall`: a lambda built in a method that pushes no sink needs a new `SinkPushingTotalityTests` row.
- **Census:** none.
- **Probe:** generator expressions with 1, 2 and 3 `for` clauses, with filters, tuple targets and conditions that hoist [exe].

### EXPR-22 — Collection display and builder statements share small builders

`LAND` · about −45 lines

- **Form:** four static helpers in RoslynEmitter.cs, over finished syntax:
  - `private static ObjectCreationExpressionSyntax NewCollection(TypeSyntax type, IEnumerable<ExpressionSyntax> elements)`
  - `private static InitializerExpressionSyntax KeyValueInitializer(ExpressionSyntax key, ExpressionSyntax value)`
  - `private static ExpressionStatementSyntax MethodCallStatement(string target, string method, ExpressionSyntax argument)`
  - `private static ExpressionStatementSyntax IndexStoreStatement(string target, ExpressionSyntax key, ExpressionSyntax value)`

  The list and set literal methods stay separate: only the list has the stack-allocated arm.
- **Sites:** `NewCollection`: RoslynEmitter.Expressions.Literals.cs:65-69, 106-110, 136-140, 161-165. `KeyValueInitializer`: Literals.cs:102-103, 128-134. `MethodCallStatement`: Literals.cs:842-852, 858-864, 870-876, 909-915; RoslynEmitter.Expressions.Comprehensions.cs:414-420, 673-679, 684-690. `IndexStoreStatement`: Literals.cs:924-930; Comprehensions.cs:662-668. Not sites: Literals.cs:818-824 and 896-902 (K2), and RoslynEmitter.Statements.Unpacking.cs:152-156.
- **Differs:** the spread builders hoist the statement and the comprehensions assign it to `innerStmt`; the helpers do neither. The keyword dict maps its type arguments with `MapSemanticType`; the caller passes the finished type.
- **Trap:** `e: list[int] = []` prints `new Sharpy.List<int>() { }`. Always attach the initializer, also when it is empty. Each site passes its generated expressions in the order it generates them now, the key before the value.
- **Census:** none.
- **Probe:** empty, one-element and n-element list, set and dict literals; `dict(a=1, b=2)`; spreads first, in the middle and last, with a tuple spread; `**` spreads; list, set and dict comprehensions with an element and with a spread [exe]; the same with the `opt_stack_collections` feature on [exe].

### EXPR-23 — Interpolation reuses its own helpers

`DROP`
Clause (1) is K5's (OPS-14), clause (3) would add a member that chooses a call; clause (2) alone saves about 2 lines.

### EXPR-24 — TryExtractModulePath re-implements ResolveModuleFromExpression

`LAND` · about −45 lines

- **Form:** `TryExtractModulePath` keeps its name, signature and caller (1698). It returns false with an empty list unless `ResolveModuleFromExpression(memberAccess.Object) is { } module && module.Exports.ContainsKey(memberAccess.Member)`. Then it walks the chain once to collect the names, base first. The two methods agree on every input: the base must be an identifier that looks up to a module, each middle segment must be an exported module, and the last segment only has to be exported. `ResolveModuleFromExpression` returns null for every other base, a parenthesized one included.
- **Sites:** RoslynEmitter.Expressions.Access.cs:1933-1999; the kept resolver is at 1426-1442. `BuildModuleAccessExpression` (2008) is a different walk and does not change.
- **Differs:** nothing. Both look the base name up once.
- **Trap:** test the last segment with `ContainsKey`, not as a module: `lib.math.add` ends in a function. Write the pattern as `{ }`, not as a type name, or the count below ends at 11.
- **Census:** `NameResolutionDifferentialTests.N6LookupCensus.cs:273`, row `RoslynEmitter.Expressions.Access.cs:TryExtractModulePath` (1 site) removed with its site (a). Row 270, `ResolveModuleFromExpression`, stays 1. The total at lines 447 and 456, 309 -> 308 or one less than its value at that point (a), with a new term in the because-string (f). `emitter-inspection-allowlist.txt`, `RoslynEmitter.Expressions.Access.cs | type-name | ModuleSymbol` 13 -> 10 (a).
- **Probe:** `import os.path` and `import math as m` with a call, a constant and a function used as a value [stdlib]; `import a.b.c` with `a.b.c.f()`, `a.b.c.X()` and `a.b.c.CONST`, an alias, a local that shadows the module name, and a package `__init__` re-export of a function and a constant [project] (a class is SPY0909 at the base).

### EXPR-25 — Synthesized callee Identifier built twice

`LAND` · about −5 lines

- **Form:** `private static Identifier IdentifierAt(string name, Expression node)` in RoslynEmitter.Expressions.Access.cs, which sets `Name`, the four line and column fields and `Span`.
- **Sites:** RoslynEmitter.Expressions.Access.cs:92-100, 116-124.
- **Differs:** the source node: a `MemberAccess` in the first, an `Identifier` in the second.
- **Trap:** the call ``builtins.`str`(3)`` emits `builtins.str(3)` today. Do not copy `IsNameBacktickEscaped`, and do not write a `with` expression.
- **Census:** none.
- **Probe:** `builtins.len([1, 2])`, ``builtins.`str`(3)``, `type Handle = int` with `Handle("42")`, the same alias called through its module, and `(len)([1])` [exe].

### EXPR-26 — Orphan doc comments, an unused parameter and unread registry members

`NARROW` · about −14 lines

- **Form:** comments and one parameter only.
  - Delete the summary of a method that no longer exists (Access.Calls.cs:560-564).
  - Move two misplaced summaries to the method each describes, which has none: Access.Calls.cs:1091-1095 to `GeneratePositionalArguments` (1173), and Comprehensions.cs:741-748 to `BindComprehensionLoopTarget` (786).
  - Delete the comments on scope code that is gone (Comprehensions.cs:379-381, 459-460, 724), each with one of the blank lines beside it.
  - `GenerateNoneLiteral()` takes no parameter. The switch arm becomes `NoneLiteral => GenerateNoneLiteral()`.

  STMT-7 owns the `GenerateForEachCore` forwarder. MEMBERS-18 owns the unread members of CollectionTypeRegistry.cs and TypeSyntaxMapper.cs.
- **Sites:** RoslynEmitter.Expressions.Access.Calls.cs:560-564, 1091-1095; RoslynEmitter.Expressions.Comprehensions.cs:379-381, 459-460, 724, 741-748; RoslynEmitter.Expressions.cs:247, 343.
- **Differs:** not a merge.
- **Census:** none.
- **Probe:** `x: int | None = None` [exe]. The rest needs only a build.

## OPS — Operators, patterns, emitted-tree precedence, line directives

### OPS-1 — Delete the non-inlined operator emitters; only __eq__/__ne__ reach that path

`LAND` · about −180 lines

- **Form:** In `BuildDunderRegistry` (RoslynEmitter.ClassMembers.cs) register one local handler for both `DunderNames.Eq` and `DunderNames.Ne`. It returns a new `List<MemberDeclarationSyntax>` holding `GenerateClassMethod(funcDef)`, then `GenerateComparisonOperator(funcDef, ctx.ClassName, funcDef.Name == DunderNames.Eq ? SyntaxKind.EqualsEqualsToken : SyntaxKind.ExclamationEqualsToken)`. Delete `ShouldGenerateDunderMethod`, `TryGenerateOperatorOverload`, `GenerateBinaryOperator`, `GenerateUnaryOperator` and `GenerateConversionOperator`. Remove the unused `funcDef` parameter of `SetupInlinedOperatorScope` and the argument at its three calls.
- **Sites:** RoslynEmitter.Operators.cs:36-49, 51-98, 379-430, 668-701, 703-728 (deleted); 169-173 (signature), 244, 305, 359 (calls); RoslynEmitter.ClassMembers.cs:724-741 (the two handlers).
- **Differs:** Nothing between the two handlers. The registry looks up by `funcDef.Name`, so each sees only its own dunder. `GenerateComparisonOperator` never returns null, so the null check goes. Keep the order class method, then operator: `GenerateClassMethod` may allocate temp numbers.
- **Census:** all in `CodeGen/EmitterAnnotationRederivationScanTests.cs`. Line 73 `ControlSiteCount` 6 -> 3, class (a): the sites at Operators.cs:398, 678 and 712 go, those at 213, 336 and 739 stay. Line 148 and its cref at line 40, `OperatorEmitters_HoldTheSixLegitimateSites_PositiveControl` -> `OperatorEmitters_HoldTheThreeLegitimateSites_PositiveControl`, class (f). Line 42 "exactly 6" -> "exactly 3", class (f). No `emitter-inspection-allowlist.txt` row changes.
- **Probe:** [exe] a class and a struct with `__eq__` only, `__ne__` only, and both; an overloaded `__eq__`; an `object` `__eq__`; an `__eq__` body that hoists temps.

### OPS-2 — One builder for the three inlined operator emitters

`LAND` · about −80 lines

- **Form:** Add `private BlockSyntax BuildInlinedOperatorBody(FunctionDef funcDef, string self, Parameter? other, List<MemberDeclarationSyntax> members)` in RoslynEmitter.Operators.cs. It holds the `RequiresInstanceImplSplit` branch (adds the `_…Impl` member to `members`, returns the delegating block) and the scoped inline branch. `GenerateInlinedBinaryOperator` gains `bool returnsBool` and replaces `GenerateInlinedComparisonOperator`; the four comparison arms of the dispatch pass `true`. `GenerateInlinedUnaryOperator` keeps its signature code and calls the builder with `"value"` and `null`.
- **Sites:** RoslynEmitter.Operators.cs:195-262 (binary), 264-323 (comparison), 325-377 (unary), 107-142 (dispatch).
- **Differs:**
  - Return type: binary and unary map `funcDef.ReturnType` or use the class type; comparison is always `bool` and never maps the annotation.
  - Exception text: "Binary operator" or "Comparison operator".
  - Unary: one parameter named `value`, an empty override dictionary (not null), an empty argument list on the Impl call. Binary: `left` and `right`, one override keyed on `ParameterCSharpName(other)`, one argument.
  - Order: null check, class type, return type, second parameter type, then the body. Compute the whole signature before the call.
  - The Impl member is added before the operator in all three.
- **Trap:** an ordering dunder with a missing or non-`bool` return annotation changes output if the merged method maps the annotation.
- **Census:** `CodeGen/ModuleCalleeQualificationMatrixTests.cs:437-439`: the three `RoslynEmitter.Operators.cs::GenerateInlined{Binary,Comparison,Unary}Operator` rows -> one row `["RoslynEmitter.Operators.cs::BuildInlinedOperatorBody"] = new[] { SpellingRole.Declaration }`, class (d). The key carries the file, so the builder stays in Operators.cs. `ControlSiteCount` stays 3 only if each `MapType(funcDef.ReturnType)` text stays as it is, receiver name `funcDef` included.
- **Probe:** [exe] binary, ordering and unary dunders on a generic and a non-generic class; the Impl split (a `super()` call to a non-operator dunder, such as `super().__hash__()`; a regular method is SPY0287) for each of the three, which no corpus input reaches; an escaped operand name; a body with temps; a missing return annotation.
- **After:** OPS-1 (lines 244, 305, 359), K6 (lines 205-206, 273-274).

### OPS-3 — The two special-case null-safe Equals builders are cases of GenerateNullLeftSafeEqualityExpression

`LAND` · about −60 lines

- **Form:** In `GenerateComparisonOperator` delete the first branch (474-487); the existing call in the second branch covers it. In `GenerateComplementaryNotEqualsOperator` set `equalsExpr = GenerateNullLeftSafeEqualityExpression("Equals", negated: false, rightAdmitsNone: false, rightIsValue: eqParamShape == Semantic.EqualityParameterShape.ValueOrOptional)`. Delete `GenerateValueSafeEqualsExpression` and `GenerateNullSafeEqualsExpression`.
- **Sites:** RoslynEmitter.Operators.cs:474-499 (branches), 519-536 and 595-618 (deleted), 552-593 (survivor), 825-833 (complement).
- **Differs:** The survivor takes the method name; for `__eq__` it is `DunderMapping.ResolveCSharpName` = "Equals" (DunderNameMapping.cs:23), the literal the deleted copies use. For a non-object `__eq__`, `IsEqualsObjectOverload` is false, so `rightAdmitsNone` is false. The survivor tests `rightIsValue` first, as the shape test does. A struct `__eq__` or `__ne__` still takes the final else branch.
- **Census:** `Conformance/SinkPushingTotalityTests.cs:146-149`: the four rows `GenerateNullSafeEqualsExpression/…` and `GenerateValueSafeEqualsExpression/…` (`BinaryExpression:CoalesceExpression` and `ConditionalAccessExpression` each) removed, class (c). The survivor's rows at 150-152 stay.
- **Probe:** [exe] equality dunders with a reference, value-type, Optional and `object` parameter; `__eq__` only and `__ne__` only; class and struct.

### OPS-4 — One shell for the public static (left, right) operator declaration, and one for operator true/false

`LAND` · about −60 lines

- **Form:** Both in RoslynEmitter.Operators.cs. `private OperatorDeclarationSyntax BoolBinaryOperator(FunctionDef dunder, string className, SyntaxKind token, StatementSyntax body)`: returns `bool`, `left` of the class type, `right` of the mapped type of `FirstNonSelfParameter(dunder.Parameters)` or the class type, body `Block(body)`. `private OperatorDeclarationSyntax GenerateBoolOperator(string className, bool whenTrue)` replaces the true/false pair and their two calls. Keep both rationale docs of the complements and of the mirror operator.
- **Sites:** RoslynEmitter.Operators.cs:440-463 and 511-516 (`GenerateComparisonOperator`), 765-796 (`GenerateComplementaryEqualsOperator`), 804-852 (`GenerateComplementaryNotEqualsOperator`), 858-885 (`GenerateThrowingMirrorOperator`), 620-666 (`GenerateBoolOperatorTrue`/`False`); RoslynEmitter.ClassMembers.cs:379, 673 (calls).
- **Differs:** `GenerateComparisonOperator` throws when there is no second parameter; the other three fall back to the class type. Keep that throw in the caller, before anything else. Three bodies are a return, the mirror's is a throw statement. The bodies only build syntax and read recorded facts, so building them before the parameter types renumbers nothing.
- **Trap:** the dataclass operators (RoslynEmitter.ClassMembers.Dataclass.cs:451-512) use nullable parameters and expression bodies. They stay out.
- **Census:** none. The symbol lookups at Operators.cs:471 and 822 stay in their callers.
- **Probe:** [exe] the synthesized complement or mirror for each of == != < > <= >= on a generic and a non-generic host; a class with `__bool__`.
- **After:** OPS-3 (lines 825-833), K6 (`FirstNonSelfParameter`; lines 441-443, 769-770, 808-809, 864-865).

### OPS-5 — One static-helper call builder for the arithmetic lowerings

`IN K5` · about −45 lines
Facts the class form needs: `GeneratePowerValue`, `GenerateFloorDivideValue` and `GenerateModuloValue` stay methods of RoslynEmitter.Operators.cs (roots at `EmitterBannedTokenScanTests.cs:237-239`). The reversed operands at RoslynEmitter.Statements.Assignments.cs:901/903 stay. The casts and forced parentheses of `CheckedIntPow` (Operators.cs:1253-1266) stay at the site. No `params` parameter: RoslynEmitter.Expressions.Access.cs:1807-1812, RoslynEmitter.TypeDeclarations.cs:1455-1463 and RoslynEmitter.ClassMembers.Dataclass.cs:554-557 allocate no argument array today. RoslynEmitter.Statements.cs:578-587 needs a [host] probe.

### OPS-6 — One initialised-local-declaration builder, plus a loop helper for re-hoisting

`IN K2` · about −95 lines
Facts the class form needs: `HoistEvaluations` takes `List<StatementSyntax>`, not `IEnumerable` (boxed enumerator). Its loops are RoslynEmitter.Expressions.Operators.cs:434-435, 444-445, 540-541, 1066-1067, 1087-1088, 1117-1118, 1180-1181; RoslynEmitter.cs:340-341; RoslynEmitter.Expressions.Comprehensions.cs:463-464, 729-730, 735-736. The declarations without an initializer (Expressions.Operators.cs:1357-1360, 1495-1498) stay out.

### OPS-7 — One 'hoists, then assign temp' block for the manufactured sinks

`IN K2` · about −15 lines
Facts the class form needs: `AssignTemp` replaces only the assignment statement at its nine sites. How the body list is built stays as it is there: STMT-11 owns RoslynEmitter.Expressions.Operators.cs:1362-1366, 1440-1447, 1500-1510, and OPS-8 owns the sites in RoslynEmitter.Patterns.cs.

### OPS-8 — One is-chain arm builder for match statements and match expressions

`LAND` · about −30 lines

- **Form:** `private static List<StatementSyntax> BuildIsChainArms(string subjectName, string takenName, List<GeneratedMatchArm> arms, bool throwIfNotTaken)` in RoslynEmitter.Patterns.cs, beside the private record `GeneratedMatchArm` it takes. It returns one `if` per arm and, when asked, the trailing `if (!taken) throw`. The statement form adds the list to its block and passes `needsUnreachableDefault`. The expression form first appends its store or throw to each `arm.Body`, passes `true`, and hoists the list with `HoistEvaluations`. Temp allocation, the declarations and the outer block stay in the callers.
- **Sites:** RoslynEmitter.Patterns.cs:184-223 (`GenerateMatchAsIsChain`), 1182-1225 (`GenerateMatchExpressionAsIsChain`).
- **Differs:** Temp order is subject, taken for the statement and subject, value, taken for the expression. The expression form declares the value temp with `= default!` between the two others. The trailing throw is unconditional for expressions and conditional for statements. A raising arm of the expression form ends in `ThrowStatement`, the others in the store to the value temp. The mark-taken node is shared in one copy and rebuilt per arm in the other; both print the same.
- **Trap:** a raising arm stored as `value = throw …` is CS8115. The appended statement must come after the result's own hoists.
- **Census:** `Conformance/SinkPushingTotalityTests.cs:96-99`: the four rows `GenerateMatchAsIsChain/…` and `GenerateMatchExpressionAsIsChain/…` (`IfStatement` and `BinaryExpression:LogicalAndExpression` each) -> two rows `BuildIsChainArms/IfStatement` and `BuildIsChainArms/BinaryExpression:LogicalAndExpression`, class (d), each reason joined from the rows it replaces. Both callers must lose their last `IfStatement`, so the trailing throw is built in the helper.
- **Probe:** [exe] a match statement and a match expression with a hoisting guard, a hoisting arm body, a binding arm with a guard, a raising arm, and a wildcard arm present and absent; a loop `break` inside a match statement arm.
- **After:** K2 (`HoistEvaluations`, `AssignTemp`; lines 171-189, 1157-1210).

### OPS-9 — Share the match scrutinee and arm pattern/guard generation

`LAND` · about −6 lines

- **Form:** Only `private ExpressionSyntax GenerateMatchScrutinee(Expression scrutinee)` in RoslynEmitter.Patterns.cs: generate the expression once, and cast it to `object?` when `IrNodeFor<IrTypedNullScrutinee>(scrutinee)` is not null. The `GetExpressionType` reads and the whole arm loop stay in the callers.
- **Sites:** RoslynEmitter.Patterns.cs:32-40 (`GenerateMatch`), 1037-1045 (`GenerateMatchExpression`).
- **Differs:** Nothing.
- **Trap:** a shared arm-head helper would take a `SemanticType?` and raise the `SemanticType` row. Do not add one.
- **Census:** `CodeGen/emitter-inspection-allowlist.txt:158` `RoslynEmitter.Patterns.cs | type-name | NullableType` 2 -> 1, class (a). In another file the helper would need a new row, so it stays in Patterns.cs.
- **Probe:** [exe] a match statement and a match expression over a composite scrutinee and over `None`.

### OPS-10 — One Deconstruct-shape table for synthetic Optional/Result cases

`IN OPS-11` · about −30 lines (counted in OPS-11)

### OPS-11 — Shared builders for positional and property recursive patterns, union-case types and or-folding

`LAND` · about −65 lines (OPS-10 included)

- **Form:** One commit with OPS-10.
  - In the static helper block of RoslynEmitter.cs: `private static RecursivePatternSyntax PositionalOf(TypeSyntax? type, params SubpatternSyntax[] subs)`; `private static RecursivePatternSyntax PropertiesOf(TypeSyntax? type, List<SubpatternSyntax> subs)`; `private static SubpatternSyntax FieldSubpattern(string fieldName, PatternSyntax sub)`, which applies `NameMangler.Transform(fieldName, NameContext.Field)`, `EscapedIdentifierName` and the name colon. They take finished sub-patterns and no `Select`, so no site gains a delegate.
  - In RoslynEmitter.Patterns.cs: `private TypeSyntax BuildUnionCaseTypeSyntax(TypeSymbol unionCaseSymbol, Pattern pattern)` reads `GetPatternUnionCaseTypeArguments(pattern)` itself.
  - In RoslynEmitter.Patterns.cs: `private PatternSyntax PayloadOrDiscard(PositionalPattern positionalPattern, List<ExpressionSyntax> memberGuards, ref int matchVarCounter)` returns the pattern of `Elements[0]` when there is exactly one element, else `VarPattern(DiscardDesignation())`. It is a method, because a lambda cannot capture the `ref` counter.
  - Drop the unused `scrutineeType` parameter of `GenerateUnionCasePositionalPattern` and its argument at line 671.
  - Fold the or-alternatives with one loop inside the `OrPattern` case.
  - The eight `Some`/`Ok`/`Err`/`None` tests (lines 342, 774, 795, 817, 965, 973, 981, 1235) and their `if` structure stay where they are. No shape table.
- **Sites:** RoslynEmitter.Patterns.cs:
  - `PositionalOf`: 346-352, 386-388, 718-729 (only with an account, see "Reach (D2)"; else it stays as it is), 777-792, 798-814, 820-836, 859-869, 960-986 (the local `Positional` goes), 1241-1247.
  - `PropertiesOf` and `FieldSubpattern`: 615-628, 691-706.
  - `PayloadOrDiscard`: 781-789, 802-810, 825-833.
  - `BuildUnionCaseTypeSyntax`: 882 (declaration), 328-330, 568-570, 609-611, 854-856, 1259-1261 (callers).
  - Or-fold: 503-530.
- **Differs:**
  - The tuple arm passes each element's scrutinee type, the other arms pass none. Sub-patterns stay generated at the call sites.
  - The union-case arm always has a type; the property arm, the positional-as-property arm and the fallback arm may not; the Deconstruct shapes have none.
  - The property arm takes `field.Name`, the positional-as-property arm `typeSymbol.Fields[i].Name`.
  - The `as` or-fold allocates its variable name before it generates any alternative, folds the `Inner` patterns, wraps the result in parentheses with `and var`, and builds the token with plain `Identifier(asVarName)` (line 518). Keep all four.
  - `Ok` puts a discard after its payload, `Err` a discard before it, `Some` neither.
- **Trap:** three inputs.
  - `case Shape.Circle(radius=Color.RED | _, z=q)` emits `Radius: var __spy_pm_1`, because lines 594-606 generate the field patterns before the shape test and lines 616-622 generate them again. Leave lines 594-606 as they are.
  - A user union with a case named `Ok`: call `PayloadOrDiscard` only inside the matched arm, or guards and the counter move.
  - A pattern that reaches the Deconstruct fallback: its warning (713-717) must stay ahead of its sub-patterns.
- **Census:** `CodeGen/emitter-inspection-allowlist.txt`: line 169 `RoslynEmitter.Patterns.cs | type-read | GetPatternUnionCaseTypeArguments` 5 -> 1, class (a); line 161 `RoslynEmitter.Patterns.cs | type-name | SemanticType` 11 -> 9, class (a) (lines 850 and 882 go). `TypeSymbol` 6, `OptionalType` 4, `ResultType` 4 and `union-case-compare` 8 stay. The `switch (pattern)` and the symbol-table lookup stay in `GenerateMatchPattern`, which rosters name by file and member.
- **Probe:** [exe] `Some`/`Ok`/`Err` in positional, zero-argument and property spelling with binding, literal, enum-member and or sub-patterns; `None` and a `Some` type pattern; a user union with cases named `Ok` and `Err`; the `Shape.Circle` input above; generic and nested union cases; class patterns, positional and keyword; tuples; or-patterns with and without `as` and with member values. No program is known that triggers the fallback warning.

### OPS-12 — Replace the fourteen Check* walkers in EmittedTreePrecedence with one switch

`NARROW` · about −85 lines (added test rows not counted)

- **Form:** In `Violations` (EmittedTreePrecedence.cs) one `switch (node)` statement with a case per node type that calls `CheckChild` with the parent kind and slot of today's walker, then `if (node.Parent is InterpolationSyntax) CheckChild(node, SyntaxKind.InterpolatedStringExpression, OperandSlot.InterpolationHole, violations);`. Delete the fourteen `Check*` methods; `CheckChild` stays. `IsRightAssociative` (176-191) stays as it is: no test would see a wrong exclusion list there.
- **Sites:** EmittedTreePrecedence.cs:325-485.
- **Differs:** Member access is checked only for `SimpleMemberAccessExpression`. An invocation is skipped when its callee is a member access. The right side of `??` uses slot `NullCoalescingRight`, every other binary right side `Right`. Prefix, postfix, assignment and binary nodes pass `node.Kind()`, the others a fixed kind. The interpolation check stays last, so the violation order is kept.
- **Trap:** emitted programs yield no violation, so a dropped case changes no program output and no corpus test.
- **Census:** none.
- **Probe:** [synthetic] First add nine flagged trees to `CodeGen/EmittedTreePrecedenceTests.cs` (a conditional expression as the child fits each slot). Eight are rows of `CrossCheckCases`: conditional condition, invocation callee, element access, conditional access, prefix operand, await operand, is-pattern subject, assignment left. The ninth, the interpolation hole, keeps its kind-shape through a reparse, so that theory is red on it with any walker: it is a `[Fact]` beside `InterpolationWithParenthesizedConditional_Sanctioned`. They must be green on the old walkers. Then rewrite, and record one mutation per case (case dropped -> red, restored -> green); Binary, MemberAccess, Cast, Postfix and Switch already have flagged tests. The `SimpleMemberAccessExpression` guard needs a tree of its own, a `PointerMemberAccessExpression` over a conditional receiver, with no violation expected. One guard mutant survives and is recorded as such: the skipped member-access callee (equivalent: a member access is primary). Also run old and new `Violations` over one tree per parent and child kind pair and compare the lists in order.

### OPS-13 — Null-pattern and None-check emission through one helper

`LAND` · about −12 lines

- **Form:** `private static PatternSyntax NullPattern(bool negated = false)` in the static helper block of RoslynEmitter.cs: the null constant pattern, or `not null`. Remove the local function of that name in `GenerateNoneTest`; its two uses pass `negated`. The `NoneCheck` arm returns `IsPattern(operand, NullPattern(kind == SyntaxKind.NotEqualsExpression))`.
- **Sites:** RoslynEmitter.Expressions.Operators.cs:58-62 with 69 and 71, 873-877, 1350; RoslynEmitter.Operators.cs:562, 587-588; RoslynEmitter.Patterns.cs:367; RoslynEmitter.Statements.Assignments.cs:1013; RoslynEmitter.ClassMembers.Constructors.cs:310; RoslynEmitter.ClassMembers.Methods.cs:304; RoslynEmitter.Expressions.cs:1288-1289.
- **Differs:** Negated: Operators.cs:587-588 and Expressions.cs:1288-1289 always, Expressions.Operators.cs:58-62 and 873-877 by condition. Each site keeps its own wrapper: the parenthesising `IsPattern` at Expressions.Operators.cs:69, 71 and 877, Assignments.cs:1012 and Expressions.cs:1287; the raw `IsPatternExpression` at Expressions.Operators.cs:1349, Operators.cs:560 and 586, Constructors.cs:308 and Methods.cs:302; none at Patterns.cs:367.
- **Census:** none.
- **Probe:** [exe] `x is None` and `x is not None` over reference, nullable value and Optional operands; `x == None` and `x != None`; a `None` match pattern; `??` and `??=`; a class `__eq__` null guard; a late-bound constructor default; truthiness of a nullable.
- **After:** OPS-3 (it deletes the site at Operators.cs:609-611).

### OPS-14 — Reuse MakeGlobalQualifiedName instead of hand-built global:: names

`IN K5` · about −20 lines
Facts the class form needs: no site may go through the `params string[]` overload, since none allocates an array today. `GenerateMaybeExpression` (RoslynEmitter.Operators.cs:1036-1040) keeps its member-access tree. Probes: [exe] a t-string with holes, `reversed()` over a class with `__reversed__`, `with` over a class whose `__exit__` takes the exception arguments, `try`, `try[E1 | E2]`, `maybe`; [host] an async `yield` fixture for RoslynEmitter.TestFixtures.cs:460-461. Compare trees as well as text.

### OPS-15 — Share Optional<T>.Some construction and the try-expression result types

`IN K7` · about −8 lines (try-expression part; EXPR-12 owns the Optional builders)
Facts the class form needs: RoslynEmitter.Operators.cs:895-970. Both forms generate the operand first and map the ok and error types after; the default branch (936-946) maps no type, so it must not call the shared local function. That function captures `resultType` and declares no `ResultType` parameter. `CodeGen/emitter-inspection-allowlist.txt:152` `RoslynEmitter.Operators.cs | type-name | ResultType` 2 -> 1, class (a).

### OPS-16 — Name the 'first parameter that is not self' rule once

`IN K6` · about −10 lines
Facts the class form needs: `FirstNonSelfParameter` has twelve sites: RoslynEmitter.Operators.cs:205-206, 273-274, 386-388 (gone with OPS-1), 441-443, 769-770, 808-809, 864-865; RoslynEmitter.ClassMembers.cs:651-652; RoslynEmitter.ClassMembers.Methods.cs:296; RoslynEmitter.ClassMembers.Events.cs:115, 253; RoslynEmitter.ClassMembers.Properties.cs:965. The by-name method lookups at Operators.cs:160, 471 and 822 stay as they are: they choose whose recorded facts drive the lowering.

## STMT — Statements: assignments, control flow, local declarations, unpacking

### STMT-1 — One factory for `T name = init;` local declarations

`IN K2`

### STMT-2 — Starred-target branches duplicate the general unpacking branch (assignment and for)

`NARROW` · about −25 lines

- **Form:** Delete both star arms. A target with a star fails `CanDeconstructInPlace` (Unpacking 30-31), so it falls through to the general arm. The merge of the last arm of `GenerateAssignment` with the tuple arm of `GenerateStore` stays out: a new method that calls the store seam needs a `StoreSeam` entry (`InitializerDependencyDifferentialTests.Locations.cs:253`), and an overload named so as to need none would dodge the census.
- **Sites:** Assignments 401-418, ControlFlow 753-774. The general arms (Assignments 585-600, ControlFlow 818-840) receive the star targets and are not edited.
- **Differs:** nothing: star and general arms agree on the order (temp name, unpacking stores, body).
- **Trap:** `(a, b), c = (((1, 2), 3))` has no recorded type, emits `var __t0` with `[0]` indexing and fails with SPY0908. Keep that output.
- **Census:** (a) allowlist Assignments `GetExpressionSemanticType` 12 -> 11; (a) allowlist ControlFlow `GetExpressionSemanticType` 3 -> 2.
- **Probe:** [exe] `a, *r =` a tuple and a list; `(a, b), *c`; `(*a,) = xs`; a nested group with an inner star; `for` with a star and with a nested tuple; with-as tuple; index and member targets inside a tuple; a parenthesised right side with no recorded type; a narrowed optional source.
- **After:** K2.

### STMT-3 — Mixed new/existing tuple assignment: the two RHS arms share one per-element store

`NARROW` · about −20 lines

- **Form:** In `GenerateAssignment`, keep the two prologues and follow them with one loop. The loop builds the read inline: `IdentifierName(tempNames[i])` when `tempNames` is not null, else `<mixedTempName>.Item{i+1}`. No array of reads.
- **Sites:** Assignments 504-576. The prologues are 507-512 and 542-553; the two loops are 514-537 and 555-575.
- **Differs:** the prologue is `T __tN = value;` for a tuple right side and `var (__dA, __dB) = value;` for any other. One `__t` name or one `__d` name per element is allocated before the loop. The read is a member access or an identifier.
- **Trap:** do not route the loop through `GenerateStore`. It wraps the value in `Builtins.Assigned` for runtime-checked locals; this path does not.
- **Census:** none. The reads at 499 and 500 stay, and the store calls stay in `GenerateAssignment`.
- **Probe:** [exe] mixed new and existing names with a tuple literal, a tuple-typed call and a doubly parenthesised tuple literal on the right (`e, g = ((4, 5))`, the only form found that reaches the `__dN` arm; a list is SPY0239); a guarded module value in the group; an element whose declared slot is a union or an optional.
- **After:** K2.

### STMT-4 — One builder for `Xunit.Assert.M(args)` and the repeated assert arms

`LAND` · about −110 lines

- **Form:** Two static helpers in the syntax block.
  - `private static StatementSyntax XunitAssert(SimpleNameSyntax method, params ArgumentSyntax[] args)`: `ExpressionStatement(StaticCall(ParseQualifiedName("Xunit.Assert"), method, SeparatedList(args)))`, with K5's `StaticCall`.
  - `private static StatementSyntax XunitAssertWithMessage(SimpleNameSyntax method, ExpressionSyntax arg, ExpressionSyntax? message)`: passes the message as second argument only when it is not null.
  In `GenerateTestAssert`, fold the arms `==`, `!=`, `is`, `is not` into one arm placed after the `is None` arm. It calls `GenerateExpressionsInOrder` in that method's own body, selects `Equal`, `NotEqual`, `Same` or `NotSame` by operator, and passes the operands swapped.
- **Sites:** Statements 589-594, 600-608, 637-644, 684-691, 761-766, 783-788, 802-807; ControlFlow 196-201, 222-224, 236-243, 250-258, 261-269, 289-296, 301-303, 313-322, 325-334, 356-360, 371-373, 402-409, 420-427, 432-439, 390-394.
- **Differs:** `IsAssignableFrom` takes a `GenericName`; every other method an `IdentifierName`. Only five arms take the user message: operator `== None` (236), `OptionalNoneTest` (289), `not` (402), comparison (420), fallback (432). `GenerateComparisonAssert` always passes its own message. The `IsEnumIdentityLowering` test applies to `is` and `is not` only.
- **Trap:** an arm that drops the user message today must keep dropping it (`assert a == b, "m"`). All None arms stay ahead of the merged arm. Keep the comparison arm apart from the fallback: only the fallback calls `WrapTruthinessIfNeeded`.
- **Census:** none. `switch (test)` stays in `GenerateTestAssert`.
- **Probe:** [host] every arm with and without a message, and each binary operator with a hoisting operand on each side; `is` on an int-backed enum. [exe] `emit csharp` reaches the seven Statements sites. [stdlib] the test sources under `src/Sharpy.Stdlib.Tests/Spy`.
- **After:** K5.

### STMT-5 — Unittest-helper recognition: one callee-name function and one switch

`LAND` · about −65 lines

- **Form:** In Statements, `private static string? UnittestCalleeName(FunctionCall call)`: a switch on `call.Function` that returns the `Identifier` name or the `MemberAccess` member, else null. `TryGenerateUnittestAssertion` gains arms for `assert_almost_equal`, `assert_count_equal` and `assert_regex`; its default stays null. `GenerateExpressionStatement` keeps one `_isInTestFunction && expr is FunctionCall` block that returns the rewrite when it is not null. Delete `IsAssertAlmostEqualCall`, `IsAssertCountEqualCall`, `IsAssertRegexCall`, `TryGetUnittestAssertionName`, `IsUnittestAssertionName` and `IsAssertRaisesCall`; the one caller of the last (ControlFlow 1066) calls `AssertRaisesForm.IsCall`.
- **Sites:** Statements 423-459, 528-539, 611-622, 659-670, 694-753; ControlFlow 1049-1053, 1066. `AsApproxCall` (ControlFlow 941-949) stays.
- **Differs:** `assert_count_equal` and `assert_regex` are taken only with exactly 2 positional arguments; otherwise their arms return null. `assert_almost_equal` is always taken; with fewer than 2 arguments `GenerateAssertAlmostEqual` returns the plain call statement. The other eight return null on too few arguments.
- **Trap:** the name lookup must not unwrap parentheses. `(assert_true)(x)` is not rewritten.
- **Census:** (d) `src/Sharpy.Compiler.Tests/Infrastructure/DispatchSiteInventoryTests.cs:302-305`: rows `TryGetUnittestAssertionName`, `IsAssertAlmostEqualCall`, `IsAssertCountEqualCall`, `IsAssertRegexCall` out; row `CodeGen/RoslynEmitter.Statements.cs::RoslynEmitter.UnittestCalleeName` in, with the same value `refusal-net:FileBasedIntegrationTests`.
- **Probe:** [exe] `emit csharp` of a `@test` function: every helper bare and module-qualified, with keyword arguments, with too few arguments, with a parenthesised callee, as a parenthesised call, and outside `@test`; `assert_almost_equal` with default, `places` and `delta`. [host] to run them: `run` fails with SPY0908 at the base.

### STMT-6 — Loop-else flag pattern written three times

`NARROW` · about −50 lines

- **Form:** Two instance helpers in ControlFlow, no delegate.
  - `private string? OpenLoopElse(Statement loop, ImmutableArray<Statement> elseBody)`: null when there is no else body; otherwise allocates `GenerateTempVarName("loopCompleted")`, registers it in `_loopElseFlags[loop]` and returns it.
  - `private StatementSyntax CloseLoopElse(string? flagName, StatementSyntax loop, ImmutableArray<Statement> elseBody)`: returns `loop` when the flag is null; otherwise a block of the `bool` flag declaration, the loop, and `if (flag) { else body }`.
  The callers keep `try { body } finally { _loopElseFlags.Remove(loop); }`. Delete `GenerateWhileWithElse`. Update the comment at 21-25, which names it.
- **Sites:** ControlFlow 516-524, 537-582, 585-615, 647-682.
- **Differs:** the loop node: `while (cond) body`; `while (true) { evals; if (!cond) break; body }`; the foreach. The hoisting form copies the body statements after the evals into one block; the plain form uses the body block itself.
- **Trap:** the order is test or iterator, flag name, body, Remove, else body. A flag allocated before a hoisting test renumbers its temps.
- **Census:** `src/Sharpy.Compiler.Tests/Conformance/SinkPushingTotalityTests.cs`: (c) row `GenerateWhileWithElse/WhileStatement` (105) out; (d) rows `GenerateWhileWithElse/IfStatement` (106) and `GenerateFor/IfStatement` (158) out, row `CloseLoopElse/IfStatement` in.
- **Probe:** [exe] `for` and `while` with else, with a plain and a hoisting test or iterator; `break` inside nested `if`, `try`, `with` and `match`; nested loops that both have else; `async for` with else.
- **After:** K2.

### STMT-7 — foreach assembly: pass-through wrapper, unused parameter and four copies of the same loop

`NARROW` · about −45 lines

- **Form:** In the syntax block, `private static StatementSyntax ForEachVar(string temp, ExpressionSyntax iterator, BlockSyntax body, bool isAsync)`: `[await] foreach (var temp in iterator) body` over a finished block. The identifier arm, the general tuple arm, the member or index arm and `GenerateYield` end with it. Delete `GenerateForEachCore`; its callers call `GenerateForEachCoreInner`, which keeps its name and loses the unused `iteratorType` parameter. Delete the then-dead read at 620.
- **Sites:** ControlFlow 620, 650, 670, 685-699, 701 (signature), 743-750, 832-839, 850-857; Statements 860-872.
- **Differs:** the identifier arm and the member or index arm generate the body first, then the store; the tuple arm unpacks first, then generates the body. `GenerateYield` awaits on `_isCurrentMethodAsync && IsAsyncEnumerableType(yieldStmt.Value)`. The in-place deconstruction arm (783-816) uses `ForEachVariableStatement` and stays.
- **Trap:** swapping body and store generation renumbers temps for nested targets. The identifier arm uses the `TargetBinding` directly, so do not replace its store with `GenerateStore`.
- **Census:** (a) allowlist ControlFlow `SemanticType` 4 -> 2; (a) allowlist ControlFlow `GetExpressionSemanticType` 2 -> 1 (line 620); (d) `SinkPushingTotalityTests.cs`: rows `GenerateForEachCoreInner/ForEachStatement` (159), `GenerateYield/ForEachStatement` (160) out; row `ForEachVar/ForEachStatement` in, its reason joined from the two.
- **Probe:** [exe] `for` over a new, an existing and a guarded identifier; member and index targets; nested and star tuples; enum iteration; `async for`; `yield from` in sync and async functions.
- **After:** EXPR-6 (line 620 is dead only then), STMT-2 (its allowlist count), STMT-6 (lines 650, 670).

### STMT-8 — Hoist all but the last statement, return the last

`LAND` · about −8 lines

- **Form:** In `RoslynEmitter.cs`, after K2's `HoistEvaluations`: `private StatementSyntax HoistAllButLast(List<StatementSyntax> statements)`.
- **Sites:** Statements 491-493; Assignments 578-581, 597-600, 1488-1490.
- **Differs:** nothing but variable names.
- **Census:** none.
- **Probe:** [exe] the STMT-2 and STMT-3 programs; a comprehension with a tuple target; a void call with an `out` operand on a guarded value (Statements 490).
- **After:** K2, STMT-2, STMT-3.

### STMT-9 — GenerateAssignment: index and member arms repeat GenerateStore and the mutation call

`NARROW` · about −40 lines

- **Form:** Two steps, one commit.
  1. In the syntax block, `private static StatementSyntax CollectionMutationStatement(ExpressionSyntax receiver, string method, ArgumentSyntax argument)`: `receiver.method(argument);`. Each arm builds its receiver, then calls `GenerateMutationArgument`, in that order.
  2. In the index arm of `GenerateAssignment`, return `GenerateStore(assign.Target, value)` first when the operator is `Assign`. The rest is augmented only: generate the two operands once, with `GenerateExpressionsInOrder` in this method's body, for both the mutation path and the general path.
  The `ArrayHelpers` calls belong to K5.
- **Sites:** Assignments 178-189, 229-250, 331-343 (mutation); 252-326 (index arm).
- **Differs:** the identifier receiver is `ApplyNarrowedReadLowering(name, StoreTargetName(name, varName))`; the index receiver is the raw element access, with no `ArrayHelpers` route and no operand hoisting; the member receiver is `GenerateMemberAccess(memberAccess)` with default narrowing. The member arm's `=` path adds `ApplyOptionalDelegateConversion`, so it does not go to `GenerateStore`.
- **Trap:** return the plain `=` before generating the operands, or they are generated twice. Keep the array branch ahead of the `??=` branch: `arr[i] ??= v` goes through `GenerateAugmentedValue` today. `arr[-1] += [3]` on `array[list[int]]` must keep emitting raw `arr[-1].Extend(..)`. Build receivers with raw `MemberAccessExpression` and `ElementAccessExpression`, not the precedence wrappers.
- **Census:** none. The reads at 274, 275, 1446 and 1447 stay.
- **Probe:** [exe] `=`, `+=` and `??=` on identifier, member, list index and array index; list `+=` on each target kind, `arr[-1]` included; a tuple on the right; a hoisting index; a hoisting value; an effectful receiver; event `+=`.
- **After:** K5.

### STMT-10 — GenerateAugmentedValue: unused and derivable parameters, unreachable throws and tests

`LAND` · about −40 lines

- **Form:** In Assignments:
  - `private ExpressionSyntax GenerateAugmentedValue(Assignment assign, ExpressionSyntax left, ExpressionSyntax right)`. Drop the four `?? throw` operands and the null test at 875.
  - `GenerateAugmentedBinaryExpression(Assignment assign, ExpressionSyntax left, ExpressionSyntax right)`. Read `OperatorLoweringOf(assign).Kind` once.
  - `GenerateNullCoalesceValue(ExpressionSyntax left, ExpressionSyntax right, Assignment assign)`, not nullable.
  - Drop the four explicit `None` arms (620-623); the default arm stays.
  - Drop the `!= NullCoalesceAssign` test at 217: line 199 has returned by then. The wrap itself stays.
- **Sites:** Assignments 213-219, 300, 319, 392 (callers); 606-626; 807-954.
- **Differs:** not a merge of copies. `StringRepeatStrRight` passes the operands reversed.
- **Trap:** keep the `NullCoalesceAssign` arm and `GenerateNullCoalesceValue`: `arr[i] ??= v` reaches them from line 300.
- **Census:** none. Keep both method names (`EmitterBannedTokenScanTests.cs:235-236`, `docs/design/spy0908-policy.md:46`). The reporting site at 891-894 passes `assign.Target.LineStart, assign.Target.ColumnStart` in the same positions, so `ReportingSiteCount` does not move.
- **Probe:** [exe] every augmented operator on identifier, member, list index and array index, with string repeat on both sides, shifts, `int8` and `int16` narrowing, `+=` on a class with a user `__add__`, and `??=` on an array element.
- **After:** K5 (lines 277-306), STMT-9 (lines 300, 319).

### STMT-11 — `evals; statement` wrapped in a block

`LAND` · about −35 lines

- **Form:** Two static helpers in the syntax block.
  - `private static BlockSyntax BlockAfter(List<StatementSyntax> evals, StatementSyntax last)`: always a block; `Block(last)` with no new list when `evals` is empty.
  - `private static StatementSyntax AfterEvals(List<StatementSyntax> evals, StatementSyntax last)`: `last` itself when `evals` is empty, else `BlockAfter(evals, last)`.
  `GuardedCoalesceAssignBody` is deleted; its callers use `AfterEvals(valueEvals, ExpressionStatement(...))`. The two arms of `GenerateAssert` become one: an empty or one-item argument list, and `BlockAfter(msgEvals, throwStmt)`.
- **Sites:** `AfterEvals`: Assignments 999, 1014, 1025-1042; ControlFlow 483-494, 924-930. `BlockAfter`: ControlFlow 106-132; `RoslynEmitter.Expressions.Operators.cs` 1362-1366, 1440-1446, 1500-1510.
- **Differs:** `??=`, `elif` and `with` emit the bare statement when nothing is hoisted; assert, `??`, `and`/`or` and the conditional always emit braces.
- **Trap:** a site that emits a bare statement today must use `AfterEvals`, or it gains braces.
- **Census:** none. The `IfStatement` calls stay in their methods; keep the names `GenerateAssert` and `GenerateIf`. Out: `GenerateWithTargetStore` (ControlFlow 1308-1317) and `BuildTail` (Operators 1210-1220), which work on lists.
- **Probe:** [exe] `elif`, `with` and `??=` with and without hoists; assert with no message, a plain message and a hoisting message; `and`/`or`, conditional and `??` operands with hoists.
- **After:** K2 (its `AssignTemp` is the `last` of the Operators sites).

### STMT-12 — GenerateWithDisposable: three arms are one using statement

`LAND` · about −25 lines

- **Form:** In the syntax block, `private static BlockSyntax AsBlock(StatementSyntax statement) => statement as BlockSyntax ?? Block(statement);`. `GenerateWithDisposable` computes a declaration or null, an expression or null, and a body per target kind, then builds one `UsingStatement(declaration, expression, body)` and adds the `await` keyword once.
- **Sites:** ControlFlow 1323-1371 (inline block tests at 1341, 1355, 1366); 1456.
- **Differs:** an identifier target declares `EscapedIdentifier(varName)`. Another target declares `Identifier(tempVar)` and prefixes the body with `GenerateWithTargetStore`. No target passes the expression and no declaration.
- **Trap:** allocate the `withTarget` temp before `GenerateWithTargetStore` runs.
- **Census:** none.
- **Probe:** [exe] `with` and `async with`, each with no target, an identifier, a member and a tuple target; several items; a disposable item nested with a dunder item, both ways.

### STMT-13 — Bound-symbol name lookup for with, except and for targets

`LAND` · about −20 lines

- **Form:** Three instance helpers in ControlFlow: `private string WithTargetName(WithItem item, Identifier id)`, `private string ExceptHandlerVariableName(ExceptHandler handler)`, `private string LoopTargetName(Identifier id)`. Each holds its family's existing lookup unchanged.
- **Sites:** with: ControlFlow 1075-1078, 1331-1334, 1429-1432. except: 1804-1807, 1861-1864, 1989-1992. for: 705-708, 794-797.
- **Differs:** the copies in one family are identical. The families differ in the fallback: with uses `GetMangledVariableName(..., isNewDeclaration: true, ...)`, except uses `false`, for uses `LocalBaseName`.
- **Trap:** `GetMangledVariableName(Identifier)` is not a substitute: it applies `_parameterNameOverrides`, which `GetCSharpNameForSymbol` does not.
- **Census:** none. `WithTargetName` passes `WithItemReaderConformanceTests` because it calls `GetWithItemSymbol`.
- **Probe:** [exe] with-as on a disposable, a dunder type and `assert_raises`; except-as with one type, with an alternation and with `except*`; `for x` and `for x, y`; backtick names; names that get a version suffix.
- **After:** DECL-10 (drops an argument at 1077, 1333, 1431), STMT-12 (rewrites 1323-1371).

### STMT-14 — Generator/async return type wrapping copied four times

`IN K3`

### STMT-15 — Dead members, empty branches and single-use forwarders

`NARROW` · about −30 lines

- **Form:** Edits only, no helper.
  - Delete `TryBuildDottedPath` and the unfinished `/// <summary>` after it.
  - Inline `GenerateSuiteFrom` into `GenerateSuite`, its one caller, and point the doc comments at 64 and 100 to `GenerateSuite`.
  - Delete the comment and the empty `if (varDecl.IsConst) { }`, and the comment "Track this variable as declared".
  - Drop `.ToList()` on the fresh list from `GenerateSuite`.
  - In the `except*` handler, move the `AddRange(GenerateSuite(handler.Body))` both branches end with to after the `if`, and drop the `else`.
- **Sites:** Statements 885-890, 892, 37-61, 64, 100; Assignments 1050-1053, 1118; ControlFlow 887, 1167, 2020-2027.
- **Differs:** the `except*` handler body is generated after the `as` declaration in both branches; keep that order. `GenerateSuite` presizes its list to the statement count; keep that.
- **Census:** none. `GenerateBodyStatement` and `IsRepeatableWithoutTypeInformation` have test callers and stay. ControlFlow 1502-1505 and 1556-1559 belong to K5.
- **Probe:** [exe] `except*` with and without `as`; `with`; `with assert_raises`; a suite with `defer`; a local `const`.

## Candidates the skeptics say were missed (unvetted)

None of these has had a skeptic. Plan-fc5ee1 D2 lets one land only after a skeptic that did not write it has attacked it.

- All from reading and grep, none probed. 1. A shared pin the review omitted: src/Sharpy.Compiler.Tests/CodeGen/emitter-inspection-allowlist.txt (rows 171-206 for these files) holds exact counts that fail in both directions. Nearly every candidate that removes a semantic read must edit it in the same commit. 2. An assignment-statement helper Assign(target, value): about 53 hand-built SimpleAssignment statements. 3. A builder for calls on global::Sharpy.Builtins and similar: the MakeGlobalQualifiedName plus InvocationExpression nest is written out many times across CodeGen (23 one-line matches for Builtins/ArrayHelpers/StringHelpers). 4. A throw builder for `throw new X(args)`: 9 ThrowStatement calls in ControlFlow.cs, three of them AssertionError with a message. 5. GenerateCatchClauses ends three arms with the same build-block, build-declaration, add tail. 6. MakeOptionalArg (ControlFlow.cs about 1625) builds Optional<T> by hand where TypeSyntaxMapper.QualifiedGenericName exists; compare the trees first. Defects seen, not simplifications, and any fix changes output: `arr[-1] += [3]` on array[list[int]] emits raw arr[-1] and throws IndexOutOfRangeException (emitted and run); `(a, b), c = (((1, 2), 3))` fails with SPY0908 CS0021 (emitted and run); a test fixture named with a C# keyword emits `_@lockFixture` and fails with SPY0599 (emitted). I did not check whether issues are already open for these.
- Scope of evidence: emitted C# was looked at for a handful of probe programs on one compiler only; nothing was built from a changed tree or compared old against new, so every 'none found' rests on reading. 1) Pins the reviewer overlooked for most candidates: src/Sharpy.Compiler.Tests/CodeGen/emitter-inspection-allowlist.txt (ratchets both ways: a drop needs its count lowered), the N6 lookup census in NameResolutionDifferentialTests.N6LookupCensus.cs, ReportingSiteCount in EmitterDiagnosticLocationRosterTests.cs, and the line-exact exemption RoslynEmitter.ModuleClass.cs:135 in ExplicitInterfaceKeyCensusTests.cs. A plan should budget one pin edit step per slice. 2) Empty 'if (varDecl.IsConst) { }' at RoslynEmitter.Statements.Assignments.cs:1051 with its comment: delete. 3) Two more private methods with no caller, outside this file group: ShouldGenerateDunderMethod (RoslynEmitter.Operators.cs:40) and TryBuildDottedPath (RoslynEmitter.Statements.cs:889). Do NOT delete IsRepeatableWithoutTypeInformation (Assignments.cs:695): GenerateExpressionReentryTests.cs:323 calls it. 4) The eighth 'new T[] { ... }' site near RoslynEmitter.Expressions.Literals.cs:690 (see DECL-17). 5) EscapeCSharpKeyword in RoslynEmitter.CompilationUnit.cs:572 has the same name as NameResolutionService.EscapeCSharpKeyword; possible forwarder or duplicate, body not compared.
- (1) Main omission: src/Sharpy.Compiler.Tests/CodeGen/emitter-inspection-allowlist.txt has exact per-file counts and fails in both directions. OPS-1, 9, 10, 11, 15 and 16 change its counts for Operators.cs or Patterns.cs, so each must update rows downward and none may raise one. (2) GenerateUnionCasePositionalPattern has an unused scrutineeType parameter (folded into OPS-11). (3) After OPS-1/2 the two dunder-to-operator-token switches could be one table; small. (4) More sites of the OPS-5, OPS-6 and OPS-16 shapes exist outside this group, listed in those verdicts; those helpers should be planned once for all of CodeGen. Not covered: I did not read LineDirectiveEditPlanner.cs, LineDirectivePostProcessor.cs or LineDirectiveTreeRewriter.cs, so I cannot say whether anything was missed there. All probes ran the base compiler only; no new form was built or compared, and no test was run.
- (1) 'func.ReturnType != null ? MapType(...) : void' is repeated about 6 times (Methods.cs twice, LruCache.cs ~112, ModuleClass.cs, TypeDeclarations.cs ~65, Statements.cs ~271): one ReturnTypeOrVoid helper. Do not touch Operators.cs (EmitterAnnotationRederivationScanTests needs exactly 6 sites there) or add one in ClassMembers.cs/Iterators.cs. (2) 'Add the abstract keyword if absent' repeats in Methods.cs 242-247, the __bool__ and __len__ generators, GenerateIndexer, GenerateFunctionStyleProperty and Events.cs ~156: one EnsureModifier(modifiers, kind). (3) 'AccessorDeclaration(kind).WithSemicolonToken(Token(SemicolonToken))' is spelled about 15 times across Properties, Methods, Dataclass and Events: one AutoAccessor(kind); GenerateAutoProperty's accessor switch also partly restates AutoHalfAccessorKinds. (4) GenerateGroupedProperty's 'customDefs.Count > 0' test is always true after the all-auto arm returns. (5) GenerateGeneratorIterMethod and GenerateNonGeneratorIterMethod are one-line forwards to GenerateIterEnumeratorMethod, whose tail repeats GenerateReverseEnumeratorMethod. (6) Stranded doc comments: Methods.cs 422-425, Properties.cs 685-687, ClassMembers.cs 426-433. All by reading, none probed old against new.
- From reading and grep unless noted. (1) The `ObjectCreationExpression(T).WithArgumentList(ArgumentList(SeparatedList(args)))` and `InvocationExpression(callee).WithArgumentList(...)` towers over ArgumentSyntax[] repeat about 10 or more times in RoslynEmitter.Expressions.Access.cs (558, 603, 659, 672, 876, 1134, 1157, 1182, 1210, 1240) and at Expressions.Operators.cs:666. Two one-line helpers (New, Invoke) would remove them, and they are safe for named and ref arguments, unlike EXPR-5. (2) Extra sites for listed candidates: Expressions.Operators.cs:1666 for EXPR-5, Expressions.Operators.cs:726 for EXPR-17, ModuleClass.cs 596-603 and TypeDeclarations.cs 1496-1501 for EXPR-3, Statements.Unpacking.cs ~153 for EXPR-22. (3) The ArgumentSyntax-prepend overload of GenerateReorderedCallArguments (Calls.cs 728-730) has no caller, by a grep of all call sites, so it and the core's prependedArgument parameter can go. (4) The QualifiedName-shaped runtime call `InvocationExpression(MakeGlobalQualifiedName("Sharpy", X, Y))` repeats at Calls 1123, Access 330 and 1779, Literals 526 and 534, Expressions 392, Expressions.Operators 392 and Assignments 1216; keep it a separate helper from EXPR-5, because the tree differs. (5) `X.ItemN` member access repeats (Calls 1158 and 1213, Literals 195 and 848). (6) Not a simplification, a defect to file first: inferred construction of an imported nested generic drops its type arguments. The base compiler emits `new global::SharpyApp.Lib.Outer.Inner(4)` across modules, but `new global::C.Outer.Inner<int>(4)` in one file. I emitted both and compiled neither. (7) Limits of this review: probes were emits from the base compiler only (four successful runs), so no old-against-new comparison was made for any candidate.

## Ledger seeds: what the reviewers noticed that is not a simplification

No candidate fixes any of these: a fix changes output. Kinds: `defect, shown` (a program shows it at the base: the lead files it by class), `defect, open` (T2 tries it with `run`, by direction), `rule 2` (a cell in T2's one comment on #2443, read at its line). A row whose code a candidate already deletes is gone from the table.

| Kind | Where | What | Evidence |
|---|---|---|---|
| defect, shown | RoslynEmitter.Statements.Assignments.cs:275-306 | `arr[i] ??= rhs` on an array[T?] never reaches GenerateNullCoalesceAssignStatement, because the array branch returns first. Statements the right-hand side hoisted into coalesceValueEvals are dropped, and SetItem always runs. The comment at 82-86, which says every `??=` reaches that seam, is false for arrays. | Yes, with the base sharpyc: `arr[0] ??= len([k for k in [1, 2, 3]])` on array[OI] fails with SPY0908 / CS0103 '__comp_0' does not exist. |
| defect, shown | RoslynEmitter.Statements.Assignments.cs:474-492 (and the mixed arm 514-575) | In-place tuple deconstruction does not set the runtime assigned-flag (#1839): only the plain identifier store and GenerateStore call MaybeWrapRuntimeAssignedStore. A local assigned by `k, n = pair()` inside a suppression-capable `with` is reported as unbound afterwards. | Yes for the all-existing arm: the program ran and raised Sharpy.UnboundLocalError on `print(n)` although no exception occurred. For the mixed arm the emitted C# shows `n = __t4.Item1;` with no flag store; I did not run that case separately. |
| defect, shown | RoslynEmitter.Statements.ControlFlow.cs:842-858 (GenerateStore called at 846) | For a for-loop target with an index, statements hoisted by the target's own subexpressions go to the sink of the enclosing statement and run once before the loop, not per iteration. The unpacking arms call GenerateStore the same way and may share this. | Yes for the index target: `for d[len([k for k in ks])] in [1, 2]: ks.append(1)` prints {1: 2}; the environment's python3 prints {1: 1, 2: 2} (I did not check which minor version it is). The unpacking arms were not probed. |
| defect, shown | RoslynEmitter.TypeDeclarations.cs:535,736,1183-1186 | Abstract stubs, Self bridges, synthesized interfaces and the string-enum check look the type up with the global LookupSymbol only. A nested type may not be found there, so it could get no stubs or interfaces; a nested enum falls back to an AST rule. | Yes, with `run`: `class Outer` holding `@abstract class Base(IShow)` gives SPY0908 (CS0535); the same at module level runs. |
| defect, shown | RoslynEmitter.TypeDeclarations.cs:1110 | The constraint clause uses typeParam.Name unescaped, while the declaration uses TypeParameterIdentifier. A type parameter named like a C# keyword may give invalid C#. | Yes, with `run`: `class Holder[lock: class]` gives SPY0599; `Holder[lock]` runs. |
| defect, shown | RoslynEmitter.TypeDeclarations.cs:2030-2037 | Union declarations emit type parameters but no constraint clauses, unlike class, struct, interface and delegate. | Yes, with `run`: `Box[int]` for `union Box[T: IShow]` compiles and runs. A class bound is not checked either (SPY0908, CS0315), so the class is wider than this row. |
| defect, shown | RoslynEmitter.ClassMembers.Properties.cs:538-666 vs 1044 | A stub getter+setter pair in an @abstract class without @abstract on the accessors is emitted as a non-abstract 'public int Area { get; set; }', while a single stub accessor is emitted abstract. An @override in a subclass then fails with CS0506 behind SPY0908. Any merge of the single and combined generators must keep this difference, or the defect must be fixed on its own as an output change. | Yes, by running the base compiler on a scratch program. With @abstract written on both accessors the same program compiles and prints 4. |
| defect, shown | RoslynEmitter.ClassMembers.Methods.cs:605 | The interface method generator tests 'self' case-sensitively; the other AST-parameter sites ignore case. A parameter named 'Self' would be treated differently. | Yes, with `run`: a second parameter named `Self` in an interface and its class gives SPY0908 (CS0535). |
| defect, shown | RoslynEmitter.Expressions.Comprehensions.cs:440 | The dict-spread comprehension generates its iterator with raw GenerateExpression, skipping the iterable projection and string/enum iteration lowering that GenerateComprehensionIterator applies, and also lacks the accessor-parameter suspension used at 595. `{**d for d in (a, b)}` over a tuple emits `foreach (var __loopVar_1 in (a, b))`, which C# cannot enumerate, whereas `[d for d in (a, b)]` emits the array projection. | Yes, with `run`: SPY0908 (CS1579). |
| defect, shown | RoslynEmitter.Expressions.Access.Calls.cs (GenerateLambdaAsLocalFunction) | A lambda emitted as a local function does not capture hoists from its body. `f = lambda x: int, k: int = 2: sum([v * x for v in [1, 2, 3]]) * k` puts the comprehension loop in the enclosing method, before `int f(int x, int k = 2) => ...`, so the loop uses x out of scope and would run once instead of per call. | Yes, with `run`: SPY0908 (CS0103). |
| defect, shown | RoslynEmitter.Patterns.cs:594-622 | Defect at the base. For a property pattern on a user-defined union case, the field patterns are generated once for the synthetic Optional/Result attempt, discarded, and generated again. The guards from the first pass stay in memberGuards. 'case Shape.Circle(radius=Color.RED):' emits 'case Shape.Circle { Radius: var __spy_pm_1 } when __spy_pm_0 == ... && __spy_pm_1 == ...', and the program fails with SPY0908 (CS0103, __spy_pm_0 does not exist). A simplification pass must either preserve this or fix it separately; OPS-10 and OPS-11 touch this code. | Yes: emitted and run with the base sharpyc from a scratch file. The same shape with a plain binding (radius=r) compiles and prints the right value. |
| defect, shown | RoslynEmitter.Operators.cs:160,471,822 | Defect at the base. The dunder's recorded facts are read from the first method with the same name, so with overloaded __eq__ every overload uses the first one's OperatorParameterShape. A class with __eq__(self, other: P) then __eq__(self, other: int) emits 'right is null' for the int overload and fails with SPY0908 (CS0037). | Yes, by running a scratch file with the base sharpyc; I saw the CS0037 errors but did not inspect that emitted file. The RequiresInstanceImpl read at line 160 has the same form and was not tested. |
| defect, shown | RoslynEmitter.Statements.Assignments.cs:1179 | The assigned-flag of a runtime-checked local is spelled `"__" + CSharpName + "_assigned"`. When the name is a backticked C# keyword the escape lands in the middle of the identifier. | Yes, with `run`: `` `checked`: int `` then `` with Sup(): `checked` = 5 `` (an `__exit__` that returns True) then `` print(`checked`) `` -> SPY0599, 3 syntax errors. Controls: the same with `count` prints 5; `` `checked` `` without the `with` prints 5. (01d, 01c, 01c2) |
| defect, shown | RoslynEmitter.ClassMembers.Constructors.cs:212 | A late-bound default (`=>`) on an `__init__` parameter compiles only while nothing reads the parameter. The constructor path never calls `GenerateLateBoundPreamble`, so only the sentinel `y__lb` exists. | Yes, with `run`: `def __init__(self, x: int, y: int => x + 1): self.v = x + y` -> SPY0908 CS0103 'y'; `super().__init__(y)` fails the same way. Controls: `y: int = 2` prints 3; the same `=>` default on a method prints 3. (02d, 02e_base, 02c, 02c2) |
| defect, shown | RoslynEmitter.TestFixtures.cs:67 | The storage field of a `@test.fixture` is spelled `"_" + camelCase(name) + "Fixture"`. A backticked keyword name puts `@` inside the identifier. | Yes, with `project` (`<TestHost>true</TestHost>`), not `run`: `` @test.fixture def `lock`() -> int `` used by `` def test_a(`lock`: int) `` -> SPY0599, 4 syntax errors. Control: the same named `seven` passes the syntax gate and stops at CS0246 'Xunit' (xunit could not be loaded here), so no fixture test was executed. `run` without a test host prints ok for both. (th_kw, th_ok) |
| defect, shown | RoslynEmitter.ClassMembers.Methods.cs:597 | An interface method declared `async def` is emitted with the bare return type and no `async`. The checker does not make the return a Task either for a stub (TypeChecker.Definitions.cs:1653). | Yes, with `run`: `interface IFetch: async def fetch(self) -> int: ...` with an `async def` implementer called on the class -> SPY0908 CS0738; awaited through the interface -> SPY0274; a default body `return 4` -> CS1061. `-> None` is CS0738 too. Controls: the class without the interface prints 4; the sync twin prints 4. A generator default method (`yield 1`) loses its wrapping at the same line: CS1624. (04e_direct, 04d_abstract, 04d_default, 04e_none, 04e_gen, 04e_direct_c, 04c_sync) |
| defect, shown | RoslynEmitter.ClassMembers.Methods.cs:271 | Found on the way, beside the row above: `async` is added to every async method, an abstract one included. C# refuses `async` on a method with no body. | Yes, with `run`: `@abstract class IFetch: @abstract async def fetch(self) -> int: ...` with an `@override` implementer -> SPY0908 CS1994. Control: the same program without `async` on the two methods prints 4. (04d_absclass, 04e_abs_ctl) |
| defect, shown | RoslynEmitter.ClassMembers.Methods.cs:86 | A generator body in a dunder other than `__iter__`/`__reversed__` is accepted by the checker, but its return type is left unwrapped, so C# gets an iterator block that returns `int` or `bool`. | Yes, with `run`: `def __call__(self) -> int: yield 1` -> SPY0908 CS1624; `def __contains__(self, item: int) -> bool: yield True` -> CS1624; `__len__` -> CS1624. Controls: the same body in a method `run` or in `__iter__` prints 1 2; `return True` in `__contains__` prints True. Iterating `C()()` is refused earlier with SPY0320. python3.15 (3.15.3) prints `[1, 2] True`. (05e_call, 05d_contains, 05e_eq, 05c_call, 05c_iter, 05c_contains) |
| defect, shown | SignatureValidator.cs:548 | `async def` on a protocol dunder is not refused; the emitter wraps the fixed return type in Task (ClassMembers.Methods.cs:90). The missing annotation is not the cause. | Yes, with `run`: `async def __str__(self): print("x")` -> SPY0908 CS0508, and `-> str: return "x"` gives CS0508 as well. Silent: `async def __contains__(self, item: int) -> bool: return False`, `print(1 in C())` prints the type name of a `Task` of Boolean instead of False. Controls: sync `__str__(self) -> str` prints ok; sync `__contains__` prints False; an async method `show` prints ok. A sync un-annotated `__str__` with no return also passes the validator and is CS0161. (06d, 06d_annot, 06e_c_async, 06c_sync, 06e_c_sync, 06c_name, 06c_sync_noannot) |
| defect, shown | TypeChecker.Definitions.cs:2340 | A property default is checked under the class scope, not an `initializer:` scope, so a local it declares never enters the ledger and gets no name. The emitter then throws (RoslynEmitter.cs:1021). | Yes, with `run`: `property n: int = len([y + 1 for y in [1, 2]])` in a class -> SPY0909 "No CodeGenInfo for local 'y'"; a struct, a `@static` property and a walrus `(z := 4) + z` fail the same way. Controls: the plain field `n: int = ...` prints 2; the property with `len([1, 2])` prints 2. Open issue #2817; new cells: walrus, `@static`, a list spread (`property k: list[int] = [*[1], 2]` -> SPY0908 CS0103). (07d, 07e_struct, 07e_static, 07e_walrus, 07c, 07c2) |
| defect, shown | RoslynEmitter.ClassMembers.LruCache.cs:139 | `@lru_cache` on a generic function or method puts the type parameter into the type of the cache field, which is declared outside the method. The case is not refused, unlike async and generator functions. | Yes, with `run`: `@lru_cache def g[T](n: T) -> T: return n`, `print(g(1))` -> SPY0908 CS0246 'T' and CS1503; a generic method in a class fails the same way. Controls: `g(n: int)` with the decorator prints 1; `g[T]` without it prints 1. #2165 (lru_cache residue) is open but does not list this cell. (08d, 08m, 08c, 08c2) |
| defect, shown | RoslynEmitter.ClassMembers.Properties.cs:762 | An auto property that explicitly implements a get-only interface property is emitted with a setter the interface lacks. No check refuses it. | Yes, with `run`: `interface IA: property get name(self) -> str: ...`, `class C(IA): property IA.name: str = "x"` -> SPY0908 CS0550. Controls: `property name: str = "x"` prints x; `property get IA.name: str = "x"` prints x. open issue #2383 (its table has this cell) |
| defect, shown | RoslynEmitter.Expressions.cs:266 | Any identifier spelled `self` in any letter case is emitted as `this`, whatever it is bound to. With a value of the class type the wrong object is read silently. | Yes, with `run`: `` `Self` = A(2); return `Self`.n `` in a method of `A(1)` prints 1 (control name: 2, python3.15.3: 2). `SELF = 4; print(SELF)` in main and `def f(SELF: int): return SELF` -> SPY0908 CS0026 (controls 4 and 3; python 4 and 3). Bare `SELF` in a method that has `self` is refused with SPY0522; bare `Self` is SPY0101. open issue #2153 (a ledger comment has the backticked `Self` read; the silent cell and bare `SELF` are not listed) (10s_local_Self, 10_local_SELF, 10_func_SELF) |
| defect, shown | RoslynEmitter.ClassMembers.Methods.cs:214 | A value parameter spelled `Self` or `SELF` is dropped as if it were the receiver. The same case-insensitive filter stands in constructors (Constructors.cs:39), accessors (Properties.cs:965, Events.cs:115) and operators (Operators.cs:387), where it throws. | Yes, with `run`: `` def m(self, `Self`: int, n: int) `` -> SPY0908 CS1501; `__init__` -> CS1729; event accessor -> CS0066; `` __add__ `` and `` __eq__(self, `Self`: A) `` -> SPY0909 "must have at least 2 parameters"; an interface keeps the parameter, so its implementer is CS0535. Silent: `property set o(self, SELF: A): print(SELF.n)` with `a.o = A(2)` prints 1, and `` __getitem__(self, `Self`: A) `` reads the receiver. Controls: every program with the name `other` runs. Bare `SELF` beside `self` is SPY0522 in methods, not in accessors. open issue #2051 is the class tracker for diverging "has self" tests; it does not list this cell. (10_method_Self, 10_ctor_Self, 10ev_Self, 10_add_Self, 10_eq_Self, 10s_iface_Self, 10s_setter_SELF, 10s_index_Self) |
| defect, shown | RoslynEmitter.ClassMembers.Methods.cs:215 | A typed parameter named `cls`, in any letter case and any position, is dropped from a class method. `@lru_cache` is only one symptom: its wrapper keeps the parameter (LruCache.cs:103), so it passes one argument too many. An indexer key or value named `cls` is dropped the same way (Properties.cs:144, 163). | Yes, with `run`: `def g(self, cls: int, n: int) -> int: return n` called `A().g(1, 2)` -> SPY0908 CS1501 without any decorator; with `@lru_cache` -> CS1501 on `__G`; `def __getitem__(self, CLS: int) -> int: return CLS` -> CS0103 'cls'. Controls: the name `k` prints 2, 2 and 5; `cls` works in a module function (12) and in `__init__` (3); an indexer whose `CLS` key is unread prints 5. python3.15.3 runs the shapes. An un-annotated `cls` is refused (SPY0226), so no receiver use exists. (13m, 13d, 13d_inst, 14_get_CLS, 14_get_cls, 14_setval_CLS, 14_unused_CLS) |
| defect, shown | RoslynEmitter.ClassMembers.Events.cs:125 | `@static` on one event accessor is dropped without a diagnostic when any accessor has `self`. The member merge does not compare the halves (NameResolver.Members.cs:483), and DecoratorValidator.cs:226 looks only at the first parameter of the same accessor. | Yes, with `run`: `@static event add e(h: H)` with `event remove e(self, h: H)` prints ok when unused, and `A.e += h` is SPY0908 CS0120; `@static event add e(h: H, self)` on both halves gives CS0120 too. Controls: both halves `@static` without `self` print add; `self` first is refused with SPY0322. open issue #2400 (its first cell is the mixed pair; the `self`-not-first shape belongs to #2051's predicate) (15e_drop, 15d_mixed, 15d_last, 15c, 15c_first) |
| defect, shown | RoslynEmitter.Expressions.Access.cs:128 | Found on the way: calling an accessor's value parameter by its own name emits that name. The rewrite to C#'s `value` covers reads (Expressions.cs:378) but not the callee. | Yes, with `run`: `@static event add e(h: H): h("add")` -> SPY0908 CS0103 'h'; `property set f(self, g: H): g("add")` -> CS0103 'g'. Controls: `k: H = h` then `k("add")` prints add in both. #2153 (name-keyed accessor rewrite) is open but does not list this cell. (16d, 16d_set, 16c, 16c_set) |
| defect, shown | RoslynEmitter.Statements.cs:423-459 | The unittest-helper rewrites test `_isInTestFunction` and not the test host, so a `@test` function that calls `assert_true` emits `Xunit.Assert.*` outside a test host. | Yes, with `run`: SPY0908 (CS0103 `Xunit`). |
| defect, open | RoslynEmitter.Statements.ControlFlow.cs:1264-1280 | The assert_raises match pattern is generated twice (GenerateExpression(matchExpr) in the IsMatch call and again in the failure message), so an effectful pattern may be evaluated twice on failure. Fixing it changes output, so it is not a candidate. | Read only. |
| defect, open | RoslynEmitter.TypeDeclarations.cs:982 vs RoslynEmitter.ModuleClass.cs:460 | The interface declaration name ignores the backtick-escape flag, while ComputeModuleShape uses NameCasing.ResolveInterface(name, escaped). An escaped interface name may be spelled two ways. | No. |
| defect, open | RoslynEmitter.ModuleClass.cs:670-718 | GenerateReExportMethod handles no params, defaults or parameter reordering, passes arguments by unescaped IdentifierName, and ignores backtick escapes. | No. |
| defect, open | RoslynEmitter.ClassMembers.cs (IndexerKeySignature) | Indexers are keyed by the annotation's Name only, so overloads on list[int] and list[str] may be treated as one. | Not verified. |
| defect, open | RoslynEmitter.Expressions.Access.cs:581-588 | Construction of a cross-module nested generic type appears to drop its type arguments (both arms use the mapped name). Possible CS0305. | Not verified; read only. |
| defect, shown | RoslynEmitter.Expressions.Access.Calls.cs:939-956 | A spread met after earlier positional arguments on the reordering path regenerates all arguments through GeneratePositionalArguments, so an earlier one that hoists is evaluated twice. | Yes, with `run`: with `def h(a: int, b: int, *, k: int)`, `h(sum([eff(i) for i in range(2)]), *(5,), k=eff(3))` prints e 0, e 1, e 0, e 1, e 3; Python prints e 0, e 1, e 3. Control: with `def h(a: int, *xs: int, k: int = 1)` it prints e 0, e 1, e 3. The same call on `def h(a: int, b: int = 0, *xs: int, k: int)` is SPY0908 (CS1744). |
| defect, shown | RoslynEmitter.Statements.Assignments.cs:275-306 | `arr[-1] += [3]` on `array[list[int]]` emits the raw index. | Yes, with `run`: System.IndexOutOfRangeException. Control: `a[-1] += 3` on `array[int]` prints 8. |
| defect, shown | RoslynEmitter.Statements.Assignments.cs (tuple targets) | A nested tuple target over a doubly parenthesised tuple literal indexes a C# tuple. | Yes, with `run`: `(a, b), c = (((1, 2), 3))` -> SPY0908 (CS0021). Control: `(a, b), c = (1, 2), 3` prints 1 2 3. |
| defect, shown | RoslynEmitter.ClassMembers.Constructors.cs:457-464, 529-536 | The synthesized struct constructor writes a keyword-named field through plain `IdentifierName`. MEMBERS-6 keeps this. | Yes, with `run`: a struct with `x: int` and `` `base`: int `` -> SPY0599, 2 syntax errors. Controls: with an explicit `__init__`, or as a `@dataclass` class, it runs. |
| defect, shown | RoslynEmitter.Expressions.Access.Calls.cs (`GenerateReorderedCallArgumentsCore`) | A value piped into a function whose first parameter is variadic is dropped without a diagnostic: it is filed under that parameter, which the second phase skips. | Yes, with `run`: `def show(*xs: int) -> int` returning `len(xs)`, `eff(1) \|> show(eff(2))` evaluates only `eff(2)` and gives 1. |
| defect, shown | RoslynEmitter.Expressions.Access.Calls.cs (nullability adaptation of a method group) | A parenthesised method group passed to a `\| None` delegate parameter is not valid C#. | Yes, with `run`: `take(1, (dbl))` -> SPY0599. Control: `take(1, dbl)` prints 1. |
| defect, shown | TypeSyntaxMapper.cs (layout fact) | Construction of a class through a package `__init__` re-export finds no recorded namespace. | Yes, with `run`: `import pkg`, `pkg.PC(3)` -> SPY0909 "no namespace recorded for type 'PC'". Control: a re-exported function runs. A cell of open issue #2402. |
| defect, open | RoslynEmitter.Expressions.Access.Calls.cs:958 versus 1328 | Named positional arguments on the reordering path skip ApplyIterableProjection, which the plain positional path applies. | Read only. |
| defect, open | RoslynEmitter.Expressions.Operators.cs:966 | Stale comment: it shows the capture as 'a < (f() is var __cmp_0 ? ...) && ...' correctly, but the GeneratePipeForward partial-application arm at 681-694 generates its operands independently, outside the ordering helper, so a hoisting later argument may run before an effectful earlier one. | Not verified; from reading only. The comment itself is fine, the point is the pipe arm. |
| rule 2 | RoslynEmitter.Statements.Assignments.cs:708-754 | MemberReadIsPlainField and CanRetargetAugmentedWrite decide from semantic types and builtin type names in the emitter (rule 2). Likewise ExplicitLocalDeclarationType (LocalDeclarations.cs:58-104), the `is GenericType { Name: Array }` tests at 275 and 1447, and the `receiverType == SemanticType.Str` gate in GenerateTestAssert (ControlFlow.cs:386-387). | Read only. |
| rule 2 | RoslynEmitter.TypeDeclarations.cs:239-248,424 and ResolveSkipReason; RoslynEmitter.CompilationUnit.cs:506; RoslynEmitter.ModuleClass.cs:51-94,574-584 | Decisions made in the emitter (rule 2): value-type name list, test-case class by base-class name, skip conditions evaluated, .NET namespace prefix list, enum/union symbols defined during emission, MemberData arity derived from the semantic type. | Read in the source; not checked against the rule's guard tests. |
| rule 2 | RoslynEmitter.ClassMembers.Methods.cs:57-82 | The emitter picks a method's return type from ProtocolRegistry, a type decision under Critical Rule 2. | Read only. |
| rule 2 | RoslynEmitter.ClassMembers.LruCache.cs (IsLruCacheDecorated) and RoslynEmitter.ClassMembers.Methods.cs (IsEqualsObjectOverload) | These read AST decorators and annotation names to choose a lowering, instead of a recorded fact. | Read only. |
| rule 2 | RoslynEmitter.Expressions.cs:1209; RoslynEmitter.Expressions.Access.cs:286-301, 1575-1652; RoslynEmitter.Expressions.Access.Calls.cs:490-522, 569, 656; RoslynEmitter.Expressions.Literals.cs:619; RoslynEmitter.Statements.Assignments.cs ~275, 1446 | Emitter sites that look like type or lowering decisions (CLAUDE.md rule 2): TryInferElementTypeFromArg; builtin element inference with a typeArg.ToString()=="object" test and a __reversed__ protocol cast; len/iter on str; ApplyArrayBridge; GetPrimitiveStaticCallTarget; ResolveConstructorForCall by argument count; t-string boxing by IsValueType; array checks by type name. | Read only. |
| rule 2 | RoslynEmitter.Operators.cs:913-915 | Rule 2 site: GenerateTryExpression decides whether to emit the typed Result.Try<T, E> by inspecting the operand's AST kind and comparing the error type's name with "Exception". | Read only. |
| rule 2 | RoslynEmitter.Patterns.cs:679-730 | Rule 2 site: a positional class pattern looks the type up by name in the symbol table and picks the property form or the Deconstruct fallback by comparing field and element counts. | Read only. |
| rule 2 | RoslynEmitter.Patterns.cs:342,774-817,965-987,1235 | Rule 2 site: the synthetic Optional/Result lowering is chosen by testing the scrutinee's semantic type and the case name, not by a recorded fact. | Read only. |

### Stale comments (T4's comment commit)

Correct or delete, in one commit that changes no code line: Assignments 82-86; ControlFlow 1105-1118, 1292-1294; `RoslynEmitter.TypeDeclarations.cs` 37-39, 780-784, 1137-1142, 1553-1565; `RoslynEmitter.ModuleClass.cs` 96, 660-661, 1020; `RoslynEmitter.ClassMembers.cs` 426-432; `RoslynEmitter.Expressions.Literals.cs` 74; `RoslynEmitter.Patterns.cs` 1086-1088. EXPR-26 owns the misplaced ones in `Expressions.Comprehensions`, MEMBERS-8 the orphan at `ClassMembers.Properties.cs` 685-687, MEMBERS-2 the orphan at `ClassMembers.Methods.cs` 422-425, MEMBERS-1 the one at `ClassMembers.Methods.cs` 43-45. Keep the line count above `RoslynEmitter.ModuleClass.cs:135`, or re-point the exemption (D3 (b)).
