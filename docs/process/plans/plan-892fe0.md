<!-- Verified by /verify-plan on 2027-01-01 @ 184031bb3 -->
<!-- Verification result: NEEDS REVISION -->
<!-- Adequacy: CELL -->
<!-- Scope: ONE-GROUP · Generator: built-first -->

# P21b — bindings: `var`, an immutable `let`, the keyword walrus

## Context

#1974 step 5 of "In what order" (`docs/design/semantic-model.md`), as the owner fixed it on 2026-12-31 (#1974 comment 8266866708; the four follow-ups of 2027-01-01 are comment 8269354313): step 5 only, module-level `let` emitted as today, class-body `var`, and of the six issues #2144 (walrus, per-binding and `out` cells), #2125 and a pin for #2150. The codemod is the next plan, P21c the one after.

## Current State

Measured @ c24da1c80 with the built `sharpyc` and in process.

- `var` is an identifier: `var x = 1` is SPY0103, `(var x := e)` SPY0104, `(let x := e)` SPY0100. A module `let` is SPY0340.
- A `let` is written again by its own function in every store form (stage 0, `store`); from another function it is SPY0225.
- Definite assignment goes by NAME: `[m for v in xs if (m := f(v)) > 0]` is refused; an unassigned `x: int` in a block prints 0 when an outer `x` is assigned (silent); `out x` assigns nothing.
- `x: int = 1` twice in a module runs with the first value (#2125).
- `sum(v for v in [1, 2] if store(out v))` loses the store (silent; the list form keeps it).
- #2150: 140 of 140 cells call the local.

A throw-away prototype of D1 to D9 (24 files, +403/−128; not on this branch) passes all 1,932 stage-0 tests with an empty allowlist. Over 6,942 units (fixtures, probes, spec blocks, spy stdlib and tests; 4,241 compile) it changes no generated C# and refuses 17 units: the 16 under Testing Strategy and, wrongly, probe r1020 (D6).

## Scope

- **Group:** P21b — bindings (chores riding along: none)
- **Tier:** full (a, b, c: rulings, a generator, the seam is `Semantic/`) — charter §3.22 and `--full`
- **Alone:** no — no corpus C# changes (A9); new programs only
- **Gates:** 1
- **Filing:** cells outside the contract go to the findings ledger; the lead files by class (contract §10)
- **Override (scope):** owner 2026-12-31, #1974 comment 8266866708: two plans and two gates for charter row 19's "one plan 21b"
- **Not here:** the codemod; P21c (bare first binding, write-through, `global`/`nonlocal`/`auto`, #2144's `nonlocal` cell); class-body `let`; `static readonly`; #2148, #2155, #2361, #2425, #2858, the rest of #2844, #2153's emitter half. None is needed: the prototype has none.

## Defect Class

- **Violated contract:** a declaration's keyword decides whether its binding may be written again, and every read, store and assignment question is asked of the BINDING the checker bound, never of its name.
- **Meta-class:** two answers to one question (name against symbol) → **standard cure:** one recorded fact, one seam, a generated matrix.
- **Known member cells:** #1974, #2144, #2125; #2150 (fixed, unpinned)
- **Sibling cells this plan must also cover:** none; see Generator.
- **Lane / reach:** silent-wrong, false-refusal · program; **fidelity-scope row:** ruled, #1974 (`var`, `let` have no python twin)
- **Standing harness that should have caught it:** `BlockScopeRedeclarationMatrixTests` knows neither a second store to a `let` nor a connective; its axes are reused
- **Generator:** stage 0 `KeywordBindingMatrixTests` @ 17c2e672b: 1,930 cases in 11 families, 12 known-red rows, one per class and outcome (#1974 8, #2144 3, #2125 1). Excluded, with reasons in the code: typed `out` under `nonlocal` (SPY0623, R-KX), and three groups the code marks as awaiting the owner, all ruled since: a same-scope `const` in a function (Q1), `out var x` (Q2), a keyword walrus outside a function (Q3).
- **Owner rulings:** comments 8266866708 and 8269354313; R-TN, R-TQ, R-TR to R-UH, R-SQ, R-TH, R-CY, R-BM, R-UE

**Ruled 2027-01-01** (comment 8269354313):

- **Q1.** In a FUNCTION, `const x` over a `let`, `var`, `const` or parameter of the same scope, and `let` or `var` over such a `const`, shadow: the later declaration is a new name. Today SPY0908 (CS0128, CS0136) or SPY0225. The ruling changes the 96 `BlockKinds` cells that pin `let` over a same-scope `const` as SPY0225. Module scope stays refused (#2125). T9.
- **Q2.** `out var x` is accepted: a fresh local that can be written later. T4.
- **Q3.** A keyword walrus in a module-level value, a class-body value or a parameter default is refused (SPY0704). The bare walrus there stays until P21c. T11.
- **Q4.** `allowlist_rows_outside_seed` may be 811 (799 in use before, 12 added). This plan removes all 12 and lowers the limit in the commit that removes the last one. T11.

## Adversarial Review (pre-mortem)

- **Alternative root cause:** a walrus' lost assignment could be the CFG's, not the analysis'. It is both: the walk in D5 cures all but reads in a nested `def`, which the CFG does not hold.
- **Alternative layer:** none lower; keywords and scopes are the language's own.
- **How the fix could be inert:** `let` is recorded in five checker sites (six with the walrus) and two symbol factories. One missed leaves one spelling mutable; the `store` family has a case per spelling and route.
- **Before/after by direction:** the 16 refusals under Testing Strategy; `run`, not `emit`.
- **Blast radius:** Compiler, LSP (`IsLet` readers), Cli (REPL), Stdlib.Tests (`np.var(`), incremental cache, formatter, tmLanguage.
- **Generated artifacts touched:** none may change (A9); keyword tables in docs.

## Design Decisions

All are rung "language": no library surface can carry a keyword or a scope. **No new `SemanticInfo` table** (pin 90 stays).

- **D1. One introducer kind.** `enum Introducer { None, Let, Var }` replaces the `IsLet` boolean on `Assignment`, `VariableDeclaration` and `ModifiedArgument`, and is new on `WalrusExpression`. A reader that asks "does it introduce" tests `!= None`; one that asks "is it immutable" tests `== Let`. Predicate: no `IsLet` is left on a syntax node.
- **D2. `var` is a hard keyword** (R-UA), escaped by backticks, legal after a dot like every keyword (`np.var(`, 2 corpus files). In a class or struct body, `@static` included, it parses to the keywordless field's node and nothing downstream may tell them apart. `var x: T` without an initializer parses wherever the keywordless form does and means the same. Unannotated `var x = e` or `let x = e` in a module or type body stays refused, with a message that asks for the type.
- **D3. `let` is a fact of the symbol.** `VariableSymbol.IsLet`, set where the symbol is made (checker, `NameResolver`, `ModuleLoader`), replaces the checker-private `_letBindings`; it is serialized, and the cache schema goes 43 → 44. Every store asks the ROOT binding: the one arm in `TryRefuseStore`, the crossing and declaration arms that exist, a typed inline `out x: T`, and a new walk over member targets for `lib.x` (assignment, augmented, tuple leaf, `out`/`ref`). All are SPY0225, "assigned once; declare it with `var`" (R-GV B10; R-UG's code). An escaped `` `x` `` and `x` stay two names (probe r819).
- **D4. A module `let` keeps today's lowering** (owner): `ModuleLevelValidator` stops refusing the annotated form, nothing else moves. C# consumers can still write it; the spec says so.
- **D5. Definite assignment is one walk, keyed by binding.** Key: name and root binding of the recorded symbol (`GetRootBinding`). One in-order walk over the CFG both credits and judges, with when-true and when-false states (C# §9.4.4): connectives, `not`, parentheses, conditional expression, comparison chain, comprehension and generator filter → later clause → element. `out` assigns, `ref` reads; a `try` expression and the arguments of `?.` credit nothing after them. A closure's read is accepted if the binding is assigned where the closure is made, or on every path of some block; the CFG builder records a nested `def` at its place in its block (`BasicBlock.Definitions`), read by this analysis alone. A read with no recorded symbol (already SPY0200) is judged by a declaration of its spelling in an enclosing block, which keeps the pinned SPY0200 + SPY0600 pair of `scoping/later_module_read_top_bare_2425` (the prototype lost it). Predicate: nothing else in the analysis is keyed by a bare name.
- **D6. #2125:** a second module declaration is SPY0204 where the checker makes its extra symbol today. A builtin (no source position) is not a first declaration. Neither is a module variable of generated code: `ProjectCompiler.Generators.cs` resolves it with no file path, so `DeclaredModuleVariable` does not know its own symbol and the checker makes a second one. The prototype therefore refused every one of them (probe r1020, and any other name); passing the target file to `ResolveNames` cures it, and a second declaration in generated code is still refused.
- **D7. The keyword walrus** is spelled `(let x := e)` / `(var x := e)`, with its own parentheses (the ruled spelling; relaxing it later only adds). It introduces, never rebinds. A header scope is pushed for an `if`, each `elif` and a `while` ONLY when that test holds one, so every other program keeps its C#. Lowering marks the statement; the emitter opens the hoist sink the mark names. An `elif`'s scope covers its own test and what follows (R-UC). A bare walrus in the same test still binds outside.
- **D8. `while`** declares the name inside the loop, fresh per pass. Its `else` may read it (R-UC), so the last pass's value is copied out before the exit and declared again in the `else`. The one shape a copy could get wrong, a test that captures a `var` name the `else` writes, is a case of T10.
- **D9. A generator clause whose filter stores** (walrus, `out`, `ref`) lowers with all that follows it into one `SelectMany` lambda, so the store and its reads share a scope, still per element and lazy. Other generators keep the LINQ chain. Only then does SPY0704's target half retire; its iterable half stays.

## Implementation

**Rosters that go red by design** (the prototype's run of `Sharpy.Compiler.Tests`, stopped after 46 minutes before its end, so the list may be short; each is updated in the task that moves it, with its reason): `SymbolFactMirrorConformanceTests` (`IsLet` travels), `BindingKindRoster_VariableFlags_MatchReflection` (12 → 13), `ScopeKindRosterTests` and `LocalConstructRoster_EveryBlockFamily_IsMapped` (three header scopes, 20 → 23), `DispatchSiteInventoryTests`, `N6LookupCensus`, `ReadPositionRoster_StatementSubclasses_MatchModuleLevelValidator`, `LetPositionRefusalTests` (module × annotated), `KeywordRosterTests`; `LexerTests` tokenizes `my-var` and needs another name. `RequiredIrCoverageTests` and `GenerateExpressionReentryTests` follow the two respelled fixtures. In the name-resolution differential, rule S2's 21 cells refused SPY0600 (#2144) agree with python, and the row `seed/A12` is stale: delete it.

### Phase 1: definite assignment per binding

**Goal:** #2144's three classes, before any syntax moves.

**Acceptance:**
- **A1.** `definite/bare`, `binding` (no keyword), `argument` green; the three #2144 rows deleted.
- **A2.** `scoping/later_module_read_top_bare_2425` unchanged. Over the fixture corpus, spec blocks and spy stdlib: no program newly refused, no C# changed (prototype: 0 and 0).
- **M1:** key by name again → `binding/annotated/inner-read` and `binding/match/outer-read` red. **M2:** swap the states of `not` → `definite` red. **M3:** drop `BasicBlock.Definitions` → the three `definite/bare/nested-def` cells red.

#### Tasks

- **T1.** `Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs`, `BasicBlock.cs`, `ControlFlowGraphBuilder.cs`, `Semantic/Validation/DefiniteAssignmentValidator.cs`: D5. Update the lookup census in `NameResolutionDifferentialTests.N6LookupCensus.cs` to the methods that remain (A1, A2).
- **T2.** Spec: `walrus_operator.md` and the three spec-block allowlist rows of #2144 that now pass (A1).

### Phase 2: `var`, and the classifier

**Goal:** `var` parses everywhere; the corpus twin is built on binding facts.

**Acceptance:**
- **A3.** `introduce`, `store/{var,var-annotated,var-tuple,var-star}`, `declare/var`, `binding/{var,var-uninitialized}` green; class and struct `var` emit the keywordless C#.
- **A4.** `LetEmissionInvarianceTests` twins every corpus program with `let` where no store follows and `var` where one does, in functions here and at module level once D4 lands in Phase 3; its C# is equal and its allowlist stays empty (prototype: 3,416 of 3,418 units; r819 is D3's escape rule, r1020 generated positions).
- **M4:** classify a written binding as `let` → twins refused once Phase 3 lands (positive control now: the classifier's own unit cases). **M5:** read `var` as `let` in the type-body validator → `declare/var/class` red.

#### Tasks

- **T3.** `Lexer/Token.cs`, `Lexer.cs`; `Parser.cs`, `Parser.Definitions.cs`, `Parser.Types.cs`, `Parser/Ast/Statement.cs`, `Ast/Expression.cs`: D1, D2, with recovery and the decorated-statement arm. `KeywordRosterTests`, `ReservedWordAsNameMatrixTests` gain `var`; probe r799 escapes its name.
- **T4.** Every `IsLet` reader follows D1: unparser, structural equality, `AstDumper`, `AstFingerprint`, `ReplSession`, `FunctionBlockBindings`, `TypeBodyStatementValidator`, the binders of `TypeChecker.*`, `out var x` (Q2); LSP semantic tokens, selection, inlay hints, rename, completion; `editors/vscode/syntaxes/sharpy.tmLanguage.json`.
- **T5.** `LetEmissionInvarianceTests.cs`: the classifier. Input: root bindings, `TargetBinding`, every recorded store of a root (all forms and routes). Output per declaration: `let`, `var`, or "mixed tuple" (49 statements declare some leaves and write others; they take no keyword). It is a class of its own in the test project, for the codemod to lift.

### Phase 3: an immutable `let`; module scope

**Goal:** D3, D4, D6.

**Acceptance:**
- **A5.** `store/{let,let-annotated,let-tuple,let-star,out-let}`, `module-store`, `declare/let`, `redeclare` green; their rows deleted.
- **A6.** A store to an imported module `let` is refused on the project route, cold and warm.
- **M6:** drop the same-function arm → `store/let` red. **M7:** drop the flag from the serializer → A6's warm cell red. **M8:** drop the member walk → `module-store/let/qualified` red.

#### Tasks

- **T6.** `Symbol.cs`, `NameResolver.Members.cs`, `ModuleLoader.cs`, `Project/SymbolSerializer.cs`, `IncrementalCompilationCache.cs`, `TypeChecker.N6Declarations.cs`, `N6Stores.cs`, `Statements.cs`, `Expressions.cs`: D3; the member walk refuses a `const` too, #2435's cells.
- **T7.** `ModuleLevelValidator.cs`, SPY0340's text: D4; `errors/let_module_annotated` becomes a running fixture.
- **T8.** `TypeChecker.Statements.cs`, `FileCompilationPipeline.cs`, `Project/ProjectCompiler.Generators.cs`: D6. Seed A12 and probes r984, members19 record the refusal.
- **T9.** Q1: the `const` arm and the SPY0225 arm of `CheckVariableDeclaration`, `StatementStorePredecessor`, the `out let` arm of `CheckModifiedArgument`, and `Scope.Define`, each in function and block scopes only. `LocalNameAllocator` already names the versions. The cells Q1 ruled join `introduce`; its 96 `BlockKinds` cells, `errors/let_same_scope_const` and `OutLet_OverASameScopeConst_IsSpy0225` change by the ruling.

### Phase 4: the keyword walrus

**Goal:** D7 to D9.

**Acceptance:**
- **A7.** `header`, `definite/let`, `store/*-walrus`, `binding/*-walrus`, `target` green; the allowlist is empty.
- **A8.** Header × form cells run under `run`: a bare and a keyword walrus in one test, nested comprehension in a test, `async`, `match` guard, `with`, D8's capture.
- **M9:** declare the `while` name outside the loop → `body-fresh-per-pass` red. **M10:** keep the LINQ chain for a storing filter → `target/*/generator/filter` red. **M11:** scope an `elif` name over the whole `if` → `elif/earlier-body` red.

#### Tasks

- **T10.** `Parser.Expressions.cs`, `TypeChecker.Expressions.cs`, `TypeChecker.Statements.cs`, `SymbolTable.cs` (`if-header`, `elif-header`, `while-header`), `Lowering/`, `RoslynEmitter.Statements.ControlFlow.cs`: D7, D8.
- **T11.** `RoslynEmitter.Expressions.Comprehensions.cs`, `WalrusPositionValidator.cs`: D9; Q3's positions are SPY0704. The last row goes, and `allowlist_rows_outside_seed` in `build_tools/scorecard-baseline.json` is lowered by 12 in the same commit (Q4).

### Phase 5: harnesses, spec, close

**Acceptance:**
- **A9.** Regenerated spy stdlib, spy tests and `.expected.cs`: empty `git diff`.
- **A10.** `check_spec_blocks.sh` green; `/ci-gate` reported as passed/failed/skipped @ sha.

#### Tasks

- **T12.** The name-resolution differential gains `var`, `(let x :=` and `(var x :=` in its `StoreSpelling` axis; `BlockKinds.Spellings` gains the `var` forms.
- **T13.** Spec (R-UE): `keywords.md`, `statements.md`, `variable_declaration.md`, `variable_scoping.md`, `walrus_operator.md`, `comprehensions.md`; the 11 refused blocks respelled; `DiagnosticExplanations` of SPY0225, SPY0340, SPY0704, SPY0204; `docs/deviations.yaml` (`while` name fresh per pass; the walrus rows).
- **T14.** `build_tools/semantic_model`: step 5's rules move to "current"; its check agrees with the matrix.

## Testing Strategy

**Running programs that become refusals** (prototype over the corpus, by direction):

| Rule | Fixtures | Spec blocks | Probes, seeds | Spy stdlib, tests |
|---|---|---|---|---|
| `let` written again, SPY0225 | 2: `let_spec_examples`, `let_edge_cells` | 4: `statements.md` × 3, `variable_scoping.md` × 1 | 0 | 0 |
| #2125, SPY0204 | 0 | 7 | 3: A12, r984, members19 | 0 |
| `var` as a name | 0 | 0 | 0 (r799 is refused today) | 0 |
| Definite assignment per binding | 0 | 0 | 0 | 0 |

Also refused, in no corpus program: a read the by-name analysis let through and that printed 0 (stage 0 `binding/*/outer-read`). The fixtures and blocks respell the written binding as `var`; expected output is unchanged. A refused block is an example of a program a ruling now refuses (R-CY, R-TN), so it is respelled, not the compiler bent (R-UE). Refusals that become programs: `errors/let_module_annotated`, `expressions/walrus_rebinding_iter_var_1724` and the false SPY0600s.

**What the next plans get.** The codemod: `var` and an immutable `let` at function and module level, `var` in type bodies, T5's classifier and the mixed-tuple list. P21c: D1's introducer kind to refuse `None`, the keyword walrus for the fixture walruses on a new name, and `VariableSymbol.IsLet` for write-through.

## Issues to Close

- #2125 — closed by T8; **close criterion:** A5's `redeclare` family @ sha
- #2150 — pinned by stage 0; **close criterion:** its 140 `callable` cells green @ sha

#2144 stays open for its `nonlocal`, suppressing-`with` and `while True` cells; #1974 is the tracker.

## Class trackers this plan may post cells to

- #1974 — bindings · #2144 — definite assignment · #2435 — stores through a qualified spelling · #2844 — comprehension scope and lowering

## Verification Summary

**Result:** NEEDS REVISION (Dimensions 4, 5, 6 and 7)
**Adequacy:** CELL
**Verified on:** 2027-01-01 @ 184031bb3
**Plan file:** `docs/process/plans/plan-892fe0.md`

"Prototype" below is the author's patch, re-applied at 184031bb3 in a worktree outside the tree. Every value was printed by `sharpyc run`.

### Paraphrase
- **Changes:** `var` becomes a keyword that means what the keywordless declaration means. A `let` may be written once, and that fact lives on the symbol, so importers see it. Module `let` is accepted with today's C#. `(let x := e)` and `(var x := e)` make a fresh name that lives in the `if`, `elif` or `while` whose test holds it. Definite assignment follows the binding, not the name. A second module declaration of a name is refused. In a function a later `const`, `let` or `var` shadows. · **Today:** `var` does not parse, a function may write its own `let` again, definite assignment goes by name, and the first of two module declarations wins silently. · **Could not paraphrase:** T9 (the task names no predicate beyond "shadow"); D7 for a `for`, `with`, `match` or `case` header.

### Corrections Made
- The stamp replaces the draft marker. Q1 to Q4 read as ruled (comment 8269354313); the `Generator:` row says the three excluded groups are ruled, not pending.
- "seven checker sites" → five (six with the walrus): `RecordLetBinding` has five call sites.
- D6 and T8, the cause of r1020: "generated code met again" → the generator path resolves names with no file path. The prototype refused `zeta: int = 1`, emitted once. With the target file passed, r1020 and `zeta` run and a second generated `zeta` is SPY0204.
- A3 and A5: the globs `store/var*`, `binding/var*` and `store/*let*` held Phase 4's walrus cells, so Phases 2 and 3 could not close.
- A4: the module half of the twin moves to Phase 3, since a module `let` is SPY0340 until D4.
- T9: "the version chain (`LocalNameAllocator`)", "3 predecessors × 2 orders" → the four checker and scope seams. A prototype of three of them (not the `out let` arm) ran 27 of 27 same-scope and nested probes with the ruled value.
- T11: the task that removes the last row lowers the limit (Q4).

### Dimensions
1. **Structural accuracy:** pass with corrections. `check_plan_refs.py --issues`: OK.
2. **Conventions:** pass. Warning: three pinned tests may not be edited to fit (4c).
3. **Architecture:** pass with corrections (T8, T9 seams). No new `SemanticInfo` table in the prototype.
4. **Correctness:** fail.
   - **4a. D5, when `out` assigns.** `take(out x, x)` with `x` unassigned is SPY0600 today and prints 0 under the prototype. The credit must come after the whole call.
   - **4b. D5, closures.** `print(read())` before `x = 1` prints 0, today and under the plan's rule "on every path of some block". A lambda's own name is not judged: `lambda: (1 if c else (let x := 2)) + x` prints 1 when `c` is true. The run-time check of #1839 already exists for reads that may be unset.
   - **4c. D5, a refused store.** A bare store in a nested `def` (SPY0621) no longer credits the outer name, so a sibling read adds SPY0600. Three `DefiniteAssignmentMatrixTests` turn red: `NestedDefWriteThrough_Undeclared_IsSpy0621NotSpy0600`, `WalrusInNestedDef_OverOuterUnassigned_Undeclared_IsSpy0621`, `AssignmentAfterNestedDefForLoop_ReachesTheEnclosingLocal_IsSpy0621`. None is in the roster list.
   - **4d. D5, edges.** `except E when give(out x): print(x)`, and `break` through a `finally` that assigns, stay refused; `for box[0] in [1]` with `box` unassigned still throws NullReferenceException. Design them or exclude them by name.
   - **4e. D3, routes.** `for lib.x in [2]`, `with CM() as lib.x`, `[… for lib.x in [2]]`, `for lib.x, k in …` and a module-level `y: int = (x := 2)` all write a `let`. A bare walrus `val :=` over an escaped `` let `val` `` is refused, which D3 says it is not.
   - **4f. D6, order.** `x: int = 1` then `const x: int = 2` is SPY0225 at the FIRST line: `NameResolver` declares constants before variables.
   - **4g. D7, headers.** The plan decides `if`, `elif` and `while` only. Under the prototype a name made in a `for` iterable or a `match` scrutinee is read after the statement, over an outer binding too (prints 2, not 9); a `with` item's and a `case` guard's are not. See Unchecked Claims for the ruling's text.
   - **4h. D7, two walruses.** In `if (y := f(1)) > 0 and (let x := 2) > 0:`, `y` is SPY0200 after the `if`, against D7's last sentence. One sink for the test cannot serve both.
   - **4i. D8.** The copy splits the binding. `while (var x := f(1)) < 2 and keep(lambda: x): pass` / `else: x = 7`, then the closure, gives 1; one binding gives 7. Naming the shape as a T10 case is not a design.
5. **Completeness:** fail. T4 covers readers of `IsLet`; the walrus has none yet. Under the prototype `sharpyc format` rewrites `(let x := 1)` to `(x := 1)`, and in the REPL `print((var x := 1))` overwrites an earlier `x: int = 7`. The unparser, structural equality, `AstDumper`, `ReplSession` and semantic tokens need a Phase 4 task and an acceptance. Q3's validator (order 408) comes after SPY0401 (order 250) for a parameter default: say which code wins. D7's "own parentheses" has no refusal cell, and the prototype accepts `print(let x := 5)`. T6's `const` arm (#2435) has no scope line and no acceptance.
6. **Adequacy:** CELL; see Adequacy.
7. **Falsifiability:** fail; see Falsifiability.
8. **Blast radius and gates:** warning. Stage 0 is red on CI (see Generator). The plan names no sweep: `Semantic/` and `CodeGen/` reach `Sharpy.Stdlib.Tests`, `Sharpy.Cli.Tests`, `FrontEndParityTests`, `InteropConformance`, `MetamorphicCorpus`, `DifferentialExecution` and the warm harness.
9. **Scope and convergence:** pass. One group, one gate, trackers named. Warning: no filing budget.

### Adequacy
- **Contract:** named, one sentence, and it is the class.
- **Axes:** open, each to be closed in a new stage-0 commit:
  - `header` constructs ← the statement and comprehension nodes that hold an expression before a body (`for`, `with`, `match`, `case` guard are missing);
  - `introduce` spellings ← D1's introducers on all four nodes (`(let x :=`, `(var x :=`, `out let x`, `out var x` are missing);
  - `binding` binders ← `NameResolutionRosters.BinderSites` (`except … as` and a nested `def` are missing);
  - `argument` modes ← `ParameterModifier`; `module-store` routes ← `ImportBindingForm` (renamed, star, re-export) and its stores ← the target positions of 4e;
  - `target` collections ← the comprehension nodes (`DictSpreadComprehension` is missing);
  - the exclusions of Q1, Q2 and Q3, now ruled: today no cell is generated for any of them.
- **Closed:** `AssignmentOperator`; the `BlockKinds` kinds and predecessors; the 26 conditions, by composition. The refusal judge accepts any subset of the permitted codes and reads no line, which hides 4f.
- **Law against the second oracle:** the `if`, `elif` and `while` cells agree with `WALRUS_SITES` of `build_tools/semantic_model` (stage `ruled`: 0 clashes, 0 gaps). Both omit `for`, `with`, `match` and guards, so there they could be wrong together.
- **Cure:** seam and generated matrix. **Harness:** named, 12 rows drain. **Layer:** rung "language", justified.

### Scope & convergence
- **Group:** one · **Alone:** no, not required: 0 of 6,942 units change C# · **Gates:** 1, and it holds.
- **Generator:** stage 0 @ 17c2e672b: 1,932/0/0 @ 184031bb3 (measured); path rule holds; both mutations re-run, 15 red, restored. It is NOT green on the gate: `CorpusPinInventoryTests` is red with nine unlisted pins of `KeywordBindingMatrixTests.cs` (CI, shard 1). One comes from an enumeration: `Equal(15, GetValues<AssignmentOperator>)`. Six are hand counts of hand lists: `argument` 14, `declare` 14, `module-store` 32, `redeclare` 32, `callable` 140, `target` 36. Two are per-cell invariants: one outcome per cell, at most one pattern. The sweep reads the file only because it names `FixtureRoots.RepositoryRoot`; its group reads no corpus, so `generator-roster` holds for all nine.
- **Trackers named:** #1974, #2144, #2435, #2844 · **Fidelity rows:** ruled, #1974.

### Falsifiability
- M1, M2, M5 to M10: named, and each has its cells. M3: re-run on the prototype, the three named cells red (and their three `let` twins).
- M4: MISSING at Phase 2, since its red needs Phase 3. Expected: drop one store form from the classifier → a unit case of that form red.
- M7: no harness. Stage 0 compiles cold; A6 needs a warm cell on `ImportBindingProjectRouteTests`.
- M11: likely inert as worded (inferred). Expected: make the `elif` name visible to the earlier arm → `earlier-body` over an outer `x` red.
- MISSING: D6 (pass no file path → r1020 red), T9 (restore the SPY0225 arm), Q2, Q3, D9's laziness (materialize the source → an order test red), formatter round trip.
- **By direction:** measured again, 17 refusals (the 16 listed and r1020); definite assignment per binding refuses no running corpus program.

### Warnings
- `BlockKinds` also pins 16 keywordless `x: int = 2` cells over a same-scope `const`. Q1 does not name them, so they stay SPY0225 unless the owner says otherwise; T9 must not move them.
- A classifier with module `let` on gives equal C# in 3,407 of 3,409 units, 587 module `let`s. r943 is refused: a `global` declaration of a name only item-stored counts as a store of it.
- #2150's tracker also asks for keyword arguments and defaults. Keyword arguments are SPY0279 on every function value; defaults are not generated.

### Missing Steps Added
- None in the body; 5 and 7 name them.

### Unchecked Claims
- Whether R-UC's "the construct whose header or test it sits in" covers `for`, `with` and `match`, whose names its list omits: the owner's word. So is whether Q3 refuses a keyword walrus inside a lambda or a comprehension of a module-level value; the prototype runs both.
- D5's fallback for a read with no symbol: in no prototype. The roster list: the full test run was not repeated, and 4c shows the list is short.
- Codex GPT-Sol reader: 16 findings reported, 13 reproduced in whole or in part.
