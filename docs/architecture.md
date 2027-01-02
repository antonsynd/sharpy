# Sharpy Compiler & Standard Library

Sharpy is a statically-typed Pythonic language for .NET. Source `.spy` files compile to C# via Roslyn.

> **See also:** `CLAUDE.md` (rules, workflow, operational contracts), `docs/language_specification/` (authoritative spec). This file is the architecture reference.

## The Three Axioms (Design Precedence)

| Priority | Axiom | When conflicts arise... |
|----------|-------|------------------------|
| 1 | **.NET** | Always compiles to valid C# for CLR. Run-time behaviour the CLR or C# defines (type initialization, initializer order, generic instantiation, numeric width) is inherited, except where the no-default clause below outranks it (N3); any other departure names the defect it removes and the cost it accepts |
| 2 | **Types** | Static typing, non-nullable by default. A CLR default never stands in for an initializer that has not run |
| 3 | **Python** | Syntax/idioms yield to above. Python is evidence for behaviour only where python3 runs the same program with the same meaning (a twin); with no twin, the two above decide. An error Python raises only because of declaration order is not evidence |

**Tie-breaks**, in order, when no rule keeps everything: (1) no silently wrong value (a CLR default standing in for an initializer that has not run, a skipped initializer, a value that depends on which initializer ran first); (2) a compile-time error over a run-time error, and either over a silently wrong value; (3) a correct program keeps its value unless a recorded decision changes it; (4) one rule for every host (module, class, generic class) over a special case. Full text: [Core Axioms](language_specification/introduction.md#core-axioms).

## Architecture & Pipeline

```
.spy → Lexer → Parser (AST) → Semantic → ValidationPipeline → Lowering (IR) → RoslynEmitter → C# → IL
```

| Stage | Key Files | Notes |
|-------|-----------|-------|
| Lexer | `Compiler/Lexer/Lexer*.cs` (partials: FStrings, Indentation, Literals), `Token.cs` | Indentation-aware tokenization |
| Parser | `Compiler/Parser/Parser*.cs` (partials: Definitions, Expressions, Primaries, Statements, Types), `Ast/*.cs` | Immutable AST records; recursive descent with precedence levels |
| Semantic | `Compiler/Semantic/` | Ordered passes — see below |
| Lowering | `Compiler/Lowering/LoweringPass*.cs`, `IrPassManager.cs`, `Passes/` | AST + `SemanticInfo` → typed immutable IR (`IrCompilation`), then feature-gated IR→IR passes (`ConstFoldPass`, `ComprehensionFusionPass`, `StackCollectionsPass`); invoked by `Project/ProjectCompiler.CodeGen.cs` (`BuildLoweringIr`) after validation and before emission; the emitter reads the pass side-tables (`FoldedConstants`, optimized comprehensions, stack-allocated literals). Design: [docs/design/lowering-ir.md](design/lowering-ir.md) |
| CodeGen | `Compiler/CodeGen/RoslynEmitter*.cs` | **SyntaxFactory only** — no string templating |

## Semantic Analysis Pipeline

**Pass 1 — Name Resolution** (`NameResolver.cs`): Collects all top-level declarations into `SymbolTable`. Runs `ResolveDeclarations()` then `ResolveInheritance()`.

**Pass 1.5 — Import Resolution** (`ImportResolver.cs`): Loads imported modules via `ModuleLoader` (caches parsed modules, detects circular imports). Registers imported symbols in the SymbolTable. `PackageResolver` handles `__init__.spy` packages.

**Pass 2 — Type Resolution** (`TypeResolver.cs`): Resolves type annotations on declarations to concrete types. Type inference provided by `TypeInferenceService` and `GenericTypeInferenceService`.

**Pass 3 — Type Checking** (`TypeChecker.cs`, split into partial files by area: Definitions, Expressions, Expressions.Access/.Calls/.Lambdas, Literals, Operators, Statements, Patterns, Utilities): Traverses the AST, infers types, records them in `SemanticInfo`, then runs the `ValidationPipeline`.

**Key registries**: `OperatorRegistry`, `ProtocolRegistry`, `BuiltinRegistry`, `ModuleRegistry`, `PrimitiveCatalog` (source of truth for primitive types and CLR mappings). A compilation sees exactly `{framework} ∪ {its own references}`: every CLR name/namespace question goes through the `ModuleRegistry`'s `AssemblyVisibility` (`Discovery/AssemblyVisibility.cs` — a process-constant index of the trusted-platform framework assemblies plus the assemblies this registry loaded; `FrameworkOnly` for a compile with no registry), never through `AppDomain` or `Type.GetType`; references load into a collectible `ReferenceLoadContext` keyed by the reference set, so a same-named assembly from another path is its own copy (`ProcessWideResolutionScanTests` keeps every process-wide resolution or load site in that one seam). The master `BuiltinRegistry` a `CompilerApi` shares across analyses is frozen after construction — a write to a master symbol throws (#2250).

**Store checks** go through `TypeChecker.CheckStore` (`TypeChecker.StoreConversion.cs`) — one entry point for every store position (declaration, assignment, return, yield, argument, default, collection element, walrus, lambda body, etc.). Value-shape predicates (integer constant conversion, float32/decimal literal narrowing, literal-derived string into `LiteralString`) live in `ImplicitConversions.cs`.

**Materialization points** — after each major phase, computed data is frozen from `SemanticBinding` onto `Symbol` properties:
1. After import resolution → `MaterializeInheritance()` (BaseType, Interfaces)
2. After type checking → `MaterializeVariableTypes()`, `MaterializeCodeGenInfo()`

### Type Narrowing

Statement-level flow (e.g. `if x is not None:` narrows `T?` → `T`) comes from CFG dataflow (`NarrowingFlowAnalysis`); expression-level scopes (ternary arms, `and`/`or` RHS) and the match-arm scope guard use `_narrowingContext` (`TypeNarrowingContext`). At every narrowed read the TypeChecker materializes a node-keyed `NarrowedReadLowering` in `SemanticInfo` (`.Unwrap()`/`.Value`/`!`/cast), which codegen applies verbatim — the emitter performs no narrowing flow re-derivation (#1081, #1080).

### Key Data Structures

- **`SemanticInfo`** — Maps AST nodes → types/symbols. Uses `ReferenceEqualityComparer` because AST nodes are records (value equality) but identity is needed. Per-file instances merge into the project-wide instance at `SemanticInfo.MergeFrom` — every node-keyed dictionary must participate or its entries are silently dropped. Node-keyed lowering carriers the emitter reads (each with a `MergeFrom` stanza and a multi-file merge-control fixture): `NarrowedReadLowering`, `TruthinessLowering`, `InterfaceCastLowering`, `SliceLowering`, `StatementLowering` (`PlainStatement` / `Discard` / `ElideNoneLiteral` / `ElideMethodGroupStatement`), `MultiAxisAccessLowering`, `OperatorLowering`, `IterationLowering`, `TargetBinding` (declare vs rebind per binding node), `ComparisonChainLowering` (per-link chain lowering, #1642); `BinaryOpLowering` (equality strategy incl. `EqualityComparerDefault`) rides the lowering IR, as do six kinds the lowering pass derives with no table behind them (P82 tranches 1–2, #2443): `IrCollectionMutation` (augmented collection mutation), `IrElidedNoneBody` (None-bodied void lambda), the Optional store wrap at an assignment, tuple element and walrus (`IrOptionalStoreWrap`, `IrOptionalWrappedElement`, `IrOptionalWalrusStore`), and `IrTypedNullScrutinee` (the `match None` typed-null cast, formerly `MatchScrutineeLowering`). Local C# spellings are symbol-keyed (`CodeGenInfo.CSharpName/Version`), allocated per function by `LocalNameAllocator` at `CodeGenInfoComputer.ComputeForModule` from the `LocalBindingLedger` that `SymbolTable.Define` appends to (#1560).
- **`SemanticBinding`** — Stores computed semantic data (CodeGenInfo, variable types) separately from symbols, materialized at phase boundaries.
- **`SymbolTable`** — Global scope of all declared symbols.

### Symbol Hierarchy

Symbols are mutable records using **reference equality** (overridden from the record default) because their properties (Type, BaseType, CodeGenInfo) are set progressively across passes.

```
Symbol (abstract)         — DeclarationSpan, DeclaringFilePath (all symbols)
├── VariableSymbol        — Type set during type checking
├── FunctionSymbol        — Parameters, ReturnType, IsStatic/Abstract/Virtual/Override
├── TypeSymbol            — TypeKind, BaseType, Interfaces, Fields, Methods, DefiningFilePath
├── ModuleSymbol          — FilePath
├── TypeAliasSymbol       — Aliased type reference
└── TypeParameterSymbol   — Generic type parameters (T in class Box[T])

PropertySymbol / EventSymbol / ParameterSymbol — standalone records (not Symbol subclasses)
```

**Position fields**: `Symbol.DeclarationLine/Column` is the statement start (used for diagnostics and identity comparisons); `Symbol.NameDeclarationLine/Column` is the name-token position (used for text edits and highlight ranges); `Symbol.EffectiveNameLine/Column` is the preferred accessor (`NameDeclarationLine ?? DeclarationLine`), and `Symbol.EffectiveNameColumnEnd` is the exclusive end column of the name token — **LSP handlers must use these for text edits, highlight ranges, and name extents. Never reconstruct a name extent from `Name.Length`; use `SymbolExtents.NameExtentLength(symbol)` or the AST node's `NameColumnEnd - NameColumnStart` (#1454). `NameExtentReconstructionScanTests` enforces this**.

### SemanticType Hierarchy

All types are immutable records inheriting from `SemanticType` (`Semantic/SemanticType.cs`):

```
SemanticType (abstract)
├── BuiltinType       — Int, Long, Float, Double, Float32, Bool, Str (singletons)
├── GenericType       — list[int], dict[str, int] (Name + TypeArguments)
├── UserDefinedType   — Classes, structs, interfaces (Name + Symbol); also CLR-backed registry builtins (bytes, Template)
├── NullableType      — T? for .NET interop (UnderlyingType)
├── OptionalType      — T? as safe tagged union (UnderlyingType)
├── FunctionType      — Lambdas/delegates (ParameterTypes + ReturnType)
├── GenericFunctionType — Generic functions with type parameters
├── ConstructorReferenceType — Bare builtin type reference as a value (`f = int`) — Sharpy's method group
├── TupleType         — tuple[int, str] (ElementTypes)
├── ModuleType        — Imported modules as namespaces
├── TypeParameterType — Generic type parameters (T in class Box[T])
├── ResultType        — T !E tagged union (OkType + ErrorType)
├── SelfType          — Self type for covariant return annotations
├── UnionType         — Tagged unions (v0.2.x placeholder)
├── TaskType          — Async Task types (v0.2.x placeholder)
├── LiteralStringType — Compile-time string literal types
├── VoidType          — None return type
└── UnknownType       — Error recovery
```

## ValidationPipeline

Pluggable validators implement `ISemanticValidator` with an `Order` property (lower runs first). **Responsibility split**: the TypeChecker handles type mismatches and in-progress inference; the ValidationPipeline handles self-contained AST analyses that don't need active inference state. Base classes: `ValidatingAstWalker` (visitor-pattern traversal — override `VisitXxx`) or `SemanticValidatorBase` (custom traversal — override `Validate()`).

- **Order 50**: `ModuleLevelValidator` — Entry point validation
- **Order 51**: `TypeBodyStatementValidator` — Statements in a class/struct/interface/union body (`let` / `var` → SPY0340 with the field steer)
- **Order 52**: `CircularImportUsageValidator` — Circular import usage detection
- **Order 53**: `DeclarationPositionValidator` — One verdict per declaration position, three arms: a type definition outside the module body / a type body, or an import outside the module body (function, block, class body), is SPY0708 (#2063, R-CS); a builtin-named `type` alias at a non-declaring position is SPY0212 (#2319; NameResolver owns the declaring positions); a nested `def` re-declaring a name of its block, an enclosing/enclosed block, or another arm of the same `match` in one function is SPY0204 (#2314, R-HJ)
- **Order 55**: `NamingConventionValidator` — Naming convention checks
- **Order 56**: `TransitionWarningValidator` — Transition hints for Python/C# behavioral differences
- **Order 57**: `BuiltinNameShadowingValidator` — Value-position builtin shadowing (SPY0483)
- **Order 58**: `LocalNameCollisionValidator` — Locals colliding after mangling (SPY0522)
- **Order 60**: `DecoratorValidator` — Decorator validation
- **Order 62**: `BodylessSyntaxValidator` — Deprecation warnings for body-less method syntax
- **Order 65**: `SourceGeneratorValidator` — Source generator attribute validation
- **Order 140**: `ConstructorOverloadValidator` — Duplicate constructor signatures
- **Order 145**: `StructRulesValidator` — Struct constructor field initialization
- **Order 146**: `AbstractMemberValidator` — Abstract member in non-abstract class (SPY0493)
- **Order 147**: `EnumRulesValidator` — Enum value type consistency
- **Order 150**: `SignatureValidator` — Dunder method signatures
- **Order 152**: `ConversionOperatorValidator` — Conversion operator validation
- **Order 155**: `GeneratorValidator` — Generator function validation
- **Order 160**: `EqualityContractValidator` — Equality contract checks
- **Order 170**: `InterfaceConflictValidator` — Interface conflict detection
- **Order 250**: `ConstantPositionValidator` — Every constant position (def/lambda/`__init__`/dataclass parameter defaults, bracket-attribute arguments, match-case constant patterns). Consults `Validation/ConstantDefaultClassifier`, the one emittable-constant classifier (per-site admission tables `ParameterDefault`, `LambdaParameterDefault`, `DecoratorArgument`, `ModuleConst`); `DecoratorValidator` and `CodeGenInfoComputer` (`IsCompileTimeConstant`) read the same tables, and the emitter prints what they admit without re-deriving constant-ness
- **Order 251**: `InitializerCycleValidator` — rule N3's cycle graph (plan-775c50 D8): every module and `@static` value with an initializer and every `const` is a node; a read resolved through the checker's bound symbols (never the spelling) is a CERTAIN edge where its slot and every enclosing slot are evaluated whenever the initializer is (`SlotMap`, equal to `InitializerDependencyDifferentialTests`' classification), and a LEXICAL edge between two consts anywhere; a node on a certain cycle no plain store in the module names, or on a const-only lexical cycle, is SPY0278. SPY0618 no longer refuses forward reads (plan-775c50 D9; the code retired by plan-777361 D9): N3 makes the value ready instead, and N2's ambiguity (a class-body read at or after its member's declaration under an outer binding, any member kind and position) is the checker's SPY0619 (`TryResolveClassBodySiblingRead`, plan-777361 D3)
- **Order 400**: `ControlFlowValidator` — CFG-based unreachable code, missing returns
- **Order 402**: `DefiniteAssignmentValidator` — bare-declared variable use-before-assign (#1559)
- **Order 405**: `ExhaustivenessValidator` — Match statement exhaustiveness checks
- **Order 406**: `MatchArmOrderValidator` — non-trailing irrefutable match arm (SPY0700, #1624)
- **Order 410**: `PropertyValidator` — Property validation
- **Order 411**: `FinalFieldValidator` — Final field validation
- **Order 412**: `EventValidator` — Event validation
- **Order 413**: `ModuleMemberStoreValidator` — a store to another module's `const` or `let` (`m.x = e`, SPY0225)
- **Order 414**: `FrozenDataclassValidator` — frozen dataclass field reassignment outside `__init__` (SPY0706, #1902)
- **Order 415**: `VarianceValidator` — Variance validation
- **Order 420**: `UnusedVariableValidator` — Unused variable warnings
- **Order 430**: `UnusedImportValidator` — Unused import warnings
- **Order 435**: `MustUseValidator` — Unused must-use carrier warnings (Result/Optional, `@must_use`)
- **Order 450**: `AccessValidator` — Private/protected member access
- **Order 460**: `DunderInvocationValidator` — Direct dunder call warnings
- **Order 480**: `InterfaceImplementationValidator` — Interface method implementation checks
- **Order 500**: `ProtocolValidator` — Protocol validation
- **Order 501**: `OperatorValidator` — Operator validation

## Code Generation

The `RoslynEmitter` is split into partial files by area — entry/name resolution (`RoslynEmitter.cs`), `.Expressions.*` (Access, Calls, Comprehensions, Literals, Operators), `.Statements.*` (Assignments, ControlFlow), `.TypeDeclarations`, `.ClassMembers.*` (Constructors, Dataclass, Events, Iterators, LruCache, Methods, Properties), `.CompilationUnit`, `.ModuleClass`, `.Operators`, `.Patterns`, `.TestFixtures`, plus `RoslynEmitterFactory.cs`.

**Emitter purity guards (CLAUDE.md Rule 2).** Pick the materialization pattern by owner: **symbol-keyed** on `Symbol.CodeGenInfo` (frozen at `MaterializeCodeGenInfo`) when a discovered `Symbol` owns the fact; **node-keyed** in a `SemanticInfo` dictionary (e.g. `BinaryOpLowering`, `IndexAccessLowering`, resolved CLR member names; merged at `SemanticInfo.MergeFrom`) when the fact belongs to an AST node with no owning symbol. CLR inspection belongs to `Discovery/ClrTypeBridge`/`ClrTypeHelper`. Enforced by `EmitterCarrierOnlyConformanceTests`: the deny universe is every type in the compiler's `Semantic` namespaces (enumerated by reflection, so it cannot go stale), and CodeGen may name only the materialized-fact carriers, ratcheted per-file-per-type against issues that drain on fix. `EmitterBannedTokenScanTests` is a five-substring backstop, **not** Rule-2 evidence (#1475).

**Name resolution strategy**:
- Module-level symbols → `Symbol.CodeGenInfo` (precomputed during semantic analysis)
- Local variables → `Symbol.CodeGenInfo` (precomputed by `LocalNameAllocator` at `ComputeForModule`; monotonic versioning: x, x_1, x_2; rebinding chains share the root's spelling)
- Types → SymbolTable lookup

**Type mappings** (`CodeGen/TypeSyntaxMapper.cs`): `int` → `int`, `long` → `long`, `str` → `string`, `float` → `double`, `list[T]` → `Sharpy.List<T>`, `dict[K,V]` → `Sharpy.Dict<K,V>`, `set[T]` → `Sharpy.Set<T>` (Sharpy.Core wrappers delegate to .NET types internally). Collection type name constants live in `Shared/CSharpTypeNames.cs`. A separate `Discovery/ClrTypeMapper.cs` maps CLR types back to Sharpy `SemanticType` instances.

**Value readiness (rule N3, plan-775c50 D2–D5).** `CodeGenInfo.StaticStorage` (Const, Guarded, Plain; round-tripped by `SymbolSerializer`) picks a module or `@static` value's shape, never its type. A Guarded value is a backing field, a state byte, an initializer method and a same-named property (`ref` for a variable or `@static` field, `ref readonly` for a computed `const`, `get` / `set` for a property default) whose getter checks one folded `__Swept.Done` flag; a plain store goes through its `__set` helper. Each host (a module, a class with Guarded values, each closed generic type) has one `__Sweep` in declaration order; `Main` and an importer's sweep require a module through its `[SharpyLoadEntry]` `__Load`. The runtime is `Sharpy.StaticInit` in Sharpy.Core; every generated helper is `[CompilerGenerated]`, which discovery skips (D10).

**Name mangling** (`Shared/NameMangler.cs`): `snake_case` → `PascalCase`, `__init__` → constructor, `__add__` → `operator+`, `__str__` → `ToString()`.

## Multi-File & Incremental Compilation

`ProjectCompiler` (in `Project/`) and `ProjectFileParser` (the single `.spyproj` parser + discovery helper, in `ProjectConfig.cs`) handle multi-file projects:

```bash
src/Sharpy.Cli/bin/Debug/net10.0/sharpyc project path/to/project.spyproj [--incremental]
```

**Incremental** (`IncrementalCompilationCache`, `SymbolSerializer`, `SymbolCache` in `Project/`): first build compiles everything and caches symbols + generated C# to `obj/{Config}/.sharpy-symbols`; later builds skip files whose content hash matches `obj/{Config}/.sharpy-cache` AND whose dependencies are unchanged (transitive, via the cached dependency graph). Caches invalidate on compiler-version change, schema-version change, source change, or a change to any non-source input recorded in the facts key (`ProjectFactsOf`: entry point, output type, root namespace, source root, effective feature set, target framework, configuration, test host, `#line` emission, and each reference, module-path assembly and resolved package assembly by path, size and mtime; warnings-as-errors and suppressed warnings are replay-time policy and stay out); force a full rebuild with `--clean` or by deleting the cache files. `.sharpy-cache` also records the last successful build (`LastBuild`: source set, build environment, policy-free diagnostics), so the CLI's `--incremental` returns before loading any reference when every input matches, replaying those diagnostics under the current warning policy (#2468).

## Sharpy.Core

- **Wrap .NET internally, expose Python API** — `list.append()` not `Add()`
- **Partial class pattern**: types split across `Partial.{Type}/` directories (`Partial.List/List.Methods.cs`, `List.Slicing.cs`, `List.Interfaces.cs`)
- **Builtins**: `partial class Builtins` split across `Print.cs`, `Len.cs`, `Range.cs`, etc.
- **Core modules**: Operator (comparison helpers) and Copy (shallow/deep copy) stay in Core due to collection type dependencies
- **Python semantics**: negative indexing, slicing, Python-matching exceptions
- Multi-targets `net10.0;netstandard2.1` — C# 9.0 on `netstandard2.1` (no global usings, file-scoped namespaces, or record structs), `LangVersion 14` on `net10.0` (`#if NET10_0_OR_GREATER` for net10.0-only paths). `Sharpy.Compiler` and `Sharpy.Cli` target `net10.0` only, with `LangVersion latest`. .NET 11 / C# 15 (released 2026-11-10) is not a target yet: #2548

## Sharpy.Stdlib

- Standard library modules (json, os, re, numpy, datetime, …) live one directory per module in `src/Sharpy.Stdlib/`; `modules/` holds per-module `.csproj` packaging.
- `spy/` holds `.spy` **source** modules: for spy-sourced modules (the `MODULES` mapping in `build_tools/regenerate_spy_stdlib.sh`) the C# under `<Module>/` is *generated* — never hand-edit; run the script (CI gate: `check_spy_staleness.sh`).
- Depends on Sharpy.Core (ProjectReference), not the reverse; same multi-targeting as Core. The compiler has **zero compile-time dependency** on Stdlib — modules are discovered at runtime via `ModuleRegistry.LoadReference()`.
- NuGet deps: MathNet.Numerics (numpy), Microsoft.Data.Sqlite (sqlite3), Tomlyn (toml), YamlDotNet (yaml).
- **Protocol interfaces** enable builtin dispatch at compile time: `ISized` (`int Count`, for `len()`), `IBoolConvertible` (`bool IsTrue`, for `bool()`), `IReverseEnumerable<T>` (`GetReverseEnumerator()`, for `reversed()`). The emitter implicitly adds them to a class's base list when the corresponding dunder (`__len__`/`__bool__`/`__reversed__`) is present, emitting the SPY1001 info diagnostic.
- **Dunder-driven protocol synthesis** (CLAUDE.md › Core & Stdlib Conventions): the compiler synthesizes `ISized`/`IBoolConvertible`/`IReverseEnumerable<T>` during inheritance resolution when `__len__`/`__bool__`/`__reversed__` is present, so the type checker sees them (SPY1001).
- **The layer ladder** (CLAUDE.md › Core & Stdlib Conventions; language before compiler): a Python behaviour on a Core/Stdlib type is expressed at the LOWEST rung that can carry it, and every plan design decision names its rung and why the lower rungs cannot: (1) Sharpy source — a spy-sourced stdlib module or a spec example; (2) Core/Stdlib C# in the dunder table's spelling (`docs/language_specification/dunder_methods.md`), discovered by reflection — `__eq__` is `operator ==`/`!=` + `Equals` (model `Dict.cs`), `__len__`/`__bool__`/`__reversed__` are `ISized`/`IBoolConvertible`/`IReverseEnumerable<T>`, `__contains__` is a public `Contains(T)`, `__iter__` is `IEnumerable<T>`; (3) a bridge/registry rule keyed on CLR identity (`ClrTypeBridge`, `ProtocolMembership.HasClrProtocol`); (4) a semantic rule keyed on a builtin NAME (`BuiltinNames.X`) — last resort, with a comment naming what the CLR surface cannot express. The checker discovers CLR operators from BOTH operand types (`TypeInferenceService.TryInferClrBinaryOp`), so a cross-type operator is an overload on either type, never a checker arm. A name-keyed rule where rung 2 was available is the "name-keyed alias diverging from reflection" meta-class (#1933).

## Testing Patterns

### File-Based Tests (`src/Sharpy.Compiler.Tests/Integration/TestFixtures/`)
```
feature/test.spy + test.expected      # Success (exact stdout match)
errors/bad.spy + bad.error            # Failure (substring in error; line ending @line:col also checks location)
multifile/main.spy + lib.spy + main.expected  # Multi-file (dir with main.spy entry point)
feature/test.spy + test.expected.cs   # C# snapshot (Roslyn-normalized)
```
Auto-discovered. `.skip` skips, `.warning` for warning expectations (an empty file expects **no** warnings; non-empty lines are expected substrings; combinable with `.expected`), `.features` enables experimental features (one name per line, `main.features` project-wide for multi-file; unknown names fail discovery loudly; pair each gated fixture with an ungated twin expecting SPY0331, see `TestFixtures/experimental/`).

Regenerate C# snapshots: `/regenerate-snapshots`, or `UPDATE_SNAPSHOTS=true .claude/scripts/dotnet-serialized test --filter "FullyQualifiedName~FileBasedIntegrationTests" --logger "console;verbosity=normal"`

### Programmatic Tests
```csharp
var result = CompileAndExecute("print(1 + 2)");
Assert.Equal("3\n", result.StandardOutput);
```
Multi-file: `ProjectCompilationHelper` (`WithRootNamespace(...).AddSourceFile(...).CreateProjectFile()`, then `Compile()`).

### Standing class-contract harnesses
Whole defect classes are guarded by conformance sweeps that ratchet against an allowlist next to the test (drain on fix; every entry cites an issue): roster and contracts in [docs/design/gap-discovery-contracts.md](design/gap-discovery-contracts.md); the process rules a fix must satisfy (class before cell, mutation-tested guards, control runs, `@ sha (measured)` counts) in [docs/design/verification-contract.md](design/verification-contract.md). CI runs the `InteropConformance`, `MetamorphicCorpus`, and `DifferentialExecution` sweeps as separate steps, excluded from the main Compiler test step.

A new hand-rolled switch on an AST `Node` or lowering `IrNode` subtype must be rostered in `DispatchSiteInventoryTests` with a justification category; the `*TotalityTests` family pins arm sets against reflection universes so a new kind fails every member site at once.

Emitter code that places a *generated* expression under an operator, cast, member access, `is` pattern, prefix/postfix operator, `await`, conditional test or element/conditional access builds the node through `EmittedTreePrecedence` (`Binary`, `Member`, `Cast`, `Prefix`, `Postfix`, `Conditional`, `IsPattern`, `Await`, `Element`, `ConditionalAccess`, or `Operand` directly), never through the raw `SyntaxFactory` call: the default compile path reparses the printed C#, so an unparenthesized lower-precedence operand re-associates (#1727, #1712). `EmittedTreePrecedence.Violations` is asserted on every `EmitterTestPipeline` emission and over both `ReparseEquivalenceConformanceTests` corpus arms, and fires as SPY0524 in production.

## Feature Implementation Order

```
Lexer → Parser → Semantic → Validation → CodeGen → LSP → Tests
```

**Experimental features** (default-off, behind a flag) follow [docs/design/feature-lifecycle.md](design/feature-lifecycle.md): register in `FeatureFlags.KnownFeatures`, gate through the `FeatureGateChecker` registry (ungated use → SPY0331), then graduate or delete per that policy.

**SPY0908 policy:** [docs/design/spy0908-policy.md](design/spy0908-policy.md) — SPY0908 is a net, not an error channel; every fix names its semantic check or lowering.

## Compiler Subdirectories

| Path | Purpose |
|------|---------|
| `Analysis/ControlFlow/` | `ControlFlowGraph`, `ControlFlowGraphBuilder`, `BasicBlock` |
| `Diagnostics/` | `DiagnosticBag`, `DiagnosticCodes`, `DiagnosticExplanations`, `DiagnosticRenderer`, `CompilationMetrics` |
| `Lowering/` | `IrNode`/`IrExpressions`/`IrStatements` (typed immutable IR), `LoweringPass*.cs` (AST → IR), `IrTreeRewriter`, `IrPassManager` (feature-gated pass registry), `Passes/` (`ConstFoldPass`, `ComprehensionFusionPass`, `StackCollectionsPass`) |
| `Discovery/` | CLR type discovery: `ClrTypeMapper`, `CachedModuleDiscovery`; `Caching/` holds `OverloadIndex`, `OverloadIndexCache`, `AssemblyIdentity` |
| `Shared/` | `CSharpKeywords` (keyword escaping), `CSharpTypeNames` (collection type constants), `NameMangler` |
| `Model/` | `CompilationUnit`, `CompilationUnitFactory`, `ProjectModel` |
| `Logging/` | `ICompilerLogger`, `StructuredLogger`, `ConsoleCompilerLogger`, `NullLogger` |
| `Project/` | `ProjectCompiler`, `DependencyGraph`, incremental-compilation caches (`.spyproj` parsing lives in `ProjectConfig.cs`'s `ProjectFileParser`) |
| `Services/` | `CompilerServices`, `CompilerServicesBuilder` (adapter pattern) |
| `Text/` | `ILocatable`, `SourceText`, `TextSpan` |
| `Utilities/` | `EditDistance`, `PathNormalizer` |

## Project Layout

| Path | Purpose |
|------|---------|
| `src/Sharpy.Compiler/` | Compiler pipeline |
| `src/Sharpy.Core/` | Runtime essentials: primitives, collections, builtins, protocol interfaces |
| `src/Sharpy.Stdlib/` | Standard library modules |
| `src/Sharpy.Cli/` | CLI (`System.CommandLine`) |
| `src/Sharpy.Lsp/` | Language Server Protocol server (OmniSharp-based) |
| `src/*.Tests/` | Unit + integration tests |
| `docs/language_specification/` | **Authoritative** spec |
| `build_tools/` | Python-based build automation and dogfooding tools (own CLAUDE.md) |
| `.claude/agents/` | Claude Code agent definitions |

## CI/CD

`.github/workflows/`: `dotnet10.yml` (tests on .NET 10; every workflow pins `dotnet-version: 10.0.x` until #2548), `docs.yml` (mkdocs + playground), `python-build-tools.yml` (pytest for `build_tools/`), `benchmarks.yml`, `cross-language-benchmarks.yml`, `nightly.yml` (property tests on a time budget and the fuzz suite at a higher scale, fresh seeds each night), `vscode-extension.yml`, `auto-tag.yml`, `release.yml`. An `.editorconfig` at the repo root enforces C# formatting and naming conventions.
