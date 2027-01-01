<!-- DRAFT, not verified: written by /create-plan on 2027-01-01 @ 17c2e672b; no /verify-plan pass has stamped this text. -->

# P21b — bindings: `var`, an immutable `let`, the keyword walrus

## Context

#1974 step 5 of "In what order" (`docs/design/semantic-model.md`), as the owner fixed it on 2026-12-31 (#1974 comment 8266866708): step 5 only, module-level `let` emitted as today, class-body `var`, and of the six issues #2144 (walrus, per-binding and `out` cells), #2125 and a pin for #2150. The codemod is the next plan, P21c the one after.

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
- **Generator:** stage 0 `KeywordBindingMatrixTests` @ 17c2e672b: 1,930 cases in 11 families, 12 known-red rows, one per class and outcome (#1974 8, #2144 3, #2125 1). Excluded, with reasons in the code: a same-scope `const` under a keyword (Q1), `out var x` (Q2), a keyword walrus outside a function (Q3), typed `out` under `nonlocal` (SPY0623, R-KX).
- **Owner rulings:** comment 8266866708; R-TN, R-TQ, R-TR to R-UH, R-SQ, R-TH, R-CY, R-BM, R-UE

**Awaiting the owner** (the plan follows the recommendation; each touches one task):

- **Q1.** `const x` in a FUNCTION over a `let`, `var`, `const` or parameter of the same scope, and `let`/`var` over such a `const`. Today SPY0908 (CS0128, CS0136) or SPY0225. R-UB reads as shadow, R-LD as refusal. Recommended: shadow (R-UB is later, names `const` and "has no exception"). It changes the 96 `BlockKinds` cells that pin `let` over a same-scope `const` as SPY0225, which only the ruling may do. T9.
- **Q2.** `out var x`: recommended accept, the mutable twin of `out let x`. T4.
- **Q3.** A keyword walrus in a module-level, type-body or default-value expression: recommended refuse, for R-TH's reason. T11.
- **Q4.** `allowlist_rows_outside_seed` 804 → 811 (799 measured, 12 added); all 12 drain here.

## Adversarial Review (pre-mortem)

- **Alternative root cause:** a walrus' lost assignment could be the CFG's, not the analysis'. It is both: the walk in D5 cures all but reads in a nested `def`, which the CFG does not hold.
- **Alternative layer:** none lower; keywords and scopes are the language's own.
- **How the fix could be inert:** `let` is recorded in seven checker sites and two symbol factories. One missed leaves one spelling mutable; the `store` family has a case per spelling and route.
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
- **D6. #2125:** a second module declaration is SPY0204 where the checker makes its extra symbol today. Two look-alikes are not redeclarations: a builtin (no source position) and generated code met again (probe r1020, refused by the prototype and wrongly so).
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
- **A3.** `introduce`, `store/var*`, `declare/var`, `binding/var*` green; class and struct `var` emit the keywordless C#.
- **A4.** `LetEmissionInvarianceTests` twins every corpus program with `let` where no store follows and `var` where one does; its C# is equal and its allowlist stays empty (prototype: 3,416 of 3,418 units; r819 is D3's escape rule, r1020 generated positions).
- **M4:** classify a written binding as `let` → twins refused once Phase 3 lands (positive control now: the classifier's own unit cases). **M5:** read `var` as `let` in the type-body validator → `declare/var/class` red.

#### Tasks

- **T3.** `Lexer/Token.cs`, `Lexer.cs`; `Parser.cs`, `Parser.Definitions.cs`, `Parser.Types.cs`, `Parser/Ast/Statement.cs`, `Ast/Expression.cs`: D1, D2, with recovery and the decorated-statement arm. `KeywordRosterTests`, `ReservedWordAsNameMatrixTests` gain `var`; probe r799 escapes its name.
- **T4.** Every `IsLet` reader follows D1: unparser, structural equality, `AstDumper`, `AstFingerprint`, `ReplSession`, `FunctionBlockBindings`, `TypeBodyStatementValidator`, the binders of `TypeChecker.*`, `out var x` (Q2); LSP semantic tokens, selection, inlay hints, rename, completion; `editors/vscode/syntaxes/sharpy.tmLanguage.json`.
- **T5.** `LetEmissionInvarianceTests.cs`: the classifier. Input: root bindings, `TargetBinding`, every recorded store of a root (all forms and routes). Output per declaration: `let`, `var`, or "mixed tuple" (49 statements declare some leaves and write others; they take no keyword). It is a class of its own in the test project, for the codemod to lift.

### Phase 3: an immutable `let`; module scope

**Goal:** D3, D4, D6.

**Acceptance:**
- **A5.** `store/*let*`, `module-store`, `declare/let`, `redeclare` green; their rows deleted.
- **A6.** A store to an imported module `let` is refused on the project route, cold and warm.
- **M6:** drop the same-function arm → `store/let` red. **M7:** drop the flag from the serializer → A6's warm cell red. **M8:** drop the member walk → `module-store/let/qualified` red.

#### Tasks

- **T6.** `Symbol.cs`, `NameResolver.Members.cs`, `ModuleLoader.cs`, `Project/SymbolSerializer.cs`, `IncrementalCompilationCache.cs`, `TypeChecker.N6Declarations.cs`, `N6Stores.cs`, `Statements.cs`, `Expressions.cs`: D3; the member walk refuses a `const` too, #2435's cells.
- **T7.** `ModuleLevelValidator.cs`, SPY0340's text: D4; `errors/let_module_annotated` becomes a running fixture.
- **T8.** `TypeChecker.Statements.cs`: D6. Seed A12 and probes r984, members19 record the refusal.
- **T9.** Q1: `const` joins the version chain (`LocalNameAllocator`); 3 predecessors × 2 orders join `introduce`.

### Phase 4: the keyword walrus

**Goal:** D7 to D9.

**Acceptance:**
- **A7.** `header`, `definite/let`, `store/*-walrus`, `binding/*-walrus`, `target` green; the allowlist is empty.
- **A8.** Header × form cells run under `run`: a bare and a keyword walrus in one test, nested comprehension in a test, `async`, `match` guard, `with`, D8's capture.
- **M9:** declare the `while` name outside the loop → `body-fresh-per-pass` red. **M10:** keep the LINQ chain for a storing filter → `target/*/generator/filter` red. **M11:** scope an `elif` name over the whole `if` → `elif/earlier-body` red.

#### Tasks

- **T10.** `Parser.Expressions.cs`, `TypeChecker.Expressions.cs`, `TypeChecker.Statements.cs`, `SymbolTable.cs` (`if-header`, `elif-header`, `while-header`), `Lowering/`, `RoslynEmitter.Statements.ControlFlow.cs`: D7, D8.
- **T11.** `RoslynEmitter.Expressions.Comprehensions.cs`, `WalrusPositionValidator.cs`: D9; Q3's positions are SPY0704.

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
