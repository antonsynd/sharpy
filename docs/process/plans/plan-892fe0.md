<!-- DRAFT, not verified: revised by /create-plan on 2027-01-01 @ bf1ad32c0 after pass 2; no /verify-plan pass has stamped this text. -->

# P21b — bindings: `var`, an immutable `let`, the keyword walrus

## Context

#1974 step 5 of "In what order" (`docs/design/semantic-model.md`), as the owner ruled it: comments 8266866708 (scope), 8269354313 (Q1 to Q4), 8270071053 (Q5 to Q7), 8287479792 (R1 to R6).

## Current State

Measured @ c24da1c80 with `sharpyc run` and in process:

- `var` is an identifier and no keyword walrus parses; a module `let` is SPY0340.
- A `let` is written again by its own function in every store form; from another function it is SPY0225.
- Definite assignment goes by NAME: `[m for v in xs if (m := f(v)) > 0]` is refused; an unassigned `x: int` in a block prints 0 when an outer `x` is assigned (silent); `out x` assigns nothing.
- `x: int = 1` twice in a module runs with the first value (#2125); beside a `const` the refusal is SPY0225, at the first line in one order.
- `sum(v for v in [1, 2] if store(out v))` loses the store (silent). `lib.K = 2` on a constant is SPY0908.

A throw-away prototype of D1 to D9 passes stage 0 with an empty allowlist, and 746 cells of T1, T6 and T10 with it. Over the corpus (6,942 units) it changes no generated C# and refuses the 16 units under Testing Strategy. Every mutation below but M5 and M21 went red on it.

## Scope

- **Group:** P21b — bindings (chores riding along: none)
- **Tier:** full (a, b, c) — charter §3.22 and `--full`
- **Alone:** no (A10)
- **Gates:** 1
- **Filing:** contract §10, budget no new issue
- **Override (scope):** owner, comment 8266866708: two plans and two gates for charter row 19's "one plan 21b"
- **Stands:** revised after pass 2, unstamped, no third pass (owner 2027-01-01, "Revise, finish unstamped (Recommended)", comment 8287479792): `/implement-plan` needs the owner's go-ahead
- **In:** step 5; #2144 (walrus, per-binding, `out`), #2125, a pin for #2150; class-body `var`; a store to an imported `const` (Q7; the rest of #2435 is out).
- **Not here:** the codemod; P21c (#2144's `nonlocal` cell with it); class-body `let`; `static readonly`; #2148, #2155, #2361, #2425, #2858, the rest of #2844, #2153's emitter half; an uninitialized `var` local that reads its default (R-RT, P104: SPY0600 here). Left open: #2144's nested `def` or lambda CALLED before the assignment, suppressing `with` and `while True`; a jump through a `finally` (#3059, unmoved by D5).

## Defect Class

- **Violated contract:** a declaration's keyword decides whether its binding may be written again, and every read, store and assignment question is asked of the BINDING the checker bound, never of its name.
- **Meta-class:** two answers to one question → **standard cure:** one recorded fact, one seam, a generated matrix.
- **Known member cells:** #1974, #2144, #2125; #2150 (fixed, unpinned); #2435's imported constant
- **Sibling cells this plan must also cover:** none; see Generator.
- **Lane / reach:** silent-wrong, false-refusal · program; **fidelity-scope row:** ruled, #1974 (`var`, `let` have no python twin)
- **Standing harness that should have caught it:** `BlockScopeRedeclarationMatrixTests` knows neither a second store to a `let` nor a connective
- **Generator:** stage 0 `KeywordBindingMatrixTests` @ 949540c49: 3,446 programs in 16 families, 2,739 of them red under 12 rows. `Axes_AreTheCompilersRosters` ties its axes to the compiler's own enumerations; T1 ties the two that are hand lists still (R6). What is excluded has its reason in the code.
- **Owner rulings:** the four comments of Context; R-TN, R-TQ, R-TR to R-UH, R-SQ, R-TH, R-CY, R-BM. The 16 `BlockKinds` cells of a keywordless `x: int = 2` over a same-scope `const` are not Q1's: they stay SPY0225.

## Adversarial Review (pre-mortem)

- **Alternative root cause:** a walrus' lost assignment could be the CFG's, not the analysis'. It is both: three reads have no place in the CFG (D5).
- **How the fix could be inert:** `let` is recorded in six checker sites, two symbol factories and the cache. A missed one leaves a spelling or route mutable: `store`, `module-store` and `warm` have a case for each.
- **Blast radius:** Compiler, LSP, Cli (REPL), Stdlib.Tests, incremental cache, formatter.

## Design Decisions

Rung "language": no library can carry a keyword or a scope. **No new `SemanticInfo` table** (pin 90 stays).

- **D1. One introducer kind.** `enum Introducer { None, Let, Var }` replaces `IsLet` on `Assignment`, `VariableDeclaration` and `ModifiedArgument`, and is new on `WalrusExpression`. "Does it introduce" tests `!= None`; "is it immutable" asks the symbol. Predicate: no `IsLet` on a syntax node, so the compiler lists every reader.
- **D2. `var` is a hard keyword** (R-UA), escaped by backticks, legal after a dot (`np.var(`). In a class or struct body, `@static` included, it parses to the keywordless field's node and nothing downstream may tell them apart. `var x: T` without an initializer parses wherever the keywordless form does and means the same. Unannotated `var x = e` or `let x = e` in a module or type body stays refused, asking for the type. `out var x` is a fresh local (Q2).
- **D3. `let` is a fact of the symbol.** `VariableSymbol.IsLet`, set where the symbol is made (checker, `NameResolver`, `ModuleLoader`), replaces `_letBindings`; it is serialized (cache schema 43 → 44). A store to a NAME asks the root binding in `TryRefuseStore`, the walrus, the typed inline `out`, and a plain `out`/`ref` in a module-level value. `` `x` `` and `x` are one name to the question, so no store in either spelling writes a `let` (R5); a keywordless binding keeps its C# (probe r819). A store through a MODULE member is one validator after the checker, over every store position (assignment with any operator, `for` and comprehension targets, `with … as`, `out`/`ref`) at any depth; it asks the recorded member for `IsLet` or `IsConstant` (Q7). All are SPY0225, "assigned once; declare it with `var`" (R-GV B10); a constant passed by `out`/`ref` stays SPY0389.
- **D4. A module `let` keeps today's lowering**: `ModuleLevelValidator` stops refusing the annotated form, nothing else moves. C# consumers can still write it; the spec says so.
- **D5. Definite assignment is one walk, keyed by binding** (`GetRootBinding` of the recorded symbol). It credits and judges in order over the CFG, with when-true and when-false states (C# §9.4.4): connectives, `not`, parentheses, conditional expression, comparison chain, comprehension clauses. An `out` argument is credited when its CALL returns, after every other argument; nothing after a `?.`, in parentheses or not, or inside `try` is credited. The CFG gives three reads their place: a nested `def` (`BasicBlock.Definitions`), a handler's filter, a `for` target's base. A closure's read of an outer name is accepted if the name is assigned where the closure is made or, unless a keyword introduced it in an expression, if some block of the function surely assigns it (R2). A lambda's own names, and those of a value outside a function, are judged there, in order, by the same rule. A store or read the checker refused has no symbol: the store credits every tracked binding of its spelling and the read is judged only by a bare declaration, so a refused store adds no second error (A2).
- **D6. #2125:** of two module variables or constants of one name, `_` included, the SECOND in the text is SPY0204 at its own line, a `const` under a variable too: `NameResolver` declares constants first, so it must ask whether a variable of the name stands above. A variable under a module `const` keeps SPY0225 (pinned by `module_property_then_variable_2360`); beside a `def`, type or property, in either order, it is SPY0204 at the variable, as today. A builtin is no declaration. Generated code resolves with its target file, or every module variable in it is its own duplicate (probe r1020).
- **D7. The keyword walrus** is an expression only in its own parentheses, `(let x := e)`; anywhere else SPY0100 says so. It introduces, never rebinds. A statement's header opens a scope ONLY when its expression holds one: an `if` or `elif` (its test and what follows), `while`, a `for` iterable (body and `else`), a `match` scrutinee (arms), in statement and expression form (Q5). A `with` item, a `case` guard and an `except` filter use the scope they have. A bare walrus in the same header is still bound outside it, an inline `out` as today: SPY0908 if read after a `while` or `for` (R4, #2144). Only `while` needs the emitter: elsewhere the declaration is hoisted as today. Where the name would belong to the module, a type body or a default it is SPY0704, alone (Q3; the SPY0401 check stands back); inside a lambda or comprehension there it is accepted (Q6).
- **D8. `while`** declares the name inside the loop, one binding per pass for test, body and `else`: `while (true) { T x; if (!test) { else; break; } body }`, emitted only when the test introduces a name. No value is copied, so a closure of the test sees a store in the `else`. A `break` or `continue` of that `else` belongs to an outer loop: it leaves by `goto`, to a label behind this loop, so no `match` arm or cancelling `finally` misdirects it (R1).
- **D9. A generator clause whose filter stores** (walrus, `out`, `ref`) lowers with all that follows it into one `SelectMany` lambda, which yields zero or one item, so the store and its reads share a scope, per element and lazy. Other generators keep the LINQ chain. SPY0704's target half retires (R-UB); its iterable half stays and gains `{**d for …}`.

**What goes red by design**, by phase:

- 1: `DispatchSiteInventoryTests`, `AssignmentTargetDispatchTotalityTests`; the name-resolution sweep's `S2-walrus` pin (21 refusals, now right).
- 2: `KeywordRosterTests`, `ReservedWordAsNameMatrixTests`, `LexerTests`, 309 `LetEmissionInvarianceTests` (T5).
- 3: `SymbolFactMirrorConformanceTests`, `ExplicitInterfaceKeyCensusTests`, `TypeDefinitionOwnSymbolMatrixTests`, `LetPositionRefusalTests` (module), `EmittedCodeIdentityTests` (members19), `ReplSessionTests`; by Q1 the 96 `let` cells over a `const` of `BlockScopeRedeclarationMatrixTests`, `OutLet_OverASameScopeConst_IsSpy0225`; six corpus sweeps, until the two fixtures are respelled; `SuperCallOrderProbeTests`, until `ProbeRunner.HoistLooseStatements` takes SPY0204 as it takes SPY0340.
- 1 to 4: nine rosters of `NameResolutionDifferentialTests`.
- 4: `ScopeKindRosterTests`, `SinkPushingTotalityTests`.

### Phase 1: definite assignment per binding (#2144)

**Acceptance:**
- **A1.** `definite/bare`, `binding` (no keyword), `argument`, `unassigned` green; the #2144 rows deleted.
- **A2.** `DefiniteAssignmentMatrixTests` (its three of SPY0621 included) and `scoping/later_module_read_top_bare_2425` unedited and green. Over the corpus: no program newly refused, no C# changed (prototype: 0 and 0).
- Each mutation turns the named cells red. **M1:** key by name → `binding/for/inner-read`, `binding/match/outer-read`. **M2:** swap the states of `not` → `definite`. **M3:** drop `BasicBlock.Definitions` → `definite/bare/nested-def`. **M4:** credit `out` at the argument → `argument/same-call`; keep the callee of a `?.` in its parentheses → its cell; report SPY0600 again without its span → `unassigned`.

#### Tasks

- **T1.** `Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs`, `BasicBlock.cs`, `ControlFlowGraphBuilder.cs`, `Semantic/Validation/DefiniteAssignmentValidator.cs`: D5. First (R6), in stage 0's files: `Axes_AreTheCompilersRosters` ties the positions of `module-store` to `UnpackingPosition` × the nodes with a target, the hosts of `outside` to the expression properties outside a function body. New cells: what that misses (a star's operand, an enum member's value), `unassigned/StarExpression`, `argument/same-call/conditional-access-parenthesized`. The judge compares errors by code, line and column. A cell red at the base joins its family's row and leaves with it: no new row, the count stays 811.
- **T2.** Spec: `walrus_operator.md` and the three spec-block allowlist rows of #2144.

### Phase 2: `var`, and the classifier

**Acceptance:**
- **A3.** Every `introduce`, `store`, `declare`, `binding` and `module-store` cell of a `var` statement or an `out var` green; class and struct `var` emit the keywordless C#.
- **A4.** `LetEmissionInvarianceTests` twins every corpus program with `let` where no store follows and `var` where one does (module level once D4 lands); its C# is equal, its allowlist empty (prototype: 3,407 of 3,410 units; not r943, `expr24_package_module_paths`, r1020).
- **M5:** drop one store form from the classifier → its unit case. **M6:** read `var` as `let` in the type-body validator → `declare/var/class`. **M7:** let `out var` be `let` → `store/out-var`.

#### Tasks

- **T3.** `Lexer/Token.cs`, `Lexer.cs`; `Parser.cs`, `Parser.Definitions.cs`, `Parser.Types.cs`, `Parser/Ast/Statement.cs`, `Ast/Expression.cs`: D1, D2, with recovery and the decorated-statement arm. Probe r799 escapes its name.
- **T4.** Every `IsLet` reader (D1), LSP included. By hand: LSP rename and completion; `editors/vscode/syntaxes/sharpy.tmLanguage.json`.
- **T5.** `LetEmissionInvarianceTests.cs`: the classifier. Input: root bindings, `TargetBinding`, every recorded store of a root, through `global` and a module member too. Output per declaration: `let`, `var`, or "mixed tuple" (49 statements; they take no keyword). A class of its own, with a unit case per store form, for the codemod to lift.

### Phase 3: an immutable `let`; module scope (D3, D4, D6, Q1, Q7)

**Acceptance:**
- **A5.** `store` (no walrus), `module-store`, `warm`, `declare/let`, `redeclare`, `shadow` (no walrus) green, T6's cells included; their rows deleted.
- **M8:** drop the same-function arm → `store/let`; ask it of a same-spelling predecessor only → `store/let/{walrus,inline-out}` in the other spelling; skip a module-level value → its cells. **M9:** drop the flag from the serializer → `warm/let`. **M10:** drop one position from the member validator → its `module-store/{let,const}` cells. **M11:** resolve generated code with no file → probe r1020. **M12:** restore the SPY0225 arm for `const` → `shadow`. **M13:** ask for no variable above → `redeclare/annotated/const`.

#### Tasks

- **T6.** `Symbol.cs`, `NameResolver.Members.cs`, `ModuleLoader.cs`, `Project/SymbolSerializer.cs`, `IncrementalCompilationCache.cs`, `TypeChecker.N6Declarations.cs`, `N6Stores.cs`, `Statements.cs`, `Expressions.cs`; `ValidationPipelineFactory.cs`; new `Semantic/Validation/ModuleMemberStoreValidator.cs` (order 413): D3. New cells in the same commit: a spelling axis (escaped binding, bare store; the reverse) on `store/{let,var}`, `module-store/let`, `warm/let`; a module-level value as a store position. `var` answers as its keywordless twin; a bare `global x` or `lib.x` names no escaped binding, as today (SPY0623, SPY0203).
- **T7.** `ModuleLevelValidator.cs`, SPY0340's text: D4.
- **T8.** `NameResolver.cs`, `TypeChecker.Statements.cs`, `FileCompilationPipeline.cs`, `Project/ProjectCompiler.Generators.cs`: D6; seed A12's row goes.
- **T9.** Q1: in function and block scopes only, a declaring keyword or `const` over any variable of the scope is a fresh binding (`CheckVariableDeclaration`, `StatementStorePredecessor`, the walrus, `out let`, `Scope.Define`). `LocalNameAllocator` already names the versions.

### Phase 4: the keyword walrus (D7 to D9)

**Acceptance:**
- **A6.** `header`, `parentheses`, `outside`, `definite/let`, every `*-walrus` cell, `target` green; the allowlist is empty.
- **A7.** `sharpyc format` keeps both keywords and formats its output to itself; two walruses that differ only in the keyword are not structurally equal; the AST dump names the introducer; a REPL line's keyword walrus shadows an earlier `x`, whose closures keep its value; the LSP colours the keyword.
- **A8.** Under `run`, by hand: nested comprehension in a test, `async for` and `async with`, `break`, `continue`, `return` in a fresh `while`'s `else`, two nested ones.
- **M14:** declare the `while` name outside the loop → `body-fresh-per-pass`. **M15:** generate the `else` after the loop → `else-store-in-the-tests-closure`; leave it through a flag → `else-continue-in-a-match`. **M16:** make an `elif` name visible to the earlier arm → `elif/earlier-body/outer`. **M17:** keep the LINQ chain for a storing filter → `target/*/generator`. **M18:** materialize the source → `target/*/generator/lazy`. **M19:** accept the walrus without its parentheses → `parentheses`. **M20:** drop SPY0704's new arm → `outside/*/direct`. **M21:** drop the keyword in the unparser → T12's cells. **M22:** judge a keyword's name in a closure by the bare rule → T10's closure cells.

#### Tasks

- **T10.** `Parser.Primaries.cs`, `Parser.Expressions.cs`, `TypeChecker.Expressions.cs`, `TypeChecker.Statements.cs`, `SymbolTable.cs`, `AstHelper.cs`, `RoslynEmitter.cs`, `RoslynEmitter.Statements.cs`, `Statements.ControlFlow.cs`, `Expressions.Literals.cs`: D7, D8. New `header` cells: in a `while`'s `else`, `continue` in a `match` and `break` under a cancelling `finally` (R1); a closure of a name that may not have run (`lambda`; `while`, stored later; R2).
- **T11.** `RoslynEmitter.Expressions.Comprehensions.cs`, `WalrusPositionValidator.cs`, `ConstantPositionValidator.cs`: D9 and Q3. The last row goes, and `allowlist_rows_outside_seed` is lowered by 12 in the same commit (Q4).
- **T12.** The walrus' readers: unparser, `StructuralEqualityComparer`, `AstDumper`, `ReplSession`, semantic tokens (A7). `UnparserTests` gains a cell per introducer (M21).

### Phase 5: harnesses, spec, close

**Acceptance:**
- **A9.** `build_tools/semantic_model` at stage `ruled` has a `WALRUS_SITES` row for each `header` construct and agrees with the matrix: a second oracle that omits `for`, `with`, `match` and guards today. Its `EXCLUDED` row `module/let` goes, and `measured/binding.json` is measured again (prototype: 3,135 of 13,364 programs move; none of the other caches' 20,783).
- **A10.** Regenerated spy stdlib, spy tests and `.expected.cs`: empty `git diff`. `check_spec_blocks.sh` green; `/ci-gate` @ sha.

#### Tasks

- **T13.** The name-resolution differential gains `var`, `(let x :=` and `(var x :=` in its `StoreSpelling` axis; `BlockKinds.Spellings` gains the `var` forms.
- **T14.** Spec (R-UE): `keywords.md`, `statements.md`, `variable_declaration.md`, `variable_scoping.md`, `walrus_operator.md`, `comprehensions.md`; the 11 refused blocks respelled; `DiagnosticExplanations` of SPY0225, SPY0340, SPY0704, SPY0204; `docs/deviations.yaml` (`while` name fresh per pass; the walrus rows).
- **T15.** `build_tools/semantic_model/{binding,render,measure,review}.py`, the cache and their tests: A9; step 5's rules move to "current".

## Testing Strategy

**Running corpus programs that become refusals:**

- `let` written again, SPY0225: `let_spec_examples`, `let_edge_cells`; 4 spec blocks (`statements.md` × 3, `variable_scoping.md`)
- #2125, SPY0204: 7 spec blocks; A12, r984, members19
- None in the spy stdlib and tests.

Also refused, in no corpus program: a read of an unassigned local (`binding/*/outer-read`, `x += 1`, a comprehension's filter or iterable, a `for` target's index), which ran on the CLR default or, in a generator consumed after the assignment, correctly (R3); a walrus or inline `out` in a `let`'s other spelling (R5); `_: int` twice in a module; a walrus in the iterable of `{**d for d in …}`. The two fixtures respell the binding as `var` (R-UE), output unchanged. Refusals that become programs: `errors/let_module_annotated`, `expressions/walrus_rebinding_iter_var_1724`, `errors/let_same_scope_const` and the false SPY0600s.

## Issues to Close

- #2125 — closed by T8; **close criterion:** A5's `redeclare` family @ sha
- #2150 — pinned by stage 0; **close criterion:** its 140 `callable` cells green @ sha

## Class trackers this plan may post cells to

- #1974 — bindings · #2144 — definite assignment · #2435 — stores through a qualified spelling · #2844 — comprehension scope and lowering

## Revision log

- @ 34ecff302 — revised after the 1st pass (NEEDS REVISION, Dimensions 4, 5, 6, 7): D3, D5, D6, D7, D8; Q5 to Q7; the walrus' readers (T12), the second oracle (A9); mutations; stage 0 @ 949540c49.
- @ bf1ad32c0 — revised after the 2nd pass (NEEDS REVISION, Dimensions 4, 6, 7): D3, D5 to D8 by R1 to R5; T1, T6, T10, T12 (R6 and the deferrable findings); M8, M15, A7.
## Implementation Checklist

Base `2d1cd93fe`. Branch `claude/p21b`. Owner's go-ahead for the DRAFT stamp: in chat, 2027-01-01. Baseline: 94520/0/10 @ 85d1b3178's merge ref, the base's tree (measured, run 53197824775).

- [x] T1 definite assignment per binding — lead — with T11's generator lowering, which its accepted programs need
- [x] T2 spec, three spec-block rows — lead — blocked by T1
- [x] Regen after the first Semantic/CodeGen commit — lead — blocked by T1
- [x] T3 lexer and parser — lead — blocked by T1
- [x] T4 every `IsLet` reader — lead — blocked by T3
- [x] T5 `LetEmissionInvarianceTests` — lead — blocked by T4
- [x] T6 `let` is a fact of the symbol — lead — blocked by T4
- [x] T7 module `let` — lead — blocked by T6
- [x] T8 #2125 — lead — blocked by T6
- [x] T9 shadowing — lead — blocked by T6
- [x] T10 header scopes, `while` — lead — blocked by T6
- [x] T11 generator clauses, the last rows — lead — blocked by T10
- [x] T12 walrus readers, unparser — lead — blocked by T10
- [x] T13 name-resolution axes — lead — blocked by T12
- [x] T14 spec, explanations, deviations, fixtures — lead — blocked by T12
- [x] T15 semantic model — lead — blocked by T12
- [x] Format, `/simplify`, gate, sweeps, staleness, spec examples — lead and `verification-expert` — 97396/0/10 @ fd19590e5 (measured, run 53313626024); Python Build Tools red by the scorecard baseline alone (six #1925 rows, the owner's decision)
- [x] Pull request, reviews — lead
