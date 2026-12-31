# Notes for plan-bbe06b — the rest of `Semantic/`: the work list

NOT a plan. This is the work list `docs/process/plans/plan-bbe06b.md` decides over: 112 candidates, one commit of members that the owner let go (R1), one of comments (K) and one that takes a stale row out of a roster (K91), 115 commits, 3,185 product lines net. Read-only finders wrote 158 numbered proposals (comment lots and questions to the owner included). Each was attacked by two skeptics who did not propose it, one for behaviour and one for tests that pin the source, and written into nine work orders. Each candidate was built as one commit and read once more by an agent that built none of it; twelve commits were then repaired, and three (C11, E5, X8) changed again on the recorder that lands. The base is 4b5d8cd73. The slice is the 103 files of `src/Sharpy.Compiler/Semantic/` without `Validation/` and `TypeChecker*.cs`: 37,256 lines at the base, 34,321 at the tip (net 2,935). The other 250 lines are in 29 files outside it: 13 `TypeChecker*.cs`, 4 in `Semantic/Validation/`, 12 elsewhere. What the inputs run, the gate of every commit, the mutants, the depth and the allocations are in `docs/process/plans/coverage-plan-bbe06b.md`.

| Branch | Holds |
|---|---|
| `claude/sxd-recorder-3` (e8885c4ac) | the recorder, T1: 23 commits on the base, tests only. The one that lands |
| `claude/sxd-trial-4` (be62c5a9e) | the 115 commits on that recorder: the tree that lands. Called trial 4, or the tip |
| `claude/sxd-recorder` (b762794e2) | superseded: the first 16 commits of the recorder, on 6cfe47c62 |
| `claude/sxd-recorder-2` (eeb8e29d8) | superseded: the first 20, on 6cfe47c62 |
| `claude/sxd-trial` (a896a0650) | superseded: the first whole trial, 116 commits on b762794e2. Called trial 1 below: the plants, most mutants, the coverage and the depth of every commit were measured on it |
| `claude/sxd-trial-2` (fef570845) | superseded: the same after twelve repairs, 115 commits on b762794e2. Called trial 2 below |
| `claude/sxd-trial-3` (b67710889) | superseded: trial 2 on eeb8e29d8. Called trial 3 below |
| `claude/sxd-l1` (780a20798), `-l2` (911f58e70), `-l3` (54c984e6a), `-l4` (d739d60ee) | the lanes trial 1 was built in, on an older recorder (e8a47e5ef): stretches 1 and 2 without C10; 3 and 4; 5 and 6; 7. History |
| `claude/sxd-ci-1` to `-108` | throwaway: recordings, gates, plants, mutants, measurements |

The shas are those of the remote on 2026-12-31. The trial stands on the recorder, so no join of the two is needed, as slice 3 needed one. `claude/sxd-recorder` and `-recorder-2` and the trials on them stand on 6cfe47c62; `dev` moved to 4b5d8cd73 afterwards and changed 33 files of the compiler.

