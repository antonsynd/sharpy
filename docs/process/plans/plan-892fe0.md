<!-- DRAFT, not verified: revised by /create-plan on 2027-01-01 @ c1bea95a8 after pass 1; no /verify-plan pass has stamped this text. -->
<!-- Scope: ONE-GROUP · Generator: built-first -->

# P21b — bindings: `var`, an immutable `let`, the keyword walrus

## Context

#1974 step 5 of "In what order" (`docs/design/semantic-model.md`), as the owner ruled it: scope in #1974 comment 8266866708, Q1 to Q4 in 8269354313, Q5 to Q7 in 8270071053. The codemod is the next plan, then P21c.

## Current State

Measured @ c24da1c80 (same `src/` at f10c971ba) with `sharpyc run` and in process:

- `var` is an identifier: `var x = 1` is SPY0103, `(var x := e)` SPY0104, `(let x := e)` SPY0100. A module `let` is SPY0340.
- A `let` is written again by its own function in every store form (stage 0, `store`); from another function it is SPY0225.
- Definite assignment goes by NAME: `[m for v in xs if (m := f(v)) > 0]` is refused; an unassigned `x: int` in a block prints 0 when an outer `x` is assigned (silent); `out x` assigns nothing.
- `x: int = 1` twice in a module runs with the first value (#2125); beside a `const` the refusal is SPY0225, at the first line in one order.
- `sum(v for v in [1, 2] if store(out v))` loses the store (silent). `lib.K = 2` on a constant is SPY0908.

A throw-away prototype of D1 to D9 (940 lines added in 55 product files) passes all 3,449 stage-0 tests with an empty allowlist. Over 6,942 units (fixtures, probes, spec blocks, spy stdlib and tests) it changes no generated C# and refuses the 16 units under Testing Strategy. Every mutation below but M5 and M21 went red on it.

## Scope

- **Group:** P21b — bindings (chores riding along: none)
- **Tier:** full (a, b, c) — charter §3.22 and `--full`
- **Alone:** no — no corpus C# changes (A10); new programs only
- **Gates:** 1
- **Filing:** cells outside the contract go to the findings ledger; the lead files by class (contract §10). Budget: no new issue; comments on the four trackers below.
- **Override (scope):** owner, comment 8266866708: two plans and two gates for charter row 19's "one plan 21b"
- **In:** step 5; of the six issues #2144 (walrus, per-binding, `out`), #2125, a pin for #2150; class-body `var`; a store to an imported `const` (Q7; the rest of #2435 is out).
- **Not here:** the codemod; P21c (bare first binding, write-through, `global`/`nonlocal`/`auto`, #2144's `nonlocal` cell); class-body `let`; `static readonly`; #2148, #2155, #2361, #2425, #2858, the rest of #2844, #2153's emitter half; an uninitialized `var` local that reads its default (R-RT, P104: SPY0600 here). Left open: #2144's nested `def` or lambda CALLED before the assignment (`print(read())` above `x = 1` prints 0), suppressing `with` and `while True`; a jump through a `finally` (#3059, unmoved by D5).

## Defect Class

- **Violated contract:** a declaration's keyword decides whether its binding may be written again, and every read, store and assignment question is asked of the BINDING the checker bound, never of its name.
- **Meta-class:** two answers to one question → **standard cure:** one recorded fact, one seam, a generated matrix.
- **Known member cells:** #1974, #2144, #2125; #2150 (fixed, unpinned); #2435's imported constant
- **Sibling cells this plan must also cover:** none; see Generator.
- **Lane / reach:** silent-wrong, false-refusal · program; **fidelity-scope row:** ruled, #1974 (`var`, `let` have no python twin)
- **Standing harness that should have caught it:** `BlockScopeRedeclarationMatrixTests` knows neither a second store to a `let` nor a connective; its axes are reused
- **Generator:** stage 0 `KeywordBindingMatrixTests` @ 949540c49: 3,446 programs in 16 families, 2,739 of them red under 12 rows. `Axes_AreTheCompilersRosters` ties its axes to the compiler's own enumerations: nodes with a body (`header`), properties that hold an expression (`unassigned`), comprehension nodes (`target`), `ImportBindingForm` (`module-store`, `warm`), the checker's binder sites (`binding`), `AssignmentOperator`, `ParameterModifier`. A refusal passes only with each error's code AT its line. What is excluded has its reason in the code.
- **Owner rulings:** the three comments; R-TN, R-TQ, R-TR to R-UH, R-SQ, R-TH, R-CY, R-BM, R-UE. The 16 `BlockKinds` cells of a keywordless `x: int = 2` over a same-scope `const` are not Q1's: they stay SPY0225.

## Adversarial Review (pre-mortem)

- **Alternative root cause:** a walrus' lost assignment could be the CFG's, not the analysis'. It is both: three reads have no place in the CFG (D5).
- **How the fix could be inert:** `let` is recorded in six checker sites, two symbol factories and the cache. A missed one leaves a spelling or route mutable: `store`, `module-store` and `warm` have a case for each.
- **Blast radius:** Compiler, LSP (`IsLet` readers), Cli (REPL), Stdlib.Tests (`np.var(`), incremental cache, formatter, tmLanguage. The gate runs the whole solution and contract §6's sweeps.
- **Generated artifacts touched:** none may change (A10); keyword tables in docs.

## Design Decisions

Rung "language": no library can carry a keyword or a scope. **No new `SemanticInfo` table** (pin 90 stays).

- **D1. One introducer kind.** `enum Introducer { None, Let, Var }` replaces `IsLet` on `Assignment`, `VariableDeclaration` and `ModifiedArgument`, and is new on `WalrusExpression`. "Does it introduce" tests `!= None`; "is it immutable" asks the symbol. Predicate: no `IsLet` on a syntax node, so the compiler lists every reader.
- **D2. `var` is a hard keyword** (R-UA), escaped by backticks, legal after a dot (`np.var(`). In a class or struct body, `@static` included, it parses to the keywordless field's node and nothing downstream may tell them apart. `var x: T` without an initializer parses wherever the keywordless form does and means the same. Unannotated `var x = e` or `let x = e` in a module or type body stays refused, asking for the type. `out var x` is a fresh local (Q2).
- **D3. `let` is a fact of the symbol.** `VariableSymbol.IsLet`, set where the symbol is made (checker, `NameResolver`, `ModuleLoader`), replaces `_letBindings`; it is serialized (cache schema 43 → 44). A store to a NAME asks the root binding in `TryRefuseStore`, the walrus and the typed inline `out`; an escaped `` `x` `` and `x` stay two names. A store through a MODULE member is one validator after the checker, over every position the grammar stores in: assignment with any operator, `for` statement and comprehension targets, `with … as`, `out`/`ref`, at any tuple, list or star depth; it asks the recorded member for `IsLet` or `IsConstant` (Q7). All are SPY0225, "assigned once; declare it with `var`" (R-GV B10); a constant passed by `out`/`ref` stays SPY0389.
- **D4. A module `let` keeps today's lowering** (owner): `ModuleLevelValidator` stops refusing the annotated form, nothing else moves. C# consumers can still write it; the spec says so.
- **D5. Definite assignment is one walk, keyed by binding** (`GetRootBinding` of the recorded symbol). One in-order walk over the CFG credits and judges, with when-true and when-false states (C# §9.4.4): connectives, `not`, parentheses, conditional expression, comparison chain, comprehension clauses. An `out` argument is credited when its CALL returns, after every other argument; nothing after `?.` or inside `try` is credited. The CFG gives three reads their place: a nested `def` (`BasicBlock.Definitions`), a handler's filter, a `for` target's base (`for box[0] in …`). A closure's read of an outer name is accepted if the name is assigned where the closure is made, or anywhere in the function; a name the lambda ITSELF introduces is judged in the lambda, in order, and so is a value outside a function. A store or read the checker refused has no symbol: the store credits every tracked binding of its spelling and the read is judged only by a bare declaration, so a refused store adds no second error (A2).
- **D6. #2125:** the SECOND module declaration in the text is SPY0204 at its own line, a `const` under a variable included: `NameResolver` declares constants first, so it must ask whether a variable of the name stands above. A variable under a module `const` keeps SPY0225 (pinned by `module_property_then_variable_2360`). A builtin is no declaration. Generated code resolves with its target file, or every module variable in it is its own duplicate (probe r1020).
- **D7. The keyword walrus** is an expression only in its own parentheses, `(let x := e)`: one arm of the parser's parenthesis rule; anywhere else SPY0100 says so. It introduces, never rebinds. A statement's header opens a scope ONLY when its expression holds one: an `if` or `elif` (its test and what follows), `while`, a `for` iterable (body and `else`), a `match` scrutinee (arms), in statement and expression form (Q5). A `with` item, a `case` guard and an `except` filter use the scope they have. A bare walrus or an `out` binding in the same header is still bound outside it. Only `while` needs the emitter: elsewhere the declaration is hoisted as today. Where the name would belong to the module, a type body or a default it is SPY0704, alone (Q3; the SPY0401 check stands back); inside a lambda or comprehension there it is accepted (Q6).
- **D8. `while`** declares the name inside the loop, one binding per pass for test, body and `else`: `while (true) { T x; if (!test) { else; break; } body }`, emitted only when the test introduces a name (a third hoist-sink kind). No value is copied, so a closure of the test sees a store in the `else`. A `break` or `continue` of that `else` belongs to an outer loop: it leaves this one through a flag.
- **D9. A generator clause whose filter stores** (walrus, `out`, `ref`) lowers with all that follows it into one `SelectMany` lambda, which yields zero or one item, so the store and its reads share a scope, per element and lazy. Other generators keep the LINQ chain. SPY0704's target half retires (R-UB); its iterable half stays and gains `{**d for …}`.

**What goes red by design**, by phase (full suite on the prototype; its other reds are the scratch path's):

- 1: `DispatchSiteInventoryTests`, `AssignmentTargetDispatchTotalityTests`; the name-resolution sweep's `S2-walrus` pin (21 refusals, now right).
- 2: `KeywordRosterTests`, `ReservedWordAsNameMatrixTests`, `LexerTests` (`my-var`), 309 `LetEmissionInvarianceTests` (T5).
- 3: `SymbolFactMirrorConformanceTests`, `ExplicitInterfaceKeyCensusTests`, `TypeDefinitionOwnSymbolMatrixTests`, `LetPositionRefusalTests` (module), `EmittedCodeIdentityTests` (members19), `ReplSessionTests` (`let x`, then `x = 5`); by Q1 the 96 `let` cells over a `const` of `BlockScopeRedeclarationMatrixTests`, `errors/let_same_scope_const`, `OutLet_OverASameScopeConst_IsSpy0225`; six corpus sweeps, until the two fixtures are respelled; `SuperCallOrderProbeTests`, until `ProbeRunner.HoistLooseStatements` takes SPY0204 as it takes SPY0340.
- 1 to 4: nine rosters of `NameResolutionDifferentialTests` (lookups, binder sites, `IsLet`, `header`).
- 4: `ScopeKindRosterTests` (two censuses), `SinkPushingTotalityTests` (`GenerateWhile`).

### Phase 1: definite assignment per binding

**Goal:** #2144's classes, before any syntax moves.

**Acceptance:**
- **A1.** `definite/bare`, `binding` (no keyword), `argument`, `unassigned` green; the #2144 rows deleted.
- **A2.** `DefiniteAssignmentMatrixTests` (its three of SPY0621 included) and `scoping/later_module_read_top_bare_2425` unedited and green. Over the corpus: no program newly refused, no C# changed (prototype: 0 and 0).
- **M1:** key by name → `binding/annotated/inner-read`, `binding/match/outer-read` red. **M2:** swap the states of `not` → `definite` red. **M3:** drop `BasicBlock.Definitions` → `definite/bare/nested-def` red. **M4:** credit `out` at the argument → `argument/same-call` red.

#### Tasks

- **T1.** `Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs`, `BasicBlock.cs`, `ControlFlowGraphBuilder.cs`, `Semantic/Validation/DefiniteAssignmentValidator.cs`: D5 (A1, A2).
- **T2.** Spec: `walrus_operator.md` and the three spec-block allowlist rows of #2144 (A1).

### Phase 2: `var`, and the classifier

**Goal:** `var` parses everywhere; the corpus twin is built on binding facts.

**Acceptance:**
- **A3.** `introduce/var*`, `introduce/out-var`, `store/{var,var-annotated,var-tuple,var-star,out-var}`, `declare/var`, `binding/{var,var-uninitialized,out-var}`, `module-store/var` green; class and struct `var` emit the keywordless C#.
- **A4.** `LetEmissionInvarianceTests` twins every corpus program with `let` where no store follows and `var` where one does (module level once D4 lands); its C# is equal, its allowlist empty (prototype: 3,407 of 3,410 units; probe r943 stores through `global`, `expr24_package_module_paths` through a module member, r1020's positions are generated).
- **M5:** drop one store form from the classifier → its unit case red. **M6:** read `var` as `let` in the type-body validator → `declare/var/class` red. **M7:** let `out var` be `let` → `store/out-var` red.

#### Tasks

- **T3.** `Lexer/Token.cs`, `Lexer.cs`; `Parser.cs`, `Parser.Definitions.cs`, `Parser.Types.cs`, `Parser/Ast/Statement.cs`, `Ast/Expression.cs`: D1, D2, with recovery and the decorated-statement arm. Probe r799 escapes its name.
- **T4.** Every `IsLet` reader follows D1: unparser, structural equality, `AstDumper`, `AstFingerprint`, `ReplSession`, `FunctionBlockBindings`, `TypeBodyStatementValidator`, the binders of `TypeChecker.*`; LSP semantic tokens, selection, inlay hints, rename, completion; `editors/vscode/syntaxes/sharpy.tmLanguage.json`.
- **T5.** `LetEmissionInvarianceTests.cs`: the classifier. Input: root bindings, `TargetBinding`, every recorded store of a root, through `global` and a module member too. Output per declaration: `let`, `var`, or "mixed tuple" (49 statements; they take no keyword). A class of its own, with a unit case per store form, for the codemod to lift.

### Phase 3: an immutable `let`; module scope

**Goal:** D3, D4, D6, Q1, Q7.

**Acceptance:**
- **A5.** `store/{let,let-annotated,let-tuple,let-star,out-let}`, `module-store/let`, `module-store/const`, `warm`, `declare/let`, `redeclare`, `shadow` (no walrus) green; their rows deleted.
- **M8:** drop the same-function arm → `store/let` red. **M9:** drop the flag from the serializer → `warm/let` red. **M10:** drop one position from the member validator → its `module-store/{let,const}` cells red. **M11:** resolve generated code with no file → probe r1020 red. **M12:** restore the SPY0225 arm for `const` → `shadow` red. **M13:** ask for no variable above → `redeclare/annotated/const` red.

#### Tasks

- **T6.** `Symbol.cs`, `NameResolver.Members.cs`, `ModuleLoader.cs`, `Project/SymbolSerializer.cs`, `IncrementalCompilationCache.cs`, `TypeChecker.N6Declarations.cs`, `N6Stores.cs`, `Statements.cs`, `Expressions.cs`; new `Semantic/Validation/ModuleMemberStoreValidator.cs` (order 413): D3.
- **T7.** `ModuleLevelValidator.cs`, SPY0340's text: D4; `errors/let_module_annotated` becomes a running fixture.
- **T8.** `NameResolver.cs`, `TypeChecker.Statements.cs`, `FileCompilationPipeline.cs`, `Project/ProjectCompiler.Generators.cs`: D6. Seed A12 (its row goes) and probes r984, members19 record the refusal.
- **T9.** Q1: in function and block scopes only, a declaring keyword or `const` over any variable of the scope is a fresh binding (`CheckVariableDeclaration`, `StatementStorePredecessor`, the walrus, `out let`, `Scope.Define`). `LocalNameAllocator` already names the versions.

### Phase 4: the keyword walrus

**Goal:** D7 to D9.

**Acceptance:**
- **A6.** `header`, `parentheses`, `outside`, `definite/let`, every `*-walrus` cell, `target` green; the allowlist is empty.
- **A7.** `sharpyc format` keeps `(let x := e)` and `(var x := e)` and its output formats to itself; two walruses that differ only in the keyword are not structurally equal; the AST dump names the introducer; a REPL line's keyword walrus leaves an earlier `x` alone; the LSP colours the keyword.
- **A8.** Under `run`, by hand: nested comprehension in a test, `async for` and `async with`, `break`, `continue`, `return` in a fresh `while`'s `else`, two nested ones.
- **M14:** declare the `while` name outside the loop → `body-fresh-per-pass` red. **M15:** generate the `else` after the loop → `else-store-in-the-tests-closure` red. **M16:** make an `elif` name visible to the earlier arm → `elif/earlier-body/outer` red. **M17:** keep the LINQ chain for a storing filter → `target/*/generator` red. **M18:** materialize the source → `target/*/generator/lazy` red. **M19:** accept the walrus without its parentheses → `parentheses` red. **M20:** drop SPY0704's new arm → `outside/*/direct` red. **M21:** drop the keyword in the unparser → A7 red.

#### Tasks

- **T10.** `Parser.Primaries.cs`, `Parser.Expressions.cs`, `TypeChecker.Expressions.cs`, `TypeChecker.Statements.cs`, `SymbolTable.cs` (one `header` scope name), `RoslynEmitter.cs`, `RoslynEmitter.Statements.ControlFlow.cs`: D7, D8.
- **T11.** `RoslynEmitter.Expressions.Comprehensions.cs`, `WalrusPositionValidator.cs`, `ConstantPositionValidator.cs`: D9 and Q3. The last row goes, and `allowlist_rows_outside_seed` in `build_tools/scorecard-baseline.json` is lowered by 12 in the same commit (Q4).
- **T12.** The walrus' readers: unparser, `StructuralEqualityComparer`, `AstDumper`, `ReplSession`, semantic tokens (A7).

### Phase 5: harnesses, spec, close

**Acceptance:**
- **A9.** `build_tools/semantic_model` at stage `ruled` has a `WALRUS_SITES` row for each `header` construct and agrees with the matrix: a second oracle that omits `for`, `with`, `match` and guards today. Its `EXCLUDED` row `module/let` goes, and `measured/binding.json` is measured again (prototype: 3,135 of 13,364 programs move; none of the other caches' 20,783).
- **A10.** Regenerated spy stdlib, spy tests and `.expected.cs`: empty `git diff`. `check_spec_blocks.sh` green; `/ci-gate` reported as passed/failed/skipped @ sha.

#### Tasks

- **T13.** The name-resolution differential gains `var`, `(let x :=` and `(var x :=` in its `StoreSpelling` axis; `BlockKinds.Spellings` gains the `var` forms.
- **T14.** Spec (R-UE): `keywords.md`, `statements.md`, `variable_declaration.md`, `variable_scoping.md`, `walrus_operator.md`, `comprehensions.md`; the 11 refused blocks respelled; `DiagnosticExplanations` of SPY0225, SPY0340, SPY0704, SPY0204; `docs/deviations.yaml` (`while` name fresh per pass; the walrus rows).
- **T15.** `build_tools/semantic_model/{binding,render,measure,review}.py`, the cache and their tests: A9; step 5's rules move to "current".

## Testing Strategy

**Running programs that become refusals** (prototype over the corpus, by direction):

| Rule | Fixtures | Spec blocks | Probes, seeds | Spy stdlib, tests |
|---|---|---|---|---|
| `let` written again, SPY0225 | 2: `let_spec_examples`, `let_edge_cells` | 4: `statements.md` × 3, `variable_scoping.md` × 1 | 0 | 0 |
| #2125, SPY0204 | 0 | 7 | 3: A12, r984, members19 | 0 |
| `var` as a name | 0 | 0 | 0 (r799 is refused today) | 0 |
| Definite assignment per binding | 0 | 0 | 0 | 0 |

Also refused, in no corpus program: a read of an unassigned local that ran on the CLR default (`binding/*/outer-read`, `x += 1`, a comprehension's filter or iterable, a `for` target's index), and a walrus in the iterable of `{**d for d in …}`. The fixtures and blocks respell the written binding as `var` (R-UE); expected output is unchanged. Refusals that become programs: `errors/let_module_annotated`, `expressions/walrus_rebinding_iter_var_1724`, `errors/let_same_scope_const` and the false SPY0600s.

**What the next plans get.** The codemod: both keywords, `var` in type bodies, T5's classifier and the mixed-tuple list. P21c: D1's introducer kind to refuse `None`, the keyword walrus, `VariableSymbol.IsLet` for write-through.

## Issues to Close

- #2125 — closed by T8; **close criterion:** A5's `redeclare` family @ sha
- #2150 — pinned by stage 0; **close criterion:** its 140 `callable` cells green @ sha (a keyword argument to a function value is SPY0279, a default is not generated)

#2144, #2435 and #1974 stay open.

## Class trackers this plan may post cells to

- #1974 — bindings · #2144 — definite assignment · #2435 — stores through a qualified spelling · #2844 — comprehension scope and lowering

## Revision log

- @ 34ecff302 — revised after the 1st pass (NEEDS REVISION, Dimensions 4, 5, 6, 7): D3, D5, D6, D7, D8; Q5 to Q7; the walrus' readers (T12), the second oracle (A9); mutations; stage 0 @ 949540c49.