Fields. **Form**: what the commit does. "Trial": its commit on `claude/sxd-trial-4`. **Net**: product lines removed less lines added. **Sites**: line ranges @ 4b5d8cd73 that it replaces, by script from the commit. A name is a file below `src/Sharpy.Compiler/Semantic/`, `Registry/` and `Validation/` included; `Diagnostics/`, `Discovery/`, `Lowering/`, `Project/`, `Services/`, `Shared/`, `Utilities/` and `FileCompilationPipeline.cs` are below `src/Sharpy.Compiler/`. "(+n of the chain)" counts further lines that an earlier commit of the chain wrote; "(new lines only)" is a file in which nothing is replaced. **Tests**: the same for test files, below `src/Sharpy.Compiler.Tests/`. **Differs**: what the copies did differently. **Trap**: the input or the order for which a careless form changes something. **Facts (D9)**: what a commit does near a write to `SemanticInfo`; "pure" says that it writes none. **Census**: each edit with its D3 letter. **Scan**: what a source scan no longer sees. **Dead (D7)**: why nothing is lost. **Allocation (D8)**, **Frames (D10)**: what a commit adds; bytes, frames in optimised Release. **Not merged**: what looks alike and stays out. **Unseen**: what no input shows; the evidence is reading, unless a measurement is named. **Reach**: the programs of the recorder that were written for the candidate or its mutants; the corpus reaches most of it besides. A few entries have a field of their own: **Order** and **After** (what must stand before it), **Gate** (a record that differs from the common one), **Ruling** (the owner's), **Mutant** and others whose name says what they hold. A field that is absent has nothing to say. The mutants are in the coverage file; an id such as C7.10 or E3-s22 is a mutant there.

Trial 1, 2, 3 and 4 are the four builds of the chain in the table above. What was measured on an earlier one than the last is said so; it stands where the commit's patch is equal, and its base was 6cfe47c62.

## Order

One chain, in this order. An id keeps the letter of the finder's list it came from, and the entries below are grouped by that letter; the chain is grouped by what the commits touch, so a letter stands in more than one stretch. Each id has its commit and its net product lines.

1. **Facts and bindings** (`SemanticInfo`, `SemanticBinding`, the dual write; net 266): A1 `3550090ae` 175, A4 `65cedb666` 21, A6 `b297208e2` 3, A2 `ab0713089` 31, A3 `06ab1ec06` 10, A5 `305c12e1e` 19, A7 `75d97a226` 7.
2. **Codegen facts, synthesis, analyzers** (`CodeGenInfoComputer`, `SynthesisAnalyzer`, `ConstEligibility`, `ExecutionOrderAnalyzer`; net 351): C1 `47e352613` 47, C2 `01470ef25` 38, C3 `56e15367b` 35, I1 `329cdcc91` 60, C5 `a6d84bfe2` 26, Z1.3 `72b73d4c0` 2, C6 `e5d1c67f2` 7, C7 `cb4444bc7` 7, C8 `a1e8317c5` 16, C9 `27db249ca` 36, C11 `ee43deab8` 8, C12 `594a02513` 9, X12 `65740c198` 13, I2 `5afaea25e` 28, I3 `8d153ac19` 19.
3. **Type inference** (`TypeInferenceService`, `GenericTypeInferenceService`, `IntegerConstantEvaluator`; net 318): B5 `ddffd0434` 24, B6 `c99042c63` 24, B8 `7aac4491f` 15, B9 `d07784c02` 4, B11 `c2c3d4d3a` 47, B12 `cf4231677` 27, B10 `05ae0ed59` 15, B2 `e43aca26d` 26, B13 `7caf1a901` 6, B15 `9e26ce2b4` 55, B16 `bd270deb9` 12, Z1.6 `b276633a8` 9, B3 `964f2b597` 54.
4. **Types, symbols, scopes** (`TypeUtils`, `SemanticType`, `SymbolTable`, `TypeSubstitution`; net 228): E3 `0e67fe314` 63, E4 `5876bda88` 11, E5 `f2fb1639d` 11, E6 `f47290790` 24, E7 `4e2e9f5e9` 20, E9 `2dc28d7df` 15, E12 `1285b05db` 11, E13 `53c0b851f` 14, B4 `c3690692f` 59.
5. **Imports and modules** (`ImportResolver`, `ModuleLoader`, `ModuleResolver`; net 338): D1 `fe6990370` 108, D2 `a5fcef5d5` 35, D4 `2b3470aa0` 16, D5 `2b4845c04` 39, D6 `fa2b09553` 14, D8 `cf17b20fd` 65, D9 `2a0b8df09` 35, D13 `5acb4b5dd` 4, D14 `429817edc` 13, Z2 `3f6769f2c` 9.
6. **Makers of symbols** (`NameResolver` with `ModuleLoader`, `Symbol`; net 396): E1 `9ad8a8836` 58, E2 `92165fa75` 65, X2 `20b5b1e3b` 68, X3 `f2a2c8734` 10, X4 `349ddf89a` 24, D16 `aa6ec59f1` 11, X6 `2eb918f30` 17, D15 `42c801c34` 87, X8 `b8d9d15a1` 10, D12 `f36fc67e2` 32, G14 `70975a893` 14.
7. **Registries and protocols** (`Registry/`, `ProtocolMembership`, `Discovery/`; net 441): H1 `1124573b9` 50, B14 `83ca6fede` 28, F14a `d57bf74e4` 26, H5 `8c3250975` 12, H2 `0cd96dfb8` 28, H3 `b8221922c` 25, H4 `9fd619f3a` 47, H6 `d3b8a1d9e` 29, H7 `759a21575` 14, H8 `fb2e4b23c` 29, H9 `6d5e33870` 15, H10 `583b065d8` 34, H12 `407818f3e` 9, H13 `dea16172e` 45, H14 `82b0d3cd6` 33, H15 `52a382f27` 17.
8. **Type references** (`TypeResolver`, `GenericReferenceResolver`, `GenericInstantiationWalker`; net 432): F9 `5ecea5e8a` 8, F15 `0d9fb1339` 25, F7 `ba5b6a35b` 49, F8 `17cf03eb5` 29, F2 `dad67d1e8` 24, D17 `fd444eb90` 8, F3 `3915903d8` 26, F1 `a44e2ef6f` 37, F4 `74fd07b20` 51, F10 `77f66f021` 11, F11 `918a7929d` 29, F12 `5fc66de4b` 20, F5 `f9545df54` 47, F6 `dc8ca72fd` 28, F13a `9f49b4731` 7, F13b `566e21110` 10, F16 `b598b0b0d` 11, F18 `077484ad7` 12.
9. **Name resolution** (`NameResolver`, `InheritanceResolver`, store targets; net 280): G1 `55c9e3fbc` 59, G2 `1403d5467` 25, G5 `a6e6e482c` 30, G6 `39c7c31b6` 23, G7 `f218e768b` 13, G8 `21358c959` 19, G10 `2d1b4d121` 13, G11 `215b2abec` 29, G12 `3a0e9805c` 22, G13 `093069721` 17, G15 `c72531745` 11, G17 `6438d1417` 19.
10. **Last** (across the files; net 135): C10 `5224fa535` 12, R1 `1c49629cb` 82, K `34b0aa50b` 41, K91 `be62c5a9e` 0.

By letter, net and number of commits: A 266 (7), B 396 (14), C 241 (11), D 467 (13), E 292 (10), F 450 (18), G 294 (13), H 387 (14), I 107 (3), X 142 (6), Z 20 (3); then R1 82, K 41, K91 0 (4 lines of a test).

The number of lines of a commit is that of its diff. Where a message says "Net", the same number stands there.

### Which orders bind

The files are shared too much for lanes side by side: 47 of the 90 product files are touched by more than one commit, `TypeInferenceService.cs` by 15, `ModuleLoader.cs` by 14, `TypeResolver.cs` by 12, `NameResolver.cs` by 11. So the chain is one lane. What binds inside it, by three searches over the commits and by the work orders:

**A commit rewrites lines that an earlier one wrote** (by script: every line that a commit deletes or replaces, traced to the commit it came from).

- In the product: C6 after Z1.3. E4 after B6. D2 after D1. X2, X3 and D12 after E2. F8 after F7. F12 after D17 and F4. F6 after B4. F13b after F12. F18 after F13b. G2 after G1. G7 after F13b, G14, G1, G2, G5 and G6. C10 after B14.
- In a census only, where one number passes from hand to hand: C2, C7, B6, F10, F13a, G6, G8 (the total of `N6LookupCensus`, 293 to 277); E1, G14, G10 (`BinderSiteCensus`, 65 to 59); F3, F16 (one line number, 2580 to 2565). In another order each edit is the same and each number another.

**A commit needs a member that an earlier one makes** (names that one commit adds, searched in the lines that later ones add). X2 and X3 call `DeclaredParameters` of E2; H4 calls `KindOf` of H2; F12 calls `DidYouMean` of D17; F6 calls `MapOf` of B4; F18 calls `TrySelectArity` of F13b. The other way round: E4 deletes `UnwrapNullable`, whose last use B6 takes away; G2 deletes `DetectInterfaceCycleForType`, whose call G1 leaves alone.

**A reason that no diff shows** (from the work orders, read):

- **F12 before F5, F6 and F13b.** The three make a frame on the cycle of nested annotations larger. F12 takes `ResolveTypeAnnotationCore` from 480 to 256 bytes first (trial 1, optimised Release), so no commit between them overflows earlier than the base.
- D1 and D2 before D13: `ResolveFromImport` calls itself through the modules, and the two make its frame smaller before D13 adds to it.
- C1 before C3 and C9; C2 before C7 and C11; C9 before C11 and X12.
- B6 before B11, which asks the same question for an enum; B5 and B11 before B12, which touch the same methods; B16 before B3.
- E3 before E4; E3, E4 and E5 before B4.
- D1 before D8; D4 and D6 before D8; D8 before D9, D14 and Z2.
- E1 before E2; X2 before G14; X6 before D12.
- H1 before B14; H5 before H2 and H4; H2 before H10; H4 before H6 and H7; H8 before H9 before H10; H12 before H13.
- F2 before D17; F1 before F10; B4 before F5.
- G5 before G8; G6 before G13; G7 before G13 and G15; G15 before G17. G10, G11 and G12 are free inside their stretch, but for the count of G10.
- A2 before A3; C7 and B14 before C10.
- Between stretches: 3 before 4; 5 before 6; 5 and 4 before 8; 2, 5, 6 and 8 before 9.
- **R1, K and K91 last.** R1 changes the public surface, so every commit behind it is compared with R1 and not with the recorder ("The gate of a commit"); before it, the 112 have one base. K comes after all code, because it corrects a comment where the code ended up. K91 has no product line, and the recorder refuses to compare two trees with the same product sources, so it too is compared with R1.

A further 26 pairs change lines at most three apart, so a cherry-pick in another order can conflict there although nothing binds: C3 near C1, C11 near C9, E3 near B13, E4 near E3 and B13, D8 near D1 and D4, E2 near E1, X2 near D4, X3 near E1, G14 near X2, H10 near H2, F5 near F4 and B4, F6 and F18 near F5, G6 near E1, G10 near E1, G13 near E1 and X6, G15 near Z1.3, R1 near A2, K near A3, C11, E2 and E3.

## The gate of a commit

On GitHub, on a throwaway branch `claude/sxd-ci-<n>`, never merged; its only file is a workflow (`git show origin/claude/sxd-ci-100:.github/workflows/sxd-recorder.yml`). One job records the base. Then one job for each commit builds `Sharpy.Compiler.Tests` at that commit, records every input, compares the record with the base's, and runs the classes that scan the source. Base and commit are recorded at the same checkout path and with the same temporary folder, because the records contain both. A commit is compared with the base, not with its parent, so a difference shows in the commit that made it and in every later one. The job prints one line, `SXD-GATE key=<id> rc=<n> EMIT-IDENTITY ...`.

Green is all of: `differing=0 missing=0 problems=0` over the full input set, the scans `rc=0`, and the coverage row of the commit accounted for. The comparison stays green when a commit answers one of the seven inputs that hang at the base; so the list of the unanswered is read too (plan, D1). A partial comparison gates nothing.

**A red mutant in every recording run.** Each run also records one tree with a planted defect. The job must see the difference; if it does not, the run is red. The test in the workflow (`claude/sxd-ci-100` and `-101`) is looser than that: it passes any summary but `differing=0 missing=0`, so a lost input counts as the mutant seen. The mutants of those runs differed in 367 and 10 inputs; the lane asks for `differing` above 0. So a run that compares nothing cannot pass for a green one. The mutants of the last runs are a lost first interface in F8 and a wrong left shift in H15.

**The scans.** The filter has 56 patterns of test classes, 54 of them different, the same as slice 3's gate and `TruthinessConformanceTests`: the censuses and rosters of `Conformance/`, the scans of `Semantic/`, `Diagnostics/`, `Infrastructure/` and `Discovery/`, and the `TypeChecker*` classes. 2,074 tests; 2,073 from G17 on, which deletes one fact. It leaves out `ScopeMeaningDifferentialTests` and `InitializerDependencyDifferentialTests`, which take most of the time; the whole-solution run holds them.

**What the filter lacks.** Slice 3's notes ask a new gate to add five classes. Only `TruthinessConformanceTests` is in. `LogicalResultSteerMatrixTests`, `AssignmentTargetDispatchTotalityTests`, `DeferBodyControlFlowTotalityTests` and `NarrowingFlowAnalysisTotalityTests` are not, and five classes that this slice touches or leans on are not either: `StaticStateConformanceTests` (H5 edits it), `NameResolverDeclarationsTotalityTests` (G15), `TypeAnnotationModifierMatrixTests` (F6), `IterableProducerAnnotationMatrixTests` (K) and `SymbolFactMirrorConformanceTests` (the mirror). They ran in the whole-solution runs of the two tips and, for the commits that edit them, in the builder's local runs; no run holds them for each of the 115 commits. Two scans of source text are missing as well: `TypeResolverModifierTailScanTests`, which counts the returns that F12 and F18 must not add to, and `TypeNameMessageSourceScanTests`, which reads every file of the compiler. Six more read a file by name that this slice changes: `ConstEligibleTypeTotalityTests` (`ConstEligibility.cs`), `CodeGenInfoComputerTotalityTests` (`CodeGenInfoComputer.cs`, `ModuleLoader.cs`), `ModuleExportTotalityTests` and `ModuleLoaderTotalityTests` (`ModuleLoader.cs`), `CheckPatternTotalityTests` and `CheckStatementCoreTotalityTests` (the type checker). They were found when the list of all 105 source scans was laid beside the filter (2026-12-31); the other scans that the filter lacks read nothing that the slice changes, as far as the sweep below and a search by file name show. The implementation adds the seventeen to its filter; together they are 294 tests, green @ be62c5a9e, the last six 87 of them, green @ e8885c4ac too (measured, local).

**R1 is the one commit with a difference, and then the base.** The recorder writes the public surface of the compiler's assembly. R1 takes six queries away, which are seven rows (a property has two), so its job says `differing=0 missing=0 problems=7` and is red by rule. Its rule is stricter than a count: the whole list of the comparison holds nothing but the seven rows `public surface: lost` (`SemanticBinding.OverridesClrBaseMember`, `.GetForwardingConstructors`, `.GetSelfInterfaceBridges`, `.GetSynthesizedInterfaces`; `SemanticInfo.IdentifierSymbolCount`, its getter, and `.GetBracketAttributeResolvedNamespace`), and no row `gained`. K and K91 are compared with a record of R1, in a run of their own, and read 0/0/0. This is why the runs that hold R1 are shown as failed on GitHub.

**Which commit was recorded where.** Every commit has a run of its own in which it reads 0/0/0 (R1: 0/0/7), but not all at the shas of this file.

| Runs | Base | Inputs, units | Commits |
|---|---|---|---|
| `claude/sxd-ci-41` 52555936206, `-42` 52555926581, `-43` 52555935315, `-44` 52555945249, `-45` 52592775041, `-46` 52608986160, `-47` 52609988697 | b762794e2 | 45,672, 18,168 | all 115 ids at trial 1, in seven runs; its 116th commit, the formatting of C7, in `claude/sxd-ci-48` (run 52619244930); scans 2,074, 2,073 from G17 on |
| `claude/sxd-ci-89` 52808714520; `-90` 52808723007 for K and K91, on R1 abe99640b (**gate-3**) | eeb8e29d8 | 45,760, 18,207 | the twelve that were repaired, C1, C7, C9, B15, E3, X2, D16, D15, H13, H15, F8 and K; and C10, R1, K91; the base against itself |
| `claude/sxd-ci-100` 52851649099; `-101` 52851658020 for K and K91, on R1 1c49629cb (**gate-4**) | e8885c4ac | 45,783, 18,225 | C11, E5, X8, F3, F16; C10, R1, K, K91; the base against itself. These are the shas of this file |

- The recorder leaves the same seven inputs unanswered in each of them.
- C10 is the last commit before R1. Its tree holds all 112 candidates, so its run compares all of them at once with the base of this file.
- 95 commits have a run of their own on trial 1 only. By `git patch-id` their diffs are the same there and here; nine of them got another message (C3, D1, D2, D13, G14, H10, D17, F6, G7). Their own runs stand on the product of 6cfe47c62, not of 4b5d8cd73.
- Five were recorded again on the final recorder. C11, F3 and F16 stand in lines that `dev` changed; their own change is the same. X8 follows a change of `dev` to the halves of a module property. E5 was repaired: for a null list it threw another exception than the base, now the same. H13 differs from trial 3 in its message alone. `git range-diff` of trial 3 and trial 4 finds 109 equal commits and these six.
- **Why that is enough.** A difference that a commit makes and a later one undoes would pass the run of C10. It would have been seen in the commit's own run on trial 1 or 3, where the same diff was compared alone with its base. What stays open is a commit that differs only in the presence of what `dev` changed between the two bases and is undone before C10; no run excludes that, and nobody found a pair of commits that could do it (reading). The implementation records each commit again on the branch that lands.
- An independent comparison of base and tip by a reviewer, on a local machine, all legs and 42 programs of the reviewer's own, 46,259 inputs: no input of the recorder differs. Three of the reviewer's own do, in the order in which kept warnings are replayed; the base differs from itself there.
- Every one of the 115 commits builds with 0 warnings (`claude/sxd-ci-103`, run 52851671472; its control, an unread field, is red), and `format whitespace` finds nothing in any of them (276 files; its control, the unrepaired C7 of trial 1, gives 18 findings).
- Whole solution: 90,060 passed, 0 failed, 10 skipped @ e8885c4ac (run 52851643663); 90,059/0/10 @ be62c5a9e (run 52851643280). The one less is the fact that G17 deletes.

The result of each commit is in the coverage file, "Per commit".

## On `dev` @ 6c95212de

Measured by verify pass 2 on 2026-12-31, on the merge commit of pull request 3023, which changes four product files and one test file.

- `git cherry-pick 4b5d8cd73..e8885c4ac`, then `e8885c4ac..be62c5a9e`: no conflict. `git range-diff` marks all 138 as equal, and so do the patch ids. The end is the tree that `git merge-tree` gives for be62c5a9e and that `dev`.
- **Fifteen of the 115 touch a file that `dev` changed,** and so are "Moved" by the plan's rule: the reader's second check, and the mutants again (R1 and K have none).

| File | Commits, in the lane's order |
|---|---|
| `GenericReferenceResolver.cs` | F2, F3, F1, F4, F10, F11, F12, K |
| `TypeChecker.Expressions.Access.Calls.cs` | E5, B4, D17, F3, F16, K |
| `TypeChecker.Expressions.Access.cs` | E3, H10, D17, F3, F1 |
| `TypeChecker.cs` | R1 |

- What `dev` added holds no new copy of a rule that has a home now, and names nothing that the slice removes (read, and the build).
- The end builds with 0 warnings. The gate's scans with the seventeen classes: 2,366 of 2,366. `ClrOverloadChoiceTests`, the fixtures of generics and of .NET and the library tests: 958 of 958.
- The 64 patches of `claude/sxd-ci-108` and both red mutants (a67ba7ef0; 64a6a91c6 on R1) apply.
- Not done: a recording on this base.

## The recorder (T1)

`EmittedCodeIdentityTests` is on `dev` since slice 1. Its variables, inputs, channels and what is unstable at the base are in `docs/process/plans/notes-plan-607bbb-candidates.md`, "The recorder (T1)"; the time limit and the legs `shapes` and `echo` are in `docs/process/plans/notes-plan-273798-candidates.md`. They bind here too. This slice adds programs, shapes and references, one better name for symbols, and facts beside the recorder for what no program shows. 23 commits, tests only: 417 files, 9,854 lines added and 37 taken away; no product file, no fixture, no census. No table of facts is renamed or left out.

| Commit | Adds |
|---|---|
| 71d9f3113 | `super` is taken out of `Hangs` (below) |
| a9d4a1d48 | r893 to r900: the seven programs slice 3 asked for, and one more (below) |
| e9335338c | two symbols that read alike are named by the program, not by a number that changes from run to run |
| b3d0d7b69 | 22 shapes `module-*`: re-exports and aliases that sort before and after `main.spy`, star, relative and dotted imports, packages, modules outside the project, import rings, errors in imported modules; a shape can hold edits of one source each |
| e84470a7d | 12 references that cannot be loaded, each from a file and from memory: 24 inputs `registry/reference-*`, the first to draw SPY0305 and SPY0306 of `ModuleRegistry` |
| ef9ae4967 | r901 to r955: 55 programs for report sites and branches of the 103 files that no input reached |
| c4c57d74f | the shape `module-bases-renamed`: generic interfaces of types that are imported under another name |
| dd8112991 | r956 to r1073: 118 programs that the nine work orders name |
| a92fa3a66 | r936 reports in one order |
| a2827a74c | an empty list of related places is written as such |
| 6441a21d2 | eleven of the programs restored from the cache, four with `main.spy` as the only source, three small ones that make sense only outside; the language server is asked at every name of two |
| a406b52c4 | facts: the merge of `SemanticInfo`, each of thirteen writes of `SemanticBinding` closed by its own freeze, the messages of the dual write |
| a9e58033d | a fact: where the names of an imported module stand, as numbers |
| a660b6aae | facts: a builtin without its CLR type; a second constant |
| 2b8e5f0dc | three facts of generic references that no output shows |
| 168640d62 | facts of the registries: the closed form, defaults, `frozenset`, the use of an assembly |
| 5bf1b0419 | r1074 to r1117: 44 programs, 42 of them for mutants that few checks or none saw; r1085 and r1092 reach lines that nothing reached |
| daca87bdd | facts: `SemanticBinding.MergeFrom` table by table, `FindSymbolByDeclaration`, `ReferencedClrTypeNames` |
| ddf3faa20 | facts: names that are taken twice, and imports that fail |
| 15a93aad1 | facts: defaults, uses, delegates and casts of discovered types; a star target at the prompt |
| 5e2ebdebd | the four facts (below) |
| fe720f1b6 | r1078, r1079 and r1097 say in their text that the base is wrong there |
| e8885c4ac | r1118, halves of a module property, also restored and from outside; r1094 from outside, r1095 restored and from outside; the shape `module-far-folders`, for the three reads of the module roots that came with `dev` |

**The seven programs of slice 3, and the eighth.** Slice 3 named seven defects that its 45,171 inputs missed. Each was planted alone and recorded over the legs that read the programs (863 inputs, `claude/sxd-ci-2`, run 52448871902): red in the inputs of its own program and nowhere else, equal without it.

| Program | The defect it catches |
|---|---|
| r893 | two default methods are compared inside an interface: a false SPY0248 (P3.9) |
| r894 | `C?.s` binds a static field (P1.5) |
| r895 | an async `__enter__` without a result binds the manager, and SPY0220 is lost (P10.7) |
| r896 | an inner `for` of the same name takes the variable, and the outer one keeps the fact that it is never negative (P10.3) |
| r897 | the same through `with ... as i`: the eighth, asked for under pair 6 of slice 3's silent scans |
| r898 | the narrowing of a conditional used as a test stays behind it (`CheckConditionalExpression`) |
| r899 | the facts of source generators are skipped on a struct (P3.7) |
| r900 | two enum symbols are compared by name, seen through a re-export (P11.5) |

**`Hangs`.** The base of slice 3 never finished on `shapes/outside-ring-super/cold`. The base of this slice answers it: SPY0313 and what follows, since P13.5 walks with a visited set. An entry of `Hangs` that answers is a problem of the record, so `super` leaves the list and the program is an input like any other. The rest stays: `reader is "field" or "init" or "suggest"` in `EmittedCodeIdentityTests.ShapePrograms.cs:337` (@ e8885c4ac).

**The four facts** (5e2ebdebd). One helper that serves two callers can lose something in both, and a comparison of the two then says nothing. Thirteen mutants on the code of the trial, one red case each; without them 0 red.

- `ModuleLoaderTests.LoadModule_RecordsHowEveryNameIsWritten`: escape, access decorator, file and text of every declaration of an imported module, and that an enum member is a static constant. The owner's ruling of 2026-12-30, question 1 (E2, X2, X4, D15, D16).
- `NameResolverTests.TestAccessDecorator_OnANestedTypeOfEveryKind`, five cases. The same ruling, question 2 (G17).
- `OperatorRegistryTests.TheThreeKindQuestions_AnswerFalseForNull`: trial 1's H15 threw for a null name where the base answers false; no program asks it.
- `ProtocolMembershipTests.AnInterfaceBelowIReadOnlyDictionary_HasGetItem_AndNoSetItem`: an arm of H13 that a mutant took away with no input to show it.

**What it holds.**

| Recorder | Inputs | Units | Measured |
|---|---|---|---|
| 46fcff9bd, slice 3 | 45,171 | 17,802 | run 52444975857 |
| 49bfd463e, with r955 | 45,376 | 17,949 | run 52470098924 |
| b762794e2 | 45,672 | 18,168 | run 52540174229 |
| eeb8e29d8 | 45,760 | 18,207 | run 52808714520 |
| **e8885c4ac** | **45,783** | **18,225** | run 52851649099 |

In the last three the recorder against itself reads 0/0/0.

**Report sites.** The 103 files hold 113. Before (run 52444975857, base 6cfe47c62) the record ran 62 in full, 21 in part and 30 not at all; with r901 to r955 (run 52470098924) 75, 26 and 12. Of their 14,708 ranges it ran 12,706 / 350 / 1,652 before and 13,056 / 318 / 1,334 then. With the programs up to r1073 (b762794e2, run 52631139348) it is 76, 25 and 12, and 13,124 / 308 / 1,276; the coverage file is of that run. The programs from r1074 on came later and the coverage was not taken again, and `dev` moved since. (The message of ef9ae4967 gives 13,047 / 319 / 1,342 for the ranges: an earlier run, up to r952.) The twelve that no input runs, by reading:

- `ImportResolver.cs:269`: a warning without a caller.
- `ModuleLoader.cs:81`, `:117`, `:187`, `:1610`; `Registry/ModuleRegistry.cs:149`, `:159`: handlers of exceptions that no input raises, or of a file that vanishes after the resolver has found it.
- `NameResolver.Members.cs:104`, `:709`, `:716`; `TypeResolver.cs:960`, `:1121`: guards against a state that the parser, the pre-pass or the caller excludes.

The lines are those of 4b5d8cd73, found by their text; the reasons were written @ 6cfe47c62. The ranges that are left have an account in the coverage file.

**What is unanswered, and why.** Seven inputs, the same in every record: `shapes/name-ring-field/edited`, `name-timer-ring/edited`, `outside-ring-field/cold`, `outside-ring-init/cold`, `outside-ring-suggest/cold`, `outside-self-base/cold` and `outside-import-ring/cold`. In each a class is its own ancestor, through a cache or a module outside the project, and the base walks the ring without end. "Unanswered" with `problems=0` says that neither side finishes within the limit: an entry of `Hangs` that answered would be a problem of the record. The owner's words for this slice: "A program on which the base never finishes is outside the contract: list it, don't compare it." (https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8175099395). The tip hangs on the same seven.

**No leg takes the prompt with stores.** One session of 64 lines was run by hand at the prompt of 6cfe47c62 and of a commit of the trial; only the line with the version differs.

## Census edits

Every edit of a test file by the 115 commits, by script from the diffs: 13 files, 40 lines added, 67 taken away. Paths are below `src/Sharpy.Compiler.Tests/`, lines @ 4b5d8cd73. Read against the text of D3 in `docs/process/plans/plan-fc5ee1.md` and the owner's words for this slice (https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8175099395): "My 2026-12-23 rulings on census edits, D3 (a) to (f), apply to this slice too. Anything beyond them is a question for me." and "Allowlists only shrink. No expected value changes, and no fixture changes except comments."

**No edit goes beyond (a) to (f) and the owner's rulings, so there is no question here.** (e) is not used. No count rises. No assertion but for its count, no theory case, scan root, scan pattern, `.expected*` or fixture file changes. One fact is deleted, by a ruling for that one alone (G17). The weakest reading is K91.

| Commit | File and line | Edit | Letter |
|---|---|---|---|
| C2 | `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs:218` | look-ups of `CodeGenInfoComputer` 17 to 15 | (a) |
| C2 | the same, `:442`, `:460`; `:459` | both totals 293 to 291; a clause of the count's history | (a); (f) |
| C7 | the same, `:220` | `ConstEligibility` 4 to 2 | (a) |
| C7 | the same, `:442`, `:460`; `:459` | 291 to 289; a clause | (a); (f) |
| B6 | the same, `:332` | the row of `IntBackedEnumOf` in `TypeChecker.Expressions.Operators.cs` goes with its look-up | (c) |
| B6 | the same, `:378` | `TypeInferenceService` 3 to 2 | (a) |
| B6 | the same, `:442`, `:460`; `:459` | 289 to 287; a clause | (a); (f) |
| F10 | the same, `:245` | `GenericReferenceResolver` 4 to 3 | (a) |
| F10 | the same, `:442`, `:460`; `:459` | 287 to 286; a clause | (a); (f) |
| F13a | the same, `:380` | `TypeResolver` 11 to 10 | (a) |
| F13a | the same, `:442`, `:460`; `:459` | 286 to 285; a clause | (a); (f) |
| G6 | the same, `:250-251` | `NameResolver.Declarations` 8 to 3, `NameResolver.Members` 7 to 5 | (a) |
| G6 | the same, `:442`, `:460`; `:459` | 285 to 278; a clause | (a); (f) |
| G8 | the same, `:252` | `NameResolver` 4 to 3 | (a) |
| G8 | the same, `:442`, `:460`; `:459` | 278 to 277; a clause | (a); (f) |
| E1 | `Conformance/NameResolutionDifferentialTests.Rosters.cs:443`; `:442` | `BinderSiteCensus` 65 to 61; a clause | (a); (f) |
| E1 | the same, `:708-712`; `:707` | five rows become one, `DefineTypeParameters(new TypeParameterSymbol)`, with their class; the heading's "(9)" is "(5)" | (d); (f) |
| X8 | the same, `:577` | the reason of a row names `DeclaredModuleProperty`, where the `Define` is asked from now | (f) |
| G14 | the same, `:443`; `:442` | 61 to 60; a clause | (a); (f) |
| G14 | the same, `:676` | the row of the second `Define` of a module function goes with it | (c) |
| G14 | `Conformance/NameResolutionDifferentialTests.Checks.cs:484-485` | two counts of the same sites, 38 to 37 and 28 to 27; the comment says why | (a); (f) |
| G10 | `Conformance/NameResolutionDifferentialTests.Rosters.cs:443`; `:442` | 60 to 59; a clause | (a); (f) |
| G10 | the same, `:729-730` | two rows of `ResolveTransitiveBaseTypes` become one, `TryAutoImport(found)`, with their class | (d) |
| C9 | `Infrastructure/DispatchSiteInventoryTests.cs:87-89` | the row of `UnionBodyMemberNames` goes with its switch, and the comment of the row | (c) |
| G11 | the same, `:163`, `:458` | the rows of `AddTarget` and `ReplSession.TargetNames` go with their switches | (c) |
| G11 | the same, `:156` | the comment over the group | (f) |
| G17 | the same, `:449` | the row of `NestedTypeDecorators` goes with its switch | (c) |
| G17 | `Semantic/DeclarationKindDispatchTotalityTests.cs:213-231` | the fact `NestedTypeDecorators_Arms_MatchNestedTypeUniverse`, which read that switch and nothing else, is deleted | ruling 4 of 2026-12-29 |
| G17 | the same, `:234` | the banner of the next section | (f) |
| H5 | `Diagnostics/StaticStateConformanceTests.cs:96-97` | the row of `SeparatelyRegisteredClrTypes` goes with the field | (c) |
| F3 | `Semantic/ExplicitInterfaceKeyCensusTests.cs:76` | `Access.Calls.cs:2580` becomes `:2571`, the same token | (b) |
| F16 | the same | `:2571` becomes `:2565`, the same token | (b) |
| F11 | `Discovery/ClrNullabilityConsumerTotalityTests.cs:77` | the reason of a row: two sites are one, for the written and the staged extension call | (f) |
| E13 | `Semantic/BuiltinTypeNameComparisonScanTests.cs:67` | a comment loses "TypeUtils.cs:66"; the comparison is gone | (f) |
| F6 | `Semantic/TypeAnnotationModifierMatrixTests.cs:303` | a comment names `ExpandAlias` for `ExpandTypeAlias` | (f) |
| G15 | `Semantic/NameResolverDeclarationsTotalityTests.cs:201`, `:273` | two comments follow the member they name | (f) |
| K | `Semantic/IterableProducerAnnotationMatrixTests.cs:41-42` | a comment quoted a check that C6 rewrote (K90). No census; the owner's words on stale comments allow it | - |
| K91 | `Semantic/StoreSeamConformanceTests.cs:76-79` | the row of `TrySameArgumentOverloadRefusal` and its comment | (c) |

- **G17's ruling:** "May one test go with the switch it reads?", answered with "Accept all four" (https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8175099684). No other test is deleted.
- **K91, the weakest reading.** (c) is a row that goes with its site. Here the method was gone before this slice, so the row exempted nothing; it could only let a later method of that name through. "Allowlists only shrink" covers it, and it makes the scan stricter. Shown by a mutant: a private method of that name that calls `IsArgumentAssignable` passes with the row (5 of 5) and is red without it (4 of 5); measured locally by the builder of K91.

Predicate, with `BASE` the merge base with `origin/dev`:

```bash
git diff --name-status --no-renames "$BASE"...HEAD -- . ':!src/Sharpy.Compiler/*.cs' ':!docs/process/plans'
```

prints `M` on the 13 files of this table, `M` on `.claude/agents/semantic-expert.md` (the plan's T8, ruled 2026-12-31), and the lines of the recorder, which share no file with them:

- `M` on `CodeGen/EmittedCodeIdentityTests.cs`, on its parts `Cases`, `FactCases`, `Inputs`, `Lsp`, `Rendering`, `Routes`, `ShapePrograms` and `Shapes`, and on `CodeGen/SemanticFacts.cs`;
- `A` on its parts `ModuleShapes` and `References`, and on 385 files below `CodeGen/ReportProbes/`;
- `M` on `Project/LibraryReferenceMatrixTests.cs`, `Services/ReplSessionTests.cs`, `Services/SemanticQueryTests.cs` and, below `Semantic/`, on `BuiltinRegistryTests`, `DualWriteAssertionsTests`, `EnumerateImplementedInterfacesTests`, `ImportErrorRecoveryTests`, `ModuleLoaderTests`, `ModuleRegistryTests`, `NameResolverTests`, `NestedGenericReferenceFactTests`, `OperatorRegistryTests`, `PrimitiveCatalogTests`, `ProtocolMembershipTests`, `ScopeUpdateShadowingTests`, `SemanticBindingMaterializationTests`, `SemanticInfoMergeConformanceTests` and `TypeUtilsTests`; `A` on `Semantic/ReferencedClrTypeNamesTests.cs`;
- `M` on `src/Sharpy.Lsp.Tests/DiagnosticPublisherTests.cs`.

The union was run at be62c5a9e in two parts, base to recorder and recorder to tip. Every other line is a failure. In the product the slice deletes one file, `Diagnostics/SemanticAnalysisException.cs` (R1), and adds none.

## Scans: old place, new place

For each scan that watches code of a candidate, the defect it looks for was planted at the base in the old place, and at the tip as a new caller of the helper and as a lost call; 14 scan classes ran on each plant. Two runs hold the plants:

- `claude/sxd-ci-72` (run 52634921865), trial 1: 44 patches, base b762794e2 and tip a896a0650.
- `claude/sxd-ci-108` (bfcdc631e, run 52908251058), the final trees: 64 patches, base e8885c4ac and tip be62c5a9e. They are the 44, the tip's patch for C9 fitted to the final tree, and base and tip for each of the ten cases of 2026-12-31. Each row states the colour that it must give, and a job is red when one differs. Two more jobs build the tip with each of the ten losses and run ordinary tests, which must be red. Result: all eight jobs `bad 0`; 64 rows and the ten built ones each gave their colour, and the controls are green, 95 tests at the base and 94 at the tip. The built losses turned red: F10 2 tests, G8 62, G14 4, `AddTarget` 1, `TargetNames` 4, C9 1, G17 5, F12 17, C3 27, G5 2, in filters that hold the named tests and little else.

So in 24 cases a scan saw a defect at the base and does not see it, or sees less of it, at the tip: fourteen that the owner accepted on 2026-12-30, and ten on 2026-12-31.

**The fourteen of 2026-12-30.** A place is a file of `Semantic/`; the base's lines are @ 4b5d8cd73, the tip's @ be62c5a9e.

| Scan | Commit | Base, old place | Tip, the helper | What it no longer sees |
|---|---|---|---|---|
| the look-up census (`N6LookupCensus`) | B6 | `TypeInferenceService.cs:176-185`, `:2214-2238`, `TypeChecker.Expressions.Operators.cs:2540-2551` | `EnumSymbolOf`, `TypeInferenceService.cs:2006`, four callers | a new caller; a lost call |
| the same | C2 | `CodeGenInfoComputer.cs:741-796` | `ProcessTypeDef`, `:713`, three callers | the same |
| the same | C7 | `ConstEligibility.cs:275-279`, `:406-409`, `:433-435` | `ConstInScope`, `:279`, three callers | the same |
| the same | F13a | `TypeResolver.cs:783-789`, `:798-808` | `QualifyingModuleOf`, `:747`, two callers | the same |
| the same | G6 | `NameResolver.Declarations.cs`, six places from `:113` to `:481`; `NameResolver.Members.cs:522-527`, `:698-704` | `RefuseRedefinition`, `NameResolver.Declarations.cs:136`, eight callers | the same |
| the binder roster (two facts) | E1 | `NameResolver.Declarations.cs:159-175`, `:222-238`, `:285-301`, `:345-361`, `:548-563` | `DefineTypeParameters`, `:116`, five callers | the same |
| the same | G10 | `InheritanceResolver.cs:176-200`, `:222-227` | `TryAutoImport`, `:188`, two callers | the same |
| `DiagnosticCodeEmissionSiteTests` | D2 | `ImportResolver.ModuleLoading.cs:36-63`, `:264-327` | the table `NativeSyntaxRedirect`, `ImportResolver.Helpers.cs:57`, read at two places | that all three reports of SPY0310, or of SPY0311, are gone. One of three was never seen |
| `DeclarationKindDispatchTotalityTests` | G17 | `NameResolver.Declarations.cs:669-687` | `TryGetNestedDeclaration` in `Parser/Ast/StatementExtensions.cs`, there before | that the union arm is lost: the fact is deleted |
| `SymbolFactMirrorConformanceTests` | E2, X2, X4, D15, D16 | the loader's own copies: `ModuleLoader.cs:274-325`, `:717-745`, `:854-870`, `:999-1010`, `:1091-1143`, `:1335-1442` | `ParameterSymbol.CreateFrom` (`Symbol.cs:959`), `DeclaredFunction` and `DeclaredField` (`NameResolver.Members.cs:24`, `:188`), `EnumMemberField` (`NameResolver.cs:718`), `PropertySymbol.OfHalf` and `EventSymbol.OfHalf` (`Symbol.cs:802`, `:875`) | a fact that the helper drops: it is lost on both sides, and the mirror compares the sides |

A look-up or a binder written in the old form is still red at the tip, in the helper's file and elsewhere (planted for B6 and G10).

**Accepted by the owner on 2026-12-30, in four questions** (https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8227203448): "Accept all four". What that decides, and what else catches the loss:

1. **The mirror (E2, X2, X4, D15, D16): accepted, with a new test.** 38 facts were red in the mirror when the loader dropped them at the base. At the tip the comparison is still red for 5; the fact of a9e58033d for 9 (line, column and end column of a function, a field and an enum member); other tests for 18. Six were left: the escape of a parameter and of an event, the file of a field, and the text, `static` and `constant` of an enum member. `LoadModule_RecordsHowEveryNameIsWritten` is red for each of the six.
2. **G17: a behaviour test is added.** `TestAccessDecorator_OnANestedTypeOfEveryKind`, one case for each of the five kinds.
3. **The census (B6, C2, C7, F13a, G6) and the roster (G10, E1): accepted.** A call of the helper is no site of its own. The scans are not taught the helpers' names, so no count rises. A lost call is caught as follows.
   - C2: `MemberEnclosingTypeCollisionMatrixTests` for a class and a struct; `ParameterDefaultConstantMatrixTests` and the fixture `interface_const_forward_read_2423` for an interface.
   - C7: the fixture `const_chained_cross_module` for the call that reads an imported constant; the other two calls, and the test of the escape inside the helper, by no test; the recorder sees each.
   - F13a: many fixtures for a type, `multi_file/qualified_type_alias` for an alias.
   - G6: `NameResolverTests` or `TypeDefinitionOwnSymbolMatrixTests` for each of the eight kinds.
   - E1: `TypeDefinitionOwnSymbolMatrixTests` for a class, a struct, an interface and a union; a delegate by no test, and by five inputs of the recorder.
   - B6 (the look-up by name inside the helper) and G10 (both calls): by no test; the recorder sees each ("What cannot be seen").
4. **D2: accepted.** `ImportRedirectTests` is red when any one of the three reports is lost.

The last sentence of that ruling, "No other scan may go silent on this ruling", was replaced on 2026-12-31.

**The ten of 2026-12-31** (https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8245226416): "yes and yes" to the ten and to a rule for later ones. Verify pass 1 found the first three; a sweep over the 105 tests and tools that read source, and over the diffs of all 115 commits, found the other seven. Each was planted at both ends (F10, G8, G14 by the verifier, then all but G8 by the sweep, local; the run above holds all ten).

| Scan | Commit | Lost in the plant | Base | Tip | Ordinary tests red at the tip, built with the loss (local) |
|---|---|---|---|---|---|
| the look-up census | F10 | the look-up for a tuple callee | red, `GenericReferenceResolver.cs` 3 for 4 | green | at least 7, the run was stopped once red: `ParameterizedTupleConversionTests`, `ExpressionTypeArgumentZeroArityTupleTests`, the fixture `basics/tuple_parameterized_construction` and two more |
| the same | G8 | the look-up of a dotted base's first part, for a nested type | red, `NameResolver.cs` 3 for 4 | green | at least 61, stopped likewise: 60 cells of `InterfaceMemberNameMatrixTests`, the fixture `nested_types/nested_interface`. For a module the recorder: G8.3 |
| the binder roster, three facts | G14 | that a module function takes over from a builtin | red | green | 4 of 7,095: `SemanticAnalyzerNegativeTests.AllowsShadowingBuiltinFunction`, `ArityOverloadShadowingTests.UserShadowedGeneric_KeepsUserSymbol_OverSameNameBuiltin`, `NonNegativeIndexLoweringTests.ShadowedRange_InductionVar_StaysNative`, `TypeTestLoweringTests.ShadowedIsinstance_IsNotClassified`; the recorder too: G14-4 |
| `DispatchSiteInventoryTests` | G11, `FunctionBlockBindings.AddTarget` | the parts of a tuple or star target | red, a roster row without its site | green | 1 of 591: the fixture `scoping/later_module_read_block_kinds_2425` |
| the same | G11, `ReplSession.TargetNames` | the same at the prompt | red, likewise | green | 4 of 71, all `ReplSessionTests.PromptStore_*`: `TupleUnpacking_WritesEachModuleVariable`, `StarOverAModuleVariable_WritesIt`, two rows of `ArgumentAndLeafForms_WriteTheModuleVariable` |
| the same | C9 | the names of a union's own members, the whole reader | red, likewise | green | 1 of 85: `MemberEnclosingTypeCollisionMatrixTests.UnionAndNestedHosts_AreSpy0525` |
| the same | G17 | the decorators of a nested type, the whole reader | red, likewise, and in the fact that G17 deletes | green | 5 of 228: `NameResolverTests.TestAccessDecorator_OnANestedTypeOfEveryKind`, each kind |
| `DiagnosticCodeEmissionSiteTests` | F12 | every report of SPY0202 together: seven, at the tip two calls and four reports | red | green, the uncalled `ReportTypeNotFound` names the code | 26 of 182: `ExceptTypeResolutionMatrixTests` (16), `AnnotationErrorRecoveryCascadeTests` (6), `TypeResolverTests.ReportsErrorForUnknownType`, three fixtures |
| the same | C3 | every report of SPY0522 together: nine, at the tip three calls and six reports | red | green, the uncalled `ReportNameCollision` | 53 of 249: `ManglingCollisionGridTests` (16), `ExplicitMemberEmittedNameMatrixTests` (13), `EnumMemberSpellingMatrixTests` (11) and three more classes |
| the same | G5 | every report of SPY0281 together: four, at the tip two reports and both calls of `ResolveInterfaceBases` | red | green, the uncalled `ResolveInterfaceBases` | 78 of 2,859, with the fixtures `errors/invalid_inheritance` and `structs/struct_inheritance_error` |

How much each weighs. In F10, G8, G14 and G11 one place serves two uses, so a lost use is no lost site. C9 and G17 are silent only when the whole reader is lost: with the call or its argument alone lost, the scan was green at the base already, and so it was for one shape less in `AddTarget`. In F12, C3 and G5 all reports of a code must go at once, as in D2: one lost report was never seen. G5 is the weakest, since the lost calls do more than report.

**A later case of this slice,** by the same ruling: a scan that sees less because of a shared helper is accepted if a named ordinary test is red at the tip when the same code is lost. The plan lists the case and the owner is told. Without such a test it goes back to the owner.

**What was tried and is no case.** Final trees unless trial 1 is named; "sweep" is the one of 2026-12-31.

| Commit | Scan | Measured |
|---|---|---|
| F11 | `ClrNullabilityConsumerTotalityTests` | Its two rows in the runs, red at the base and green at the tip, plant two different things: a raw mapping, and a call of the helper. The same raw mapping is red at the tip as well. The helper lowers type arguments, or applies the declared nullability, so a new caller of it is not the defect that the scan looks for. Lost code: one of the two copies of the lowering was green at the base, both red; the one that is left is red at the tip, so the scan sees more. Both calls of `RecordBclExtensionMethodFact` lost are green at base and tip. Even if one counts that loss as a case, the rule accepts it: 21 of 1,843 tests are red at the tip, among them `generics/bcl_extension_staged_1206` and `generics/bcl_extension_method_explicit_args`, and 0 without the plant (e8885c4ac and be62c5a9e, local) |
| D17 | `DiagnosticInterpolationScanTests` | Its row at the tip plants a raw type inside `DidYouMean`, whose only argument is a `string?`: a type handed to it does not compile (CS1503, built @ be62c5a9e). A raw type in a caller's text, or in a text handed to the helper, is red at the tip as at the base. So nothing that the scan saw is lost |
| C9 | `DispatchSiteInventoryTests` | one arm less in the switch, for a function or a property: green at the base already; the roster lists the site, not its arms |
| C10 | `EmitterCarrierOnlyConformanceTests` | the helper used in the emitter is red at the tip: the scan sees more (trial 1) |
| E6 | `SemanticDisplayKeyScanTests` | a display name in the comparison is red at the base and, in the helper, at the tip (trial 1; again by the sweep) |
| E13 | `BuiltinTypeNameComparisonScanTests` | a comparison of the name in `TypeUtils.IsNumeric` is red at the base and at the tip (sweep) |
| H4 | the Python test of the rendered type roster | the flag dropped row by row, 14 rows: the same colours at base and tip (trial 1) |
| G6, G2 | `DiagnosticCodeEmissionSiteTests` | every report of SPY0204, or of SPY0288, lost together: green at the base already (sweep) |
| F2 | the same | SPY0203: the helper held the code at the base already (sweep, read) |
| D9 | `ModuleExportTotalityTests`, `ModuleLoaderTotalityTests` | a kind that no module has, added to the arms of a stub, for the first; a kind taken out of them, for the second: each red at base and tip (sweep) |
| C11 | `ConstEligibleTypeTotalityTests` | the arm for a conditional lost: red at base and tip (sweep) |
| F12 | `TypeResolverModifierTailScanTests` | an early return in the arm "type not found": red at base and tip (sweep) |
| H2, H8 | several | read only: H2 moves four ladders and `Invoke` copies that no scan names, H8 three bodies in `ModuleRegistry.cs` that no scan names; no mapping of a CLR type is in either (pass 2) |
| G7 | `DiagnosticCodeEmissionSiteTests` | the overload of `AddError` made to swallow SPY0617: silent, but the same plant in the base's `AddError` is silent too, since the scan asks only whether the code's name stands somewhere (pass 2, read) |

These are all the commits that lower a count of the look-up census (seven) and of the binder roster (three), and all that took a row out of the inventory of dispatch sites (C9, G11 twice, G17). Of the codes that lost a spelling, SPY0310 and SPY0311 are D2's and SPY0202, SPY0281 and SPY0522 are above; SPY0203, SPY0204 and SPY0288 are in this table; SPY0300 was in a text elsewhere at the base already (read).

**What the sweep did not do.** Most of its other verdicts rest on equal sites, equal text of a method, or reading, not on a plant. Nine test classes that test behaviour, by their names, were opened by verify pass 2: `StubClassificationTableTests`, `ImportedStubClassificationReachabilityTests`, `BuiltinCaseReservationMatrixTests`, `CollapsedClrShapeBridgeRosterTests`, `AnnotationExpressionPathAgreementTests`, `NumericLiteralRangeMatrixTests`, `IntegerConstantEvaluatorTests`, `ClrTypeResolutionPriorityTests`, `CoreGenericTypeMappingConformanceTests`. None compares a helper of this slice with itself. Seven hold stated values. `AnnotationExpressionPathAgreementTests` and one fact of `CoreGenericTypeMappingConformanceTests` compare two makers of a type, and those makers are still two at the tip (read).

The mirror had blind spots at the base that this slice leaves as they are: all facts of a module property, a union case and a delegate's `Invoke`, some of the halves of properties and events, and four of a parameter. Its specimens do not show them.

## Stale comments

The owner's words for this slice: "Comments in tests and fixtures that this slice makes stale may be corrected, comments only." In the product a comment may be corrected in the files of the slice. No fixture changes, so no text that the recorder holds changes and K needs no base of its own but R1.

**K** (`34b0aa50b`) corrects 68 items, numbered K1 to K101 with gaps, in 36 product files and one test (+138 −179, net 41 in the product). By script no line that is not a comment differs in any of the 37 files. Lines @ 4b5d8cd73; "moves" is a block that stood over the wrong member and goes to the one it describes.

| File | Items |
|---|---|
| `AstPositionIndex.cs` | K1 `:9`, K2 `:48`: the cost of a search and its direction |
| `BuiltinNameShadowing.cs` | K3 `:192-199`: history of a refusal that is gone |
| `ClrMemberCache.cs`, `ClrSignatureKey.cs` | K4 `:140`: XML that does not parse. K5 `:25`: a reference to a test class; 20 is 19 |
| `CodeGenInfo.cs` | K6 `:44-47`: where the mark of a compile-time constant comes from |
| `CodeGenInfoComputer.cs` | K7 `:10-14`, K8 `:41-43`, K9 `:177-179`, K10 `:390-391`, K11 `:1521`, K12 `:2062-2066`: the summary of the class, which types carry a record, which names have an escape, and history |
| `CoercionPossibility.cs`, `DualWriteAssertions.cs` | K13 `:163`: which types count as `object`. K14 `:6`, K15 `:95`: who calls the assertions; the name of the arity check |
| `ExceptHandlerReachability.cs`, `FeatureGateChecker.cs` | K16 `:246` moves. K18 `:19`: where the features are united |
| `GenericReferenceResolver.cs`, `GenericTypeInferenceService.cs` | K93 `:491`, `:632`: `CheckFunctionCall`, not `CheckCall`. K20 `:167`: the name of a seam |
| `ImplicitConversions.cs`, `ImportResolver.cs`, `ImportResolver.Requirements.cs` | K21 `:17`: "Renamed from". K23 `:14`: the list of the partial files. K24 `:19`: a reference that does not resolve |
| `IntegerConstantEvaluator.cs`, `IntegerPowerRules.cs` | K95 `:17-19`, K96 `:107-114`: which operators fold and who asks. K25 `:20-22`, `:41`: which operand types arrive |
| `IterableElementDecider.cs`, `NotIterableDiagnostic.cs`, `ModuleInfo.cs` | K26 `:24`, K27 `:9`: references. K28 `:82-83`: what a stub holds |
| `ModuleLoader.cs` | K29 `:233-236` moves. K30 `:461-465`: `lib.Handle` does resolve. K31 `:751`, K34 `:1504`: which kinds. K32 `:1087-1088`, K33 `:1167-1168`: line numbers of other files |
| `NameResolver.cs` | K92 `:692`: which method words the refusal |
| `Registry/BuiltinRegistry.cs` | K36 `:28`, K37 `:284-286`, K38 `:376`, K39 `:744-745`, K40 `:765-767`, K41 `:1160`: a reference, how generic builtins are found, half a summary, `IEnumerable` is registered generic |
| `SemanticBinding.cs` | K42 `:680-682`: a line number |
| `SemanticInfo.cs` | K43 `:331-333`: the beginning of a comment that was replaced. K44 `:578-583`, K45 `:1677-1679`, K46 `:2495-2500` move. K94 `:3094-3095`: a rule that is retired |
| `SemanticType.cs` | K47 `:49-51`, `:1342-1343`: things that exist are called future. K48 `:56` and the tag of K51 `:662` move. K49 `:117`, K52 `:1422`: references |
| `Symbol.cs` | K22 `:272`, K54 `:415`: a name, a reference. K97 `:287-293`: where the constant of a `const` lives |
| `SymbolTable.cs`, `SynthesisAnalyzer.cs`, `TypeAnnotationHelper.cs`, `TypeBodyMembership.cs` | K53 `:819`, K56 `:7`: a user that is none. K55 `:158-159`: the gate that C6 made one. K57 `:47`: the name of a method |
| `TypeInferenceService.cs`, `TypeResolver.cs` | K58 `:612`, K59 `:81`: names. K60 `:633`: a reference. K61 `:721-726`: a summary left behind by a split |
| `TypeChecker.Definitions.cs`, `TypeChecker.Expressions.Access.Calls.cs`, `TypeChecker.Expressions.Operators.cs` | K65 `:415-420`; K68 `:833-835`, K70 `:2645`; K81 `:590-609`, which moves: below |
| `Semantic/IterableProducerAnnotationMatrixTests.cs` (test) | K90 `:41-42`: it quoted the check that C6 rewrote |

K55 and K90 are true at the base and stale since C6. The others were false, misplaced or history at the base. Five numbers are no item of K because the comment went with a candidate or became true: K17 (I1), K19 (F4), K50 (E7), K99 (C8), K98 (true since G13).

**K91** (`be62c5a9e`) is no comment but the row of a roster ("Census edits").

**What slice 3 left, all four done.**

- `CloseGenericCall`, "Three steps" where there are four: K70, `TypeChecker.Expressions.Access.Calls.cs:2645`. The summary no longer counts them.
- `IsDeclaredBy`, which named a parameter that does not exist and two declaring sites: K65, `TypeChecker.Definitions.cs:415-420`.
- The check of a constant that overflows: K81, `TypeChecker.Expressions.Operators.cs:590-609`. The summary moves to its method and names the two shifts.
- `StoreSeamConformanceTests.cs:79`, the row of `TrySameArgumentOverloadRefusal`: K91.

**Left, 27 items.** All are false or misplaced at the base, and all still stand at the tip (each text found there by script). The reason is one for all: the file is outside the 103, and this slice does not make the comment stale. K touches the checker for four only: the three that slice 3 left, and K68, over a method that this slice changes. Lines @ 4b5d8cd73 and, behind the arrow, @ be62c5a9e where they moved.

- `Shared/`: K35 `NameCasing.cs:57`, a summary over the wrong member; K101 `BuiltinNames.cs:115`, a rule about erased collections that is retired.
- `TypeChecker.cs`: K62 `:172`, "No consumer yet"; K63 `:289`, names or symbols; K64 `:497` → 496, a tag that is not closed.
- `TypeChecker.Definitions.cs`: K66 `:1779` → 1763, a line number.
- `TypeChecker.Expressions.Access.cs`: K75 `:2336` → 2324, a summary over the wrong member; K100 `:880` → 868, `CheckCall`.
- `TypeChecker.Expressions.Access.Calls.cs`: K67 `:362`, a discipline that the named method does not follow; K69 `:923` → 917 and K74 `:5729` → 5696, line numbers; K71 `:2801` → 2784, K72 `:3540` → 3521, K73 `:3938` → 3911, summaries over the wrong member; K100 `:1087` → 1081, `:2343` → 2337, `:2443` → 2428.
- `TypeChecker.Expressions.Access.Calls.Construction.cs`: K76 `:380`. `...Calls.Overloads.cs`: K77 `:1034` → 1020, K78 `:1598` → 1584, K79 `:2433` → 2419, K80 `:2923` → 2909. Summaries over the wrong member or left behind by a move.
- `TypeChecker.Expressions.Operators.cs`: K82 `:3012` → 3001, "this helper has no caller yet".
- `TypeChecker.Statements.Patterns.cs`: K83 `:901`, a line number; K84 `:1426` → 1421, K85 `:1430` → 1425, K86 `:1649` → 1644, summaries.
- `TypeChecker.Utilities.cs`: K87 `:722` → 700, K88 `:872` → 850, summaries; K89 `:1444` → 1422 and `:1454` → 1432, XML that does not parse.

**Stale texts that no item holds.**

- **Made false by this slice:** `.claude/agents/semantic-expert.md:136`, "Promotion priority system (0-100 scale)". H1 removed the priorities. The owner ruled on 2026-12-31: "correct it in the lane" (https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8240757517). It is the plan's T8: this one line, in a commit of its own behind K91; no file below `src/` and no other file outside the slice.
- False at the base, in a file of the slice: `ConstEligibility.cs:373` says that a field const "reaches no such arm" of the checker, and `TypeChecker.Statements.cs:1026` at the tip folds it. Found after K was written; K does not hold it, and the implementation may add it.
- False at the base, in tests: `QualifiedBareSpellingConformanceTests.cs:62`, `:96`, `:375` and `:945`, `ModuleLoaderTests.cs:81`, and two that name a member wrongly. `NestedClrTypeSymbolIdentityTests.cs:21` names `TypeHierarchyService.SameTypeSymbol` (it is `IsSameType`; K59 corrects the same slip in the product), and `SymbolFactMirrorConformanceTests.cs:564` names `NameResolver.RecordModulePropertyAccess` (it is `AddModulePropertyHalf`). Not made stale by this slice, so not covered.

Searched at the tip: every member name that the slice removes, about eighty, over the sources, the tests, the documentation and the tools without the plans and audits. No comment names one of them but the line above; the hits that are left are other members of the same name (read).

## What cannot be seen

What no run of this slice shows. For these the evidence is reading, or a measurement of its own. What a single commit hides is under **Unseen** in its entry.

- **Release only.** The recorder is a Debug build. An assertion that stops the base stops the input too, so such a program cannot be one.
- **Stack depth, allocation and time.** No record holds them and no test guards them. They were measured apart (coverage file), at every commit on trial 1 and again at the tip. Twelve recursive methods have a larger frame than at the base (runs of be62c5a9e, `claude/sxd-ci-104` to `-106`): the eight `Equals` of E6 (16 to 32 bytes), `ExpandAlias` (8 to 48), `ExpandAliasAtUse` (128 to 144), `ResolveTypeParameterDefault` (80 to 96) and `ReplSession.TargetNames` (32 to 48). Of 528 shapes of program none uses more stack than the base does within its own scatter.
- **Rings.** Seven inputs of `shapes` in which a class is its own ancestor are unanswered at base and tip ("The recorder (T1)"). They are listed and not compared, by the owner's words. A ring of two or more type aliases kills base and tip at any size (#2769), so it is no input.
  - **One program, no input, on which the base hangs and the tip answers:** a module outside the project with `class E(E)`, `class Other` and `def sink[T](x: Other) -> T`, and a call `sink(e)` with `e: E`. The base does not finish in 150 seconds; the tip reports SPY0313 and SPY0237. B3 does it: the last case of `Unify` no longer asks `IsAssignableTo`, whose walk over the bases has no guard. With that call put back the tip hangs too. The base never finishes, so by the owner's words it is listed only.
- **The hang at the edge of the stack (the class of #2769).** A program that is nested too deep kills the compiler with an overflow. For one shape, a chain of calls with explicit type arguments (`.g[int](1)`, some 960 long at the base and 1,080 at the tip, 2 MB of stack), the process sometimes hangs instead. The base did so in 3 of 179 overflowing runs (eeb8e29d8, local, optimised Release). The tip did so once on GitHub (K91 of trial 3, run 52809410805, stopped after 600 seconds), in none of 162 and none of 36 local runs, and not in the last run on GitHub (run 52851692334). Both do it, the cause was not looked for, and nothing here says that one does it less often.
- **Orders that change from run to run at the base (#2914).** The order between modules that do not import each other and between sibling scopes: several SPY0450, several SPY0908 (r1016), the order in which a warm build replays kept warnings, which ring an SPY0302 names, and the lines `Deferring cycle` when a program holds several rings. The programs avoid them; a change of such an order cannot be told from the base's own. Several SPY0450 of one function do not change from run to run: they follow the identity hashes of their blocks, so one command on one build keeps one order, `run` and `emit diagnostics` can differ at the base already, and base and tip can differ (verified by /verify-implementation).
- **A package whose `__init__` imports its own submodule, while the importer does not import the package (#2752).** The emitted text of the importer changes from run to run at the base, so no such program is an input.
- **Lost calls that no test sees.** Of the helpers that took over a rule, seven parts can be taken away one at a time without a red test. Only the recorder shows them, and it is no part of an ordinary test run. The tests: a part of the `Semantic` tests, 3,348 to 3,860 fixtures and one or two programs for each, on trial 1; those of the language server did not finish. The recorder: the mutant of the coverage file, "Every mutant", and the inputs that differ. The base has the same parts, in the copies.
  - the look-up by name in `EnumSymbolOf`, for a type without its symbol: B6.1, one input;
  - two of the three calls of `ConstInScope`: C7.10, the declaration, one input; C7.9, the fold, no input until `r1088` was written for it. The test of the escape inside it: C7.1, four;
  - the two calls of `TryAutoImport`: G10.a and G10.b, six each;
  - the type parameters of a delegate: E1-5, five, all of the leg `crowded`.
- **Mutants that only a unit test sees.** The null name of the three operator questions (H15) and `IReadOnlyDictionary` (H13) are red in the facts of 5e2ebdebd and in no input. So are the tables of `SemanticBinding.MergeFrom`: a merge that loses one shows in no program.
- **Lines that run and are not seen.** The coverage says that a line ran, not that its result reached a record. 27 lines that the slice adds are reached by nothing, and 210 lines that it removes or replaces were reached by nothing (trial 1); each has an account in the coverage file.
- **What the recorder does not record.** SPY0908 and what a program does when it runs, since the recorder stops after emission; what the command line prints around a result; the assemblies that a compilation counts as used (H8; a unit fact covers it); the order of reports between files (r936 was changed so as not to depend on it). The byte count in the log depends on the length of the checkout path, so two records are compared only from one path.
- **The public surface** has rows for exported types only. `TypeChecker` is internal, and what R1 takes from it shows nowhere.
- **Test classes that fail where the checkout lies under the temporary folder.** 9 of 11 tests of `ModulesOutsideTheTreeTests` are red there, at the base and at the tip alike; with a temporary folder elsewhere all 11 pass on both. `Normalize_ChangesPathsAndNothingElse` is red when the path holds `/record`. Neither says anything about a commit. Run them from another place before believing a red.
- **The scans that went silent.** "Scans: old place, new place". What a scan guards for a call that nobody has written yet, no input can show.
- **Two reads in `Discovery/ClrTypeHelper.cs`** that came with #3018: `ClrOverloadChoiceTests` sees them, the recorder does not.
- **The language server and the prompt.** The leg `lsp` compares what an analysis answers for a sample of files; half-typed programs were compared by hand only. The prompt has no leg; one session was run by hand.
- **Other platforms.** Everything ran on Linux x64.

## Group A — The stores of semantic facts: `SemanticInfo` and `SemanticBinding`

Mutants (A1.6, B4-6, B14.a) were run on commits of trial 1 (a896a0650), those of A, B and C in run 52632227303 except for B4 and B14; another run is named where it counts. "Seen" means by the recorder unless a test is named. Frames are bytes in optimised Release as the commit's message gives them; nothing was measured again for these notes. An entry that says nothing about census, facts or allocation has none to name: no count changes, no write moves, nothing new is allocated.

### A1 — One call for each table in `SemanticInfo.MergeFrom`
Trial `3550090ae` · **Net:** 175 · **Sites:** `SemanticInfo.cs`:2588,2597-2832,2838-2866,2879-2881,2883-2884,2889-2894

- **Form:** `MergeTable(table, added, source, comparer = null)`, private and static, for 89 loops over 89 tables. It holds the loop and what `MergeEntry` did: one `GetOrAdd` per entry, and a conflict throws.
- **Differs:** the table, and the comparer of four: `_importRequirements`, `_inferredTypeArguments`, `_fromImportBoundNames` and `_generatorBindings` hand over a `SequenceValueComparer`, because their values are lists.
- **Trap:** an equal entry goes on to the next entry. A `return` there ends the table after the first key that both sides hold, and all later entries are lost without a report (A1.1). Tried on the older base 6cfe47c62, it broke 142 of 181 fixture projects.
- **Trap:** the name in the conflict comes from `CallerArgumentExpression(nameof(table))`. A wrapper around `MergeTable` would report "table" for every store (A1.5). The order of the calls decides which conflict is thrown first (A1.7): r717 and r865, built as projects, conflict in `_typeAnnotations`.
- **Trap:** the bag union of `_symbolReferences` and the comment on #1042 stay as they are. This is not the rule of A3: there the first value stays and nothing throws.
- **Facts (D9):** the same tables in the same order, one `GetOrAdd` per entry.
- **Frames (D10):** `MergeFrom` 176 to 80; not recursive.
- **Unseen:** no program shows a dropped comparer. `SemanticInfoMergeConformanceTests` does, for each of the four, and it is red for each of the 89 calls left out (switched build, run 52632280592, trial 1).
- **Reach:** every project input; r717, r865. `SemanticInfoMergeConformanceTests.MergeFrom_ListsWithTheSameElements_AreNoConflict` and `MergeFrom_EntriesBothSidesHold_DoNotEndTheLoop`.

### A4 — One test for "declared here"
Trial `65cedb666` · **Net:** 21 · **Sites:** `SemanticInfo.cs`:2977,2979-2982,2984-3007

- **Form:** `DeclaredAt(symbols, name, line, column)`, private and static, for three loops of `FindSymbolByDeclaration`; the three sources are joined with `??`. The public method and `ISemanticQuery` do not change. Only the language server asks it.
- **Differs:** the source: symbols with a reference, symbols of identifiers, symbols of the module scopes. The third stands behind a null test of `_symbolTable`.
- **Trap:** a later source is read only when the earlier ones have no hit. `Concat` or a lambda would allocate a closure and an iterator for each question.
- **Trap:** all three of name, line and column are compared. With the cursor on the name in `property set value(self, value: int)`, a test without the column answers the setter's parameter (A4.2). `Symbol.IsDeclaredAt` asks about a span and is another question.
- **Trap:** a module-level declaration that nobody names is found by the third source alone (A4.1).
- **Facts (D9):** reads only. The order inside a source is hash order at the base too (#2914).
- **Unseen:** no input shows the second source left out (A4.4): `SetIdentifierSymbol` also records a reference for every parsed name, so the source does nothing in the product. The unit fact sees it.
- **Reach:** r957 on the recorder's server leg; `SemanticQueryTests.ASymbolIsFoundByNameLineAndColumn` for A4.4 to A4.6.

### A6 — No arm for a type that nothing records
Trial `b297208e2` · **Net:** 3 · **Sites:** `SemanticInfo.cs`:1885-1887

- **Form:** the arm of `ConstructorReferenceType` in `ReferencedClrTypeNames.Walk` goes.
- **Dead (D7):** the type has one maker, for a private record of the overload check (`TypeChecker.Expressions.Access.Calls.Overloads.cs`), and each answer of that check is a function type, Unknown or null. Cold build: that maker. Restored from the cache, unchanged or edited: the names come from a live `SemanticInfo` or from the cache as strings, and the codec leaves the type out. Module outside the project and circular base: the same checker. Assembly: `ClrTypeBridge` does not make it. Language server, REPL and playground: the same checker; the tests make the type and never put it into a `SemanticInfo`. A plant in the arm had no hit in a cold, a warm and an edited build at the base 6cfe47c62.
- **Trap:** the arm of `UnionType` beside it stays, although it looks as dead: that type can be made elsewhere, also from the cache. The arms of `GenericFunctionType` and of the type arguments stay too.
- **Trap:** the guards against `ConstructorReferenceType` in `TypeSyntaxMapper` and in the emitter's assignments stay. They report a compiler bug and are not part of this proof (read).
- **Frames (D10):** `Walk` is recursive; its frame is the same.
- **Unseen:** no program shows a neighbouring arm taken out instead (A6.1 to A6.3): the inner type is nearly always the type of another expression too.
- **Reach:** `ReferencedClrTypeNamesTests.ATypeInsideAnotherType_IsNamed`, 13 places, holds those neighbours.

### A2 — One gate in front of the symbol stores
Trial `ab0713089` · **Net:** 31 · **Sites:** `SemanticBinding.cs`:146,149,203-206,230-233,253-256,274-277,295-298,310-313,332-335,390-393,413-416,426-429,445-448,467-470,796-798

- **Form:** `AssertNotFrozen(frozen, storeName, symbol)` for twelve writers of `SemanticBinding`; `ThrowFrozen(storeName, symbolName)` is the old report, unchanged.
- **Differs:** the flag and the name of the store: seven writers with `_codeGenInfoFrozen` and "CodeGenInfo", one with `_variableTypesFrozen` and "VariableTypes", four with `_inheritanceFrozen` and "Inheritance". `MarkAsNetModule` has a name and no symbol: it keeps its own `if` and calls `ThrowFrozen("NetModuleNames", moduleName)`.
- **Trap:** the gate takes the symbol, not `symbol.Name`. `SetCodeGenInfo(null!, info)` on an open store must still reach the dictionary and throw `ArgumentNullException`, not `NullReferenceException` (A2.5).
- **Trap:** the gate is the first statement of each writer: before the removals in `RemoveBaseType` and before the `GetOrAdd` in `AddInterface`. Not merged with `SemanticInfo.ThrowIfFrozen`, which has one flag and other words.
- **Frames (D10):** the writers as before (`SetBaseType` 64, `RemoveBaseType` and `AddInterface` 48), the gate 8, the report 48; no recursive method differs.
- **Unseen:** no program writes to a frozen store, so a lost gate or a wrong name shows in none, and a wrong flag only where that store is frozen earlier (A2.2, two inputs). The unit fact is red for each of the 13 gates when it is absent, asks the wrong flag or gives the wrong name (run 52632280592, trial 1).
- **Reach:** `SemanticBindingMaterializationTests.AWrite_IsClosedByItsOwnFreezeAlone` and `AnOpenWrite_DoesNotReadTheSymbol`.

### A3 — "The first value stays" is spelled once
Trial `06ab1ec06` · **Net:** 10 · **Sites:** `SemanticBinding.cs`:675-676,683-684,688-689,693-697,701-717,719-720

- **Form:** `AddMissing` for twelve loops of `SemanticBinding.MergeFrom`, one `TryAdd` per entry.
- **Differs:** `_clrBaseOverrides` and `_requiresInstanceImpl` wrote the literal `true`. Their only writers store `true`, so the copied value is the same (read).
- **Trap:** not `MergeTable` of A1: there a conflict throws, here the value that is there stays (A3.3).
- **Trap:** the loop over `_codeGenInfo` has a rule of its own and stays. `_netModuleNames`, `_netModuleClassNames`, `_baseTypes`, `_baseTypeRefs` and `_interfaces` are not merged today; do not add them for symmetry.
- **Trap:** each table has its call. Without `_requiresInstanceImpl`, a `class Q(P)` whose `__add__` returns `super().__str__()` loses its instance method (A3.d2). The comments on the single tables stay with their calls.
- **Facts (D9):** the same tables in the same order.
- **Frames (D10):** `MergeFrom` 272 to 144; not recursive.
- **Unseen:** no program shows the five import tables left out (`_resolvedModulePaths`, `_resolvedModuleFilePaths`, `_reExportedSymbols`, `_importChains`, `_moduleHasSweep`: A3.d8 to A3.d12), since imports write them straight to the project's binding; nor a last value that wins. The unit fact sees all of these. For the two marks it shows the copy only, as it plants `true`.
- **Reach:** r958; `SemanticBindingMaterializationTests.MergeFrom_CopiesWhatIsMissing_AndKeepsTheFirstValue`, twelve tables.

### A5 — A variable and a field are asked once
Trial `305c12e1e` · **Net:** 19 · **Sites:** `DualWriteAssertions.cs`:155-177,189-200,202-213

- **Form:** `AssertVariableTypeMaterialized(semanticBinding, symbol, owner)` in `DualWriteAssertions`, for the loop over module variables (no owner) and the loop over fields. It asks the binding once where each loop asked twice.
- **Differs:** the words, which stay letter by letter: "VariableSymbol 'x'" and "Field 'T.f'" in one direction, "'x'" and "field 'T.f'" in the other. What a loop skips (a re-export; a symbol with a CLR type or a defining module) stays with the loop.
- **Trap:** the words are put together inside the `throw`. Built before the test, they cost a string for each symbol of each compilation (D8).
- **Trap:** the symbol's direction is tested first. The two exclude each other, so the order decides nothing; swapped texts would show in the fact below.
- **Frames (D10):** the caller 400 to 64, the helper 176; not recursive.
- **Unseen:** every program. The throws report a compiler bug, and the loops over variables ran no time in 4122 single and 4 times 181 project builds at the base 6cfe47c62.
- **Reach:** `DualWriteAssertionsTests.AssertVariableTypeConsistency_SaysWhichSideHoldsTheType`, the whole message in four cells.

### A7 — A list backing that nobody writes
Trial `75d97a226` · **Net:** 7 · **Sites:** `ListBackingKind.cs`:26-32

- **Form:** `ListBackingKind.NarrowedIList` goes with its comment.
- **Trap:** `Unknown` is 2 now and was 3. The default, 0, must stay `SharpyList`.
- **Dead (D7):** no other place names the member. The kinds live in a private dictionary of the checker, are compared with `SharpyList` only, and are never cast, printed, recorded as a fact, cached or read by reflection. So one answer holds for a cold build, a build from the cache, a module outside the project, a circular base, an assembly, the language server, the REPL, the playground and the tests.
- **Unseen:** the compiler is the guard. The one mutant beside it, a variadic parameter taken for a list (A7.1), changes nothing: its type is `array[T]`, which is answered before the backing is asked.

## Group B — Type inference: operators, elements, constants and unification

B1 is part of E3, and B7 of E4.

### B5 — The validator asks inference about an operator on `T`
Trial `ddffd0434` · **Net:** 24 · **Sites:** `TypeInferenceService.cs`:559; `Validation/OperatorValidator.cs`:178,191-214

- **Form:** `OperatorValidator` tests `TypeInferenceService.TryInferTypeParameterBinaryOp(…) != null`; the method becomes internal and static (it reads no field). The validator's copy `IsTypeParameterOperatorAllowed` goes.
- **Differs:** nothing. Both take the left operand's type parameter before the right one's, always admit equality, and admit an ordering when the name of a bound contains "Comparable".
- **Trap:** call it on the class, not through `Context.TypeInference`: that is null in `OperatorValidatorTests`, and it goes through the cache of answers.
- **Trap:** the left operand first. In `a < b` with a bounded `T` on the left and an unbounded `U` on the right the answer is bool; with the operands swapped it is a refusal (B5.2).
- **Facts (D9):** pure; asked at the same point, before the test for an earlier error.
- **Unseen:** at the validator, `==` and `!=` leave before the question, so an equality that the helper refused would show in inference only (read).
- **Reach:** r970.

### B6 — One question for an enum type
Trial `c99042c63` · **Net:** 24 · **Sites:** `TypeChecker.Expressions.Operators.cs`:2540,2547-2551; `TypeInferenceService.cs`:170-171,176-185,2214-2217,2219,2221-2236,2238 · **Tests:** `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs`:332,378 (+3 of the chain)

- **Form:** `EnumSymbolOf(type, symbolTable)`, internal and static: the enum that a type names, or null. `IsEnumType` is that answer compared with null; the checker's `IntBackedEnumOf` and the test of two different enums ask it too.
- **Differs:** `IsEnumType` now looks through `OperandView`, which turns only a `LiteralString` into `str`; neither is an enum. `IntBackedEnumOf` keeps its two own steps: it takes off one nullable layer (`E | None`) and refuses a string enum.
- **Trap:** the look-up by name happens only where the type has no symbol. The field type of an imported class has none, so `h.c is Color.RED` with an imported `h` needs it (B6.1).
- **Trap:** the cross-enum test unwraps both operands: `==` between one enum and `Other | None` on the right (B6.5).
- **Census:** `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs`: `:378` `TypeInferenceService.cs` 3 to 2, (a); `:332` the row of `IntBackedEnumOf` goes with its look-up, (c); the total 289 to 287 at `:442` and `:460`, (a); one clause of the history, (f).
- **Scan:** accepted by the owner on 2026-12-30 (item 3): a call of `EnumSymbolOf` is no site, so a new caller and a lost call are green at the tip and were red at the base. A look-up in the old form is still red.
- **Frames (D10):** `IntBackedEnumOf` 64 to 32; not on a recursive path.
- **Unseen:** no test shows the look-up by name lost; one input of the recorder does.
- **Reach:** r960 (also as a module shape, untouched and edited), r972, r1077 (B6.5).

### B8 — The element of a CLR iterator, once
Trial `7aac4491f` · **Net:** 15 · **Sites:** `TypeInferenceService.cs`:1650,2105-2119

- **Form:** the one call names `Discovery.ClrTypeHelper.GetIteratorElementType`; the private copy in `TypeInferenceService`, equal token for token, goes.
- **Trap:** the local that takes the answer keeps the name `elementType`: `ClrNullabilityConsumerTotalityTests` pins the line that reads it.
- **Trap:** the helper walks the base types, as the copy did. What `enumerate` returns is a class below `Sharpy.Iterator<T>`: without that walk it has no element (B8.2).
- **Reach:** r366, r1066.

### B9 — The operand that is compared with None
Trial `d07784c02` · **Net:** 4 · **Sites:** `TypeChecker.Expressions.Operators.cs`:333-335; `TypeInferenceService.cs`:1125,1128-1136,1164-1169,1172,1229

- **Form:** `OperandAgainstNone(op, left, right)` for the head of `IsNoneReferenceEquality` and `IsClrReferenceNoneEquality`; what each does with the operand stays there. The arm of `AdmitsNullPattern` for a user-defined type calls `IsReferenceUserType`, which becomes internal.
- **Differs:** the CLR question takes a nullable layer off the operand, the other does not. That stays with the callers.
- **Trap:** exactly one side is the literal. `None == None` answers null, and the helper returns the side that is not None (B9.1).
- **Trap:** a user-defined type of no known kind, as after a parse error, is not a reference type (B9.6). `IsReferenceUserType` asks the CLR type first and the kind only without one.
- **Not merged:** `ClrReferenceNoneComparandSlot`, which has asked the question already, and the arm of `AdmitsNullPattern` for a `GenericType`, which asks the definition.
- **Unseen:** the CLR type not read in `AdmitsNullPattern` (B9.5): every maker of such a symbol takes the kind from the CLR type, so both answers are one.
- **Reach:** r967, r968, r1074 (B9.6).

### B11 — The arms of an operator as one chain
Trial `c2c3d4d3a` · **Net:** 47 · **Sites:** `TypeInferenceService.cs`:234-272,500-511,1329-1344

- **Form:** `InferBinaryOpTypeUncached` and `InferUnaryOpTypeUncached` end in one chain of `??`. `TryInferTupleBinaryOp`, one expression with one caller, goes; what its summary said about SPY0222 stands beside the arm.
- **Trap:** the order is the rule: built-in, type parameter, enum, tuple, declared type, CLR type, named method. `a | b` over two `dict[str | None, int]` is answered by the declared arm; with the CLR arm before it the result type is another one (B11.1; B11.9 for a unary operator).
- **Trap:** both enum look-ups come before the test of the operator, and the block for a nullable operand above the chain stays where it is.
- **Trap:** the tuple arm is needed where the element types differ, as in `(1, 2) == (1L, 2)`. `(1, 2) == (1, 2)` does not show it lost (B11.2).
- **Facts (D9):** pure; an arm is asked only when all before it answered null.
- **Frames (D10):** on a recursive path: `InferBinaryOpType` 80, `InferBinaryOpTypeUncached` 64 and `IsTupleEquality` 96, before and after; one frame of 16 less for each level of nested tuples.
- **Reach:** r969; r966 for the named method (`@`, B11.3).

### B12 — The table of the built-in operators
Trial `cf4231677` · **Net:** 27 · **Sites:** `TypeInferenceService.cs`:363-371,374-380,382-383,418-423,435-437,458-460,571-578

- **Form:** `IsComparisonOperator(op)` for the six operators listed in three tables (numbers, `str`, bytes) and in the ordering of type parameters. The two blocks for two integers, shift and bitwise, are one block.
- **Differs:** a bitwise operator on two integers without a common type answers null at once. It went on to the numeric table, whose default is null, and no arm after that takes it.
- **Trap:** a shift is promoted by its left operand alone: `1 << 2L` is an `int` (B12.1); `&`, `|` and `^` promote both (B12.4).
- **Trap:** the numeric comparison keeps its promotion test: `1.0m == 1.0` has no common type and answers null (B12.2).
- **Trap:** in the ordering of type parameters `IsComparisonOperator` also admits `==`, but equality has returned before. Moved above that return, it would ask an unbounded `T` for a bound.
- **Frames (D10):** `TryInferBuiltinBinaryOp` 64 before and after, a leaf.
- **Unseen:** the bytes table never answers for the built-in type, whose CLR arm would say the same. It does for a user's own class named `bytes`: r1075, which the base answers with SPY0908 and CS0019, a defect that stays.
- **Reach:** r969, r1075 (B12.7), r1076 (B12.5), r1080 (B12.6).

### B10 — One rule for `??` over nullable and optional
Trial `05ae0ed59` · **Net:** 15 · **Sites:** `TypeInferenceService.cs`:321,323-337,339-352,354

- **Form:** `InferNullCoalesceType` is one rule over the payload of the left operand, with a static local function `PayloadOf`; it had one arm for a nullable and one for an optional left. The method becomes static.
- **Differs:** when the right operand is assignable to the payload, an optional left is kept for a nullable or an optional right, a nullable left for a nullable right only.
- **Trap:** that asymmetry looks like a slip and is the behaviour. `a ?? b` with `a: object | None` and `b: int?` is `object`; made symmetric, it is `object | None` (B10.1). The comment in the code says so and stays.
- **Trap:** the assignable right decides first, and only a right that is not assignable is asked for its payload. The other way round, `a ?? b` above keeps the left. Without the second question a nullable right over the same payload is refused (B10.3).
- **Frames (D10):** 48 before and after; not on a recursive path.
- **Reach:** r959.

### B2 — One element of a producer dunder
Trial `e43aca26d` · **Net:** 26 · **Sites:** `IterableElementDecider.cs` (new lines only); `TypeInferenceService.cs`:1534-1546,1616-1627,1712,1714-1743

- **Form:** `IterableElementDecider.ElementOf(method)`: the element that a declared `__iter__` or `__reversed__` hands out, or null for no method, for a return that names no producer, and for an element that is unknown or none. It serves four sites; the two arms for `__reversed__` are one over `TryGetGenericHostCore`, which gives a plain user type its own symbol and the identity.
- **Differs:** how the method is found stays with the callers. `__iter__` of a declared type reads the type's own methods, the other three walk the base chain. A class with its own `__getitem__` over a base with `__iter__` is iterated by index (B2.8).
- **Trap:** none is tested after the unpeeling. An unannotated generator has the return type None and hands out `object`: `list(reversed(Loose()))` fails when None is tested first (B2.2).
- **Trap:** an enumerator whose `__iter__` returns itself (`-> Counter`) names no producer and falls through to the arms below (B2.1). The generic host still substitutes the receiver's arguments (B2.3, B2.5).
- **Not merged:** `IterationMembershipElement`, which looks alike and asks something else.
- **Allocation (D8):** none new: the host view is a struct and the identity a cached lambda.
- **Frames (D10):** `InferReversedElementType` 112 to 96; not on a recursive path.
- **Unseen:** an element None handed out (B2.6): `Iterator[None]` is refused with SPY0614 before.
- **Reach:** r971, r1079 (B2.8), r1081 and r1082 (B2.7).

### B13 — The overloads that a type itself declares
Trial `7caf1a901` · **Net:** 6 · **Sites:** `TypeChecker.Expressions.Literals.cs`:874-875; `TypeInferenceService.cs`:1760-1763,1843-1845,1877-1882,1884

- **Form:** `OwnOverloads(type, dunderName)`, internal and static: the operator table, then the protocol table, or null. Asked by `FindOverloadsInChain`, the indexer's return type, `TypedIndexerOverloads` and the slice protocol of the checker.
- **Differs:** the walk over the base chain stays in `FindOverloadsInChain`. The slice reads the type's own overloads only, so an inherited `__getitem__` that takes a slice is SPY0320 (B13.4).
- **Not merged:** the call resolver, which asks the protocol table first and skips an empty list.
- **Unseen:** the operator half never answers (B13.3). The helper is asked for `__getitem__` and `__setitem__` only, and neither the declaring build, the cache nor discovery files those as operators. It stays, since the four copies had it.
- **Reach:** r961, r1078 (B13.4), r793, r829.

### B15 — One parser for the text of an integer literal
Trial `9e26ce2b4` · **Net:** 55 · **Sites:** `IntegerConstantEvaluator.cs`:48,128-186; `Shared/IntegerLiteralClassifier.cs`:110-111

- **Form:** `IntegerConstantEvaluator` calls `IntegerLiteralClassifier.TryParseMagnitude`, which becomes internal. The evaluator's `TryParseIntegerLiteral` and `ParseBase` go; the comment on the "0" before hex digits moves along.
- **Differs:** malformed text only. A digit of another script (`1` or `0x` followed by U+0661), which the lexer admits, is refused by an exception that is caught, where `TryParse` said false; both answer false. A digit outside the radix (`0b2`) would now be computed with, but no literal holds one: the lexer refuses it (SPY0009, SPY0010).
- **Trap:** the "0" in front of hex digits stays. Without it `0xFFFFFFFF` reads as -1 (B15.1).
- **Allocation (D8):** none for a good literal. For a malformed one, in a program that is refused, one caught exception, as the classifier throws for the same literal already.
- **Frames (D10):** `TryGetConstantInteger`, which is recursive, 144 before and after.
- **Reach:** r964, r965 (the digits of other scripts; keep the file in UTF-8).

### B16 — A dead error kind and a counted loop
Trial `bd270deb9` · **Net:** 12 · **Sites:** `GenericTypeInferenceService.cs`:61-66,125-135

- **Form:** two small edits of one file. `InferenceErrorKind.AmbiguousTypes` goes. In the first `InferTypeArguments` a `foreach` with a counter beside it is a `for` up to `Math.Min(parameters.Count, argumentTypes.Count)`.
- **Trap:** the bound is the smaller count. Up to the count of the parameters, a call that leaves out a default, `with_defaults(1)`, reads past the arguments (B16.2).
- **Dead (D7):** nothing constructs, compares or prints the member: not a cold build, not a symbol from the cache, a module outside the project, a circular base or an assembly, nor the language server, the REPL, the playground or the tests. It is the last member of an internal enum, so no other value moves.
- **Facts (D9):** the same pairs in the same order.
- **Reach:** r963.

### B3 — Unification answers a failure, or null
Trial `964f2b597` · **Net:** 54 · **Sites:** `GenericTypeInferenceService.cs`:157-159,198-203,223-225,227,246,253,304-316,319-322,328,332,340,351,383,388,394,408,414-418,421,434,450-453,456,463,474-478,481,500-504,506-507,515,544-550,553,556,576,581,587-591,601,605,610-614,617,623-634,650-653,672,679-684,687,693,708,719,723,729,740,749,753; `Discovery/ClrTypeHelper.cs`:701

- **Form:** the ten private methods of unification and of the constraint checks return `InferenceResult?`: the failure, or null. They made a success with an empty list that nobody read. `TryUnifyViaClrReflection`, whose boolean and result said one thing twice, is `UnifyViaClrReflection`. The last case of `Unify` returns null; it asked `IsAssignableTo` and answered success either way.
- **Trap:** null means success inside and failure outside: the public `UnifyTypes` returns its bindings, or null for a failure (B3.11). The two `InferTypeArguments` and `CheckWrittenTypeArguments` still return a result, and each success has a list of its own, because a caller in `TypeChecker.Expressions.Access.Calls.cs` writes into it.
- **Trap:** in each loop the first failure is returned, and the next pair is asked only after null. A dropped answer shows only where the later pair fits: `Result` types that disagree in the ok half (B3.12), a tuple (B3.2), a function's parameters (B3.7).
- **Trap:** `UnifyTypeParameter` loses the default of `variance`, so each caller hands it on; without it a type parameter is not widened through `Iterator[out T]` (B3.13).
- **Facts (D9):** bindings made before a failure stay. The supertypes are walked lazily, up to the first match. The dropped `IsAssignableTo` only read.
- **Allocation (D8):** one result and one list less for each unified pair and each checked bound.
- **Frames (D10):** recursive: `Unify` 48, and 64 for generic, function and tuple types, as before; `UnifyTypeParameter` 112 to 96; `UnifyViaClrReflection` 208 to 176. `InferTypeArguments` 176 to 208 is on no cycle.
- **Unseen:** three of the rewritten returns are reached by no input (lines 324, 381 and 687 of the file at the tip of trial 1; 14 calls tried). Each returned a success and returns null.
- **Reach:** r962, r963, r1083 (B3.13), r1084 (B3.12), r1085. `GenericTypeInferenceServiceTests.UnifyTypes_CovariantPosition_WidensToMoreGeneralType` sees B3.13 too.

### B4 — One map from type parameters to arguments
Trial `c3690692f` · **Net:** 59 · **Sites:** `GenericInstantiationWalker.cs`:446-456; `TypeChecker.Definitions.cs`:1214-1216; `TypeChecker.Expressions.Access.Calls.Overloads.cs`:265-267,270-283,446-448; `TypeChecker.Expressions.Access.Calls.cs`:2749-2751,3774-3777,3780,3811-3814,3816,4212-4220; `TypeChecker.Utilities.cs`:2033-2038,2124-2133; `TypeInferenceService.cs`:885-895,897-898; `TypeResolver.cs`:1220-1223,1290-1296,1298,1313-1320; `TypeSubstitution.cs` (new lines only); `Validation/StructRulesValidator.cs`:122-125

- **Form:** `TypeSubstitution.MapOf(typeParameters, typeArguments)`: names to the arguments in the same places, over the shorter list, ordinal, a new map each time. Fourteen loops wrote it. `TypeInferenceService.ReceiverSubstitution(receiver)` is the one test of a closed receiver, for `CloseOverReceiver` and `BuildReceiverSubstitution`. The private forwarder `TypeResolver.SubstituteTypeParameters` goes.
- **Differs:** what unequal counts mean, and it stays with the callers: null for the walker and for the written binding of a call; the type unchanged for `CloseOverReceiver` and the checker's `SubstituteTypeParameters`; cut short for the others, or the counts compared earlier. Four sites used the default comparer, which is the same relation.
- **Trap:** the test of the counts stands before the call. `MapOf` cuts short in silence, and no scan asks. The walker without its test binds what it can (B4-4).
- **Trap:** `BuildReceiverSubstitution` builds its map once, outside the lambda it returns. `MapOf` writes by the indexer: `Add` would throw on `[T, T]`.
- **Facts (D9):** the bindings published for a call are a new map with the same entries in the same order.
- **Dead (D7):** the forwarder is private, had one caller, and no string names it; the same on every route.
- **Allocation (D8):** the same maps, now with their capacity.
- **Frames (D10):** recursive: `HoldsByValue` 80 to 64; `ResolveInTypeParameterScope` 144 and `ExpandGenericTypeAlias` 128, as before. On no cycle: `FormalSlots.For` 96 to 112, `ClosedByReceiverChain` and `GetUnionCaseFieldTypes` 64 to 80; nine small lambdas end at 48 or 64, six of them from 8.
- **Unseen:** unequal counts at the receiver, at a call and in the checker (B4-6, B4-s15, B4-s16): SPY0224 refuses the count first. A name written twice (B4-7): SPY0909 at the definition. An empty map for a pending overload selection (B4-s5): about 30 spellings tried, not proved.
- **Reach:** r1102 (B4-s12: a struct that holds itself through a generic struct, SPY0616).

### B14 — An integer type is asked of the catalog
Trial `83ca6fede` · **Net:** 28 · **Sites:** `ConstEligibility.cs`:316-317,365-368,384-385,802-803; `IntegerConstantEvaluator.cs`:118-123; `IntegerPowerRules.cs`:50-58,60,65; `Registry/PrimitiveCatalog.cs`:161-162,362,372-373,381-382,420-421,423-424; `TypeChecker.Statements.cs`:2314,2322-2323; `TypeInferenceService.cs`:2018-2020

- **Form:** outside the catalog `PrimitiveCatalog.IsInteger(type)`, inside it the private `IsIntegerKind(info)`, for "signed or unsigned integer kind" spelled in four files. A fifth copy, `ImplicitConversions.cs:56`, asks an entry it already holds and is left. `IntegerPowerRules.Classify` loses two null tests and the test of a ulong exponent; `InferPowerResultType` asks `Classify` alone.
- **Differs:** nothing: a type without a catalog entry was no integer at any site.
- **Trap:** not `IsSharpyInteger`, which is `int` and `long` only: `const A: uint8 = 3` is an integer const (B14.1, B14.a).
- **Trap:** not `IsNumeric` either: a `const F: float` would then need a folded integer value (B14.3). Where the checker folds a value, float and decimal are decided before the question. In `Classify` the sign of the exponent decides for a ulong base: `u ** -1` (B14.4).
- **Dead (D7), in `Classify`:** `IsInteger` has read the same row of a static table a line earlier, so the entry is not null; ulong is unsigned in it. The table is the same on a cold build, from the cache, for a module outside the project, a circular base, an assembly, the language server and the tests.
- **Facts (D9):** `ConstantValue` and `FloatConstantValue` are written by the same lines.
- **Census:** none; the counted look-ups of `ConstEligibility.cs` and of the evaluator stay. H1 comes before this commit, C10 after it.
- **Frames (D10):** `Classify` 64 to 48; `InferBinaryOpType`, which is recursive, stays at 80.
- **Unseen:** `int` and `long` only for an exported const (B14.b, B14.c): the loader gives every narrow name a type without a symbol, so both answers are one. The casts between `char` and an unsigned integer (B14.h, B14.i): no route of the compiler asks `CanExplicitlyConvert`; the unit test does.
- **Reach:** r1064, r1112 (B14.a), r1113 (B14.f), r1115 (B14.1); `PrimitiveCatalogTests.CanExplicitlyConvert_ReturnsExpectedResult`; `NarrowWidthArithmeticMatrixTests` sees B14.f too.

## Group C — What the emitter reads: `CodeGenInfo`, synthesized members, consts

C4 is part of I1. C13, the comments, is K. C10 comes near the end of the order, after C7 and B14.

### C1 — A declaration's position is read in one place
Trial `47e352613` · **Net:** 47 · **Sites:** `CodeGenInfoComputer.cs`:1605,1644-1645,1783-1786,1788-1845,1981,1983-1991,2039,2042,2044,2047,2049,2051,2053,2055,2057

- **Form:** no new helper. Three switches of `CodeGenInfoComputer.cs` give the name only and ask `DeclarationPosition.Of(…)`: the walk over module names, the walk over the layout's names, and `FindMemberPosition`, whose eight labels share one return. The report on an enum asks `Of(enumDef)`; a case's field, which is no arm of `Of`, stays with `DeclarationPosition.From`, now with two arguments.
- **Trap:** `FindMemberPosition` gets no `default`. A union or a delegate has no position there today: a nested `delegate FooBar` beside `def foo_bar` is reported without a line. `Of` would give one (C1.1). It is a defect of the base and stays.
- **Trap:** the module walk hands over the statement as it is, the layout walk the unwrapped one. Do not unify them.
- **Trap:** the guard on an explicit interface implementation (#2399) stays at the property label (C1.3). The module walk keeps its arms for a property and a union: `property CAP_P` beside `property cap_p` is found by the first only (C1.2).
- **Unseen:** the wrapper's position in place of the declaration's in `FindMemberPosition` (C1.8): the parser wraps none of these kinds, so the unwrapping there does nothing.
- **Reach:** r977, r978, fixture `diagnostics/members_class_collision_2039` (C1.4). `DeclarationPositionTotalityTests` holds `Of` to every kind.

### C2 — One walk for class, struct and interface
Trial `01470ef25` · **Net:** 38 · **Sites:** `CodeGenInfoComputer.cs`:125,128,131,741,743-770,772,774-778,780-796 · **Tests:** `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs`:218,442,459-460

- **Form:** `ProcessTypeDef(name, csharpName, body, isInterface = false)` for `ProcessClassDef`, `ProcessStructDef` and `ProcessInterfaceDef`. The three arms of `ComputeForModule` stay and hand over the name from `ResolveType` or `ResolveInterface`.
- **Differs:** an interface computes no synthesized interfaces here, and its own name is no collision for its members (CS0542 is a rule of classes and structs). Both hang on `isInterface`: `interface IShape` with `def i_shape` is legal (C2.1).
- **Trap:** the order: the info, the synthesized interfaces, the members, the collisions. The collisions read the C# names that the walk over the members writes (C2.3); with the synthesized interfaces after the members, the report of a type and that of its nested type change places (C2.6).
- **Facts (D9):** the same writes in the same order. The C# name is computed before the look-up now; it is pure.
- **Census:** `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs`: `:218` `CodeGenInfoComputer.cs` 17 to 15, (a); the total 293 to 291 at `:442` and `:460`, (a); one clause of the history, (f).
- **Scan:** accepted by the owner on 2026-12-30 (item 3): a new caller and a lost call of the helper are green at the tip and were red at the base. A lost call turns other tests red: `MemberEnclosingTypeCollisionMatrixTests` for a class and a struct, `ParameterDefaultConstantMatrixTests` and the fixture `interface_const_forward_read_2423` for an interface (plants, trial 1).
- **Reach:** r976 (C2.2, a refused program and facts only), r977, r1089 (C2.6).

### C3 — One way to report a collision
Trial `56e15367b` · **Net:** 35 · **Sites:** `CodeGenInfoComputer.cs`:1229-1238,1241-1242,1244-1255,1387-1395,1427,1431-1434,1468,1473-1476,1510,1513-1516,1646,1651-1654,1721,1727-1730,1743-1750,1870-1878,2003,2007-2010,2014,2017-2020

- **Form:** `ReportCollision(message, code, position, relatedLocations = null)` for seven reports, with the phase and the optional position. `ReportNameCollision(pair, csharpName, first, steer, position)` for the three that name a first declaration, with "(line N)" and its related location. The two helpers for the first declaration fold in; their comment about #1388 stays.
- **Differs:** the texts and the codes, which stay with the callers: SPY0522, SPY0523 and SPY0525. An enum member gets the short steer "Rename one.", the others the long one about backticks (C3.2).
- **Trap:** the related locations are null, not an empty list, when the first position is unknown: a nested union `FooBar` first, then `property foo_bar` (C3.4). The cache tells the two apart, and the recorder writes an empty list as such.
- **Trap:** the first and the second position are neighbours in one call (C3.1).
- **Not merged:** the report on a namespace that shadows a CLR type, which has a plain line and column.
- **Scan:** `DiagnosticCodeEmissionSiteTests` stays green when all reports of SPY0522 are lost together, because `ReportNameCollision` names the code; accepted by the owner on 2026-12-31 ("Scans: old place, new place"). 53 tests are red then, `ManglingCollisionGridTests` among them.
- **Allocation (D8):** only when it reports, as before.
- **Reach:** r977, r978.

### C5 — One builder for the synthesized dataclass members
Trial `a6d84bfe2` · **Net:** 26 · **Sites:** `DataclassSynthesis.cs`:169-179,189,191-204,212-223,231,233,235-237,243-246

- **Form:** a local function `SynthesizedMethod(name, returnType, parameters, isOverride = true)` in `DataclassSynthesis.cs`, for `__init__`, `__eq__`, `__hash__` and `__repr__`.
- **Differs:** `__init__` alone does not override (C5.1). The tables differ, so the writes stay with the callers, in their order: `__eq__` goes to the operator table, `__hash__` and `__repr__` to the protocol table (C5.2).
- **Trap:** the four `explicitMethods.Contains(DunderNames.X)` stay as text: `ScopeMeaningDifferentialTests.Axes.cs` reads them with a regular expression.
- **Facts (D9):** the same symbols. The parameters are built before the symbol instead of inside its initializer; nothing counts symbols. The mistakes tried (C5.1 to C5.4) show in facts only, not in the C#.
- **Allocation (D8):** the same; the local function is only called, never made a delegate.
- **Reach:** r980, also as a module shape, untouched and edited.

### C6 — One row for a dunder that produces an iterator
Trial `e5d1c67f2` · **Net:** 7 · **Sites:** `SynthesisAnalyzer.cs`:165-173,175-176,201-210,212-213 (+2 of the chain)

- **Form:** a local function `AddProducerRow(dunder, interfaceName, interfaceNamespace)` in `SynthesisAnalyzer.cs`, for `__reversed__` and `__iter__`: a generator, or an annotation that names a producer. The file's own comment asked that the two copies agree.
- **Differs:** `__iter__` gives this row only without `__next__`; that test stays with its call. It shows only where the two dunders name different elements (`__iter__ -> Iterator[str]` beside `__next__ -> int`), since an equal second row is dropped later (C6.1).
- **Trap:** `__reversed__` first, and `__iter__` after the row of `__next__`: the order of the rows is the order of the emitted base list (C6.3). The two comments on #1832 stay over their calls.
- **Census:** none. Z1.3 comes before this commit: it shortens the row that the function builds.
- **Allocation (D8):** none: the lambda in the function captures nothing.
- **Reach:** r988, r793.

### C7 — One look-up and one classification of a const
Trial `cb4444bc7` · **Net:** 7 · **Sites:** `ConstEligibility.cs`:275-279,307-311,337-339,342-346,406-409,433-435,812-833 · **Tests:** `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs`:220 (+3 of the chain)

- **Form:** `ConstInScope(name, isNameBacktickEscaped)` for three look-ups of `ConstEligibility.cs`, `ClassifyInitializer(entry, initializer)` for two calls of the classifier with the same three hooks. Two arms that answer `IneligibleType` are joined, and an overload of `IsOperandTypeIndependentNativeOperator` becomes a default argument. Its parameters stand on a line of their own, so the 18 lines of the switch below it are indented one step more: whitespace only.
- **Trap:** the escape belongs to the name. `` const y: int = `foo` `` must not find an imported plain `foo` (C7.1), and an escaped twin that is refused must not take over the value of the first const (C7.5, r1087).
- **Trap:** `ConstInScope` answers a const only. A module variable of the same name declared before is none (C7.8, r1086).
- **Trap:** `ClassifyInitializer` hands on the hook for a member const; only a string const shows it, as an int is folded apart (C7.3). `IsAdmitted` stays in `Compute`: `ScopeMeaningDifferentialTests.Axes.cs` keys it by method.
- **Census:** `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs`: `:220` `ConstEligibility.cs` 4 to 2, (a); the total 291 to 289, (a); one clause of the history, (f).
- **Scan:** accepted by the owner on 2026-12-30 (item 3): a new caller and a lost call of `ConstInScope` are green at the tip and were red at the base. Of the lost calls the tests see only that of the compile-time fact (fixture `const_chained_cross_module`); the recorder sees the other two (C7.10; C7.9, r1088).
- **Allocation (D8):** the same closure and delegates for each classification.
- **Frames (D10):** a link of a const chain is recursive and gets shallower: `Compute` 80 to 48, `ClassifyInitializer` 48, `ResolvesToCompileTimeConst` 96 to 48. On a stack of 512 KB a forward chain of `str` consts reaches about 2990 links, 2460 before (commit message, measured when the commit was first built). A reverse chain takes 164 bytes for each level, 195 before (run 52634358161, trial 1). All of this holds with `DOTNET_TieredCompilation=0`. With the default tiered JIT, which the released CLI uses, tier-0 code gives the new method 80 bytes and `Compute` and `ResolvesToCompileTimeConst` shrink by 48 together (160 to 128, 160 to 144), so a level costs 32 bytes more and a chain fits 3 to 4 % fewer levels (coverage file, "Verified with the shipped JIT settings").
- **Unseen:** a missing initializer with another cause (C7.11): the parser refuses a const without a value (SPY0104).
- **Reach:** r979, r1086, r1087, r1088, r1092.

### C8 — No .NET arm in the speller of a from-import
Trial `a1e8317c5` · **Net:** 16 · **Sites:** `CodeGenInfoComputer.cs`:523,534,577-578,586-587,597,601,644,667-679,681,683

- **Form:** the arm of `DetermineCSharpNameForFromImport` for the variable of a .NET module goes, and with it the parameter `isNetModule` of that method and of `RecordFromImportedName`. One comment says both cases.
- **Dead (D7):** the arm is the general code: a name in constant case has no lower-case letter, so `ResolveConstant` returns it unchanged, and any other name goes to the same `ResolveMethod`. The answer depends on the name and its escape alone. So it is the same for a cold build, a symbol from the cache, unchanged or edited, a module outside the project, a circular base, an assembly, the language server, the REPL, the playground and the tests; nobody names the private method.
- **Trap:** `sourceIsNetModule`, the other read of `IsNetModule`, stays: it decides the layout recorded on the import (C8.3).
- **Trap:** the test for constant case stays in front. `from csv import QUOTE_ALL` keeps its spelling (C8.2), `from string import digits` becomes `Digits` (C8.1).
- **Unseen:** one of the two callers, for the exported variable of a .NET module, is reached by no input: that variable has its record already.
- **Reach:** r985.

### C9 — Dead arms of a union's member names
Trial `27db249ca` · **Net:** 36 · **Sites:** `CodeGenInfoComputer.cs`:1037-1038,1163-1164,1549,1551,1554-1555,1574-1583,1658-1700 · **Tests:** `Infrastructure/DispatchSiteInventoryTests.cs`:87-89

- **Form:** `UnionBodyMemberNames` goes; the union hands over `unionDef.Body.OfType<FunctionDef>().Select(…)`. `FunctionCSharpName(funcDef)` for three copies of "the dunder's mapped name, else the method speller's". `ReportMembersNamedLikeTheirType(members, hostCSharpName, hostName, body)` for the walk over a nested type and the one over a union.
- **Dead (D7):** the parser is the only maker of a `UnionDef` in the product and puts only `def` and `async def` into its body, never wrapped; `const shape: int = 1` there is SPY0104. Cold build, edited module, module outside the project, circular base, language server, REPL and playground use that parser. The cache and an assembly give no tree. One test builds a `UnionDef` by hand (`AstValidatorTests`) and does not come here.
- **Differs:** a nested host's members come from `EnumerateMemberNames`, which reads the `CodeGenInfo` of fields and methods; a union's come from the tree, because the members of a module-level union have no `CodeGenInfo`.
- **Trap:** the host is compared by its C# name and printed by its source name: `union circle` with `def circle` (C9.3), a nested host whose two names differ (C9.7). Each host has its own set of reported names.
- **Trap:** if a union body ever admits a property, a type or a decorated function, its name goes unchecked against the union's (SPY0525), and no scan or test turns red. The comment "Methods only: …" belongs to the commit.
- **Census:** `Infrastructure/DispatchSiteInventoryTests.cs`: `:87-89`, the row of `UnionBodyMemberNames` with its comment, (c).
- **Scan:** `DispatchSiteInventoryTests` no longer sees that the names of the members of a union are not read at all; accepted by the owner on 2026-12-31 ("Scans: old place, new place"). `MemberEnclosingTypeCollisionMatrixTests.UnionAndNestedHosts_AreSpy0525` is red then.
- **Allocation (D8):** for each union the enumerators of `OfType` and `Select`, in place of one iterator.
- **Unseen:** the set of reported names left out (C9.4): the bag drops a second report of one code at one place.
- **After:** the emitter keeps its two spellings of the same rule (`CodeGen/RoslynEmitter.ClassMembers.Methods.cs:43-44`, `:490-491`), through `DunderMapping`. It is outside this slice.
- **Reach:** r982, r1090 (C9.7), r1091 (C9.5); `MemberEnclosingTypeCollisionMatrixTests.EscapedDeclarationAndUses_Run` sees C9.5 too.

### C11 — An unread set, a constant parameter, two flags
Trial `ee43deab8` · **Net:** 8 · **Sites:** `CodeGenInfoComputer.cs`:22,36-39,104-105,140,164,313,350,385-386,445-446,450,452-454,1160-1161,1166,1178,1180; `StaticStorageFacts.cs`:108-111

- **Form:** `_processedModuleLevelVars` and the parameter `isModuleLevel` of two methods go. `_declaresGuardedValue` and `_anyImportHasSweep` are one `_hasSweep`. `RequiredSweep(facts, path, isImported, deferredCycleFiles)` takes the path and the flag instead of the requirement.
- **Dead (D7):** the set was written and never read; the one call passed `true`; the two flags were only joined with "or"; the one caller of `RequiredSweep` has handled a load entry and skipped a missing path before it asks, so two answers could not come. All are members of internal classes with one caller in the product, and none looks at where a symbol comes from: the same for a cold, an unchanged and an edited build, a module outside the project, a circular base, an assembly (its load entry leaves earlier), the language server, the REPL and the playground. No test names them.
- **Trap:** compute the sweep into the local, then `_hasSweep |= hasSweep`. An assignment lets an import without a sweep clear the flag of one before it: `import aaa` with a sweep, then `import zzz` without (C11.1). Seen at the tip be62c5a9e too, 48 inputs, run 52851665285. A short-circuit `||` in front of the call would skip the fact of the second import.
- **Trap:** the reset in `ComputeForModule` stays, and so do the three reads of `_moduleRoots` beside these lines.
- **Facts (D9):** the sweeps are noted for every import and recorded at the same place with the same value.
- **Allocation (D8):** one set less for each module.
- **Unseen:** the reset left out (C11.9): the checker makes one computer for each module. The sweep of a bound import not noted (C11.10) is seen by two inputs only, the shapes `module-outside-circle-aaa` and `-zzz`.
- **Reach:** r991, r975 (as a project), r984. Its text differs from that of trial 3 in context, so the whole record was made again: run 52851649099, 45783 inputs, no difference.

### C12 — "Nested under a generic type" is spelled once
Trial `594a02513` · **Net:** 9 · **Sites:** `TypeChecker.TypeDenotingReceiver.cs`:219-228

- **Form:** `IsNestedUnderGeneric(type)` in the checker is `StaticStorageFacts.IsGenericHost(type.DeclaringType)`; its own walk over the declaring types goes.
- **Trap:** hand over the declaring type, not the type. With the type itself, `D.n` with `class D(Box[int])` and a static `n` of the top-level `Box[T]` reads as nested (C12.1); `Box[int].make()` does not show that. The walk goes on to the top: a class two levels below a generic one counts (C12.2).
- **Not merged:** the copy in `RoslynEmitter.Patterns.cs`: `EmitterCarrierOnlyConformanceTests` does not admit `StaticStorageFacts` in `CodeGen/`.
- **Frames (D10):** 32 to 8; not recursive.
- **Reach:** r990, r712, r713.

### C10 — The type a binding records, or the symbol's own
Trial `5224fa535` · **Net:** 12 · **Sites:** `ConstEligibility.cs`:303,332,860-868 (+1 of the chain); `TypeChecker.DeclarationOrder.cs`:228-231; `TypeUtils.cs` (new lines only); `Validation/ConstantPositionValidator.cs`:720-722,839-842; `Lowering/LoweringPass.cs`:370-372

- **Form:** `TypeUtils.VariableTypeOrOwn(binding, symbol)` for five spellings: the const eligibility (its private `GetVariableType` goes), `GetVariableTypeRaw` of the checker, the lowering, and two in `ConstantPositionValidator`.
- **Differs:** `is UnknownType` at some sites and `== SemanticType.Unknown` at others: the type is sealed and has no fields, so the two are one test.
- **Trap:** each site hands over its own binding. A const of another module as an attribute argument has no type in the file's own binding; the symbol's own answers (C10.3, SPY0425).
- **Trap:** the lowering asks for the root binding of the variable, `GetRootBinding(variable)`, not for the variable (C10.2).
- **Trap:** the helper stands on `TypeUtils`, which `CodeGen/` may not name. On `SemanticBinding` the emitter could call it, and `EmitterCarrierOnlyConformanceTests` would say nothing; a use in the emitter is red now (plant, trial 1).
- **Not merged:** `StructRulesValidator`, whose recursive `StructHolds` would grow from 96 to 112.
- **Frames (D10):** `GetVariableTypeRaw` 32 to 8, the helper 32; no recursive method grows.
- **Unseen:** six mutants (C10.4 to C10.9), for instance always the symbol's own type: every writer of the record writes the same type on the symbol.
- **Reach:** r956, r807. Run 52851649099 at this commit: 45783 inputs, no difference.

## Group D — Imports, stub modules and what the module loader extracts

Net 467.

For the groups D, E, I, Z, R and K. Frames are optimised Release, SDK 10.0.405, taken from the commit's message. "By input" means the full record of 45,672 inputs, measured on `claude/sxd-trial` (a896a0650, recorder b762794e2) by one mutant per rule, runs 52632227303 (I, Z1.3, Z1.6) and 52632800693 (D, E, Z2); programs from r1074 on were written for what those runs missed. Allocation figures with a byte count are of the same trial, run 52634358161, 4109 fixtures.

### D1 — One recovery module for an import that failed
Trial `fe6990370` · **Net:** 108 · **Sites:** `ImportResolver.Helpers.cs`:84,86-90,92,94-103; `ImportResolver.ModuleLoading.cs`:44-52,64-72,98-101,105-113,177-192,205-207,220-224,255-261,287-305,331-349,371-374,380-382,384-398,401-407; `ImportResolver.cs`:214-215,276-279

- **Form:** two overloads of `ErrorRecoveryModule` in `ImportResolver.Helpers.cs`. The one for a plain import takes the name and the flag; the one for a from-import adds the placeholders and the root-cause marks. `InCurrentFile` and `ReportModuleNotFound` in `ImportResolver.cs` hold the suffix " (in file)" and the report of a missing module. They replace eight sites, each of which built a `ModuleSymbol` whose exports alone were read.
- **Differs:** `IsErrorRecovery`. True at the plain imports and at the from-import that is not found, false at a refused from-import (namedtuple, `__future__`, typing, dataclasses). It stays an argument.
- **Trap:** `from missing import b as c`: the placeholder is exported, and marked as root cause, under the target name `c`. `from missing import *` still returns null, since a star names nothing.
- **Trap:** the report of a missing module passes no span, so it must not go through `AddError`. The log lines stay at their site, one per name, in the order of the names.
- **Facts (D9):** none written. For `__future__` the marks now follow the reports; `AddError` reads no mark.
- **Dead (D7):** `CreateErrorRecoveryModule`, private: no caller is left, which the compiler decides for every route.
- **Allocation (D8):** one `ModuleSymbol` fewer per failed import; one short string more per reported import error.
- **Frames (D10):** both on the recursion over a chain of imports, both smaller: `ResolveImport` 528 to 416, `ResolveFromImport` 1232 to 1056.
- **Unseen:** by input, the flag of a from-import. True for a refused one is red only in `ImportErrorRecoveryTests.ResolveFromImport_MarksAMissingModuleAsErrorRecovery_AndNotARefusedOne`; false for a missing one was red in `PackageResolverTests.ResolvePackage_ImportNonExistentModule_ContinuesProcessing`. The project compiler reads the flag for plain imports only.
- **Reach:** r993, r998; r160, r901.

### D2 — typing and dataclasses are redirected by one arm
Trial `a5fcef5d5` · **Net:** 35 · **Sites:** `ImportResolver.Helpers.cs` (new lines only); `ImportResolver.ModuleLoading.cs`:36,38-43,53-63,264-265,269-273,279-286,306-327 (+2 of the chain)

- **Form:** `NativeSyntaxRedirect(moduleName)` gives the module's message, the message for a name and the code, or null. Each of the two import statements has one arm in place of two.
- **Differs:** the table of messages and the code (SPY0310, SPY0311), nothing else.
- **Trap:** the order of the tests. The redirect stands before the .NET look-up and, in a from-import, after namedtuple and `__future__`. `from typing import *` is reported once at the statement, `from typing import List, Dict` at each alias.
- **Facts (D9):** none.
- **Census:** none edited.
- **Scan:** `DiagnosticCodeEmissionSiteTests` finds both codes in the table and stays green when every report of them is lost. `ImportRedirectTests` is red when any one of the three reports is lost. The owner accepted this on 2026-12-30 (pull request 3004).
- **Allocation (D8):** none: the answer is a tuple of value type, and the delegate of a static method is cached.
- **Frames (D10):** `ResolveFromImport` 1056 to 1024; `ResolveImport` stays at 416.
- **Reach:** r998, r901.

### D4 — One export of a function with its overloads
Trial `2b3470aa0` · **Net:** 16 · **Sites:** `ImportResolver.ModuleLoading.cs`:717-726,783-794; `ModuleInfo.cs` (new lines only); `ModuleLoader.cs`:326-333

- **Form:** `ModuleInfo.AddFunction`, for the module loader's function arm and two places of the import resolver that export the functions of a .NET module.
- **Trap:** two writes, in this order: the exports keep the last function of a name, the list of overloads keeps all in the order of the declarations.
- **Trap:** two places look alike and stay out. The functions of asyncio have no list today, and `ExtractReExportedSymbols` files none; a list there would change which calls are accepted.
- **Facts (D9):** none.
- **Allocation (D8):** the same.
- **Frames (D10):** not recursive; `TryResolveNetModule` 336 to 304.
- **Unseen:** the third site, a .NET namespace that is also a module class. Its loop never turns: a discovered module with functions has a class name and is answered earlier (read; no input of the record reached it).
- **Reach:** r992 (`math.log` with one and two arguments), r995.

### D5 — One computation of the canonical module name
Trial `2b4845c04` · **Net:** 39 · **Sites:** `ModuleLoader.cs`:1450-1489; `ModuleResolver.cs`:246

- **Form:** `ModuleResolver.ComputeCanonicalModuleName` stays and becomes `internal static string`; the method of `ModuleLoader` calls it. That one stays an instance method, because `ModuleLoaderTests` call it on one.
- **Trap:** a package's name goes in front, the stem `__init__` is dropped, and the walk ends at the first directory without `__init__.spy`. `ModuleIdentifiers` holds another rule and is not merged.
- **Facts (D9):** none.
- **Allocation (D8):** none. **Frames (D10):** not recursive.
- **Unseen:** `GetFullPath` in the body: every caller, the tests included, passes a full path (read).
- **Reach:** r996, r936.

### D6 — The result of a relative import is made once
Trial `fa2b09553` · **Net:** 14 · **Sites:** `ModuleResolver.cs`:183-192,206-215,225-234

- **Form:** a local function `Resolved(path, what)` in `ResolveRelativeImport`, where `what` is "package " or empty.
- **Trap:** the log line comes before the result. The canonical name is computed from the path without `GetFullPath`, which the callee applies itself. `TryResolveInDirectory` logs another text and gives no canonical name; it stays.
- **Facts (D9):** none.
- **Allocation (D8):** none: the local function never becomes a delegate, so its captures are a struct.
- **Frames (D10):** the method is a leaf; 96 bytes for the local function.
- **Unseen:** `SearchPath` of the result: no code of the product reads it.
- **Reach:** r996, r936.

### D8 — Members of the import classes that nothing reads
Trial `cf17b20fd` · **Net:** 65 · **Sites:** `ImportResolver.Requirements.cs`:43,72,84,86,92; `ImportResolver.Symbols.cs`:193,234-242; `ImportResolver.cs`:266-272; `ModuleInfo.cs`:5-14,34-43,86-91; `ModuleLoader.cs`:19,104-109,1146-1151,1162,1525-1526,1579,1591,1595-1596; `ModuleResolver.cs`:393-402

- **Form:** gone are `ImportResolver.AddWarning`; `ModuleInfo.ExportedTypes` and `.StubSourcePath`; the record `ImportChainEntry`, so the chain is a stack of paths; `ImportResolver.GetResolvedModulePath`, whose one caller asks the semantic binding; `ModuleResolutionKind.StandardLibrary` and `.ExternalPackage`; the parameter `isImported` of `ResolveRequirement`. The overload of `ConvertTypeAnnotationToSemanticType` with one parameter becomes a default.
- **Trap:** the chain is asked with `Contains`, not `Peek`: a ring of three modules overflows the stack otherwise. The text of a cycle searches the reversed list, so that the files stand in the order of the imports.
- **Trap:** the public `FromImportStatement.ResolvedModulePath` stays, and so do the names `_importChain`, `_importChainLock` and `IsModuleInChain`, which the recorder and the documentation name.
- **Facts (D9):** none written.
- **Dead (D7):** a missing caller, enum member or argument is the compiler's own proof, on every route. Cold build: `ResolvedModulePath` of the statement has no writer in the product, and nothing reads `StubSourcePath`. Restored from the cache: the serializer knows neither `ModuleInfo` nor the entry of the chain. Module outside the project and circular base: the same `LoadModule`; readers of a stub ask `IsStub`. Assembly: its `ModuleInfo` sets none of them. Language server, REPL and playground import through the project compiler. Tests call only the overload, with one argument, and compile unchanged.
- **Allocation (D8):** one record fewer per loaded module, one closure and one delegate fewer per question to the chain.
- **Frames (D10):** `ModuleLoader.LoadModule`, on the recursion, has 336 before and after.
- **Unseen:** by input, the order of the text of a cycle; it is made only when a file that was read a moment before is gone. `ModuleLoaderTests.LoadModule_ACycleWhoseFileIsGone_NamesTheFilesInTheOrderOfTheImports` is red for it.
- **Reach:** the import rings of the leg `shapes`; r1001.

### D9 — A stub module uses the ordinary export of a type
Trial `2a0b8df09` · **Net:** 35 · **Sites:** `ModuleLoader.cs`:762-763,773-774,777-778,781-782,785-786,789-790,793-794,797,805,1533-1561,1563-1566

- **Form:** `CreateStubModuleInfo` repeated the six type arms of `ExtractExportedSymbol`. One arm names the six kinds (class, struct, interface, enum, union, delegate) and passes the statement on. `ExtractNestedTypes` makes its two lists at the top.
- **Trap:** no function, variable, property or alias may join the arm: `from b import f` inside a ring is refused today and would bind. It stays a switch statement over named kinds, which the roster tests read.
- **Trap:** the module's name is the same on both ways only because the stub sets `CanonicalModuleName`; it is never null.
- **Facts (D9):** none written.
- **Allocation (D8):** new and accepted under D8: one small closure object per type declaration of a stub, which `ExtractExportedSymbol` makes at entry (read from the language rule, not measured).
- **Frames (D10):** `ExtractNestedTypes`, recursive over nested types, 240 to 80. `CreateStubModuleInfo` 288 to 128, not recursive.
- **Reach:** r999 (a function), r1000 (an alias), r1001 (every kind).

### D13 — A from-import looks a name up once
Trial `5acb4b5dd` · **Net:** 4 · **Sites:** `ImportResolver.ModuleLoading.cs`:522,551-552,560-563,565-566,568-576

- **Form:** one `TryGetValue` in the loop over the imported names. The branch for a missing name leaves the round, so two later tests were always true and go.
- **Trap:** no `continue` after SPY0283: in `from lib import __priv` the name is reported and re-exported all the same. In a ring, `from b import B as BB` defers `BB`, not `B`.
- **Facts (D9):** the same reports, log lines and re-exports in the same order; nothing writes to the exports between the old look-ups.
- **Allocation (D8):** none.
- **Frames (D10):** `ResolveFromImport`, on the recursion, 1024 to 992. Compiled before the static constructors ran it is 1008 to 1120, and it was 1232 in both before D1. So this one stands behind D1 and D2.
- **Reach:** r997, r1002, r940, r937.

### D14 — One clone of a re-exported function or variable
Trial `429817edc` · **Net:** 13 · **Sites:** `ImportResolver.Helpers.cs`:30; `ImportResolver.ModuleLoading.cs`:459; `ImportResolver.Symbols.cs`:56,112,114-123,125-128,131,143-144,209-210

- **Form:** `CreateReExportSymbol` has one arm `FunctionSymbol or VariableSymbol`, a `with` over the base type; all seven members are declared on `Symbol`, and the virtual clone keeps the type at run time. `IsExportedByImportAll` is asked at the two places that had its test written out.
- **Trap:** the type arm stands first, and `_ => originalSymbol` stays: an alias, a module and a type parameter come back as the same object. Cloned too, an alias shows in 29 inputs.
- **Trap:** the star test is the culture-sensitive `StartsWith` it was.
- **Facts (D9):** none.
- **Allocation (D8):** one clone, as before; one delegate fewer in `GetImportAllSymbols`.
- **Frames (D10):** no method on a recursion changes.
- **Unseen:** by input, that an import under another name does not take over the escape of the declaration. `ModuleMemberQualificationMatrixTests.CrossModule_ImportedMember_IsSpelledByItsDeclaration` was red for it; r1093 is written for the case.
- **Reach:** r1005, r994, r1003, r1004, r1093.

### D16 — One maker of the field of an enum member
Trial `aa6ec59f1` · **Net:** 11 · **Sites:** `ModuleLoader.cs`:854-870; `NameResolver.Declarations.cs`:452-466; `NameResolver.cs` (new lines only)

- **Form:** `NameResolver.EnumMemberField(EnumMember)`, twelve members, for the name resolver and the module loader.
- **Trap:** it sets neither a type nor the declaring file; neither copy did. The refusal of a second member of one name stays in the name resolver.
- **Facts (D9):** none.
- **Census:** none edited.
- **Scan:** `SymbolFactMirrorConformanceTests` compares the loader with the declaring file and no longer sees a fact of an enum member that the maker loses for both. The owner accepted this on 2026-12-30, with `ModuleLoaderTests.LoadModule_RecordsHowEveryNameIsWritten` (recorder, 5e2ebdebd), which is red for the text, `IsStatic` and `IsConstant`.
- **Allocation (D8):** none. **Frames (D10):** not recursive.
- **Unseen:** the column of the name against the start of the member: the parser fills both from one token (read).
- **Reach:** r1009, r1010.

### D15 — One rule for a half of a property or an event
Trial `42c801c34` · **Net:** 87 · **Sites:** `ModuleLoader.cs`:1335-1346,1349-1358,1363-1379,1398-1412,1415-1424,1426-1442; `NameResolver.Members.cs`:368-381,383-398,400-418,420,461-480,482-495,497-513,515; `Symbol.cs` (new lines only)

- **Form:** `PropertySymbol.OfHalf` and `EventSymbol.OfHalf` in `Symbol.cs` make the symbol of a first half and join a second one to it, a whole auto-property or auto-event included. Finding and storing the symbol stay with the name resolver and the module loader.
- **Differs:** what makes a member static. The name resolver also counts an accessor without `self`, the loader reads the decorator alone. So it is an argument. The difference is a defect of the base (SPY0290 on such a property of a type that is imported under another name) and is kept.
- **Trap:** a join keeps modifiers and observers of the first half. The getter's access is taken only if the first half had no getter; the setter's whenever this half sets or inits; an event's per accessor. A shared rule for getter and setter differs on two setters of one name with two accesses.
- **Trap:** the callers find the place of an event, and the name resolver that of a property, by value equality (`IndexOf`), as before.
- **Facts (D9):** the modifiers are read from the decorators only for a first half, `@static` in the loader for a second half too; all of it is pure.
- **Census:** none edited.
- **Scan:** `SymbolFactMirrorConformanceTests` as at D16, for a fact of a property or an event; accepted on 2026-12-30 with the same new test.
- **Allocation (D8):** none.
- **Frames (D10):** not recursive; `ResolvePropertyDeclaration` 400 to 320.
- **Reach:** r1009, r1010, r1007, r1014. r1094 (two setters) and r1095 (a `...` property of an imported abstract class) close what no input showed on trial 1; r1118 has halves of a module property.

### D12 — One loop over the methods of a type body
Trial `f36fc67e2` · **Net:** 32 · **Sites:** `ModuleLoader.cs`:495-509,544,592-605,631,653-663,953-962,1071,1075-1078 (+1 of the chain)

- **Form:** `ExtractMethods` walks the body of a class, a struct, an interface and a union for the module loader. Class and struct take their constructors out of the list, the same objects in the same order. `ExtractMethodSymbol` loses four defaults that no caller used and a test for a missing owner name that could not fail.
- **Differs:** kind and abstractness of the owner: a class by its decorator, a struct never, an interface and a union always. Class and struct record constructors, interface and union none; that stays with the callers.
- **Trap:** the type parameters of the owner go in: a method of an imported `union U[T]` that names `T` needs them.
- **Facts (D9):** none.
- **Allocation (D8):** new and accepted under D8: per extracted union declaration one temporary list, and one boxed enumerator when `AddRange` reads it. No construct measured has an imported union, so this is read.
- **Frames (D10):** on the recursion over nested types, all smaller: class 240 to 208, struct 192 to 128, interface 128 to 112.
- **Reach:** r1008, r1010. r1095 closes two holes of trial 1: the type parameters of a union, and a `...` method of an abstract class.

### D17 — One speller for the near miss of a name
Trial `fd444eb90` · **Net:** 8 · **Sites:** `TypeChecker.Expressions.Access.Calls.cs`:3484-3486; `TypeChecker.Expressions.Access.cs`:146-149; `TypeChecker.Expressions.cs`:693-694; `TypeResolver.cs`:532-536,1040-1044; `Utilities/EditDistance.cs` (new lines only)

- **Form:** `EditDistance.DidYouMean(suggestion)` gives ". Did you mean 'x'?", or an empty text for null. Five reports use it.
- **Differs:** where the suggestion comes from, and whether it also goes into the report's data; both stay with the callers.
- **Trap:** the text starts with the full stop that ends the sentence before it. Left out: the import of a name, whose recursive method would get a larger frame; the keyword spelled as in .NET and the operator for `== None`, which always have a suggestion.
- **Facts (D9):** the same texts at the same points.
- **Allocation (D8):** on a report only.
- **Frames (D10):** no recursive method grows. `TryResolveInheritedClrMember` 112 to 96; `ReportAbsentMember`, not recursive, 64 to 80.
- **Reach:** r1043, r1024, r1034. The data is no part of the text of a report; `AnAbsentMember_PublishesTheSuggestedName` (recorder, 2b8e5f0dc) holds it for the reports of an absent member.

## Group E — What a type names, when two types are one, and the scope

Net 292.

### E3 — One answer for the declaration behind a type
Trial `0e67fe314` · **Net:** 63 · **Sites:** `AsyncGuardedUseAnalyzer.cs`:195-200; `CoercionPossibility.cs`:85-86,126-127,153-159; `ExceptHandlerReachability.cs`:253-258; `GenericTypeInferenceService.cs`:839,859,868,871-882; `TypeChecker.Expressions.Access.cs`:3224-3229; `TypeChecker.Expressions.Literals.cs`:767,873; `TypeChecker.Expressions.Operators.cs`:274,2804-2809; `TypeChecker.Statements.Patterns.cs`:956-961; `TypeInferenceService.cs`:597-608,657,772,788,1141,1384-1389,1836-1841,1871-1876; `TypeUtils.cs` (new lines only); `Validation/InitializerCycleValidator.cs`:743-748

- **Form:** `TypeUtils.DeclarationOf(SemanticType?)`: the symbol of a user type, the definition of a constructed generic, else null. The switch stood three times under a name of its own (`OperatorReceiverSymbol`, `TypeSymbolOf`, `ConstraintSymbolOf`) and nine times inline.
- **Trap:** it unwraps nothing and has no answer for a builtin type. If `V | None` named `V`, an operator, an index, a call or `with` on `a: V | None` would find the members of `V` (r1018).
- **Trap:** the parameter is nullable, for a receiver without a recorded type. Copies that tested the symbol for null and copies that passed it on give the same: null.
- **Not merged:** switches with an arm for a builtin type, a look-up by name or an unwrapping; the emitter's own copy, which reads what it is given.
- **Facts (D9):** pure. `SetIdentifierSymbol` is written for the same node and symbol.
- **Allocation (D8):** none.
- **Frames (D10):** on recursive paths: `StructuralType` 48 and `DenotedType` 64 as before, `CheckPropertyPattern` 192 to 176.
- **Unseen:** a generic definition lost at one caller alone changes nothing at five of them: guarded use in async, the source of a cast to the same declaration, the symbol of a type argument, the index read, the initializer cycle. A reason is known for the first four, from reading the callers and from programs; the last is not proved, 17 spellings of the receiver showed nothing.
- **Reach:** r1018, r919; r1098 (a constructed generic against `None`) and r1099 (an exit through a generic class) close two holes of trial 1; r1100.

### E4 — One unwrap of every `T | None` layer
Trial `5876bda88` · **Net:** 11 · **Sites:** `TypeInferenceService.cs`:229,1512,1674,1779,1870,1904,1925,2093-2104 (+2 of the chain); `TypeUtils.cs`:148

- **Form:** the private `UnwrapNullable` of type inference was `TypeUtils.UnwrapAllNullable` written as a recursion. Its ten calls ask the public loop, whose summary now says that an Optional is deliberately not unwrapped.
- **Trap:** `SemanticType.UnwrapNullable()` has nearly the name and takes one layer off: with `type L = list[int] | None` and `l: L | None`, the report of `x: str = l[0]` needs both. An Optional stays: `xs: list[int]?`, `xs[0]` is refused.
- **Facts (D9):** pure.
- **Allocation (D8):** none. **Frames (D10):** one recursive method less.
- **Unseen:** one layer instead of all in the comparison of nullables: the caller calls itself again while a side is nullable.
- **Reach:** r1022; r1101 closes the holes at five callers; r243, r299, r323 for the Optional.

### E5 — One index of the variadic parameter
Trial `f2fb1639d` · **Net:** 11 · **Sites:** `SemanticType.cs`:814-823; `TypeChecker.Expressions.Access.Calls.cs`:3294; `TypeChecker.Expressions.Operators.cs`:928; `TypeChecker.Utilities.cs`:17-32

- **Form:** `FunctionType.VariadicIndexOf(IReadOnlyList<ParameterSymbol>)`. `FromParameters` had the loop inline, the checker had `GetVariadicIndex`, which goes.
- **Trap:** `FromParameters` asks it of the parameters that are left after `skipLeading`. For `f = m.q` with `def q(self, *xs: int)` the index is 0; counted with `self` it is 1.
- **Trap:** the index is taken into a local before the initializer. A null list is a `NullReferenceException` then, as at the base; trials 1 to 3 threw an `ArgumentNullException`.
- **Facts (D9):** pure.
- **Allocation (D8):** less: the parameter is a list, so no enumerator is boxed for a checked call (-617,408 bytes on trial 1).
- **Frames (D10):** `FromParameters` 80 to 64, not on a recursive path.
- **Gate:** the patch differs from that of trials 1 to 3, so f2fb1639d has a record of its own: equal over 45,783 inputs (run 52851649099).
- **Reach:** the probe `decl6_mapped_parameters` and the fixtures with `*args`.

### E6 — Equality by canonical key, written once
Trial `f47290790` · **Net:** 24 · **Sites:** `SemanticType.cs`:479-486,1128-1135,1200-1207,1317-1324

- **Form:** `SemanticType.SameCanonicalKey(other)` holds the body of `Equals` of `UserDefinedType`, `TypeParameterType`, `GenericFunctionType` and `UnionType`: null, the same object, the same `CanonicalKey`.
- **Trap:** each type keeps its typed `Equals`, else the record compares every member; and its `GetHashCode`. `GenericType`, `FunctionType` and `TupleType` compare element by element and stay out.
- **Facts (D9):** pure. The public surface is the same.
- **Allocation (D8):** none.
- **Frames (D10):** open under the letter of D10: the eight `Equals` of the four, typed and untyped, grow 16 to 32 (run 52851685413; the message names the untyped ones), and the helper has 32. They stand at the end of the recursive `Equals` of the composed types, whose frames do not change, and no `CanonicalKey` calls an `Equals`. So it is at most 48 bytes, once, at any depth. Measured on trial 1: +32 bytes once, on the shape default-deep-call.
- **Unseen:** by input, `GenericFunctionType` and `UnionType`; `SemanticTypeIdentityTotalityTests.EqualPair_KeysAgree` was red for both.
- **Reach:** r1021 (a nested class by its long and its short name), r1019 (a bounded type parameter).

### E7 — The qualified key of a type without a builder
Trial `4e2e9f5e9` · **Net:** 20 · **Sites:** `SemanticType.cs`:150-154,166-187

- **Form:** `BuildQualifiedTypeKey` puts each enclosing name in front of the key, and then the module, else the file. It had collected them in a list, reversed it and joined it by hand. One of two summaries on the method goes.
- **Trap:** an empty module does not fall through to the file: `??` and no test for an empty text. A comment says so now.
- **Facts (D9):** pure; the same text.
- **Allocation (D8):** less for the programs there are: a builder, its buffer and a list go; one string comes per enclosing type and one for the module (-5,179,952 bytes on trial 1). More for a type nested deep, because each string holds the one before: with names of 64 characters from 3 enclosing types on (48 to 296 bytes per key), of 24 from 5 (64), of 12 from 6 (120), of 6 from 7 or 8 (80 to 128); 20 types deep 2,200 to 24,816 (both bodies side by side, Release, by the verifier of pass 2). The commit message says "less" alone; this entry replaces it. A key is built for a comparison or a hash of two such types, so D8 names it.
- **Frames (D10):** 64 to 48, a leaf.
- **Unseen:** the order of the enclosing names: turned round they are as distinct, and the key serves equality only. An empty module: nothing writes one (read).
- **Reach:** the fixtures `own_method_annotation_keeps_nested_2423` and `cross_module_same_name_overloads_1721`.

### E9 — When a name may be taken over
Trial `2dc28d7df` · **Net:** 15 · **Sites:** `Scope.cs`:108,110-130

- **Form:** `Scope.Define` names its two reasons, `reassigns` and `shadowsBuiltin`, before one throw and one store. It stored the symbol in three places.
- **Trap:** the throw comes before the store. Stored first, the refused symbol stays in the scope that a crashed build leaves (87 inputs).
- **Trap:** the reason "a builtin" looks dead, since a module has a scope of its own. It is not: the output of a source generator is resolved in the global scope (`def abs(...)`, r1020).
- **Facts (D9):** the exception and its text are the same.
- **Allocation (D8):** none. **Frames (D10):** 48 before and after, a leaf.
- **Unseen:** by input, a variable over a constant and a constant over a variable: the checker refuses first. `ScopeUpdateShadowingTests.Define_AVariableAndAConstantOfOneName_ThrowsAndLeavesTheFirst` is red for both.
- **Reach:** r1020.

### E12 — The visible names are the names of the visible symbols
Trial `1285b05db` · **Net:** 11 · **Sites:** `SymbolTable.cs`:770-781

- **Form:** `GetVisibleSymbolNames` takes the names from `GetVisibleSymbols`, whose walk over the scopes it repeated.
- **Trap:** innermost scope first, and the first symbol of each name: with `abcy` local and `abcx` in the module, "did you mean" for `abcz` depends on it. The key is the symbol's name, not the key of the scope.
- **Facts (D9):** the list is complete before the caller looks a name up, as the set was.
- **Allocation (D8):** new and accepted under D8: an iterator, a selection and a list, only where a name was not found (up to +8,208 bytes in one fixture on trial 1).
- **Frames (D10):** not on a recursive path.
- **Unseen:** names read lazily: the one caller that asks the table during the walk writes nothing.
- **Reach:** r207, r131, r180, r10.

### E13 — A numeric type, by the catalog
Trial `53c0b851f` · **Net:** 14 · **Sites:** `TypeUtils.cs`:19,22-38 · **Tests:** `Semantic/BuiltinTypeNameComparisonScanTests.cs`:67

- **Form:** `TypeUtils.IsNumeric` listed eleven CLR types. It asks `PrimitiveCatalog.GetByClrType` whether the kind is one of a number.
- **Trap:** not `PrimitiveCatalog.IsNumeric`, which falls back to the name: a builtin type named `int32` without a CLR type would be a number. The null test of the CLR type stays in front of the look-up, which throws for null.
- **Facts (D9):** pure.
- **Census:** `BuiltinTypeNameComparisonScanTests.cs`:67, a comment that named the line of the old list (f).
- **Allocation (D8):** none. **Frames (D10):** 16 to 80, a leaf.
- **Unseen:** by input, the trap itself; `TypeUtilsTests.IsNumeric_ABuiltinWithoutItsClrType_IsNotOne` is red for it.
- **Reach:** every arithmetic operator.

### E1 — One definition of the type parameters of a type
Trial `9ad8a8836` · **Net:** 58 · **Sites:** `NameResolver.Declarations.cs`:159-175,222-238,285-301,345-361,548-563 · **Tests:** `Conformance/NameResolutionDifferentialTests.Rosters.cs`:442-443,707-712

- **Form:** `NameResolver.DefineTypeParameters(typeParameters, declaringType)` for class, struct, interface, delegate and union.
- **Differs:** the declaring type.
- **Trap:** it stands between entering the scope and the first member. Before the scope, the `T` of two types meet in one table; behind the members, a method or case called `T` is taken first (r1017).
- **Trap:** `Define` throws on `class C[T, T]`, and the build ends in SPY0909. That is the base's answer and stays (r1097 says so).
- **Facts (D9):** the same symbols in the same order.
- **Census:** `NameResolutionDifferentialTests.Rosters.cs`: `BinderSiteCensus` 65 to 61 (a); the five rows become the one of the helper, in the same class (d); the count in the heading and a clause of the history (f).
- **Scan:** a call of the helper is no binder site of its own, so the roster sees neither a new call nor a lost one. The owner accepted this on 2026-12-30.
- **Allocation (D8):** none.
- **Frames (D10):** on the recursion over nested types, all smaller: class 176 to 160, struct and interface 176 to 144.
- **Unseen:** variance, constraints, declaring type and the name's column of these symbols: they live in the resolver's own table and are dropped after the merge (read, with 17 programs that showed nothing). A call lost for delegates shows in five inputs, all of the leg `crowded`.
- **Reach:** r1017, r1097.

### E2 — One maker of the symbol of a declared parameter
Trial `92165fa75` · **Net:** 65 · **Sites:** `ModuleLoader.cs`:274-288,999-1010,1091-1099,1101-1108; `NameResolver.Declarations.cs`:364-377,383; `NameResolver.Members.cs`:14-28,35,123-137,145; `Symbol.cs` (new lines only); `TypeChecker.Definitions.cs`:185,1616,1622-1635

- **Form:** `ParameterSymbol.CreateFrom(parameter, type, isLateBound)` for seven places: three of the name resolver, three of the module loader, one of the type checker, whose `DeclaredParameter` goes. `DeclaredParameters` makes the three lists of the name resolver. The loader's function arm takes the names of the type parameters from `CollectTypeParameterNames`, as its other arms do.
- **Differs:** the type, and `IsLateBound`, which only the name resolver sets. The symbols and the cache hold it, so setting it everywhere shows (9 inputs); it stays an argument.
- **Trap:** a leading `self` is typed as the owner for methods only, and only at index 0: neither in `def f(self: int)` of a module nor in `@static def f(a: int, self: int)`.
- **Facts (D9):** none; the types are converted in the same order.
- **Census:** none edited.
- **Scan:** `SymbolFactMirrorConformanceTests` as at D16, for a fact of a parameter; accepted on 2026-12-30 with the same new test, which is red for the escape of a parameter.
- **Allocation (D8):** none. **Frames (D10):** no method on a recursion grows.
- **Reach:** r1009, r1010, r1016.

## Group I — Analyses that kept more than they used

Net 107.

### I1 — ExecutionOrderAnalyzer keeps names, not positions
Trial `329cdcc91` · **Net:** 60 · **Sites:** `ExecutionOrderAnalyzer.cs`:22-27,31-40,42,45-61,65,67,69-71,73,75-77,79-80,83-84,86,88-104,106,108-120

- **Form:** three local sets replace two dictionaries of first positions, two sets, their clearing and a copy of the result. The analyzer needs only to know whether a name was declared before.
- **Trap:** the consts are collected before the walk, and only the walk looks through a decorated statement.
- **Facts (D9):** the same names. What it answers for a name declared twice is open issue #2125 and stays.
- **Dead (D7):** the branch "assigned before declared" added a name that the assignment itself had added. The answer depends on the list of statements alone and no symbol enters, so it is the same for a cold build, a module outside the project, a circular base, the language server and the tests. A module restored from the cache does not run it, and an assembly has no statements.
- **Allocation (D8):** less: three sets per module (-643,432 bytes on trial 1).
- **Frames (D10):** not recursive.
- **Reach:** r983, r984, r974, r973.

### I2 — functools.partial is recognised by one pattern
Trial `5afaea25e` · **Net:** 28 · **Sites:** `FunctoolsPartialHelper.cs`:36,38-42,51-72,97,102-107,113

- **Form:** `IsFunctoolsPartialCall` is one pattern and one look-up in place of five early returns; `GetRange` copies the parameters that are left.
- **Trap:** the module is looked up after the member's name was tested, and by its canonical name (`import functools as f`). Parentheses, `(f.partial)`, are still looked through. Too many arguments still give null.
- **Facts (D9):** none.
- **Dead (D7):** the test for a null symbol table and the one for a negative count. Each method has one caller: it hands over a field that is never null, and a length minus one after it has refused an empty list. Both are about arguments of the call and not about symbols, so no route differs: cold, cache, outside the project, circular base, assembly, language server. No test names the methods.
- **Allocation (D8):** the same one list. **Frames (D10):** not recursive.
- **Reach:** r986, r987.

### I3 — The template splitter reads a spec once
Trial `8d153ac19` · **Net:** 19 · **Sites:** `FormatTemplateGrammar.cs`:71-72,74-83,100-109,113

- **Form:** a field without a colon has an empty spec from the start, where it had null and became empty a few lines later. One test is left: whether the spec holds a brace.
- **Trap:** the index of the outer field is resolved before the nested spec is split; `"{:>{}}|{}".format(1, 3, 9)` numbers its fields by that order. A nested spec is still null, which means "known at run time only".
- **Facts (D9):** none.
- **Allocation (D8):** the same substrings. **Frames (D10):** `SplitInto` calls itself once at most.
- **Reach:** r981.

## Group Z — Values that every reader threw away

Net 20.

### Z1.3 — No line and column on a synthesized row
Trial `72b73d4c0` · **Net:** 2 · **Sites:** `NameResolver.cs`:524,526; `SynthesisAnalyzer.cs`:125,128,144,149-150,174,183,185,188,211,218,220-221,232

- **Form:** the rows of `ClassifyDundersFromAst` lose `Line` and `Column`, which their one reader in the product, `AddSynthesizedInterfaces`, discarded. Three look-ups whose value is no longer used become `ContainsKey`.
- **Trap:** the order of the rows is the order of the emitted base list. `Namespace` stays: `SynthesisAnalyzerTests` read it.
- **Facts (D9):** the same rows in the same order.
- **Dead (D7):** the rows live inside the name resolution of a parsed module. Cold build, module outside the project, circular base and language server pass there and discard both parts. A module restored from the cache and an assembly build no rows. The tests read the other four parts by name.
- **Allocation (D8):** a smaller tuple per row. **Frames (D10):** not recursive.
- **Reach:** r988.

### Z1.6 — hash() is int, said where it is asked
Trial `b276633a8` · **Net:** 9 · **Sites:** `Registry/BuiltinReturnTypeInference.cs`:25; `TypeInferenceService.cs`:1990-1998

- **Form:** `InferHashType` answered `int` whatever type it was given. The arm for `hash()` answers it, and the method goes.
- **Trap:** `InferLenType` beside it looks alike and stays: a test calls it.
- **Facts (D9):** pure.
- **Dead (D7):** the fallback for null behind the call, on every route: the method had this one caller and one answer, which no symbol enters (read; the commit's message does not go through the routes).
- **Allocation (D8):** none. **Frames (D10):** not on a recursive path.
- **Reach:** r964 (`h: int8 = hash(7)`).

### Z2 — ImportResolver has one constructor
Trial `3f6769f2c` · **Net:** 9 · **Sites:** `ImportResolver.cs`:226,228-229,231-237,240

- **Form:** one constructor of the logger, the module registry, the semantic binding and the dependency recorder. It makes the module loader and the module resolver itself. The second constructor took a loader, the first one a resolver.
- **Trap:** the parameter that goes stood in the middle of the list; no caller passes a third argument by position. The logger goes to both helpers as it came in, null included. The fields keep their order, since the recorder walks them.
- **Facts (D9):** none.
- **Dead (D7):** nobody passes a loader or a resolver. The project compiler is the one place that makes the import resolver for a build: cold, from the cache, outside the project, with a circular base, against an assembly, and for the language server. The package resolver passes the logger alone, the tests neither, and nothing reaches the constructor by reflection.
- **Allocation (D8):** none. **Frames (D10):** not recursive.
- **Reach:** every import; without the registry, the binding or the recorder more than 2,200 of the 2,277 inputs of the small legs differ (trial).

## Group R and K — Public members without a reader, comments, and one roster row

Net 123. (R1 82, K 41, K91 none.)

### R1 — An abort and six queries that nobody asks
Trial `1c49629cb` · **Net:** 82 · **Sites:** `SemanticBinding.cs`:237-242,281-286,302-307,317-319; `SemanticInfo.cs`:2065-2073,2108-2112; `TypeChecker.Utilities.cs`:2783-2786; `TypeChecker.cs`:335; `Diagnostics/SemanticAnalysisException.cs`:1-10; `FileCompilationPipeline.cs`:24,101-102,175-176,178-190,193,346,349,354-356; `Project/ProjectCompiler.Phases.cs`:962-980

- **Form:** gone is the abort: `TypeChecker.ContinueAfterError` with the throw behind it, `SemanticAnalysisException` (the one product file that this slice deletes), its only catch, `TypeCheckResult.Aborted`, and the arm of the project compiler that read it. Gone are six queries: `SemanticInfo.IdentifierSymbolCount` and `.GetBracketAttributeResolvedNamespace`; `SemanticBinding.GetForwardingConstructors`, `.GetSelfInterfaceBridges`, `.GetSynthesizedInterfaces` and `.OverridesClrBaseMember`.
- **Trap:** the report that too many errors were found, and the return behind it, stay. `ContinueAfterErrors`, in the plural, is another setting. `CodeGenInfo` has a fact `OverridesClrBaseMember` of its own, which stays.
- **Facts (D9):** every store that the queries read stays, with its writers and its other readers.
- **Ruling:** they are public, so the owner decided: they go (2026-12-29, pull request 3004).
- **Dead (D7):** nothing sets the flag, which is true, and no name of these stands in the sources, the tests, the build tools or the documentation of the language, except in earlier plans. The route does not matter: every host reaches the checker through `FileCompilationPipeline`, for a cold build, a module from the cache or outside the project, a circular base and an assembly alike. Nothing looks a member of these classes up by a name that it builds.
- **Census:** none.
- **Gate:** the one commit whose record is not equal, and only in the public surface: seven rows lost, none gained (the property counts twice). `differing=0`, `problems=7` over 45,783 inputs (run 52851649099). K and the tip are compared with R1.
- **Allocation (D8):** none. **Frames (D10):** one try fewer above `CheckModule`.

### K — Comments that are false, misplaced or stale
Trial `34b0aa50b` · **Net:** 41 · **Sites:** `AstPositionIndex.cs`:9,48; `BuiltinNameShadowing.cs`:192-199; `ClrMemberCache.cs`:140; `ClrSignatureKey.cs`:25; `CodeGenInfo.cs`:44-47; `CodeGenInfoComputer.cs`:10-14,41-43,177-179,390-391,1521,2062-2066; `CoercionPossibility.cs`:163; `DualWriteAssertions.cs`:6,95; `ExceptHandlerReachability.cs`:246; `FeatureGateChecker.cs`:19; `GenericReferenceResolver.cs`:491,632; `GenericTypeInferenceService.cs`:167; `ImplicitConversions.cs`:17; `ImportResolver.Requirements.cs`:19; `ImportResolver.cs`:14; `IntegerConstantEvaluator.cs`:17-19,107-114; `IntegerPowerRules.cs`:20-22,41; `IterableElementDecider.cs`:24; `ModuleInfo.cs`:82-83; `ModuleLoader.cs`:233-236,461-465,751,1087-1088,1167-1168,1504; `NameResolver.cs`:692; `NotIterableDiagnostic.cs`:9; `Registry/BuiltinRegistry.cs`:28,284-286,376,744-745,765-767,1160; `SemanticBinding.cs`:680-682; `SemanticInfo.cs`:331-333,578-583,1677-1679,2495-2500,3094-3095; `SemanticType.cs`:49-51,56,117,662,1342-1343,1422; `Symbol.cs`:272,287-293,415; `SymbolTable.cs`:819; `SynthesisAnalyzer.cs`:158-159; `TypeAnnotationHelper.cs`:7; `TypeBodyMembership.cs`:47; `TypeChecker.Definitions.cs`:415-420; `TypeChecker.Expressions.Access.Calls.cs`:833-835,2645; `TypeChecker.Expressions.Operators.cs`:590-609; `TypeInferenceService.cs`:612; `TypeResolver.cs`:81,633,721-726 · **Tests:** `Semantic/IterableProducerAnnotationMatrixTests.cs`:41-42

- **Form:** 68 items of the slice's order for comments, in 36 files of the product and one test file. By script, the lines that are not comments are the same and in the same order in each of the 37.
- **What goes:** names that no longer exist, line numbers that moved, statements that the code contradicts, history, and references that the documentation build cannot resolve.
- **What moves:** eight blocks stood over the wrong member. Seven go to the one they describe, word for word but for K81, which gains the two shifts; for the eighth a summary tag moves.
- **Trap:** `Symbol.cs` and `TypeChecker.Expressions.Access.Calls.cs` keep their number of lines, because `ExplicitInterfaceKeyCensusTests` pins lines in both.
- **Stale by this slice only:** K55 and K90, since C6.
- **In checker files:** K65, K68, K70, K81. Three were left by the slice before; K68 stands over a method that this slice changes.
- **Not built, already done:** K17 by I1, K19 by F4, K50 by E7, K99 by C8; K98 is true since G13.
- **Left out:** K35, K62 to K64, K66, K67, K69, K71 to K80, K82 to K89, K100, K101 (by the report of the build).
- **Facts, census, allocation, frames:** none.
- **Gate:** compared with R1, equal over 45,783 inputs (run 52851658020).

### K91 — The roster row of a method that is gone
Trial `be62c5a9e` · **Net:** 0 · **Sites:** none in the product · **Tests:** `Semantic/StoreSeamConformanceTests.cs`:76-79

- **Form:** `StoreSeamConformanceTests` loses the row `TrySameArgumentOverloadRefusal` of `IsArgumentAssignableAllowedMethods`, and its comment. No product line changes; the tests lose four.
- **Census:** the row (c). In the letter (c) goes with its member, and this member was gone before the slice: the weakest reading of the letter here. The allowlist only shrinks.
- **Trap:** `TryReportSameArgumentRefusal`, which took the method's place, does not call `IsArgumentAssignable`, so it needs no row.
- **Mutant:** a private method of the old name that calls `IsArgumentAssignable`. With the row `IsArgumentAssignable_CallersAreInMethodAllowlist` is green (5 of 5 in the class); without it red, naming the method (4 of 5); without the mutant green again.

## Group F — type resolution: annotations, aliases, generic references, supertypes

18 commits, net 450. In the order of the chain; G14 stands before F14a there, and D17 between F2 and F3. What binds: F7 before F8 (both rewrite the walker); F2 before D17 before F12; F1 before F10; F3 before F16 (the same pinned line); F4 before F12; F12 before F5, F6 and F13b, which call its reports; F13b before F18; F13a before G8 and F10 before F13a (the running total of the census). All 18 are inside the record of C10 (5224fa535, run 52851649099: 45,783 inputs, 0 differing, 0 missing, 0 problems); F3 and F16 have a complete record of their own there with the same result. Each commit was also recorded by itself on trial 1 (run 52592775041, 45,672 inputs, 0/0/0); its product lines are the same there, but for F8, whose present form has its own complete record on trial 3 (run 52808714520, 45,760 inputs, 0/0/0). Trial 1 to trial 3 are the earlier builds of the chain, on 6cfe47c62. Frames are of an optimised Release build and stand in the commit's message, in bytes; they, the allocations and the mutants named here were measured on trial 1 unless a run or another trial is named.

### F14a — A builtin type's name is asked of the catalog
Trial `d57bf74e4` · **Net:** 26 · **Sites:** `TypeResolver.cs`:812-843

- **Form:** `TryResolveBuiltinType` had eleven arms and then asked `PrimitiveCatalog`, which holds the same names. Ten arms go; what is left is the arm for `object` and `PrimitiveCatalog.GetByName` through `ClrTypeToSemanticType`.
- **Differs:** nothing. `SemanticType.Float` is the object `Double`, so `float`, `double` and `float64` answer what they did, and `float32` stays its own type.
- **Trap:** `object` is in the catalog, but `ClrTypeToSemanticType` has no arm for it. Do not add one there: its other callers read that null. Without the arm here `object` is no builtin (mutant F14a.1, seen).
- **Allocation (D8):** none. A dictionary look-up and a chain of type tests in place of a string switch, once per annotation name.
- **Frames (D10):** `ResolveTypeAnnotationCore`, recursive, 480 as before.
- **Unseen:** a type whose catalog name differs from its Sharpy name; both tables are keyed by the same name, and a control that throws there was not reached by the record (trial 1).
- **Reach:** r1061, every spelling of a builtin type.

### F9 — A nested Self is a Self below the top
Trial `5ecea5e8a` · **Net:** 8 · **Sites:** `SelfTypeAnalysis.cs`:19-28

- **Form:** `ContainsNestedSelf(type)` is `type is not SelfType && ContainsSelfAnywhere(type)`. Its six arms for composite types had the text of the other method's.
- **Differs:** nothing; null gives false in both.
- **Trap:** the guard asks the top only. `def merge(self, other: Self) -> Self` in an interface has no nested `Self`; without the guard it gets one (mutant F9.1, seen).
- **Frames (D10):** 48 to 16, not recursive itself.
- **Unseen:** the tuple arm: SPY0497 refuses such a member first. The arms are shared now, so a loss there shows in `ContainsSelfAnywhere` too.
- **Reach:** r1041; r1040 the error type of a Result (`-> int !Self`); r1104 a function type, seen in the stored `_selfInterfaceBridges` only.

### F15 — The SPY0607 gate needs no comparer
Trial `0d9fb1339` · **Net:** 25 · **Sites:** `InterfaceInstantiationGate.cs`:1,109-123,174-184

- **Form:** `reached.GroupBy(e => DefinitionIdentity(e.Definition))` in place of a dictionary filled by hand; `DefinitionIdentityComparer` goes.
- **Differs:** nothing. The comparer took a runtime `Type` by equality and all else by reference; `TypeSymbol` compares by reference and `Type` by its own equality, so the default comparer makes the same groups.
- **Trap:** the order of first sight, of the groups and inside a group: SPY0607 names the first two routes (mutant F15.3, seen). The key of a .NET interface must stay the CLR type: `from system import IEquatable as Eq` and `class C(Eq[int])` with `__eq__(self, other: C)` reach one interface through two symbols. Without the `as` nothing shows it.
- **Dead (D7):** the comparer. Both equalities agree on every key whatever made it: a cold build, a symbol restored from the cache, a module outside the project, a circular base and the language server give a `TypeSymbol`; a referenced assembly gives a `Type`, and one loaded twice differs in both. Private, and no test names it.
- **Allocation (D8):** a grouping per definition and the list that is read, for a type with two interfaces or more: 128 bytes per such class (run 52636313411, trial 1). With F8 the sum is below the base again.
- **Frames (D10):** `Check` 224 to 144, not recursive.
- **Reach:** r1033, r1042.

### F7 — One reader of the arguments of a supertype
Trial `ba5b6a35b` · **Net:** 49 · **Sites:** `GenericInstantiationWalker.cs`:82,204,238,291-302,378,397,405-428,469-472,474-475,477-478,480,483-484; `SynthesizedInterfaceReader.cs`:30,50-71

- **Form:** `GenericInstantiationWalker.ResolveArguments(resolved, annotations, declaringSymbol, typeResolver)` in place of `ResolveReferenceArguments`, `ResolveBaseReferenceArguments` and the copy in `SynthesizedInterfaceReader`, which calls it with `?.ToArray()`. The forwarder `ConvertInterfaceArgument` goes; its reason (#1746, #1717) stands in the summary of the new method.
- **Differs:** a base reference without arguments gave null and gives an empty list. `InstantiateBaseType`, the one caller, asks for null and for an empty list in one test. An interface gave the empty list already.
- **Trap:** both arrays may be `default`: ask `IsDefaultOrEmpty`, not `Length`. The scope is the type that declares the reference, not the definition it names. One argument that cannot be converted makes the whole answer null; skipping it would shift the others (mutant F7.2, seen).
- **Allocation (D8):** in the reader, one list (or one box, for resolved arguments) more per synthesized interface with arguments: 64 bytes per type that has one (run 52636313411, trial 1). In the walker none.
- **Frames (D10):** 80, as each copy had.
- **Unseen:** resolved arguments in the reader. A synthesized reference is made from annotations only (a control that throws was not reached, trial 1), so the box is by reading.
- **Reach:** r1023 a `dict` passed to `IEnumerable[T]`; r1033, r1041, r1042; resolved arguments of a base only the unit test `EnumerateImplementedInterfacesTests.TwoLevelComposition_ForwardsThroughAGenericMiddle`.

### F8 — One walk over the supertypes
Trial `17cf03eb5` · **Net:** 29 · **Sites:** `GenericInstantiationWalker.cs`:62-81,83-116,223,229-230,242-244,249-253,257,260-261,272,380-385 (+2 of the chain)

- **Form:** the private iterator `Walk(start, typeArguments, interfacesOnly, binding, typeResolver)` holds the breadth-first walk. `EnumerateImplementedInterfaces` calls it with true, `EnumerateSupertypes` with false. `ApplyAll` substitutes a list of arguments, which was written three times.
- **Differs:** with `interfacesOnly` a base is walked and not yielded, and an entry carries its route and whether .NET declares it. Without it bases are yielded and no route is computed, nor its string.
- **Trap:** the interfaces of a type come before its base. The key of what was visited holds the arguments: `class G(IA[int], IB)` with `interface IB(IA[str])` has two instantiations of `IA`, and SPY0607 needs both. The route of an entry is its own, not the one of the type before it.
- **Trap:** `EnumerateSupertypes` is a plain method that returns the walk, and is `NoInlining`. As an iterator around the iterator it cost 104 bytes per call (trial 1); inlined it would widen `IsGenericAssignableWithVariance` and `UnifyThroughSupertypes`, which recurse.
- **Order:** the definition is looked up at the call and not at the first step. All three callers are the head of a `foreach`, so nothing stands between. A null type now throws at the call; no caller passes one (read).
- **Allocation (D8):** fewer. A generic value used as one of its supertypes takes 48 to 240 bytes less, `set()` of a list about 3,000; of 127 constructs none takes more (trial 2 and trial 3, run 52809398683).
- **Frames (D10):** `Walk` 64, `EnumerateSupertypes` 48 to 64, `ApplyAll` 48, on no recursion of the walk; `InterfaceInstantiationGate.Check` and `RecordSelfInterfaceBridges`, not recursive, 16 more each.
- **Unseen:** whether .NET declares the entry: only `EnumerateImplementedInterfacesTests.FromClrDeclaration_IsTheDeclaringTypes`.
- **Reach:** r1033, r1039, r1042. A walk that loses the first supertype is the red control of the last gate: 367 inputs differ (run 52851649099).

### F2 — An absent member is reported in one place
Trial `dad67d1e8` · **Net:** 24 · **Sites:** `GenericReferenceResolver.cs`:470-480,732-737,740-743,1064-1074

- **Form:** three reports of SPY0203 in `GenericReferenceResolver` call `ReportAbsentMember(memberAccess, owner, suggestion, remedy)`, which the member access has already.
- **Differs:** the owner is `GetDisplayName()` for the generic instance member and the extension method, and the declared `Name` for a nested type. The extension method gives no suggestion; its hint (`'then_by' is a .NET extension method on …`) is the remedy, empty when nothing extends.
- **Trap:** pass calls and strings into the interpolated text, not a type: `DiagnosticInterpolationScanTests` reads the holes. The `return true` and `return null` of the callers stay. A suggestion for the generic instance member needs a .NET receiver (`List[int]` of `System.Collections.Generic`, `convert_al[str]`); a Sharpy `list[int]` gives none.
- **Trap:** the suggestion stands before the remedy in the text. No caller here has both; `def f(o: object): o.get_typ()` elsewhere has.
- **Unseen:** the data of the quick fix is in no output of `sharpyc`; the recorder shows it (mutant F2.b, seen).
- **Reach:** r1031, r1034 (language server too).

### F3 — TryGetExport answers a folded .NET export
Trial `3915903d8` · **Net:** 26 · **Sites:** `GenericReferenceResolver.cs`:319-327; `TypeChecker.Expressions.Access.Calls.cs`:2374-2383; `TypeChecker.Expressions.Access.cs`:396-404,410,445-446 · **Tests:** `Semantic/ExplicitInterfaceKeyCensusTests.cs`:76

- **Form:** three places looked an export up by the written name and, for a .NET module, by the name in Pascal case. `ModuleSymbolExtensions.TryGetExport` is that rule already.
- **Differs:** `CheckMemberAccessCore` also refuses a bare spelling of an escape-declared export (#1328). That test stays with it, behind the call.
- **Trap:** the folded name is for .NET modules only: `m.widget` for `class Widget` of a `.spy` module stays SPY0203 (mutant F3.2, seen). `TryGetExportedType` reads another table and is no replacement. `memberName` keeps the written name now; the only text that reads it later is the exception for an unknown kind of symbol, which needs a new subtype of `Symbol`.
- **Facts (D9):** `SetModuleMemberResolution` gets the same export; the comment above it says where the name comes from.
- **Census:** `ExplicitInterfaceKeyCensusTests`, the pin `TypeChecker.Expressions.Access.Calls.cs` 2580 to 2571, the same construct, (b). It is the line at this commit; build the chain in order.
- **Frames (D10):** `TryResolveGenericReference`, recursive, 640 to 624; `CheckMemberAccessCore` as before.
- **Unseen:** the folded name asked before the exact one: no .NET module in the record has both (read).
- **Reach:** r1024, r1032 (`g.hash_set[int]()`), r1037 (`system.console`). A .NET export that is not folded: 3 inputs differ (run 52851665285).

### F1 — One binder of a generic function reference
Trial `a44e2ef6f` · **Net:** 37 · **Sites:** `GenericReferenceResolver.cs`:154-156,192,216,271-296,335-357,360-361,412-433,436-441; `TypeChecker.Expressions.Access.cs`:2610-2611

- **Form:** `BindGenericFunctionReference(indexAccess, calleeName, function, kind, receiverType, typeArgs, out resultType)`: the count of the arguments, the constraints, then the `GenericReference` and the function type. False when a check reported; the type is then Unknown and nothing is stored.
- **Differs:** the kind (`Builtin` or `UserFunction`; `ModuleFunction`; `BclInstanceMethod` or `InstanceMethod`), the receiver (none, the module, the owner's type), and the caller's own store after a true answer: `SetIdentifierSymbol` for a bare name, `SetModuleMemberResolution` for a module.
- **Trap:** neither store for a refused list: `other[int, int](1)`, for a function of one type parameter, leaves the name without a symbol. The callee's name in the text is the written one. `typeArgs` is filled in place by the arity check, so the fact holds the completed list.
- **Facts (D9):** the same. The caller's store comes after the `GenericReference` now; they are different tables. The kind of a bare callee is asked for a refused list too: two look-ups without an effect.
- **Dead (D7):** five `SetExpressionType(indexAccess, …)`. `CheckExpression` stores that type last, and the only way here is `CheckExpression`, `CheckIndexAccess`, `CheckIndexAccessCore`; nothing between reads it. The proof is inside one check of a tree, so a cold build, a restored symbol, a module outside the project, a circular base, an assembly, the language server and the tests are alike. By reading; no control was run, but the recorder holds `_expressionTypes`.
- **Frames (D10):** `TryResolveGenericReference`, recursive, 624 to 400; the binder has 96 and is no part of the recursion.
- **Unseen:** the function's name for the written one: the bound symbol carries the spelling, also under an alias (12 calls tried on trial 1, and reading).
- **Reach:** r1031 refused lists and constraints; r1032 what binds, with two overloads `conv[T](self, x: T)` and `conv[T](self, x: T, y: int)` for the receiver.

### F4 — One completion of short type arguments
Trial `74fd07b20` · **Net:** 51 · **Sites:** `GenericReferenceResolver.cs`:1125,1151-1152,1155-1161,1163,1206-1231,1236,1238,1247-1248,1251-1257,1259; `TypeResolver.cs`:1055,1057-1089

- **Form:** `TypeResolver.TryCompleteTypeArguments(typeParameters, typeArgs)` fills the list from the declared defaults (PEP 696), stops at the first parameter without one, and says whether the list is whole. It replaces `FillTrailingTypeArgumentDefaults` and the loop in `ResolveGenericType`.
- **Differs:** the three texts stay with the callers: "Type" with the written name (annotation), "Type" with the declared name (type reference), "Generic function … type argument(s)".
- **Trap:** the count in the text is taken after the filling. It shows where a parameter with a default stands before one without, which is itself refused: `def bad[A, B = int, C]` called as `bad[str]("a")` says it got 2, not 1. Do not read `typeArgs.Count` before the call. The list grows as it is filled, so `class Dup[K, V = K]` written `Dup[str]` is `Dup[str, str]`.
- **Trap:** `typeSymbol.IsGeneric` stays in front at the annotation: `x: Plain[int]` with a plain `class Plain` is not refused there.
- **Frames (D10):** on the recursion through a default, `ResolveGenericType` 352 to 272, with the helper's 48.
- **After:** `NameResolver.FillTypeParameterDefaults` and the loop of `GenericTypeInferenceService` are not this rule and stay.
- **Reach:** r1029, r1031, r1043; r1105 the count after the filling, for a function (a hole until the last recorder).

### F10 — One look-up of a bare generic callee
Trial `77f66f021` · **Net:** 11 · **Sites:** `GenericReferenceResolver.cs`:213,227-228,1273-1283 · **Tests:** `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs`:245 (+3 of the chain)

- **Form:** the bare callee is looked up once, above the tuple arm. `IsBuiltinGenericFunction` is `BuiltinOverloads?.Contains(symbol) == true`; a function symbol compares by reference, as the loop did.
- **Trap:** the look-up stands behind the arm for `array`. The tuple arm asks for a `TypeSymbol`, the arms below for any symbol, so the local is a `Symbol?` (mutant F10.1, seen).
- **Census:** `N6LookupCensus`, `GenericReferenceResolver.cs` 4 to 3 and the total 287 to 286, (a); its history, (f). The total is a running one: G6, G8 and F13a write the same lines.
- **Scan:** one look-up serves the tuple arm and the general one, so the census does not see that the tuple arm is lost; accepted by the owner on 2026-12-31 ("Scans: old place, new place"). `ParameterizedTupleConversionTests` is red then.
- **Frames (D10):** `TryResolveGenericReference`, recursive, 400 to 384.
- **After:** `LookupNestedTypeSymbol` looks alike and stays; the pair would cost a wider recursive frame than it saves.
- **Reach:** r1031, r1032.

### F11 — One builder of a staged extension method
Trial `918a7929d` · **Net:** 29 · **Sites:** `GenericReferenceResolver.cs`:564-567,587,606,793,820,833,845,850,857-885,977-980,982 · **Tests:** `Discovery/ClrNullabilityConsumerTotalityTests.cs`:77

- **Form:** `BuildStagedExtensionSymbol(memberName, partial, permissive: true)` is the former `BuildPermissiveStagedExtensionSymbol`. `RecordBclExtensionMethodFact` lowers the type arguments itself; both callers had the loop.
- **Differs:** the permissive form stands for several candidates: parameters and return type Unknown, no `ClrMethod`. It does not ask the type bridge: a candidate such as `Take(Range)` may have no faithful type.
- **Trap:** `ClrNullabilityConsumerTotalityTests` pins whole lines. The mapping of a parameter and the line `loweredTypeArgs.Add(…)` keep their text; put the conditional in front of `ClrDeclaredNullability.Apply`, not inside it. The lowering is the first thing `RecordBclExtensionMethodFact` does.
- **Facts (D9):** the same. A reference that is refused because nobody calls it (`g = lst.select[str]`) no longer lowers its arguments; that filled a cache of the bridge only.
- **Census:** `ClrNullabilityConsumerTotalityTests.cs`, the reason that counted two sites, (f).
- **Scan:** none goes silent. A new call of a helper is no site there and no defect of the kind; a raw mapping is red as before ("Scans: old place, new place").
- **Frames (D10):** `CompleteStagedExtensionCall`, recursive, 208 to 176; `RecordBclExtensionMethodFact`, a leaf, 304 to 352.
- **Unseen:** the return type and the `ClrMethod` of the staged symbol, which nothing reads (read). The nullability of a staged parameter only by the scan.
- **Reach:** r1030 (`lst.select[str](f)`), the fixture `generics/bcl_extension_permissive_1206`.

### F12 — A report at an annotation takes the node
Trial `5fc66de4b` · **Net:** 20 · **Sites:** `GenericReferenceResolver.cs`:577-580,999-1002,1164-1167,1199-1202,1260-1263; `TypeResolver.cs`:313-314,320-321,400-401,408-409,537-538,562-563,923-924,960-961,1039,1045-1047,1348-1349 (+6 of the chain)

- **Form:** `TypeResolver` gets `AddError(message, TypeAnnotation at, code)` and `ReportTypeNotFound(noun, annotation)` for "Type '…' not found" and "Generic type '…' not found", both SPY0202 with the near miss. Eleven reports there and five in `GenericReferenceResolver`, which has the overload from the checker, stop spelling line, column and span.
- **Trap:** the report at an alias's declaration ("has no type definition") has no span and keeps the long form. `code:` stays by name; the scans of the codes read it.
- **Trap:** in `ResolveTypeAnnotationCore` write `result = ReportTypeNotFound(…)`, not `return`: the tail that applies the modifiers must run, and `TypeResolverModifierTailScanTests` counts the returns. In `ResolveGenericType` it is a `return`, as before.
- **Scan:** `DiagnosticCodeEmissionSiteTests` stays green when all reports of SPY0202 are lost together, because `ReportTypeNotFound` names the code; accepted by the owner on 2026-12-31 ("Scans: old place, new place"). 26 tests are red then, `TypeResolverTests.ReportsErrorForUnknownType` among them.
- **Frames (D10):** on the recursion over annotations `ResolveTypeAnnotationCore` 480 to 256 and `ResolveGenericType` 272 to 192; `ReportTypeNotFound` has 48. F5, F6 and F13b spend part of this.
- **Unseen:** `function` without arguments: SPY0202 refuses the name before (tried on trial 1). Read only.
- **Reach:** r1024, r1036, r1043.

### F5 — ScopedValue in the resolver
Trial `f9545df54` · **Net:** 47 · **Sites:** `TypeResolver.cs`:119-125,138-143,162,185,204-229,264,658,1165-1168,1174-1178,1196,1215-1216,1228,1267-1268,1270,1285-1288

- **Form:** four places that saved, set and restored a field by hand, and the token `UseNames`/`NameUseScope`, use `ScopedValue.Push`, as the checker does.
- **Trap:** in `ResolveInTypeParameterScope` the cache is switched back before the scope is left: the `using` stands inside the `try` whose `finally` calls `ExitScope`. `_suppressDiagnostics` takes `!reportDiagnostics`. In `ResolveTypeParameterDefault` the push stands around the call, not in the lambda it hands over.
- **Trap:** `ResolveEvaluatedType` is `NoInlining`. Inlined, its scope makes `CheckTry` 512 and `CheckTryExpression` 160 bytes, above the base's 480 and 144, and both recurse (measured by a skeptic on a tree of its own).
- **Trap:** the set of judged aliases must be pushed with the two contexts: without it an alias ring overflows the compiler's stack (mutant F5.b).
- **Frames (D10):** larger and recursive: `ExpandAliasAtUse` 128 to 144, `ResolveTypeParameterDefault` 80 to 96. Each such cycle goes through `ResolveTypeAnnotationCore`, which F12 made 224 smaller: one alias in another took 768 bytes at the base and 560 here, one default in another 1,136 and 816. `CheckTry` 480 to 384, `CheckTryExpression` 144 to 80, `CheckTypeCoercion` 224 to 192, `TryResolveExpressionAsType` 112 to 96.
- **Unseen:** the push in `ResolveAliasTarget`: its callers are in the checker, outside every other push (a control was not reached, trial 1). It stays.
- **Reach:** r1026, r1028 (a default that names no type), r1038; r1106 for `ResolveDottedTypeName` (`o as? Part.Inner` where the class body hides `Part`), r1108 for `ResolveEvaluatedType`.

### F6 — An alias's body is resolved in one place
Trial `dc8ca72fd` · **Net:** 28 · **Sites:** `TypeResolver.cs`:128,133-135,200-202,588,606,1105,1107,1109-1132,1239,1269,1271-1284,1299-1305 (+1 of the chain) · **Tests:** `Semantic/TypeAnnotationModifierMatrixTests.cs`:303

- **Form:** `ResolveAliasBody(alias)` answers the annotation in a return slot, else the function type, else null. The judge of an alias, `ExpandTypeAlias` and `ExpandGenericTypeAlias` call it. `ExpandAlias` wraps the `?` of the use, once for both.
- **Differs:** what null means stays with the caller: a report at the declaration in `ExpandTypeAlias`, Unknown in silence in the other two.
- **Trap:** the return slot: `type Unit = None` is legal, and refused where a value uses it. The wrapping asks `result != SemanticType.Unknown`: an alias of a missing type written `Id?` must not become an Optional. `ExpandGenericTypeAlias` keeps its own scope of parameters and does not go through `ResolveInTypeParameterScope`, which also carries constraints.
- **Trap:** keep the report for no body. The parser always gives one body, but a module's alias restored from the cache has neither (`SymbolSerializer`, read).
- **Census:** `TypeAnnotationModifierMatrixTests.cs`, a comment that named the method that wraps, (f).
- **Frames (D10):** `ExpandAlias` 8 to 48 and `ResolveAliasBody`, new, 32, on the recursion over aliases; `ExpandGenericTypeAlias` 128 to 112. One alias in another takes 608 bytes, 768 before the group.
- **Unseen:** the report itself: the recorder does not reach it, only the suite does. The null of a generic alias: nothing reaches it.
- **Reach:** r1025; r1107 the missing type with a `?`.

### F13a — A dotted name's module is found once
Trial `9f49b4731` · **Net:** 7 · **Sites:** `TypeResolver.cs`:783-789,798-808 · **Tests:** `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs`:380 (+3 of the chain)

- **Form:** `QualifyingModuleOf(dottedName, out parts)` splits the name and looks its first part up. `LookupModuleQualifiedType` and `LookupModuleQualifiedAlias` are one line each: `ResolveQualifiedType` or `ResolveQualifiedAlias` from index 1.
- **Trap:** a name without a dot answers null before the look-up, with the shared empty array. The walk starts behind the module (mutants F13a.1 and .a, seen).
- **Census:** `N6LookupCensus`, `TypeResolver.cs` 11 to 10 and the total 286 to 285, (a); its history, (f).
- **Scan:** the census counts the look-up in the helper, not the helper's callers, so a new caller needs no row and a lost one is not red there (planted on trial 1: red at the base, green after). Accepted by the owner on 2026-12-30 (https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8227203448). A lost call is red in many fixtures for a type and in `multi_file/qualified_type_alias` for an alias.
- **After:** G8 takes the copy in `NameResolver`. The one in `TypeSyntaxMapper` stays; `EmitterCarrierOnlyConformanceTests` keeps it from the resolver.
- **Reach:** r1027, r1043.

### F13b — One text refuses a wrong arity
Trial `566e21110` · **Net:** 10 · **Sites:** `NameResolver.cs`:362-379,654; `TypeResolver.cs`:476,1007,1336-1340,1342,1345-1347,1350 (+1 of the chain)

- **Form:** the static `TypeResolver.TrySelectArity(group, arity, name, out member, out refusal)` picks the member of a .NET name group (`Action`, `Action[T]`, …) or gives the text of the refusal. Both methods `TryResolveClrArityGroup` go.
- **Differs:** who reports. `TypeResolver` and `NameResolver` each call their own `AddError`, so the report keeps its phase and its file.
- **Trap:** the arities in the text are sorted; a dictionary's order is not theirs (mutant F13b.1, seen). The text is built on a refusal only. In the last arm of `ResolveTypeAnnotationCore` a refusal also sets `refusedByArityGroup`; without it the member first found is taken all the same.
- **Frames (D10):** `ResolveTypeAnnotationCore`, recursive, 256 to 272, 208 below the base; `ResolveBaseReference`, not recursive, 176 to 224.
- **Reach:** r1043 (`IComparable[int, int]` in a base list and in an annotation).

### F16 — The escape decides a binding in one place
Trial `b598b0b0d` · **Net:** 11 · **Sites:** `NameResolver.cs`:639-645; `Registry/BuiltinRegistry.cs` (new lines only); `TypeChecker.Expressions.Access.Calls.cs`:852-859; `TypeChecker.Utilities.cs`:468-475; `TypeResolver.cs`:994-1000 · **Tests:** `Semantic/ExplicitInterfaceKeyCensusTests.cs` (+1 of the chain)

- **Form:** `BuiltinRegistry.BindingForSpelling(bound, name, escaped)` is the rule of #1325: null stays null; an escaped spelling that found the registry's own symbol gives null; a bare one that found an escaped declaration gives the registry's type of that name; else what was bound. Four sites: the base list, the generic annotation, the operand of `isinstance`, the type operand.
- **Trap:** the order of the two cases, and the escape that each asks: `` `list`[int] `` beside a `` class `list`[T] `` and beside none. `resolution` stays a local at both checker sites, because `resolution.Bound` is compared with the answer further down. In `TypeResolver` the answer is read `as TypeSymbol`.
- **Not merged:** the arm in `ResolveTypeAnnotationCore` that gives null, not the registry's type, for a bare name of an escaped declaration.
- **Census:** `ExplicitInterfaceKeyCensusTests`, the pin that F3 moved, 2571 to 2565, (b).
- **Frames (D10):** no method grows; the helper, 64, is not recursive.
- **Reach:** r1035, r1036. An escaped spelling that keeps the registry's symbol: 6 inputs differ (run 52851665285).

### F18 — Tests always true, and a forwarder
Trial `077484ad7` · **Net:** 12 · **Sites:** `TypeResolver.cs`:1,468-470,472-474,511,885-894,1031 (+1 of the chain)

- **Form:** the last arm of `ResolveTypeAnnotationCore` is reached without written arguments only, so the test for their count goes and `arity: 0` is written, twice. The property `BuiltinCamelCaseAliases` goes; its reader asks `BuiltinRegistry.CamelCaseAliases`. One `using` goes with it.
- **Trap:** `!bareGenericFillsFromContext` stays: `IComparable` as a type argument that its place completes must not be resolved to arity 0 here. No `return` more or less in this method (`TypeResolverModifierTailScanTests`).
- **Dead (D7):** the arm above takes every annotation with arguments, and the node does not change during the call. So it holds for a cold build, a restored symbol, a module outside the project, a circular base, an assembly, the language server and the tests alike. The property is private with one reader; no text names it.
- **Reach:** r1044; r1103 a bare generic of several arities that its place completes.

## Group G — name resolution: declarations, bases, members

13 commits, net 294. In the order of the chain; G14 stands before F14a there. What binds: X2 before G14 (`ResolveFunctionDeclaration` begins with X2's call); E1 before G14 before G10 (`BinderSiteCensus`); F13a before G6 before G8 (the total of `N6LookupCensus`); G1 before G2; G1, G2, G5 and G6 before G7, which shortens the reports they leave; G7 before G13 and G15. All 13 are inside the record of C10 (5224fa535, run 52851649099: 0 differing, 0 missing, 0 problems); each was also recorded by itself on trial 1, with the same product lines and 0/0/0 (G14 in run 52555935315, the others in run 52608986160). Frames, allocations and mutants as in group F.

### G14 — A module function is defined at one site
Trial `70975a893` · **Net:** 14 · **Sites:** `NameResolver.Members.cs`:51-84,86-93,95-101,103,109 · **Tests:** `Conformance/NameResolutionDifferentialTests.Checks.cs`:484-485; `Conformance/NameResolutionDifferentialTests.Rosters.cs`:676 (+2 of the chain)

- **Form:** `ResolveFunctionDeclaration` defines the function once, when `existingSymbol?.DeclarationLine == null`: the name is free, or a builtin holds it. The other cases return early instead of nesting: the same function already registered; no function holds the name (SPY0204); the same overload registered; an equal signature (SPY0204); else one more overload.
- **Trap:** the test for a function that the pre-pass has registered stays first. The list of overloads is seeded with the first function when there is none, and the first one stays the symbol of the name.
- **Census:** `NameResolutionDifferentialTests.Rosters.cs`, the row `ResolveFunctionDeclaration(funcSymbol)#2` goes, (c); `BinderSiteCensus` 61 to 60, and in `.Checks.cs` 38 to 37 and 28 to 27, (a); a clause and a line that say why, (f).
- **Scan:** one `Define` serves a free name and a name of a builtin, so the roster does not see that the second is lost; accepted by the owner on 2026-12-31 ("Scans: old place, new place"). Four tests are red then, `SemanticAnalyzerNegativeTests.AllowsShadowingBuiltinFunction` the most direct.
- **Frames (D10):** 192 as before, a leaf.
- **Unseen:** the refusal over a variable or a type in a program: module functions are entered first, so the other declaration reports. `NameResolverTests.AFunctionOverAVariable_IsRefusedAndLeavesTheVariable` holds it. A builtin is found in the same scope only where a file is resolved in the global one (the unit tests); a compilation enters a module's scope.
- **Reach:** r1009, r1013, r1015.

### G1 — One walk over the definitions of pass 2
Trial `55c9e3fbc` · **Net:** 59 · **Sites:** `NameResolver.cs`:142-191,216,219-223,225-228,230-241,243-247,255,258-270,274,277-289

- **Form:** `ForEachDefinition<TDef>(definitions, resolve, cancellationToken)` holds the cancellation, the file, the module scope and its exit, for classes, structs and interfaces. The three loops that look for a cycle keep the file and no longer enter the scope.
- **Differs:** the detection asked for no cancellation and still does not.
- **Trap:** the order: classes, structs, interfaces, then the cycles. The file is set per definition in both passes; without it in the detection a report names the file of the last class. The base of a class in a ring is removed after every ring of classes is reported, not inside the loop.
- **Why without the scope:** nothing that the detection calls reads a scope (it walks symbols and the stored bases), and pass 2 has just entered each of these scopes, so none is created late.
- **Allocation (D8):** three delegates, 192 bytes per compilation (trial 1). None per definition.
- **Reach:** r1052; r1111 a struct with the name of its interface in another file, where the report names the file.

### G2 — One walk for a ring of interfaces
Trial `1403d5467` · **Net:** 25 · **Sites:** `NameResolver.cs`:293,306-335 (+1 of the chain)

- **Form:** `DetectInterfaceCycle(startSymbol, definition)` for a struct and for an interface; the kind of the first symbol chooses the text.
- **Differs:** the two texts only: "interface '…' inherits from itself through its base interfaces" and "type '…' has a circular interface chain".
- **Trap:** the walk compares by name: `struct Area(Outer.Area)` is refused, though the two are different types. That is the base's behaviour; by identity the program would compile. The walk goes on after a report, so the count of reports is the base's; stopping shows in the log only.
- **Reach:** r1047, r1052.

### G5 — One reader of a base list of interfaces
Trial `a6e6e482c` · **Net:** 30 · **Sites:** `NameResolver.cs`:459,461,463-464,466-467,469-473,475-483,486-487,489-494,554-586

- **Form:** `ResolveInterfaceBases(bases, definition, typeSymbol, notInterfacePrefix)` for a struct and an interface; the prefix is "Structs can only implement interfaces, " or empty.
- **Trap:** both reports stand at the definition, not at the base's annotation. A base that a failed import left (`IsErrorRecovery`) is silent. A wrong count of arguments reports and adds no row. The row holds the completed arguments and, beside them, the written annotation: `struct S(P2[int])` with `interface P2[T, U = T]`.
- **Trap:** an interface without bases still returns before `PropagateInterfaceMethods`.
- **Facts (D9):** the same `AddInterface` rows in the same order.
- **Scan:** `DiagnosticCodeEmissionSiteTests` stays green when all reports of SPY0281 are lost together, because `ResolveInterfaceBases` names the code; accepted by the owner on 2026-12-31 ("Scans: old place, new place"). 78 tests are red then, the fixture `errors/invalid_inheritance` among them.
- **Not merged:** the loop of a class, which also takes a base class.
- **Reach:** r1049, r1050; that the resolving type is passed on, the fixture `nested_struct_interface_1528`.

### G6 — A taken name is refused in one place
Trial `39c7c31b6` · **Net:** 23 · **Sites:** `NameResolver.Declarations.cs`:113-117,119,188-191,193,251-254,256,317-320,322,406-409,411,476-479,481; `NameResolver.Members.cs`:522-525,527,698-702,704 · **Tests:** `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs`:250-251 (+3 of the chain)

- **Form:** `RefuseRedefinition(kind, name, declaration)` asks whether this scope holds the name and reports SPY0204 at the declaration. Eight nouns: Class, Struct, Interface, Delegate, Enum, Union, Constant, "Type alias".
- **Trap:** `searchParents: false`: a nested `class Box` beside a module's `Box` is no redefinition. Every caller returns on true. The debug line of each declaration stays before the question.
- **Not merged:** a function, which admits overloads.
- **Census:** `N6LookupCensus`, `NameResolver.Declarations.cs` 8 to 3, `NameResolver.Members.cs` 7 to 5, the total 285 to 278, (a); its history, (f).
- **Scan:** a new declaration that asks through the helper is no site and needs no row, and a lost call is not red in the census (planted on trial 1). Accepted by the owner on 2026-12-30 (the comment cited at F13a). For each of the eight a lost call is red in `NameResolverTests` or `TypeDefinitionOwnSymbolMatrixTests`.
- **Frames (D10):** the declarations of the types recurse per nested type, and shrink.
- **Reach:** r1053 every kind twice; r1057 nested names that the module holds too.

### G7 — A report takes its place from one node
Trial `f218e768b` · **Net:** 13 · **Sites:** `NameResolver.Declarations.cs` (+2 of the chain); `NameResolver.Members.cs`:105,334-335,354-355,645-647,661-663,709-710,717 (+2 of the chain); `NameResolver.cs`:356,405-406,412-413,425,474,726-727 (+9 of the chain)

- **Form:** `AddError(message, Node at, code)` in `NameResolver`: the start of the node and its span. Nineteen reports use it; `code:` stays by name.
- **Trap:** these keep the long form: a method defined twice (SPY0355) and a reserved type name (SPY0212), which have no span, the second at the name's start on purpose; a member conflict in `TryDeclareMember`, whose place its callers give; and an enum member, since `EnumMember` is no `Node`. A span wins over line and column where a report is shown, so one too many moves the caret (mutant G7.2, seen).
- **Trap:** a wrong count of arguments in a base list stands at the base's annotation, the other reports of a base list at the definition.
- **Frames (D10):** smaller or equal but for two: `ResolveUnionDeclaration`, on the recursion over nested types, 208 to 224, and `ResolveEnumDeclaration` 176 to 192. The base has 304 and 224.
- **Unseen:** the reports of an alias with no body and with two: the parser gives exactly one. Read only.
- **Reach:** r1053, r1055.

### G8 — The first part of a dotted base is asked once
Trial `21358c959` · **Net:** 19 · **Sites:** `NameResolver.cs`:664,666-668,670,672-681,873-885 · **Tests:** `Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs`:252 (+3 of the chain)

- **Form:** in `ResolveBaseReference` one split and one look-up of the first part, then a switch: a module gives `ResolveQualifiedType`, a type `WalkNestedTypes`, anything else null. `LookupModuleQualifiedType` of `NameResolver`, private with one caller, goes.
- **Differs:** a module whose path led nowhere fell through to the second look-up. That gave the same module again, which is no type, so the answer was null there too.
- **Trap:** a name in backticks returns before this: `` class Quoted(`Plain.Inner`) `` is no dotted name (mutant G8.4, seen). Both walks start at index 1.
- **Census:** `N6LookupCensus`, `NameResolver.cs` 4 to 3 and the total 278 to 277, (a); its history, (f).
- **Scan:** one look-up serves a module and a type, so the census does not see that the arm for one is lost; accepted by the owner on 2026-12-31 ("Scans: old place, new place"). `InterfaceMemberNameMatrixTests` is red when the type's is.
- **Allocation (D8):** one split fewer per dotted base that no module answers.
- **Reach:** r1049 (a module), r1050 (`Plain.Inner`, `Plain.Nope`, `Nope.Inner`).

### G10 — A missing base type is imported by one method
Trial `2d1b4d121` · **Net:** 13 · **Sites:** `InheritanceResolver.cs`:176-187,189-200,222-227 · **Tests:** `Conformance/NameResolutionDifferentialTests.Rosters.cs`:729-730 (+2 of the chain)

- **Form:** `TryAutoImport(importResolver, name, role, neededBy)` looks a base class or an interface of an imported type up in the loaded modules and defines it. The two loops that collect the types of all modules are one, over the global scope and then the module scopes.
- **Differs:** the word "base" or "interface" in the debug line, which the log of the record shows.
- **Trap:** `addedNew |= TryAutoImport(…)`, never `||`: every name of a round is asked, else the order of the definitions changes. The answer of `TryDefine` is read: for `class Elm(len)` in a module outside the project the global scope holds `len`, nothing is defined, and a true answer would run the rounds up to their limit of 100.
- **Census:** `BinderSiteRoster`, the two rows of `ResolveTransitiveBaseTypes` become `InheritanceResolver.cs:TryAutoImport(found)`, the same class, (d); `BinderSiteCensus` 60 to 59, (a); its summary, (f).
- **Scan:** the roster holds the helper, not its two callers: a new caller or a lost one is not red there (planted on trial 1). Accepted by the owner on 2026-12-30 (the comment cited at F13a). The recorder sees each of the two calls lost (6 inputs each, trial 1).
- **Allocation (D8):** one iterator per round, 16 to 96 bytes per compilation (trial 1).
- **Unseen:** the global scope in the collecting loop: no module with types stands there in any input (a control was not reached, trial 1). It stays.
- **Reach:** the recorder's shapes `outside-bases-in-rounds` and `outside-base-named-like-a-builtin`.

### G11 — The parts of a target come from one list
Trial `215b2abec` · **Net:** 29 · **Sites:** `FunctionBlockBindings.cs`:48,68-69,76,80,85,89,94,153,155-171; `Services/ReplSession.cs`:542-563 · **Tests:** `Infrastructure/DispatchSiteInventoryTests.cs`:156,163,458

- **Form:** `FunctionBlockBindings.AddTarget` and `ReplSession.TargetNames` ask `InitializerCycleValidator.StoreTargetParts` for the parts of a tuple, a list, a parenthesis and a star, and stop at a name. `Collect` takes a block kind that is never null; the outermost call passes `TopLevel`, and five `?? TopLevel` go.
- **Trap:** the order of the parts: the first binding of a name wins (`TryAdd`) and gives the line in the report. Only a target written over two lines shows it: `for (v,` with `v) in …` on the next line, and a read of `v` before the loop.
- **Census:** `DispatchSiteInventoryTests.cs`, the rows of the two switches go, (c); one comment, (f).
- **Scan:** `DispatchSiteInventoryTests` no longer sees that either walk takes no target apart; accepted by the owner on 2026-12-31 ("Scans: old place, new place"). Red then: the fixture `scoping/later_module_read_block_kinds_2425` for `AddTarget`, four cases of `ReplSessionTests.PromptStore_*` for `TargetNames`. A walk with a switch of its own is still red.
- **Allocation (D8):** an array of one per star or parenthesis. In a function body per star only, since the parser leaves no parenthesis in a `for`, `let` or `with` target, and once per body: `TryGetFirst` collects the body when a bare name in it, or in a function nested in it, is read as a module variable declared below. That program is refused only if a body binds the name too, so an accepted one can pay it. At the prompt once per input, where the iterator objects go. The commit message says "only when a refusal asks"; this entry replaces it.
- **Frames (D10):** `TargetNames`, recursive, 32 to 48; the `MoveNext` that ran beside it at each level goes, so a level at the prompt takes 160 bytes for 176 (trial 1). The parser refuses a target nested deeper than 120 (SPY0119).
- **Unseen:** a list and a parenthesised target of a `for` or a `let`: the parser turns both into a tuple or the name. At the prompt an `out` or `ref` argument keeps them, so `fill(out (x))` and `fill(out [x])` do reach `TargetNames`; both are SPY0389, and base and tip print the same (local). The arm for a decorated function in `Collect`: the parser wraps none.
- **Reach:** r1045; the prompt only `ReplSessionTests.PromptStore_TupleUnpacking_WritesEachModuleVariable` and `PromptStore_StarOverAModuleVariable_WritesIt`.

### G12 — One record for a member read by its bare name
Trial `3a0e9805c` · **Net:** 22 · **Sites:** `TypeBodyMembership.cs`:137-145,150-157,161-168,173-181,186-193

- **Form:** the local function `Member(kind, isConstant, typeLevel, csharpName, symbol, memberType)` in `DescribeMemberOf` writes the name, the owner, `IsInherited` and `ReachableThroughSelf: !typeLevel && reachableThroughSelf`. Five arms call it.
- **Differs:** a property and an event have no symbol; a field asks `NameCasing.ResolveField`, the others `ResolveMethod`, a nested type keeps its name.
- **Trap:** a constant belongs to the type though it is not static: `field.IsStatic || field.IsConstant`. A nested type always does. A method asks `DunderNameMapping.ResolveCSharpName` before the casing. The order of the arms is field, property, event, method, nested type; two members of one name in a library outside the project show it.
- **Frames (D10):** not recursive.
- **Unseen:** the escape of an event: it is refused before its C# name is read (a control was not reached, trial 1). `ResolveField` for `ResolveMethod`: equal bodies (read).
- **Reach:** r1051, r1056; r1109 escaped members and r1110 events and dunders, in the stored `_classBodySiblingReads` only; the shape `outside-const-beside-its-property`.

### G13 — A reserved type name is refused in one place
Trial `093069721` · **Net:** 17 · **Sites:** `BuiltinNameShadowing.cs`:62-66,77,97,115,144-153,171; `NameResolver.Declarations.cs`:99,101-106,512-519; `Project/ProjectCompiler.Phases.cs`:306

- **Form:** `RefuseReservedTypeName(name, escaped, line, column)` (SPY0212) for a type declaration and a union case. "Some, Ok, Err or None" was spelled three times in `BuiltinNameShadowing`; `BuiltinUnionCaseReservation.IsReservedCaseName` answers. The overload of `Classify` over a `SymbolTable` and `ShadowsBuiltin` go.
- **Trap:** the report has no span on purpose and stands at the name: with the statement's span the caret goes to `class`. In `Classify` the escaped form is asked first, then the type names, then the constructor names, so `` case `Ok` `` is allowed.
- **Dead (D7):** the overload had the two callers that are joined here; `ShadowsBuiltin` had one, in `ProjectCompiler.Phases.cs`, which asks `IsReservedBuiltinName` itself. Both only passed the question on, so a cold build, a restored symbol, a module outside the project, a circular base, an assembly, the language server and the tests ask the same registry as before. The class is internal, and no text names either.
- **Frames (D10):** smaller in the declaration of a union.
- **Unseen:** the set without `None`: `None` is a keyword and an escaped name returns before (a control was not reached, trial 1).
- **Reach:** r1046, r1058 (an import).

### G15 — Values that have a name already
Trial `c72531745` · **Net:** 11 · **Sites:** `NameResolver.Members.cs`:194-199,764-767; `NameResolver.cs`:528,541-548 · **Tests:** `Semantic/NameResolverDeclarationsTotalityTests.cs`:201,273

- **Form:** three second spellings go. The test for a method defined twice reads `funcSymbol.SignatureKey`. The default arm of a type body calls `ResolveNestedTypeDeclaration`, which returns at once for anything that is no nested declaration. The forwarder `ResolveSynthesizedInterfaceDefinition` is written at its one call, with its reason (#1746).
- **Trap:** read the key into a local inside the block that compares it. A lambda that captures `funcSymbol` itself makes the compiler allocate a closure for every method, the dunders too. The report of a method defined twice has no span and keeps the long form.
- **Census:** `NameResolverDeclarationsTotalityTests.cs`, two comments on the default arm, (f).
- **Allocation (D8):** one string fewer per method and one record fewer per nested type: 269,376 bytes less over the fixtures (trial 1). The look-up handed to the analyzer is a delegate per synthesized interface, as before.
- **Frames (D10):** `ResolveTypeBodyMember`, recursive over nested types, 64 to 48.
- **Reach:** r1048 (an interface named like a synthesized one), r1054, r1055 (`add` twice), r1057.

### G17 — A nested type's decorators are in its record
Trial `6438d1417` · **Net:** 19 · **Sites:** `NameResolver.Declarations.cs`:661,669-687 · **Tests:** `Infrastructure/DispatchSiteInventoryTests.cs`:449; `Semantic/DeclarationKindDispatchTotalityTests.cs`:213-231,234

- **Form:** `ResolveNestedTypeDeclaration` passes `declaration.Decorators`, which `TryGetNestedDeclaration` has just answered, and the switch `NestedTypeDecorators` over the seven kinds goes.
- **Differs:** nothing; the record holds the declared list for five kinds and an empty one for a delegate and an alias.
- **Census:** `DispatchSiteInventoryTests.cs`, the row of the switch, (c). The fact `NestedTypeDecorators_Arms_MatchNestedTypeUniverse` scanned that switch and goes with it, by the owner's ruling of 2026-12-29 for this one (https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8175099684); the next banner, (f).
- **Scan:** a kind that loses its decorators in the classifier is seen by no scan now: not by the deleted fact (ruling of 2026-12-30), nor by `DispatchSiteInventoryTests`, which was red at the base when the whole switch was lost (ruling of 2026-12-31). `NameResolverTests.TestAccessDecorator_OnANestedTypeOfEveryKind`, new in the recorder, and r1055 see it: `@private class Pocket` read from outside is refused. A missing arm of the classifier is red in its own totality fact.
- **Dead (D7):** the switch: private, one caller. Its input is the syntax tree in a cold build, a module outside the project, a circular base, the language server and the tests; a symbol restored from the cache or read from an assembly does not come here.
- **Frames (D10):** equal.
- **Unseen:** a decorator on a nested delegate: the parser refuses it (SPY0105).
- **Reach:** r1055.

## Group H — registries and protocols

Net 387. Frame sizes are those of the commit messages: optimised Release, taken at the end of the group and not at each commit, on trial 1 and its base 6cfe47c62; the repairs held them against local builds or the numbers of a896a0650. H2 comes before H4 and H10, which stand on it; the commits that share a file are cut in the order below. H2, H3, H4, H6 and H7 put or use the one copy in `Discovery/`, where another copy stood already or the index is built.

### H1 — One widening order, one table of singletons
Trial `1124573b9` · **Net:** 50 · **Sites:** `Registry/PrimitiveCatalog.cs`:188-217,229,240-241,262-266,281-297,308-311

- **Form:** `GetPromotedType` picks the wider side by `WideningRank`, the order that the conversion cost uses already, and finds the singleton with `TypeResolver.ClrTypeToSemanticType`. `GetPromotionPriority` and the switch over eleven CLR types go. The three comments that named the priority table name the rank.
- **Differs:** the numbers only. The priorities told `int32` from `uint32`; the rank gives integers of one size one level. That is never asked: two integers return above, by the rule of C#, and `None` and a decimal with a float return null above. For the pairs that are left (`1 + 1.5`, `decimal(2) + 1`) both orders agree.
- **Trap:** `>=`, not `>`: a tie answers the left side, and the overload over `PrimitiveInfo` is public and hands out that row itself, where `float`, `double` and `float64` are rows of one CLR type (read). A rank that puts `float32` over `float64`, or `decimal` under the integers, changes `a + b` for `float32` and `float64`, or `d + l` for `decimal` and `int64`.
- **Dead (D7):** the arms for void and for null, in both tables, and the priorities' order among the integers. The integer arms themselves are asked: by `1 + 1.5` in the first table, by two integers in the second; the rank and `ClrTypeToSemanticType` answer there now. The method is a function of two rows of a static table, so the answer is one for a cold build, for one restored from the cache, for a module outside the project, for a circular base, for a referenced assembly, and for the language server and the tests. No string names the private method.
- **Unseen:** nothing. The registry calls `TypeResolver` now, one static method; that class has no static field, so no order of initialisation arises (read). `.claude/agents/semantic-expert.md:136` still names the priority scale; the plan's T8 corrects it.
- **Reach:** r1059.

### H5 — The set `SeparatelyRegisteredClrTypes` is dead
Trial `8c3250975` · **Net:** 12 · **Sites:** `Registry/BuiltinRegistry.cs`:34-43,199-200 · **Tests:** `Diagnostics/StaticStateConformanceTests.cs`:96-97

- **Form:** the set of `void` and `object` and the `continue` that asked it go. The test one line earlier, for a row without a `ConversionFunction`, skips both.
- **Trap:** that earlier test is the only guard now. Without it `object` and `void` are registered in the loop as well as below it (the control: 16 inputs differ, @ a896a0650).
- **Census:** `Diagnostics/StaticStateConformanceTests.cs:96-97`, the row of the field, goes with it, (c).
- **Dead (D7):** the loop runs in the constructor of the registry only, over a static table. Cold build: every row for `void` and `object` has null there. Restored from the cache: nothing is restored into this loop. A module outside the project, a circular base: they are read after the constructor. A referenced assembly: it adds no row to the catalog. Language server, REPL and tests: the same constructor; nothing reads the field by name but the row above.
- **Allocation (D8):** one static set less.
- **Unseen:** no mutant can exist for a line that is never reached; the evidence is the control and the table (read).

### H2 — One kind ladder and one Invoke for a CLR type
Trial `0cd96dfb8` · **Net:** 28 · **Sites:** `Registry/BuiltinRegistry.cs`:1235-1241,1246,1261-1266; `Registry/ModuleRegistry.cs`:488-495,582-587; `Discovery/CachedModuleDiscovery.cs`:301-306; `Discovery/ClrTypeBridge.cs`:338,343-345,350,773-775,895,900-904,910-915

- **Form:** `ClrTypeBridge.KindOf` in place of four ladders; `ClrTypeBridge.AddDelegateInvoke` in place of four copies that gave the symbol of a delegate its `Invoke`. It does nothing to any other symbol.
- **Differs:** the order of the tests. Two ladders asked for a delegate first, the two registries last; a type is one of delegate, interface, enum and struct only. The ladder at `:343-345` had no arm for an interface or an enum, because both return before it.
- **Trap:** `Delegate` and `MulticastDelegate` themselves are classes, not delegates: `m(1)` with `m: MulticastDelegate` stays refused. The discovered type keeps the kind that the index recorded (`CachedModuleDiscovery.cs:279-286`) and does not ask `KindOf`. The bridge's own arm for a plain type synthesises with `this`, whose cache is shared, and stays out of `AddDelegateInvoke`, which makes a bridge of its own.
- **Scan:** none goes silent. `ClrNullabilityConsumerTotalityTests` leaves `ClrTypeBridge.cs` out, so a raw mapping written into the helper later would not be seen, as in `SynthesizeDelegateInvoke` at the base (read).
- **Allocation (D8):** the same bridge per delegate as before.
- **Frames (D10):** `AddDelegateInvoke` is a new link of 48 bytes on the cycle that maps a CLR type, once for each delegate nested in the signature of a CLR delegate, not for the program's nesting. Around it the lambda of `GetOrCreateClrDefinitionSymbol` goes from 80 to 64 and that of `TryResolveClrType` from 96 to 80. No shape of the delegate chain that the depth runs hold costs more per level (@ a896a0650). A chain of over 1,200 distinct generic .NET delegates, each returning the next, is no such shape and costs about 34 bytes more a level: 1,213 levels in 1 MB, 1,262 at the base (#2876).
- **Reach:** r1067; r1117 (`RuntimeHelpers.TryCode`, a nested delegate, is called) for the `Invoke` of a definition; `LibraryReferenceMatrixTests.ADelegateOfAReferencedLibrary_IsImportable_ColdAndWarm` for the discovered type, which no program shows.

### H3 — One text of a default, one attribute reader
Trial `b8221922c` · **Net:** 25 · **Sites:** `Registry/BuiltinRegistry.cs`:875,899-908,939,1004-1020; `Discovery/Caching/OverloadIndexBuilder.cs`:475-479,723-724,727-733,940

- **Form:** `BuiltinRegistry` asks `OverloadIndexBuilder.ConvertDefaultValue`, whose copy it held. `FirstStringArgument(attributes, fullName)` in place of three readers of the first string of a Core attribute; `GetRecordedPythonName` and `GetFormatSpecOf` stay as names of one line, `GetKeywordSteer` goes.
- **Differs:** the full name of the attribute.
- **Trap:** the reader is a plain loop. `FirstOrDefault` with a lambda over `fullName` would make a closure and a delegate for each parameter, method and field at index build; the copies made none (D8). `DeriveModuleNameForType` and `DeriveModuleName` in the same file look alike and are not sites: they cast, and fall back to the namespace. The two builders of a signature from a CLR method stay two: they answer differently for arrays, constructed generics and tuples.
- **Unseen:** the default of a parameter of a `str` method: nothing in the product reads it, so only the fact below shows its loss.
- **Reach:** r1063 (a format spec, an unknown keyword); `ModuleRegistryTests.DefaultValues_AreReadBackAsTheyWereWritten`; `BuiltinRegistryTests.AStrMethod_KeepsTheDefaultOfItsParameter`.

### H4 — `RegisterType` reads the CLR type
Trial `9fd619f3a` · **Net:** 47 · **Sites:** `Registry/BuiltinRegistry.cs`:175-176,208-209,214,220-223,226,229,235,238,246,252-254,259,265-268,271-272,275,278-279,294,435,437-438,440-446,451-467,495,543-564,710-717,720,724

- **Form:** a row of a builtin gives its name, its CLR type and the flag `isGeneric`. The kind is `ClrTypeBridge.KindOf` (H2), the type parameters are `ClrTypeBridge.ClrTypeParameterDefs`, variance included. `ApplyClrVariance` and the list that `CreateInterfaceSymbol` built by hand go.
- **Differs:** nothing. The discovered parameters came from `ClrTypeParameterDefs` already and got the variance of the same CLR type a second time; every kind that a row stated is that of its type.
- **Trap:** `tuple` alone is generic without a generic definition (`System.ValueTuple`) and gets its one `T0` from the flag. The names must be `T0`, `T1`, not the CLR's `T` and `K`, and the shared `TypeParameterType`s are made from them: else `xs.pop() + 1` over `list[int]` loses its type. Without the variance `IEnumerable[Dog]` is refused where `IEnumerable[Animal]` is asked. `ClrTypeParameterDefs` must go on answering a new list each time, since the `T0` is added to it.
- **Scan:** the flag stays on every generic row, because `build_tools/tests/test_generate_stdlib_docs.py` reads it from the source by pattern. On a row other than `tuple` a wrong flag changes no symbol any more; only that Python test sees it, for the names it lists. Dropped row by row, 14 rows, the test has the same colours at the base and at a896a0650 (plants).
- **Allocation (D8):** fewer lists, once per builtin and registry.
- **Reach:** r1073.

### H6 — Arms that repeat, and one table of dunder stubs
Trial `d3b8a1d9e` · **Net:** 29 · **Sites:** `Registry/BuiltinRegistry.cs`:489,779,786,812-815,819-822,842,859-861,1062-1065,1067-1082; `Discovery/CachedModuleDiscovery.cs`:361,665,670-671,674

- **Form:** `CachedModuleDiscovery.DunderStubs(names)` makes the table of marker symbols that `NormalizeToDunderStubs` and `MakeDunderDict` both built; the latter is one line. The arms of `int`, `float` and `str` add to the list of methods as the arm of `bytes` does, and the parameter is no longer passed by reference.
- **Differs:** the arms put a new list in the place of an empty one. The list belongs to the symbol of this registration, and `int`, `float` and `str` are not discovered at all, so nothing else sees the difference (read).
- **Trap:** the two dictionaries are replaced, not filled, and stay by `ref`. The names keep their order in the table. `frozenset` states three protocols and no `__getitem__`: `fs[0]` stays refused.
- **Allocation (D8):** one view of the keys per discovered type; 27,368 bytes over the 4,109 fixtures in the semantic phases and 1,536 per compilation where the registry is loaded (@ a896a0650).
- **Frames (D10):** `PopulateTypeSymbolMembers` 496 to 512 bytes, not recursive.
- **Reach:** r1062; `BuiltinRegistryTests.Frozenset_HasThreeProtocols`.

### H7 — One list of the public interfaces of a CLR type
Trial `759a21575` · **Net:** 14 · **Sites:** `Registry/BuiltinRegistry.cs`:593-605,609-611; `Discovery/ClrTypeBridge.cs`:823-835,839-841,931

- **Form:** `ClrTypeBridge.PublicInterfacesOf` holds the filter that the bridge and the registry both had: the public interfaces, in the order of reflection, without a non-generic form whose generic form is there. `IsPublicInterface` is private now. The bodies of the two loops differ and stay.
- **Trap:** the generic names are taken from the public list, not from `GetInterfaces()`. `IEnumerable` goes only because `IEnumerable<T>` is there; a filter over generic forms too would drop both. The bridge calls the helper inside its `try`, where it read the interfaces before: the `finally` behind it takes the type off the list of types in progress.
- **Allocation (D8):** new, a closure and a delegate for `RemoveAll`, 88 bytes per CLR type whose interfaces are read; the answer is cached per type. 2,747,440 bytes over the 4,109 fixtures in the semantic phases and 5,544 per compilation where the registry is loaded (@ a896a0650).
- **Frames (D10):** `BuildInterfaceList`, which is recursive, goes from 224 to 176 bytes.
- **Reach:** r1062, r1065.

### H8 — One guarded read of what a module exports
Trial `fb2e4b23c` · **Net:** 29 · **Sites:** `Registry/ModuleRegistry.cs`:198-216,222-240,250,258,262-263

- **Form:** `ExportsOf` in place of the bodies of `GetModuleFunctions`, `GetModuleTypes` and `GetModuleFields`: read, record the use of a module that exports something, answer an empty list with a warning for the two exceptions.
- **Differs:** one word of the second warning, a parameter.
- **Trap:** the use is recorded inside the `try` and after the count, for all three: a program that takes only a type (`from fractions import Fraction`) or only a field (`string.digits`) of a library module would else lose the reference to its assembly, and `sharpyc run` ends in a FileNotFoundException. A module that answers nothing is not used.
- **Allocation (D8):** none, and only because the three lambdas are `static` and take the discovery as an argument. A method group over `_discovery` would be an object per call, and a member access that misses on a module makes all three calls (`TypeChecker.Expressions.Access.cs:3506-3508`).
- **Unseen:** the recorder does not record the used assemblies: the mutants that lose the use for functions, for types or for fields are red in the two facts below only. No input reaches the two exception arms or their texts.
- **Reach:** r1068, r1069; `ModuleRegistryTests.GetUsedAssemblyPaths_CountsTypesAndFields` and `.GetUsedAssemblyPaths_CountsFunctions_AndNotAnEmptyAnswer`.

### H9 — The segments of a namespace are spelled once
Trial `6d5e33870` · **Net:** 15 · **Sites:** `Registry/ModuleRegistry.cs`:638-647,649-659

- **Form:** `MapModuleToNamespace` splits, renames and joins the segments once. What differs is the test of the answer: a name below `system.` is taken as it is, any other must be declared by a visible assembly.
- **Trap:** `import system.nothing` must still get a namespace, so `NamespaceExists` is not asked for it. The early answers for `sharpy` and `system` stay: member access asks this for each expression (`TypeChecker.Expressions.Access.cs:3534`, `:3552`, `:3575`), and without them the two plain names would split and join each time (D8). `StartsWith("system.")` depends on the culture and is left as it is. The doc comment keeps `"system.text.regular_expressions"`, which a Python test reads.
- **Allocation (D8):** none more than before; the lambda is `static`.
- **Reach:** r1070.

### H10 — `CreateTypeSymbolFromClrType` never answers null
Trial `583b065d8` · **Net:** 34 · **Sites:** `Registry/ModuleRegistry.cs`:449-451,483,485-487,520,522-528,538-542,594-595,597-598,604-606,611-619; `TypeChecker.Expressions.Access.cs`:3535-3539,3579-3588

- **Form:** the return type is `TypeSymbol`; the test of the argument and those of the result go. `MapClrBaseTypeArguments` loses a parameter that nobody read, a test for a generic type without arguments, the arm for a generic parameter and a default for null.
- **Differs:** a type parameter among the arguments of a generic base goes through the bridge, which answers the same `TypeParameterType { Name }`, and gives one object where two were made; no reader asks for identity (read).
- **Trap:** the line `var mapped = bridge.MapClrTypeToSemanticType(arg);` is a row of `ClrNullabilityConsumerTotalityTests` and stays letter for letter; joining it with the next would re-key the row one for one, which D3 does not allow.
- **Facts (D9):** `MarkTypeReference` and `SetModuleMemberResolution` in the module's member access, as before and in the same order, behind the entry in `Exports`.
- **Dead (D7):** null came for a null argument only. Cold build: member access tests the type first (`Access.cs:3534`, `:3576`), the registry enumerates (`ModuleRegistry.cs:446`, `:533`) or tests (`:517`). Restored from the cache, unchanged or edited: `Project/ProjectCompiler.Initialization.cs:279-280` tests; its `?.` stays, since the registry itself may be null. A module outside the project and a referenced assembly: the callers of a cold build. A circular base: a CLR type has none. Language server, REPL: no caller of their own. Tests: `Discovery/DelegateInvokeSynthesisTests.cs:41` passes a type. No string names the method.
- **Allocation (D8):** per CLR type, not per expression: a type parameter costs a delegate and an entry of the bridge's cache, at most 792 bytes for a fixture and 72,352 over the 4,109 (@ a896a0650).
- **Frames (D10):** the method, recursive over the bases and interfaces of a CLR type, goes from 256 to 224 bytes together with H2; `CheckMemberAccessCore` is unchanged.
- **Unseen:** the exported type of a submodule's field (`Access.cs:3535-3539`): no field of a library module bears the name of a .NET type of its namespace. The evidence is reading.
- **Reach:** r1060.

### H12 — The closed form of a definition, asked once
Trial `407818f3e` · **Net:** 9 · **Sites:** `ProtocolMembership.cs`:204-220,232,235-254

- **Form:** `ClosedFormHas(definition, generic, dunderName)` closes a generic definition over the arguments of a type, with `object` for an argument without a CLR type, asks the protocol, and takes a constraint that forbids the closed form as no answer. The two definitions differ and stay with the caller.
- **Trap:** the protocol is asked inside the `try`, as before, so an ArgumentException from it is no answer either. The second look-up scans assemblies and stays under its condition (`:230`). `len(x)` with `x: Nullable[str]` cannot be closed and must be refused, not thrown.
- **Frames (D10):** `Has`, recursive over nullable types, goes from 112 to 64 bytes; the helper is a leaf.
- **Unseen:** the first call never answers true: a closed form with a protocol that the open definition lacks was not found, over 440 definitions of .NET, Core and Stdlib, 1,089 closed forms and seven dunders (@ a896a0650). For the second call an inverted arity test, `int` for `object`, and the call left out show in the fact below only.
- **Reach:** r1072 (the constraint); `ProtocolMembershipTests.ATypeKnownByItsNameAlone_IsAskedInItsClosedForm`.

### H13 — `HasClrProtocol` has one arm per dunder
Trial `dea16172e` · **Net:** 45 · **Sites:** `ProtocolMembership.cs`:299-300,302-412,415,417,420

- **Form:** a `switch` over the seven dunders in place of twelve tests in a row that each named the dunders they serve. `ImplementsGeneric(clrType, open, orOpen)` spells the test for a generic interface that was written five times. The comments of #1808, #1860 and #1778 move with their arms.
- **Differs:** the tests for a dictionary are gone from `__len__` and `__contains__`. They decided nothing: a dictionary, generic or not, is a collection and an enumerable, which the arm's own tests take. The order of the tests within an arm stays.
- **Trap:** `ImplementsGeneric` does not ask the type itself; if it did, `len(r)` with `r: ICollection[int]`, refused today, would be accepted. `__contains__` does ask the type itself, beside the call: `2 in xs` with `xs: IEnumerable[int]`. `__setitem__` asks for the setter and not for `IReadOnlyDictionary<,>`: `b[0] = 1` on `bytes` and `fd["a"] = 2` on a `frozendict` stay refused.
- **Allocation (D8):** a pair of interfaces is asked in one call, because each call of `GetInterfaces` makes a new array: with two calls `len(d)` on a `deque` cost 56 bytes more. As it is, less in 34 of 65 questions (five dunders, 13 CLR types) and more in none, measured @ fef570845, whose code this commit has.
- **Unseen:** `__bool__` and `__reversed__`: no caller in the product asks them here. The test for `Sharpy.Iterator<T>` under `__iter__` is kept and decides nothing in the framework, Core or Stdlib. `IReadOnlyDictionary<,>` under `__getitem__` shows in the second fact only. Base and tip agree for 38,806 CLR types times 46 names (@ fef570845).
- **Reach:** r1072, r1114, r1116; `ProtocolMembershipTests.AnInterfaceBelowIReadOnlyDictionary_HasGetItem_AndNoSetItem`; `ProtocolMembershipTests.RegistryTable_NeverDeniesWhatTheClrShapeProves`, there before, for `IEnumerable<T>` under `__contains__`.

### H14 — One maker of the iterator that a builtin answers
Trial `82b0d3cd6` · **Net:** 33 · **Sites:** `Registry/BuiltinReturnTypeInference.cs`:49-55,80-87,218-225,238-245,259-265,269-275

- **Form:** `IteratorOf(element)` builds `Iterator[T]` for `reversed`, `iter`, `enumerate`, `zip` and, twice, `map`.
- **Differs:** the element.
- **Trap:** `sorted` answers `list` and is not a site. The element of `enumerate` and `zip` is a tuple: `enumerate(["a"])` is `Iterator[tuple[int32, str]]`. `iter("ab")` answers `str`, not the element of the string's CLR type.
- **Unseen:** the arm of `map` for a generic function: a reference to one that is no callee is refused with SPY0335 and recorded as Unknown, so no program brings that type here; only tests of the suite reach the line.
- **Reach:** r1066.

### H15 — `OperatorRegistry` holds one table
Trial `52a382f27` · **Net:** 17 · **Sites:** `Registry/OperatorRegistry.cs`:23-65,83,89,112

- **Form:** the dictionary from name to kind is written out, 22 rows; `IsUnaryOperator`, `IsComparisonOperator` and `IsConversionOperator` compare the kind that it answers. Five sets and the static constructor that poured them together go.
- **Trap:** the class is public, in a published package. A set answers false for a null name, the dictionary throws; so the three test the name for null first. `IsOperatorDunder`, `GetOperatorKind` and `GetExpectedParamCount` threw before and still do. Every public member stays.
- **Allocation (D8):** five static sets fewer.
- **Unseen:** null, by any program: no caller in the product passes it. Only the fact below shows it.
- **Reach:** r1071; `OperatorRegistryTests.TheThreeKindQuestions_AnswerFalseForNull`.

## Group X — rules spelled in more than one file

Net 142. X2, X3, X4, X6 and X8 each join the name resolver's symbol of a declaration with the one that the module loader extracts for an importer. The maker is `internal static` in `NameResolver`; the loader calls it. On the way to a user the loader's symbols show best where the project does not list the module, so programs written for these commits are also built there ("outside") and restored from the cache.

### X12 — The comparison dunders are asked of the registry
Trial `65740c198` · **Net:** 13 · **Sites:** `CodeGenInfoComputer.cs`:2,1018-1029,1050

- **Form:** `ComputeOperatorParameterShape` asks `OperatorRegistry.IsComparisonOperator` in place of a set of its own with the same six names, by ordinal in both.
- **Trap:** not `IsOperatorDunder`: `__add__(self, other: A)` would get a shape. That shows in the recorded facts, not in the C#.
- **Allocation (D8):** one static set less. The set had no row in `StaticStateConformanceTests`, so no census edit.
- **Reach:** r989.

### X2 — One maker of the symbol of a declared function
Trial `20b5b1e3b` · **Net:** 68 · **Sites:** `ModuleLoader.cs`:270,273,290-296,299-325,1110-1118,1121-1143; `NameResolver.Members.cs`:29-34,36-48,117-122,138-144,146-162 (+2 of the chain)

- **Form:** `NameResolver.DeclaredFunction(def, parameters, returnType, access, filePath, members)` in place of four copies: a module's function and a type's method, declared and imported.
- **Differs:** the return type: Unknown in the resolver, converted or `Void` in the loader. The access of a module's function: public in the resolver, read from its name in the loader. A module's function has no classification; `default` gives null and false for the five members that were never set.
- **Trap:** the access is an argument of its own: that of a `default` classification is the enum's zero and must not reach the symbol. The resolver's Unknown must not become `Void`: for methods alone 174 inputs differ (@ 83a506f90). In the loader a function that writes no return type is `Void`, not Unknown. A `def` inside a body (`TypeChecker.Definitions.cs:179-194`) is another rule: private, without file, signature key, deprecation or must-use.
- **Scan:** `SymbolFactMirrorConformanceTests` compares the loader's symbol with the declaring file's, so it does not see a fact of a function or method that the maker loses for both. The owner accepted it (2026-12-30) with the new fact below; parameters, return type and span are still compared. The recorder sees each such loss: 20 mutants of the maker and its calls, all red (@ 83a506f90, this commit in trial 1).
- **Allocation (D8):** none; the classification is a struct.
- **Reach:** r1009, r1013, r1015 for the resolver's side; r1010 and r1011, plain, restored and outside, for the loader's; r1006 for a private name; `ModuleLoaderTests.LoadModule_RecordsHowEveryNameIsWritten` and `.LoadModule_RecordsWhereEveryNameStands`.

### X3 — One maker of a delegate's Invoke
Trial `f2a2c8734` · **Net:** 10 · **Sites:** `ModuleLoader.cs`:1012-1018,1021-1029; `NameResolver.Declarations.cs`:378,384,386-392,395-401 (+1 of the chain)

- **Form:** `NameResolver.DelegateInvoke(def, parameters, returnType, filePath)`, the synthetic abstract `Invoke` of a delegate declaration.
- **Differs:** the return type: Unknown in the resolver, converted or `Void` in the loader.
- **Trap:** neither copy sets the signature key, the escape or the documentation, so it does not go through X2; do not add them. With `Void` for the resolver's Unknown, `x: int = a(1)` is refused where `a: Op` is called above `delegate Op(a: int) -> int`. The `Invoke` of a CLR delegate is H2's and another rule.
- **Reach:** r1009, r1010, r1096.

### X4 — One maker of the symbol of a declared field
Trial `349ddf89a` · **Net:** 24 · **Sites:** `ModuleLoader.cs`:717-745; `NameResolver.Members.cs`:237,239-250,255-256,258-259,261; `Shared/MemberClassification.cs`:56-60

- **Form:** `NameResolver.DeclaredField(field, ownerKind, type, filePath)` classifies the field and builds it. The comment of `MemberClassification.ClassifyField` said that two places answer for themselves; it names the one that does.
- **Differs:** the type. The resolver passes Unknown, the object that the property has by default.
- **Trap:** the kind of the owner is the caller's: `_b: int` in a struct is private, in a class protected, and `TypeKind.Class` for all emits a protected member in a struct. Not sites: the variables of a module (`NameResolver.Members.cs:566`, `ModuleLoader.cs:392`) and the fields of a union case (`ModuleLoader.cs:916`), which carry other facts. A field of an interface that is no `const` still claims its name without a row in `Fields`; that test stays with the caller.
- **Scan:** as X2, for the facts of a field. Its type is still compared; the file is guarded by the first fact below, the place of the name by the second.
- **Unseen:** the column of the name taken from that of the statement: the parser fills both from one token (read).
- **Reach:** r1009, r1010, r1011, r1012 (a default that a constructor keeps, a struct's `_b`); the two `ModuleLoaderTests` of X2.

### X6 — One maker of the type of a union case
Trial `2eb918f30` · **Net:** 17 · **Sites:** `ModuleLoader.cs`:913,916,929-949; `NameResolver.Declarations.cs`:521-539,541

- **Form:** `NameResolver.DeclaredUnionCase(caseDef, unionDef, unionSymbol, filePath, definingModule)`: a class whose base is the union, with the union's type parameters.
- **Differs:** the loader gives the defining module and the fields; the resolver gives neither, the checker resolves the fields.
- **Trap:** the maker has no argument for the fields: the resolver would hand over an empty list, one more list and wrapper per case (D8). So the loader makes the case first and adds each field to the list the case has. No `with` on the answer: a second `TypeSymbol` is a second identity.
- **Allocation (D8):** the loader makes one list and one wrapper fewer per case.
- **Frames (D10):** the resolver's union method, on the recursion over nested types, goes from 304 to 256 bytes together with E1.
- **Unseen:** the new order in the loader, the case before the types of its fields: the conversion neither reports nor sees the case. That is a skeptic's and the engineer's reading.
- **Reach:** r1008, r1009, r1010 (plain, restored and outside).

### X8 — One maker of the symbol of a module property
Trial `b8d9d15a1` · **Net:** 10 · **Sites:** `ModuleLoader.cs`:433-451; `NameResolver.Members.cs`:668-686 · **Tests:** `Conformance/NameResolutionDifferentialTests.Rosters.cs`:577

- **Form:** `NameResolver.DeclaredModuleProperty(def, type, access, filePath)`.
- **Differs:** the type: Unknown in the resolver, converted in the loader. The access: public in the resolver, read from the name in the loader.
- **Trap:** the maker sets no accessor and no explicit level. Both callers run `AddModulePropertyHalf` directly behind it, as before, and once more for a half that joins; without the first call the property has neither getter nor setter. What a joined half changes stays with the callers: the resolver's refusal of a second half of one form, and the loader's rule that a later half may bring the type (`property set q(v: int)` before `property get q() -> int`).
- **Census:** `Conformance/NameResolutionDifferentialTests.Rosters.cs:577`: the reason named the method that sets `IsStatic` at module level; it names the maker, (f). The row of the binder stays.
- **Unseen:** nothing: each of the 13 members that the maker sets besides `Name` and `Kind`, lost at the loader, changes 6 to 29 inputs, and 11 of them, lost at the resolver, 4 to 30. The two others, type and access at the resolver, are the values it passes (@ be62c5a9e).
- **Reach:** r1006 (a setter before its getter, a private name); r1095 (an escaped name) and r1118 (halves whose access differs), both plain, restored and outside; `ModuleLoaderTests.LoadModule_SplitModulePropertyHalves_AreOneExportWithBothAccessors`, there before.

## Dropped after a trial or a verdict

158 proposals were written: A to I by part of the code, X over all of it, Z from the lists of a tool. 110 of them became a commit of their own, or two (F13, F14 in part, Z1 in part). The 48 others are here, and so are the parts of a built proposal that fell. The script that counted them compares the ids of the proposals and the work orders with those of the 115 commits up to be62c5a9e; K, K91 and R1 are commits without a proposal of that name. "Lines" is what the author counted, or a skeptic after him: an estimate, no commit's net. `Access.cs`, `Access.*.cs` and `Operators.cs` stand for `TypeChecker.Expressions.Access.cs`, its parts and `TypeChecker.Expressions.Operators.cs`. Line numbers are those of 4b5d8cd73, unless a line says "at the tip" (be62c5a9e).

**Built under another id**

| Id | What | Where it went |
|---|---|---|
| A10, C13, D18, E14, F19, H18, I7, I8, I9, X13 | comments that are false, stale or on the wrong member | K (34b0aa50b), 68 items; the roster row of I7 is K91 (be62c5a9e). Items that a candidate corrects in passing went with it: I1, F4, E7, C8, D9 |
| A11, Z5 | six public queries that nothing calls; `TypeChecker.ContinueAfterError` | R1 (1c49629cb), by the owner's rulings 1 and 2 of 2026-12-29. Five of A11's six went, and `SemanticBinding.OverridesClrBaseMember` of Z7. The sixth, `HasUnknownExpressionTypes`, has a test and stays |
| B1 | one reading of the type that a type names | E3 (0e67fe314) |
| B7 | `UnwrapNullable` is `UnwrapAllNullable` | E4 (5876bda88) |
| C4 | `ExecutionOrderAnalyzer` without fields | I1 (329cdcc91): C4 was 16 lines longer, with one method more |
| D3 | "Cannot find module" spelled once | D1 (fe6990370): 2 lines alone |
| D7, the half `StubSourcePath`; I5 | what a stub and the import chain record for nobody | D8 (cf17b20fd) |
| D10 | `ExtractNestedTypes` makes its two lists up front | D9 (2a0b8df09): 6 lines alone |
| D11, G4 | the parameter list of the loader, of the name resolver | E2 (92165fa75), all seven copies. G4's `DeclaredParameters` came in; D11's list helper did not, it gave two sites an indexed `Select` they do not need |
| F14, half (b); Z4 | the name of a builtin type has one table; arms of `GetPromotedType` that no pair reaches | H1 (1124573b9) |
| F17 | the map from type parameters to arguments | B4 (c3690692f) |
| G3 | a type's own type parameters | E1 (9ad8a8836) |
| G9, X5 | the symbol of an enum member | D16 (aa6ec59f1), in G9's home |
| G16, H16 | the backtick escape in one place | F16 (b598b0b0d) |
| H17 | "an integer type" is asked of the catalog | B14 (83ca6fede) |
| I6 | what a star import takes | D14 (429817edc) |
| X1 | the canonical module name | D5 (2b4845c04) and D6 (fa2b09553), two rules in two places; X1's private method is not needed |
| X7 | a half of a property and of an event | D15 (42c801c34) |
| X9 | an exported function with its overloads | D4 (2b3470aa0) |
| X10 | the parts of a store target | G11 (215b2abec), which also passes `TopLevel`, so five fallbacks go |
| Z1 parts 1 and 2, part 4 | arguments and a field that nothing reads | C11 (ee43deab8), H10 (583b065d8). Parts 3 and 6 are the commits Z1.3 (72b73d4c0) and Z1.6 (b276633a8) |
| Z3 | two forwarders | G13 (093069721) and B4 (c3690692f). The work order named F6 for the second; B4 took it first |

**Not built**

| Id | What | Why |
|---|---|---|
| A8 | a test in `AstPositionIndex.FindNodeAtPosition` (`AstPositionIndex.cs:43`) that is never true, 8 lines | no product code makes an `AstPositionIndex`; the server and `CompilerApi` use `AstPositionService`. So no input shows a mutant, and the class is code that only tests use (ruling 3) |
| A9 | `LocalNameAllocator.cs:117` asks for the root binding | net 0, no rule merged. 22,177 compared answers were equal, so it is no defect either |
| D7, the half `ModuleLoader._loadedModules` | a store that decides nothing | dead in value, but the recorder writes the field in every record that was searched, so identity cannot be 0/0/0. A row in `OmittedFields` grows an exemption, and a filter explains a difference away (D2) |
| D19, H19, H20, Z6 | `PackageResolver`, four methods of `ClrMemberCache`, public and internal members that only tests use | the owner's ruling 3: such code stays in this slice and one issue lists it, #3034 |
| E8 | the canonical key of a function type without its builder, 13 lines | joins no rule; on a recursive path, and with more strings when a suffix applies |
| E10 | `UserDefinedType.IsAssignableTo` in fewer tests | net 9 out of three unrelated tidyings; one test is really said twice, 5 lines |
| E11 | the current ledger owner is the top of its stack (`SymbolTable.cs:29`, `:115`, `:206`) | right as code, but the recorder writes every instance field of `SymbolTable` by name, so every input would differ. The variant that keeps the field saves 4 lines |
| H11 | the second look in the current directory (`ModuleRegistry.cs:700`) is dead | refuted by a run: in a current directory that has been deleted, `-r nosuch.dll` answers SPY0306 or crashes at the base, and SPY0305 without these lines. A change of behaviour (D1); the eight lines go with the fix of the crash |
| I4 | `IsStoreSite` is `IsStoreTarget` at the node's parent (`AsyncGuardedUseAnalyzer.cs:177`), 6 lines | no copy goes, `SkipParentheses` keeps two callers, and no program shows a mutant: the answer is asked only before a check that throws when the checker has missed a binding |
| X11 | the first definition of each dunder in a body | net 2 with the loop; the form that saves 8 lines allocates more for each type body (D8) |
| Z1 part 5 | `GetAncestorChain` without its `binding` (`TypeHierarchyService.cs:253`), which no caller passes | net 1, and no commit opens the file |
| Z7 | public members without a caller, and parts of records that are written and never read | the parts are facts (D9), the members public surface (D1). Kept but for the one that R1 took |

The questions that the finders wrote for the owner under their own numbers went the same way: EQ1 to EQ4, IQ1, IQ2, XQ1 and XQ2 fall under ruling 3; EQ5, the type parameters of the checker through E1's helper, would re-key a census row one for one, which D3 forbids; XQ3 is G17 (6438d1417), by ruling 4.

**Parts of a built proposal that were dropped or changed**

| Id | Dropped or changed | Why |
|---|---|---|
| A1 with A3 | one helper for both | in `SemanticInfo` a conflict throws, in `SemanticBinding` the first value stays |
| A2 | `symbol.Name` in the call of the gate | a null symbol would throw another exception than today |
| B2 | step three, `UnpeelProducerType` asks `IsRecognizedProducerType` | a cast in place of a pattern, 6 lines: golf |
| B9 | the third site, `ClrReferenceNoneComparandSlot` | it has asked the question a line above |
| B15 | the form without the comment on the "0" before hex digits | the reason would be lost; the comment moved along |
| C10 | the helper on `SemanticBinding`; `StructRulesValidator.cs:155` as a site | on `SemanticBinding` the emitter could call it out of sight of a scan; the validator's recursive walk would get a larger frame (D10) |
| C, one more | one setter for the module infos of an import | built and compiled by the finder: net 3 |
| D6 | a private method with four parameters | meant to avoid an allocation that does not exist |
| D17 | the import of a name (`ImportResolver.ModuleLoading.cs:542`) | a recursive method would get 16 bytes more, for two lines |
| E5 | the index asked after the `Select` (the form of trial 1 to 3) | a null list would throw `ArgumentNullException` where the base throws `NullReferenceException`. The commit asks it before |
| F5 | the form without `NoInlining` on `ResolveEvaluatedType` | the frames of `CheckTry` and `CheckTryExpression` would grow (D10) |
| F8 | `EnumerateSupertypes` as a plain method that may be inlined; as an iterator over the walk (the form of trial 1) | the first makes the frames of two recursive methods 32 bytes larger; the second allocated 48 to 112 bytes more than the commit before it for each use of a generic value as a supertype, measured on trial 1 (run 52636313411). The commit has a plain method marked not to be inlined |
| F10 | half (a), `LookupNestedTypeSymbol` asks its twin | one recursive method of 96 bytes would become a pair of 128 for each member |
| F13a | the copy in `NameResolver` | G8 (21358c959) does more there |
| G14 | with the overload of `AddError` from G7 | that overload comes later in the chain |
| G15 | half (2) as proposed | a closure for each method declaration (D8); the key is read inside the block |
| H3, H8, H9 | a LINQ predicate, a method group, no early answers | an allocation per parameter or per question (D8) |
| H4 | without `isGeneric: true` | a Python test reads the flag from the source (D3) |
| H13 | two questions for a pair of interfaces (the form of trial 1) | `GetInterfaces` ran twice: 112 bytes and not 56 for `__len__` on `Deque`, measured on trial 1. The commit asks one or two interfaces in one pass |
| H15 | without the test for null (the form of trial 1) | three public questions answer false for null at the base and would have thrown |
| X6 | an argument `fields` | a new list and wrapper for each case (D8) |

Mutants that change nothing are not repeated here: each work order named its own under "Do not count", and the measurement on trial 1 (a896a0650) found 49 of 818 equivalent (14, 17 and 18 in its three parts). The entries name those that matter.

**Comment items.** The work order for comments has 101, K1 to K101. 68 are in K and one is K91. Four went with a candidate: K17 (I1), K19 (F4), K50 (E7), K99 (C8). K98 is true since G13. 27 are left, listed below under "Comments that stay false": their lines are in files outside the 103.

**Refused before it was a proposal.** The finders listed 209 more places that they read and did not propose. Most are in the next section. The rest save one to five lines, or are held by a test: accessors over `TryGetValue` in `SemanticInfo.cs`, five `Debug.Assert`s in `SemanticBinding.cs`, three catches in `ModuleRegistry.LoadReference`, null tests that the analysis calls needless although their value comes from `null!`, parameters that are constant in the product and vary in the tests.

## Looked alike, and are not the same rule

Do not propose these again without new evidence. The cited lines were looked up at 4b5d8cd73 for this file. What tells a pair apart is the finding of the finder, the skeptic or the builder; "Reading" marks a point for which no program and no comparison was run. The lists in `notes-plan-961087-candidates.md` and `notes-plan-273798-candidates.md` still stand.

**Facts**

- **Merge of `SemanticInfo` and of `SemanticBinding`** (A1, A3). A key with two values throws `SemanticInfoMergeConflictException` in the first and keeps the first value in the second. The loop over `_codeGenInfo` (`SemanticBinding.cs:642`) has a third rule: an entry without a layout gains the one recorded later.
- **`FindSymbolByDeclaration` and `Symbol.IsDeclaredAt`** (`SemanticInfo.cs:2975`, `Symbol.cs:215`). The first compares name, line and column, the second the span, and line and column only without one.
- **The two gates of a frozen store** (`SemanticInfo.cs:760`, `SemanticBinding.cs:149`). Another text of the operation and another key. Reading.
- **"Is a `@test.fixture`"** (`SemanticInfo.cs:3603`, `:3606`, `CodeGen/RoslynEmitter.TestFixtures.cs:46` against `Validation/DecoratorValidator.Tests.cs:278`). The last does not ask for a bracket attribute: `@[test.fixture]` on a method gives SPY0448 beside SPY0495.

**Types**

- **The declaration behind a type** (E3). `Access.cs:2076` and `Access.Calls.cs:1557` fall back to the builtin's definition; `TypeChecker.TypeDenotingReceiver.cs:272` and `TypeChecker.Expressions.cs:423` to a look-up by name; `TypeChecker.Statements.Patterns.cs:18` and `Sharpy.Lsp/Handlers/TypeDefinitionHandler.cs:221` unwrap first; `ExceptHandlerReachability.cs:228` wants the type arguments too. `SemanticType.DeclaringSymbol` (`SemanticType.cs:216`) is null for a constructed generic and set for a union. Reading.
- **Unwrapping** (E4). `UnwrapAllNullable` takes off every `T | None`; `CoercionPossibility.Unwrap` (`CoercionPossibility.cs:146`) takes off `T?` as well; `SemanticType.UnwrapNullable()` one layer. `x: list[int]?` with `x[0]` tells the first two apart: it is refused, and would not be.
- **`TypeUtils.IsNumeric` and `PrimitiveCatalog.IsNumeric`** (E13). The catalog falls back to the name (`PrimitiveCatalog.cs:137`), so a .NET type that is called like a primitive would be a number. `IsSharpyInteger` is `int` and `long` only, `IsInteger` every width.
- **Equality of types** (E6). `GenericType`, `FunctionType` and `TupleType` compare element by element, the four that E6 joins by their key. One helper for the three would add a frame for each level of nesting (D10).
- **What unequal counts mean** (B4). Cut short at `TypeResolver.cs:1220`, two sites of the overload code and the struct validator; null in the walker; the type unchanged in `CloseOverReceiver`; the binding as written at one call site. SPY0224 refuses a wrong count first, so on trial 1 no program showed a caller without its own test; the tests stay.
- **Symbols of a type parameter** (E1). `TypeResolver.cs:1202` and `:1249` set the access level and no declaring type; `GenericTypeInferenceService.cs:807` has no positions. `TypeChecker.Definitions.cs:149` makes the same symbol as E1's helper and stays for its census row. Reading.
- **`TypeSubstitution` and `SemanticTypeWalker`.** The walker drops flags and names that the substitution keeps. Reading.

**Inference**

- **`__iter__`** (B2). For a declared type `TypeInferenceService.cs:1615` reads the type's own methods; for a generic host (`:1533`), for `__reversed__` and for `in` the base chain is walked. `reversed(Further())`, where only the base declares `__reversed__`, shows it.
- **`IterationMembershipElement`** (`Operators.cs:1588`). It leaves out only an unknown element, not `None`, and has refusals of its own. `SynthesisAnalyzer.cs:179` states a rule over annotations, before any type is resolved, and gives rows of a base list.
- **The overloads of a dunder** (B13). `Access.Calls.cs:1989` asks the protocol table first and skips an empty list; `OwnOverloads` asks the operator table first and does not look at the count.
- **`??` with an optional and with a nullable left side** (B10). An optional left keeps its type beside an assignable nullable or optional right, a nullable left beside a nullable right only: `a: object | None` with `b: int?`.
- **The text of an integer literal** (B15). `CodeGen/RoslynEmitter.Expressions.cs:809` parses into `ulong` and throws on overflow. The evaluator and the classifier differed on digits outside the radix; the lexer refuses those (SPY0009, SPY0010).

**Codegen info**

- **An interface and a class** (C2). An interface computes no synthesized interfaces and passes no name of its own: `interface IShape` may have `def i_shape`.
- **The three walks over declarations** (C1). `FindMemberPosition` has no arm for a union or a delegate, so a report about those has no position today; `DeclarationPosition.Of` would give one. `DetectModuleLevelCollisions` (`CodeGenInfoComputer.cs:1768`) switches on the statement as it stands, `DetectLayoutSeedCollisions` (`:1970`) on the unwrapped one. A union case (`:1594`) is no arm of `Of`.
- **"Static"** (`CodeGenInfoComputer.cs:970`, `:1009`). The first leaves bracket attributes out, the second does not. Reading.
- **The operators of a constant** (`ConstEligibility.cs:686`, `:821`). Two sets: the first has multiplication, division, power, order and identity, the second does not.
- **`IsGenericHost`** (C12). It is asked of the declaring type, not of the type: `Box[int].make()` on a generic class at module level is no nested case.

**Imports**

- **The module that takes the place of a failed import** (D1). `IsErrorRecovery` is true for the three plain imports and for a from-import whose module is not found; it is false for a from-import of `namedtuple`, `__future__`, `typing` and `dataclasses`. The caller passes it.
- **An export with its overloads** (D4). The functions of `asyncio` have no list of overloads, and a re-export writes the symbols only. The second is a defect (`from reex import f` with two `f`), and the helper would mend it.
- **Two spellings of a module's name** (`Shared/ModuleIdentifiers.cs:133`, `SharpyModuleName`, against `ComputeCanonicalModuleName`, D5). The first is relative to a source root and answers `module` for an `__init__.spy` in it; the second climbs while a directory has an `__init__.spy`. Reading.
- **`TryResolveInDirectory` and the relative import** (`ModuleResolver.cs:299`, D6). Another log text, and no canonical name in the first.
- **Re-exports and from-imports** (`ImportResolver.Symbols.cs:22`, `ImportResolver.ModuleLoading.cs:451`). The loop over re-exports has no fallback to Pascal case, no test of visibility and no case for a stub.
- **`StartsWith("_")`** (D14). `Shared/AccessLevelConventions.cs:35` asks for an access level and `Discovery/Caching/OverloadIndexBuilder.cs:530` for accessors of .NET; neither asks what a star import takes.
- **The export in Pascal case** (F3). `LookupModuleFunctionOverloads` (`Access.Calls.cs:1538`) tries it for every module, not only for .NET ones; `ImportResolver.ModuleLoading.cs:481` works on another table; `CodeGen/RoslynEmitter.Expressions.Access.cs:1353` returns the key.
- **A stub and an ordinary export** (D9). A stub exports six kinds of type. A function, a variable, a property or an alias in the list would bind a ring that is refused today.

**Makers of symbols**

- **A function of the resolver and of the loader** (X2). The return type is unknown in the first and converted, or none, in the second; the access of a module function is public in the first and by its name in the second. The helper takes both as arguments.
- **A `def` in a body** (`TypeChecker.Definitions.cs:179`). Private, no key, no file, no deprecation: not X2.
- **`IsLateBound`** (E2). Only the name resolver sets it. A late default through an aliased import printed the right value (run by the finder), so no program shows the omission.
- **`IsStatic` of a property's half** (D15). The resolver also counts an accessor without `self`, the loader only `@static`: `from lib import C as CC`, then `CC.total`, is SPY0290.
- **Variables of a module and fields of a union case** (X4). Other facts than a field of a type body. Reading.
- **Constructors** (D12). An interface and a union record none.
- **The type symbols of the kinds.** Bases, constructors, overloads and deprecation differ, and the common part is init-only, so sharing it costs a clone and a second identity.

**Type references**

- **The escape gate** (F16). `TypeResolver.cs:459` answers null for a bare name that meets an escaped declaration; the four merged sites answer the registry's type.
- **Defaults of type parameters** (F4). `NameResolver.FillTypeParameterDefaults` works on annotations in the first pass, `GenericTypeInferenceService.cs:178` inside the loop of an inference.
- **The type arms and the function arms of a generic reference** (F1). Receiver, extra store and result differ between the three type arms.
- **`_clrTypeBridge`** (`GenericReferenceResolver.cs:141`) and the bridge of the type resolver. Each has its own symbol cache, so joining them changes the identity of symbols. Reading.
- **`LookupNestedTypeSymbol` and `LookupNestedType`** (`GenericReferenceResolver.cs:1113`, `TypeResolver.cs:662`). The second also reflects over nested .NET types.
- **`WrapModifiers` and `ConvertAnnotation`** (`GenericInstantiationWalker.cs:534`, `:501`) against the resolver. The order of the modifiers differs, and the walker answers differently for a function type and for `Optional[T]` as the argument of a base: cells of #2943.
- **`ResolveDefinition`** (`GenericInstantiationWalker.cs:434`) against `ProtocolMembership.cs:181`. The second also tries Pascal case and a look-up by any case. Reading.
- **What an alias without a body means** (F6). The alias judge and the generic arm give unknown in silence, `ExpandTypeAlias` reports. A symbol cache restores such an alias, so a warm build can reach the report. Reading.
- **`auto` and `Self`** (`TypeResolver.cs:296`, `:308`). They store their type even while the cache is suppressed.

**Name resolution**

- **The bases of a class and of a struct or an interface** (G5). A class admits one class, says "Base type" and writes a base reference.
- **A ring of interfaces** (`NameResolver.cs:293`). The walk compares names, not symbols: `interface Shape(lib.Shape)` is SPY0288. That is #3006, no simplification.
- **A taken name** (G6). A function admits overloads and has its own refusal (`NameResolver.Members.cs:86`); a module property may have a second half (`:645`).
- **Reports without a span** (G7). SPY0355 and SPY0212 have none, the second on purpose: a reader prefers the span to line and column.
- **A type alias at module level and in a body** (`NameResolver.Members.cs`, `TypeChecker.Utilities.cs:2980`). The same three texts, in another order, and the second reports only where the first does not.

**Registries**

- **`CreateTypeSignatureFromClr` and `CreateTypeSignature`** (`BuiltinRegistry.cs:952`, `OverloadIndexBuilder.cs:753`). A probe over the signatures of `StringExtensions` gave other answers for arrays, constructed generics and tuples: #3007.
- **Readers of a Core attribute** (H3). `OverloadIndexBuilder.cs:448` and `:494` cast the argument and fall back to the namespace. Reading.
- **`Invoke` of a delegate** (H2). `ClrTypeBridge.cs:350` maps with the bridge itself and its shared cache.
- **The kind of a discovered type** (H2). `CachedModuleDiscovery` takes it from a recorded string, not from the .NET type.
- **`HasClrProtocol`** (H13). `__contains__` also tests the type itself, `__len__` does not: `len(r)` over `r: ICollection[int]` is SPY0320.
- **`sorted`** (H14) answers a list, the others of its group an iterator.
- **`tuple`** (H4) is generic without a generic definition, and gets its one parameter from the flag.

## Seen, and left for a later pass

This is the last slice, so nothing here has a next one. "Checked": the code was read at be62c5a9e for this file; line numbers in this section are those of the tip where they say so.

**Code that does nothing in the product.** No input shows the first four; each was a mutant that the complete record of trial 1 (a896a0650) missed.

- Checked: the second source of `FindSymbolByDeclaration` (A4; `SemanticInfo.cs:2782` at the tip), the values of `_identifierSymbols`. Whoever writes that table records a reference too, so a hit there is a hit in the first source; only a name without a span is not. A unit test holds it now, `SemanticQueryTests.ASymbolIsFoundByNameLineAndColumn`.
- Checked: the operator half of `OwnOverloads` (B13; `TypeInferenceService.cs:1590` at the tip). It is asked for `__getitem__` and `__setitem__` only, and nothing files those as operators: not the declaring build, not the cache, not discovery.
- Checked: the unwrapping in `FindMemberPosition` (C1; `CodeGenInfoComputer.cs:1846` at the tip). The parser alone makes a `DecoratedStatement`, and never around one of the eight kinds of this switch.
- Checked: the reset of `_hasSweep` (C11; `CodeGenInfoComputer.cs:95` at the tip). The one caller in the product (`TypeChecker.cs:812` at the tip) makes a computer for each module and calls it once.
- Checked: the fallback of `ImportFacts` to the computer's own binding (`CodeGenInfoComputer.cs:25` at the tip). Only unit tests build the class without one.
- Checked: `ModuleLoader._loadedModules` (D7), `SymbolTable._currentFunctionScopeId` (E11) and the parameter `binding` of `GetAncestorChain` (Z1 part 5). The first two are written into every record of the recorder, so a pass that wants them needs a filter that it declares.
- Not proved: `canEnter` in `InterfaceInstantiationGate.cs:66`. Both routes look global.

**Code that only tests use.** Issue #3034 is open and lists it: 62 members and classes, about 1075 lines, counted at 4b5d8cd73, among them `PackageResolver`, `SymbolSet`, `AstPositionIndex`, `SymbolTable.MergeFrom` and nine members of `TypeUtils`. `SymbolTable.MergeFrom` comes first there: its six tests hold a copy of the merge in `ProjectCompiler.Phases.cs`, not the one that runs. Four public members have no caller at all: `SymbolTable.Remove`, `GetVisibleSymbolsOfKind`, `ScopeDepth` and `SymbolMemberList.Exists`. `ITypeInfo` and part of `IGlobalSymbolTable` have implementations that are used and rows that are not. All of the public ones are the owner's.

**Still spelled twice inside `Semantic/`**

- Checked: the near miss of a name, by hand at two more places (`ImportResolver.ModuleLoading.cs:376` and `Operators.cs:1505` at the tip). The commit D17 says why. The keyword spelled as in .NET (`Access.Calls.cs:3480` at the tip) always has a suggestion.
- Checked: "the recorded type, or the symbol's own" in `Validation/StructRulesValidator.cs:155` (C10 says why).
- Checked: the parts of a store target are one list now, but it stands in a validator (`InitializerCycleValidator.StoreTargetParts`); four other files, one in `Services/`, ask it. `Shared/` would be the place. Reading: a conformance test on that file has to be looked at first.
- Checked: `ModuleLoader.IsExportedCompileTimeConst` and `ExportedConstantLookup` (`ModuleLoader.cs:235`, `:245` at the tip) share a look-up; about 4 lines, and merging them hides which one accepts a const that is not folded.
- What slice 3 left in the `TypeChecker` files: see the leads below.
- Reading: `TypeChecker.DefineTypeParameter` against E1's `DefineTypeParameters`; it needs the owner's word for a census row.
- Reading: `MarkNamespaceSiblings` (`CodeGenInfoComputer.cs:181`) could ask `TryGetNestedDeclaration`; a totality test pins its switch.

**Comments that stay false or stand on the wrong member.** Read in the work order for comments and looked up again by its old text at be62c5a9e. But for the first two, all are in `TypeChecker` files or in `Shared/`, outside the 103 files. The three that slice 3 left by name were taken.

- Checked: `ConstEligibility.cs:373` says that a field const "reaches no such arm" of the checker. It does: `TypeChecker.Statements.cs:1026` at the tip folds it, and the comment there says so. What is left for `EnsureFolded` is a read of a later const. This one is inside the 103 files; it was seen while the mutants were measured, after K was written.
- Checked: `.claude/agents/semantic-expert.md:136` still names a "Promotion priority system (0-100 scale)". `GetPromotionPriority` went with H1 (1124573b9); the order is `WideningRank`. Corrected by the plan's T8.
- False or stale: `TypeChecker.cs:172` ("No consumer yet"), `:289` ("Names" of symbols), `:497` (a `<para>` never closed); `TypeChecker.Definitions.cs:1779` and `Access.Calls.cs:923`, `:5729` and `TypeChecker.Statements.Patterns.cs:901` (line numbers that moved); `Access.Calls.cs:362` (names `ConstructorReferenceOf`, which does not exist); `Access.Calls.cs:1087`, `:2343`, `:2443` and `Access.cs:880` (`CheckCall` for `CheckFunctionCall`); `Operators.cs:3012` ("this helper has no caller yet"); `Shared/BuiltinNames.cs:115` (the erasure of a bare collection).
- On the wrong member, or beside a second summary: `Access.Calls.cs:2801`, `:3540`, `:3938`; `Access.cs:2336`; `Access.Calls.Construction.cs:380`; `Access.Calls.Overloads.cs:1034`, `:1598`, `:2433`, `:2923`; `TypeChecker.Statements.Patterns.cs:1426`, `:1430`, `:1649`; `TypeChecker.Utilities.cs:722`, `:872`; `Shared/NameCasing.cs:57`.
- XML that does not parse: `TypeChecker.Utilities.cs:1444`, `:1454`.
- In tests, stale before this slice: `QualifiedBareSpellingConformanceTests.cs:62`, `:96`, `:375`, `:945`, `ModuleLoaderTests.cs:81`, `NestedClrTypeSymbolIdentityTests.cs:21`, `SymbolFactMirrorConformanceTests.cs:564` (names `RecordModulePropertyAccess`; noted on #2458).

**Seen in other directories**

- Checked: `CodeGen/` has copies of six rules that now have a home: `RoslynEmitter.Statements.Assignments.cs:595` (E3), `RoslynEmitter.Patterns.cs:857` (C12), `RoslynEmitter.cs:1414` (C10), `RoslynEmitter.cs:1475` (the resolved path of a from-import), `TypeSyntaxMapper.cs:1030` (F13a) and `RoslynEmitter.Expressions.Access.cs:1353` (F3). They stay: `EmitterCarrierOnlyConformanceTests` does not admit the helpers there, and a helper that hides a read would blind the count of what the emitter reads.
- Checked: `Pretty/UnparseVisitor.cs:177` and `Lowering/LoweringPass.cs:657` at the tip list the decorators of the same ten kinds. For anything else the first answers `default` and the second an empty array.
- Checked: `Pretty/UnparseVisitor.cs:853`, `:871`, two operator tables.
- Reading: `Discovery/` maps a .NET type to a signature in two ways (#3007).
- Reading: `Project/SymbolSerializer.cs:846` restores an alias without its body, and a stub, with fewer facts than the loader gives. The defects of a warm build and of a ring that were met on the way are in #3008 and on the trackers.
- `DualWriteAssertions.AssertVariableTypeConsistency` (`DualWriteAssertions.cs:148`, inside the slice) walks the global scope only, where no module's variables stand: it checked no variable and no field in the builds that a skeptic counted at 6cfe47c62. A guard that checks nothing, not a copy.

**Measured, and not explained**

- The inherit phase alone is 0.7 to 1.8 % slower, 2 to 3 ms over 685 fixtures (be62c5a9e against e8885c4ac, run 52851698779). Nobody looked for the commit. The semantic phases and the whole are not slower.
- Twelve recursive methods have a larger frame than at the base (run 52851685413); no kind of nesting is less deep for it.
- Seven ring shapes give no answer at the base and none at the tip.

**Defects.** None is repaired here. They are in #3005 to #3008 and in comments on the open trackers that the pull request of this plan names.

## What became of the leads

Every lead of `notes-plan-273798-candidates.md`, section "Seen for slice 4 and the rest of Semantic/", in its order, then what the verification of slice 3 left by name. Places are as that section cites them, at the base of slice 3 or cee9eaa5f. "Left" means: looked up at be62c5a9e and still there.

**One rule in several files**

| Lead | What became of it |
|---|---|
| five loops define a type's parameters, `NameResolver.Declarations.cs:160` and four more | E1 (9ad8a8836). `TypeChecker.DefineTypeParameter` stays apart, for its census row |
| one parameter list, `NameResolver.Members.cs:15`, `:124`, `NameResolver.Declarations.cs:364`; `ModuleLoader.cs:277`, `:1001`, `:1093` without `IsLateBound` | E2 (92165fa75), all six and one in the checker. The omission was asked first: no program shows it, and the flag stays an argument that only the name resolver passes |
| the escape gate, four places, and PX.3 | F16 (b598b0b0d). At the two sites of PX.3 the gate is the shared one; the rest of PX.3 was not proposed again |
| `OperatorReceiverSymbol`, a type to its symbol, ten copies and `TryResolveDestructuringHead` | E3 (0e67fe314), `TypeUtils.DeclarationOf`, with `TryResolveDestructuringHead`. The copy in `CodeGen/RoslynEmitter.Statements.Assignments.cs` is left |
| the map from type parameters to arguments, five places | B4 (c3690692f), fourteen loops. What unequal counts mean stays with each caller |
| `dict(a=1)` beside `ExpectedElementTypes` (`Access.Calls.Construction.cs:440`) | left: nobody proposed it. It reads the second argument of an expected `dict`, in two lines |
| `ReportOptionalProtocol` and `ReportStrictOptional` | left, both outside this slice's files. The same text and code, but one is a validator's and takes a line and a column |
| `TypeUtils.UnwrapAllNullable` and `TypeInferenceService.UnwrapNullable` | E4 (5876bda88) |
| `SemanticType.cs:815`, the loop of `GetVariadicIndex` | E5 (f2fb1639d), `FunctionType.VariadicIndexOf` |
| the three refusals of a type alias, and `RegisterScopedTypeAlias` | refused by the finder: another order, and the second reports only where the first does not. The first of the three texts in `NameResolver` comes from G6 (39c7c31b6) now |
| the parts of a store target, `FunctionBlockBindings.cs:151`, `Services/ReplSession.cs:540` | G11 (215b2abec). Left, lines @ be62c5a9e: `IsElementOf` in `AsyncGuardedUseAnalyzer.cs:279`, the same four kinds, inside this slice; `DeclareTarget` in `Validation/LocalNameCollisionValidator.cs:189`, `TargetBindsName` in `TypeChecker.Statements.cs:1566` and `FirstInvalidAssignmentTarget` in `TypeChecker.Utilities.cs:2199`, a tuple and a star only, outside it. No output differs: the parser turns a list and a parenthesis into a tuple or the name |
| `EnumSymbolOf` and `IntBackedEnumOf` | B6 (c99042c63), with `IsEnumType` |
| the synthetic module of a .NET namespace, `TypeChecker.Expressions.cs:1521`, `Access.cs:3564` | left: 5 lines, other names and paths, both in `TypeChecker` files |
| "Did you mean", eight places | D17 (fd444eb90), and F2 (dad67d1e8) for the two in `GenericReferenceResolver.cs`. Left: the import of a name (a recursive frame) and the keyword spelled as in .NET |
| `ComparisonOperatorText`, `AssignmentOperatorText` in `Pretty/UnparseVisitor.cs` | left: outside `Semantic/`. Nobody proposed it |
| `UnparseVisitor.cs:177` against `LoweringPass.DecoratorsOf` | left: outside `Semantic/`, and the answers for other statements differ |
| `NameResolver.Declarations.cs:670`, a list of the type kinds | G17 (6438d1417): the switch is gone, the record of the nested declaration has the list |
| `CodeGen/RoslynEmitter.Patterns.cs:857` and `IsNestedUnderGeneric` | the checker's copy went with C12 (594a02513); the emitter's is left, a conformance test keeps it out |
| `SynthesisAnalyzer.cs:179` and `IterationMembershipElement` | dropped: not one rule, see above |
| `NamesSameDeclaration` for `GenericReferenceResolver.cs` | dropped: the finder found no comparison of two declarations in that file |

**One file**

| Lead | What became of it |
|---|---|
| `GenericReferenceResolver.cs:192`, `:216`, `:286`, `:349`, `:429`, a type stored before a return | F1 (a44e2ef6f): five stores go, `CheckExpression` stores the type last on every route |
| `:319-325`, a third Pascal case rule | F3 (3915903d8), `ModuleSymbolExtensions.TryGetExport` |
| `:1273-1283`, a membership loop | F10 (77f66f021) |
| `:470-480`, `:1063-1074`, two absent-member reports | F2 (dad67d1e8), with a third |
| `ConstEligibility.cs:307-311`, `:342-346`, one call; `:812-813`, an overload that passes null | C7 (cb4444bc7) |
| `ConstEligibility.cs:864-868`, a rule of `ConstantPositionValidator` too | C10 (5224fa535), `TypeUtils.VariableTypeOrOwn` |
| `SemanticInfo.cs:1885`, an arm for a type that no expression has | A6 (b297208e2), proved for each route |
| `TypeChecker.ContinueAfterError` | R1 (1c49629cb), after the owner's ruling of 2026-12-29 |

**Questions of behaviour, no simplification.** The owner's rule for this slice is "No behaviour fix, however small", so all are left.

| Lead | What became of it |
|---|---|
| `TypeInferenceService.cs:645` walks the bases without the binding | left. A skeptic ran a program near it: `class Der(Base)` with `Base` from a re-exporter that sorts after the main file, `Der() + 1`, is SPY0222 at 6cfe47c62. That this walk is the cause was not traced |
| `TypeSubstitution.cs:64-74` drops a function's flag and a tuple's names | left, still not run |
| `_bclGenericMethodMemo`, keyed by symbol and member | left, still not run. The cache of binary operators beside it does confuse two types of one name: #3006 |
| walks over `BaseType` without a visited set, six places | left, all six. A finder read that a cycle in source loses its base edge at name resolution; other ways to close one were not run |
| `Access.cs:262`, `:2483` compare the qualifier with its parentheses on | left (`:259`, `:2461` at the tip). Near it a static read through a parenthesised name, `(P).y`, is SPY0908, run at b762794e2: a cell of #2414 |

**Left in the 27 `TypeChecker` files.** These files belong to slices 2 and 3; this slice opened them only as callers of its helpers.

| Lead | What became of it |
|---|---|
| `RefuseExpression` at two sites of `Access.cs` | left (`:131`, `:352` at the tip) |
| reports at a keyword argument, `kwarg.Span ?? kwarg.Value.Span` | left, seven places at the tip |
| fields saved and restored by hand in `TypeChecker.cs` and `Access.Lambdas.cs`, `CheckFunction` | left. F5 (f9545df54) did the same for the type resolver |
| `ClearExpectation` never reads its argument | left |
| `ValidateCallArguments` asks for the variadic parameter twice | left; the second question is `FunctionType.VariadicIndexOf` since E5 |
| arms not reached from source; `allowConstantConversion` | left, not looked at |
| one binder for captures; one for `assert_raises` and `with ... as` | left: the owner's, beyond D3 |

**Comments**

| Lead | What became of it |
|---|---|
| `TypeChecker.cs:171-174`, `:289-291`; `Operators.cs:3319` | left, see above |
| two summaries on one member, fifteen places | the two in `SemanticInfo.cs` and `Operators.cs:618` went with K (34b0aa50b); the others are left, listed above |
| `TypeChecker.Utilities.cs:787-797` over `HasRemoveNoneFact` | left |
| `Access.Calls.cs:833-834`, a type-erased test | K (34b0aa50b) |

**Left by name when slice 3 was verified** (`plan-273798.md`: three stale comments and an exemption)

| Lead | What became of it |
|---|---|
| the comment on `IsDeclaredBy` | K (34b0aa50b) |
| the comment on `CloseGenericCall`, three steps or four | K (34b0aa50b) |
| the summary of the constant-overflow check | K (34b0aa50b): moved to its member, and the two shifts added |
| `StoreSeamConformanceTests.cs:79`, an exemption for a method that does not exist | K91 (be62c5a9e), with a mutant that the row let through |
