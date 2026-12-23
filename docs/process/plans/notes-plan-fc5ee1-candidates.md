# Notes for plan-fc5ee1 — CodeGen simplification: the vetted candidate inventory

NOT a plan. This is the work list `docs/process/plans/plan-fc5ee1.md` decides over: 98 candidates from five read-only reviewers (one per file group of `src/Sharpy.Compiler/CodeGen/`), each attacked by a skeptic that did not write it. Measured @ 36edef5c3 on 2026-12-23. Nothing here was built from a changed tree or compared old against new: every "none found" rests on reading and on emitting probe programs with the base compiler. The plan's D2 says what an implementer must still run per candidate.

Verdicts: 61 keep, 35 narrow (do the narrowed form), 2 drop. Estimated lines removed by the 96 that survive: about 3,900 of 31,533 (the reviewers' estimates, not measured).

Fields. **Form**: the change (for a narrowed candidate, the narrowed form is the one to do). **Sites**: paths are relative to `src/Sharpy.Compiler/CodeGen/`. **Copies differ**: every difference between the copies the reviewer saw. **Trap**: the input for which a careless form changes emitted text, from the skeptic. **Pins**: tests, census files and tools that name an involved member or count its sites. **Probe**: the old-against-new comparison this candidate needs beyond the corpus. **After**: ordering against other candidates.

## Classes that span file groups

Several groups proposed the same helper. Each class lands once, for all of CodeGen, before the per-file candidates that touch the same lines (plan-fc5ee1 phase 2).

| Class | Candidates | The one helper |
|---|---|---|
| K1 no-op parameter loops | DECL-1, MEMBERS-1 | none: deletion |
| K2 initialised local declaration | STMT-1, EXPR-2, OPS-6, OPS-7 | one `T name = init;` / `var name = init;` builder taking finished syntax |
| K3 async and generator return type | DECL-3, MEMBERS-15, STMT-14 | one wrap over an already mapped type; the caller passes the generator flag |
| K4 declaration epilogue | DECL-5, MEMBERS-3, MEMBERS-4, DECL-8 | doc comment, attribute list, type parameters and constraints, each its own helper |
| K5 static helper calls | EXPR-5, OPS-5, OPS-14 | one builder per spelling (`global::` and plain stay apart) |
| K6 receiver parameter rule | MEMBERS-9, MEMBERS-14, OPS-16 | one named test per spelling of `self` / `cls` |
| K7 Optional and Result construction | EXPR-12, OPS-15 | one factory builder; the `global::` sites stay as they are |
| K8 scope-sink capture | DECL-18, EXPR-20 | `WithScopeSink` |

## DECL — Emitter core, compilation unit, module class, type declarations, static values, test fixtures

### DECL-1 — Delete the dead 'track parameters as declared variables' loops

`keep` · worth high · dead-code · about −75 lines

- **Form:** Delete each loop and its comment, and the empty `if (stmt is ClassDef or ...) { }` in ModuleClass. No helper needed.
- **Sites:** RoslynEmitter.TypeDeclarations.cs:101-114; RoslynEmitter.ModuleClass.cs:827-843; RoslynEmitter.ModuleClass.cs:234-238; RoslynEmitter.ClassMembers.Methods.cs:221-237; RoslynEmitter.ClassMembers.Methods.cs:625-634; RoslynEmitter.ClassMembers.Constructors.cs:52-60; RoslynEmitter.ClassMembers.Iterators.cs:75-83; RoslynEmitter.ClassMembers.Iterators.cs:176-183; RoslynEmitter.ClassMembers.Iterators.cs:245-252; RoslynEmitter.ClassMembers.Properties.cs:181-187; RoslynEmitter.ClassMembers.Properties.cs:213-222; RoslynEmitter.ClassMembers.Properties.cs:469-476; RoslynEmitter.ClassMembers.Properties.cs:600-611; RoslynEmitter.ClassMembers.Properties.cs:1015-1024
- **Copies differ:** Some call ParameterCSharpName, some only skip self/cls. The only side effect found is that ParameterCSharpName -> GetCSharpNameForSymbol throws InvalidOperationException when a parameter symbol has no CodeGenInfo. GenerateParameter makes the same call for the same parameters at most sites. At __next__ (Iterators 75-83), later __setitem__ parameters and custom-getter parameters the loop is the only call, so an internal invariant failure would no longer throw there.
- **Trap:** none found (a missing-allocation internal error could surface at a different site or not at all; no program found that reaches it)
- **Pins:** None by member name. ModuleClass.cs deletions lie below line 135, so the line-exact exemption in src/Sharpy.Compiler.Tests/Semantic/ExplicitInterfaceKeyCensusTests.cs:74 does not move. Re-run src/Sharpy.Compiler.Tests/CodeGen/EmitterCarrierOnlyConformanceTests.cs in case a deleted line named a counted type.
- **Probe:** Module function, method, constructor, interface default method, indexer get and set, __next__, __iter__, __reversed__, mixed auto/function property, late-bound default parameter, and a test-host function consuming a fixture.
- **After:** touches the same methods as DECL-3 and DECL-5

### DECL-2 — Delete three uncalled predicates and the write-only _memberDataVariables set

`keep` · worth medium · dead-code · about −35 lines

- **Form:** Delete the three methods, the field, its Clear and both Adds.
- **Sites:** RoslynEmitter.cs:1143-1177; RoslynEmitter.cs:470-474; RoslynEmitter.ModuleClass.cs:120; RoslynEmitter.ModuleClass.cs:535; RoslynEmitter.TypeDeclarations.cs:1897
- **Copies differ:** Not a merge. If an Add's return value or argument has a side effect it must be kept; none was seen.
- **Trap:** none found
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/emitter-inspection-allowlist.txt: the RoslynEmitter.cs Symbol count falls (by my count 11 to 8; confirm with the scanner). Removing ModuleClass.cs:120 moves the line-exact exemption RoslynEmitter.ModuleClass.cs:135 in src/Sharpy.Compiler.Tests/Semantic/ExplicitInterfaceKeyCensusTests.cs:74.
- **Probe:** One test-host program with @test.parametrize over a module variable; otherwise the build proves it.
- **After:** DECL-11 shifts the same exempted line in ModuleClass.cs

### DECL-3 — One helper for the async/generator return-type wrap

`keep` · worth high · duplication · about −45 lines

- **Form:** `TypeSyntax WrapReturnTypeForAsyncOrGenerator(FunctionDef func, TypeSyntax mapped, bool isGenerator)`; each site keeps its own mapping and calls it. Optionally `TypeSyntax MapReturnTypeOrVoid(TypeAnnotation?)` for the seven `ReturnType != null ? MapType : void` sites (TypeDeclarations 65 and 2200, ModuleClass 790, Statements 271, Methods 53 and 598, LruCache 112).
- **Sites:** RoslynEmitter.TypeDeclarations.cs:64-88; RoslynEmitter.ModuleClass.cs:790-807; RoslynEmitter.Statements.cs:270-291; RoslynEmitter.ClassMembers.Methods.cs:84-103
- **Copies differ:** Methods guards the generator arm with !DunderMapping.IsDunderMethod(func.Name), so an async generator dunder falls through to the Task arm; that caller passes `_isCurrentMethodGenerator && !dunder`. Methods also substitutes the protocol return type between mapping and wrapping, hence the helper takes an already mapped type. The Task<T> test is `func.ReturnType != null && !IsVoidType(mapped)` in all four, evaluated on the mapped type.
- **Trap:** None if the dunder guard is kept. Without it: a class with async def __contains__ that yields would change from Task<bool> to a stream type.
- **Pins:** emitter-inspection-allowlist.txt counts calls to the emitter's own TaskType(): one row each for ModuleClass, Methods, Statements and TypeDeclarations. Put the helper in RoslynEmitter.TypeDeclarations.cs (its row stays 1) and delete the other three rows; RoslynEmitter.cs has no TaskType row and would need a new one. NameCasing.ResolveMethod sites are pinned per member in src/Sharpy.Compiler.Tests/CodeGen/ModuleCalleeQualificationMatrixTests.cs, so the host methods keep their names and calls. src/Sharpy.Compiler.Tests/CodeGen/EmitterAnnotationRederivationScanTests.cs bans MapType(x.ReturnType) in the enumerator partials.
- **Probe:** sync/async x generator/not x None/T/no annotation x module function, method, local function, @test function; plus async generator __iter__ and __contains__.
- **After:** calls the wrappers of DECL-4; same methods as DECL-1 and DECL-5

### DECL-4 — Build the IEnumerable/IAsyncEnumerable/IEnumerator/Task wrappers through QualifiedGenericName

`narrow` · worth medium · reuse · about −45 lines

- **Form (narrowed):** WrapInIEnumerable, WrapInIAsyncEnumerable, WrapInIEnumerator and the generic Task wrapper become one-line calls to TypeSyntaxMapper.QualifiedGenericName; Iterators.cs 296-306 calls WrapInIEnumerator. Leave TaskType() and ConvertSynthesizedInterfaceToBaseType alone.
- **Why narrowed:** The four wrappers hand-build what TypeSyntaxMapper.QualifiedGenericName builds. The ConvertSynthesizedInterfaceToBaseType part is misdescribed: three arms build names by hand and only the default arm parses; parsing them all trades factory tokens for parser tokens for little gain.
- **As proposed:** Each wrapper becomes one expression, e.g. `QualifiedGenericName("System.Collections.Generic.IEnumerable", t)`. Iterators calls WrapInIEnumerator. The switch computes the namespace name once.
- **Sites:** RoslynEmitter.cs:680-734; RoslynEmitter.cs:740-747; RoslynEmitter.ClassMembers.Iterators.cs:296-306; RoslynEmitter.TypeDeclarations.cs:755-763; TypeSyntaxMapper.cs:1070-1138
- **Copies differ:** These wrappers use the non-global:: spelling and must keep it. FuncOfTaskType (TestFixtures 459) and Expressions.Access.Calls.cs:589 use global:: and are excluded. TaskType is non-generic, so it shares only the prefix.
- **Trap:** none found for the narrowed form; using a global-qualified helper instead would change every wrapped return type
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/GlobalQualifiedNameConformanceTests.cs bans raw ParseName/ParseTypeName outside marked lines. Allowlist TaskType rows count calls to TaskType(), so keep that method.
- **Probe:** sync and async generators, async functions with and without a value, a class with __iter__ and __reversed__.
- **After:** land before or with DECL-3

### DECL-5 — Shared epilogue helpers for doc comments, type parameters and constraints

`narrow` · worth medium · duplication · about −80 lines

- **Form (narrowed):** WithDocComment<T>(T node, string? doc) used in place at the 21 sites, still the last step; and two small list builders (method form, type form with variance) returning null when empty, followed by the existing GenerateConstraintClauses. No bundled helper.
- **Why narrowed:** The repeated doc comment and type parameter list code is real, but a single bundled finishing helper would need flags: the order of attributes, modifiers and type parameters differs between sites, and unions take type parameters without constraint clauses.
- **As proposed:** `T WithDocComment<T>(T node, string? doc) where T : SyntaxNode`, plus helpers returning the TypeParameterListSyntax? and the constraint-clause list, one for the method form and one for the type form. Returning list syntax avoids depending on what TypeDeclarationSyntax's base exposes (not checked).
- **Sites:** RoslynEmitter.TypeDeclarations.cs:149-156,458-466,580,940-948,973,1000-1008,1035,1308,1519,2069,2221-2229,2234; RoslynEmitter.ModuleClass.cs:870-883; RoslynEmitter.ClassMembers.Methods.cs:334-341,416,518,648-655; RoslynEmitter.ClassMembers.LruCache.cs:369-376; RoslynEmitter.ClassMembers.Constructors.cs:239; RoslynEmitter.ClassMembers.Iterators.cs:202,279; RoslynEmitter.ClassMembers.Properties.cs:246; RoslynEmitter.CompilationUnit.cs:68; RoslynEmitter.TestFixtures.cs:233,452; RoslynEmitter.Statements.cs:319-325
- **Copies differ:** Method form uses GenerateMethodTypeParameterSyntax (no variance); type form uses GenerateTypeParameterSyntax (variance). The union (TypeDeclarations 2030-2037) emits no constraint clauses and must stay so. The doc comment must be applied after attributes and modifiers, because leading trivia attaches to the first token.
- **Trap:** None for the narrowed form. A shared helper that always adds constraint clauses would add a where clause to a generic union with a constraint. A doc comment attached before the attribute list would move inside the declaration.
- **Pins:** none by name; src/Sharpy.Compiler.Tests/CodeGen/ModuleCalleeQualificationMatrixTests.cs keeps the host methods' names
- **Probe:** Docstring + attribute + constrained generic on each declaration kind (function, method, local function, class, struct, interface, enum, delegate, union, property, event); variance on interface and delegate; a non-generic twin of each.
- **After:** same methods as DECL-1 and DECL-3

### DECL-6 — One ParameterSymbol -> ParameterSyntax builder

`narrow` · worth medium · duplication · about −35 lines

- **Form (narrowed):** ParameterFromSymbol(ParameterSymbol) for the three sites only. The constructor forwarder keeps its own .WithDefault(GenerateParameterDefault(...)). No ReturnTypeFromSymbol, and the re-export method is excluded.
- **Why narrowed:** Three sites build a parameter from a ParameterSymbol by the same rule. The return-type helper adds a SemanticType mention that raises a ratcheted count for two sites' saving. The re-export method has different rules.
- **As proposed:** `ParameterSyntax ParameterFromSymbol(ParameterSymbol p)`; the constructor site adds its default clause to the result. `TypeSyntax ReturnTypeFromSymbol(SemanticType?)` for the two return sites.
- **Sites:** RoslynEmitter.TypeDeclarations.cs:826-838; RoslynEmitter.TypeDeclarations.cs:883-904; RoslynEmitter.ClassMembers.Constructors.cs:623-651; RoslynEmitter.TypeDeclarations.cs:812-817,870-877
- **Copies differ:** Only Constructors emits a default (GenerateParameterDefault(p.DefaultValue, p.Type is OptionalType)); bridge and stub must stay without one. ModuleClass 676-683 (re-export) is excluded: it has no variadic, default or Unknown handling, so merging would change output.
- **Trap:** none found for the narrowed form
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/EmitterParameterDefaultSeamConformanceTests.cs: SeamSiteCount 5 and NullSentinelCount 4. emitter-inspection-allowlist.txt: Constructors.cs UnknownType 1 to 0 (delete the row), TypeDeclarations.cs UnknownType 4 to 3; a SemanticType mention would raise 1 to 2 and fail. src/Sharpy.Compiler.Tests/Integration/BacktickEscapedForwarderTests.cs covers the names.
- **Probe:** Self bridge, abstract stub and exception-subclass constructor forwarder, each with a variadic, a default, a keyword-only, a backtick-named and an unresolved-type parameter.
- **After:** DECL-17 (VariadicArrayType)

### DECL-7 — Share the common parts of the sync and async fixture classes

`narrow` · worth medium · duplication · about −45 lines

- **Form (narrowed):** FixtureValueProperty(type) on top of ClrDefaultInitializer(), FixtureValueAssignment(expression) and FixtureTeardownField(type). Keep the generation order setup, value, teardown.
- **Why narrowed:** The value property, value assignment and teardown field are the same in the sync and async fixture classes. The bigger pieces are not worth it: the finishing helper needs four parameters, and the lambdas, conditional access and if-statement are pinned to their current methods.
- **As proposed:** Small helpers: FixtureValueProperty(type), FixtureValueAssignment(expr), FixtureTeardownField(delegateType), FinishFixtureClass(name, members, baseTypes, func), and one enumerator of non-receiver parameters. Keep the two outer methods.
- **Sites:** RoslynEmitter.TestFixtures.cs:151-154,167-170,191-206,221-236; RoslynEmitter.TestFixtures.cs:347-361,367-370,382-385,444-455; RoslynEmitter.TestFixtures.cs:264-276,291-304; RoslynEmitter.StaticValues.cs:56-58
- **Copies differ:** Teardown type is System.Action? vs Func<Task>?. Sync has a constructor, Dispose and an optional IDisposable; async has InitializeAsync/DisposeAsync and always IAsyncLifetime, an async lambda and CS1998 awaits, and generates under SetAsyncScope(true). User code is generated in the order setup, value, teardown, which fixes temp-name numbering. GetConsumedBuiltinFixtures and GetConsumedFixtures have different early exits; share only the loop.
- **Trap:** None found by reading. Generating the value expression before the setup statements would renumber hoisted temporaries.
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/SinkPushingTotalityTests.cs ExemptSites: GenerateFixtureClass (ConditionalAccessExpression, ParenthesizedLambdaExpression) and GenerateAsyncFixtureClass (IfStatement, ParenthesizedLambdaExpression) must stay there, stale rows fail. src/Sharpy.Compiler.Tests/CodeGen/LayoutFactConsumerScanTests.cs names RegisterFixture. emitter-inspection-allowlist.txt: TestFixtures.cs NullableType 2 to 1 if it moves into the helper; TaskType stays 4.
- **Probe:** Test host: sync/async x return/yield/no value x docstring or not x a value expression with a walrus or comprehension.
- **After:** none

### DECL-8 — Helpers for string-argument attributes

`keep` · worth medium · duplication · about −60 lines

- **Form:** `AttributeListSyntax StringAttribute(NameSyntax name, params string[] args)` and `AttributeArgumentSyntax NamedStringArgument(string name, string value)`, both on MakeStringLiteral. Other raw string literals (TypeDeclarations 1399, 1404, 1444, 1454, 1954; StaticValues 364, 373) can call MakeStringLiteral.
- **Sites:** RoslynEmitter.cs:625-629; RoslynEmitter.ModuleClass.cs:364-370,381-391; RoslynEmitter.TypeDeclarations.cs:1253-1258,1647-1652,1664-1674; RoslynEmitter.TypeDeclarations.cs:1689-1700,1770-1775,1840-1845; RoslynEmitter.Statements.Assignments.cs:1269-1275; RoslynEmitter.Expressions.Literals.cs:715
- **Copies differ:** Attribute names are spelled differently per site (some global::-qualified), so the caller passes the NameSyntax. Fact may carry DisplayName then Skip, in that order. An attribute without arguments must keep a null argument list, not `()`.
- **Trap:** None found. Two ways to break it: calling the helper with no arguments would emit empty parentheses, and DisplayName must stay before Skip.
- **Pins:** none found by name; src/Sharpy.Compiler.Tests/CodeGen/GlobalQualifiedNameConformanceTests.cs constrains how the attribute name is built, so callers pass the name node
- **Probe:** Module, module-type, name, field-name and source-generator attributes; @test with a name plus skip, skip only, parametrize plus skip, mark, collection; strings holding quotes, backslashes, newlines and non-ASCII text.
- **After:** none

### DECL-9 — Use DeclaredTypeSymbol(name) at its open-coded copies

`keep` · worth medium · reuse · about −8 lines

- **Form:** Call DeclaredTypeSymbol(name); the enum site keeps its TypeKind.Enum filter on the result.
- **Sites:** RoslynEmitter.TypeDeclarations.cs:1233-1235; RoslynEmitter.TypeDeclarations.cs:1020-1022,1265-1269,2011-2013; RoslynEmitter.ClassMembers.cs:44-46
- **Copies differ:** All copies run before _currentTypeSymbol is replaced, and must keep doing so. TypeDeclarations 535, 736 and 1184 use the global LookupSymbol only; they are excluded because a nested type would resolve differently.
- **Trap:** none found
- **Pins:** The reviewer missed these. src/Sharpy.Compiler.Tests/Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs: TypeDeclarations.cs 11 to 8, and delete the ClassMembers.cs row. emitter-inspection-allowlist.txt: TypeDeclarations.cs TypeSymbol 17 to 14 and name-lookup 10 to 7; ClassMembers.cs TypeSymbol row deleted and name-lookup 3 to 2. The figures are my own count: confirm with the scanners.
- **Probe:** A nested type sharing its name with a top-level type, for class, struct, interface, enum, string enum and union.
- **After:** DECL-13 changes the same census count; the final figure depends on both

### DECL-10 — Remove unreachable fallbacks in CodeGenInfo name resolution

`narrow` · worth low · dead-code · about −30 lines

- **Form (narrowed):** Drop the unreachable '?? info.GetVersionedCSharpName()' fallbacks, the isNewDeclaration argument of GetCSharpNameForSymbol (callers ControlFlow.cs 1077, 1333, 1431), and the always-true null test near RoslynEmitter.cs:1008, behind one private non-null wrapper. Leave NameResolutionService as it is.
- **Why narrowed:** The fallback after TryResolveFromCodeGenInfo can never run for a non-null info, and isNewDeclaration is ignored there. But NameResolutionService's nullable API is test-pinned, and isNewDeclaration is still needed on GetMangledVariableName and ResolveViaNodeKeyedSymbol.
- **As proposed:** Drop the dead fallbacks in RoslynEmitter.cs and the isNewDeclaration parameter of GetCSharpNameForSymbol. Leave NameResolutionService's own signatures alone.
- **Sites:** RoslynEmitter.cs:899-915,951,971,1008,1127-1135; NameResolutionService.cs:20-183; RoslynEmitter.Statements.ControlFlow.cs:1077,1333,1431
- **Copies differ:** isNewDeclaration must stay on GetMangledVariableName, where it gates parameter overrides and the TypeSymbol and FunctionSymbol arms.
- **Trap:** none found for the narrowed form
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/NameResolutionServiceTests.cs calls the service with a null info and with isNewDeclaration. N6 census rows RoslynEmitter.cs:TryGetCSharpNameFromCodeGenInfo = 1 and RoslynEmitter.cs:GetMangledVariableName = 1; allowlist RoslynEmitter.cs Symbol count.
- **Probe:** with-as, assert_raises as, inlined operator bodies, redeclared locals (x and x_1), module variables with execution-order issues.
- **After:** DECL-2 changes the same allowlist row

### DECL-11 — Merge the enum and union symbol-shell pre-scans

`narrow` · worth low · duplication · about −22 lines

- **Form (narrowed):** A local function for the enum shell and the union shell, called for all enums first and then all unions. Leave module-level property grouping alone.
- **Why narrowed:** Sharing the property grouping with the class form changes output: the module form groups by Name, the class form by MemberKey. Only the enum and union shell merge survives, and it saves few lines for four pin edits. Skipping the candidate is reasonable.
- **As proposed:** One local function taking the name, kind and IsAbstract, called in an enum pass and then a union pass. The property grouping can call GroupPropertiesByName only if the key difference below is shown not to matter.
- **Sites:** RoslynEmitter.ModuleClass.cs:51-69; RoslynEmitter.ModuleClass.cs:71-94; RoslynEmitter.ModuleClass.cs:135-147; RoslynEmitter.ClassMembers.cs:476-495
- **Copies differ:** The union shell sets IsAbstract = true. GroupPropertiesByName keys on MemberKey() = (Name, ExplicitInterface); the module loop keys on Name alone. They agree only if a module-level property can never carry an explicit interface, which I did not verify.
- **Trap:** interface IA: property get area(self) -> int: ... ; module level: property get IA.area() -> int: return 1 ; property set area(v: int): pass. Today it emits one merged property; keyed by MemberKey it would emit two.
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/NameResolutionDifferentialTests.Rosters.cs:739-740 (two GenerateModuleMembers rows become one); N6 census ModuleClass.cs 3 to 2; ExplicitInterfaceKeyCensusTests.cs:74 line-exact ModuleClass.cs:135; allowlist ModuleClass.cs TypeSymbol 3 to 2; src/Sharpy.Compiler.Tests/Infrastructure/DispatchSiteInventoryTests.cs has a GenerateModuleMembers row.
- **Probe:** A module with two enums and two unions interleaved in source order, plus c1 and c2 above.
- **After:** DECL-2 shifts the same exempted line

### DECL-12 — Drop unused parameters of CollectSynthesizedInterfaces and a one-caller overload

`keep` · worth low · dead-code · about −12 lines

- **Form:** Remove the three parameters and their arguments. Inline the overload at line 91 after confirming by grep that it has no other caller.
- **Sites:** RoslynEmitter.TypeDeclarations.cs:728-732; RoslynEmitter.TypeDeclarations.cs:481,957; RoslynEmitter.TypeDeclarations.cs:279-289,91
- **Copies differ:** Not a merge. If an argument expression at 481 or 957 has a side effect it must be kept; none was seen.
- **Trap:** none found
- **Pins:** none found
- **Probe:** None beyond the build and the ordinary snapshot tests.
- **After:** none

### DECL-13 — One dispatch for walking a named base interface

`keep` · worth low · duplication · about −15 lines

- **Form:** A local function CollectNamed(string name) called from both places.
- **Sites:** RoslynEmitter.TypeDeclarations.cs:662-677; RoslynEmitter.TypeDeclarations.cs:681-701
- **Copies differ:** The two copies differ in where the name comes from, which stays with the caller. Dropping the AST walk altogether is not proposed: AST and symbol method order can differ, and the EmitError tripwire at 651-653 would go.
- **Trap:** none found; the order of the emitted stubs must stay the traversal order
- **Pins:** N6 census TypeDeclarations.cs falls by one (11 to 10 alone, 7 together with DECL-9). src/Sharpy.Compiler.Tests/Conformance/EmitterDiagnosticLocationRosterTests.cs ReportingSiteCount is unaffected as long as the reporting call is not merged.
- **Probe:** An abstract class implementing same-module and imported interfaces, each with base interfaces; check stub order.
- **After:** DECL-9 (same census count)

### DECL-14 — Use ModuleLayout.NamespaceParts for the from-import container path

`keep` · worth medium · reuse · about −10 lines

- **Form:** FromImportMembersClassPath returns `layout.NamespaceParts(_context.ProjectNamespace).Append(layout.MembersClassName)`; both callers drop their split.
- **Sites:** RoslynEmitter.CompilationUnit.cs:364-368; RoslynEmitter.CompilationUnit.cs:396-404; RoslynEmitter.ModuleClass.cs:640-643; ../Semantic/SemanticInfo.cs:3565-3573
- **Copies differ:** NamespaceParts skips the root when it is null or empty and otherwise uses Split('.'), as the sites do. Its missing-layout exception text (401-404) must stay. Any caller of FromImportMembersClassPath other than these two would gain the root prefix; the grep found only these two.
- **Trap:** none found
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/LayoutFactConsumerScanTests.cs lists FromImportMembersClassPath as the reader and RegisterFromImportMembers and GenerateReExportMembers as routes: keep those names and calls. If a new method reads GetModuleLayout, the Readers count (17) changes.
- **Probe:** A project with no root namespace, a simple one and a dotted one; from-import, module import and a package __init__ re-export.
- **After:** none

### DECL-15 — Extract the module field name rule

`keep` · worth medium · duplication · about −7 lines

- **Form:** `string ModuleFieldName(VariableDeclaration varDecl)` used by both.
- **Sites:** RoslynEmitter.ModuleClass.cs:564-572; RoslynEmitter.Statements.Assignments.cs:1280-1284
- **Copies differ:** Inputs are the same (variableName == varDecl.Name at the first site). GenerateReExportProperty (ModuleClass 725-732) is excluded: it uses ToConstantCase with no IsConst check and no escaping.
- **Trap:** none found
- **Pins:** SinkPushingTotalityTests row GenerateMemberDataProperty/SimpleLambdaExpression needs that lambda to stay in its method; LayoutFactConsumerScanTests names GenerateMemberDataAttribute. src/Sharpy.Compiler.Tests/CodeGen/EmitterConstEmissionSeamConformanceTests.cs is unaffected.
- **Probe:** Test host: parametrize over a const, an upper-case non-const, a lower-case and a backtick-named variable.
- **After:** DECL-2 removes the _memberDataVariables.Add lines beside it

### DECL-16 — One lookup for a stdlib module's C# class path

`narrow` · worth low · duplication · about −20 lines

- **Form (narrowed):** NetModuleClassPath(module) that returns null only for a null class name and keeps the present fallback for a null namespace and an empty class name. Expressions.Access.cs 2074-2084 may call it under its own guard.
- **Why narrowed:** As written, returning null when either part is missing changes output: today a site is skipped only when the class name is null, while a null namespace falls back to 'Sharpy'.
- **As proposed:** `string? NetModuleClassPath(string moduleName)` returning null when either part is missing; the sites skip on null.
- **Sites:** RoslynEmitter.CompilationUnit.cs:267-271; RoslynEmitter.CompilationUnit.cs:292-301; RoslynEmitter.CompilationUnit.cs:355-360; RoslynEmitter.CompilationUnit.cs:555-568; RoslynEmitter.Expressions.Access.cs:2074-2084
- **Copies differ:** The alias arms build NameEquals differently (string vs EscapedIdentifierName) and stay as they are. Expressions.Access.cs:2084 also calls ConvertNetModuleToFullyQualified; I did not read its guards, so leave it out and do not remove the PascalCase fallback at 563-568.
- **Trap:** By reading only: a .NET module with a class name but no recorded namespace loses its using line in the proposed form
- **Pins:** src/Sharpy.Compiler.Tests/Semantic/SymbolFactMirrorConformanceTests.cs names GenerateFromImportUsings
- **Probe:** import math; import math as m; import os.path; import fractions; from math import sqrt; and one referenced assembly module without a recorded namespace.
- **After:** none

### DECL-17 — Use VariadicArrayType for one-dimensional T[]

`narrow` · worth medium · reuse · about −15 lines

- **Form (narrowed):** One private helper (elementType, elements) building the array creation with its initializer on top of VariadicArrayType, used at the 8 sites: ModuleClass 597, TypeDeclarations 1497, Access.Calls 1048 and 1164, Literals 46, 675 and about 690, Expressions 995.
- **Why narrowed:** The repeated thing is the whole 'new T[] { ... }' expression, not only its array type. MakeArrayType returns TypeSyntax, is public and is test-pinned, so it cannot serve as the array type here.
- **As proposed:** Call one helper, ideally MakeArrayType if it builds the same tree, with VariadicArrayType removed or delegating to it.
- **Sites:** RoslynEmitter.cs:846; RoslynEmitter.ModuleClass.cs:597-599; RoslynEmitter.TypeDeclarations.cs:1497-1498; RoslynEmitter.Expressions.Access.Calls.cs:1048,1164; RoslynEmitter.Expressions.Literals.cs:46,675; RoslynEmitter.Expressions.cs:995
- **Copies differ:** Only the ModuleClass and TypeDeclarations sites were read in full. The others were found by regex and may carry an explicit size or feed an array creation that needs ArrayTypeSyntax rather than TypeSyntax. TypeSyntaxMapper:994 is multi-rank and excluded. The body of MakeArrayType was not read.
- **Trap:** none found
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/TypeSyntaxMapperTests.cs:499 pins MakeArrayType. Array creation in the listed methods is not in the SinkPushing exemptions I read; run OperandOrderEntryPointTotalityTests after the change, because GenerateStringEnumClass has a row there.
- **Probe:** A bytes literal, a t-string, a list literal with the stack-collections flag, a call combining positional and *args, a tuple spread into varargs, a parametrize variable, a string enum.
- **After:** coordinate with DECL-6 (VariadicArrayType); touches expression files owned by another group

### DECL-18 — Express FlushIntoStatement through WithScopeSink

`keep` · worth low · duplication · about −12 lines

- **Form:** `StatementSyntax? result = null; var hoisted = WithScopeSink(() => result = generate()); if (result == null) return new(); hoisted.Add(result); return hoisted;`
- **Sites:** RoslynEmitter.cs:201-215; RoslynEmitter.cs:227-247; RoslynEmitter.cs:265-266; RoslynEmitter.StaticValues.cs:428-433
- **Copies differ:** FlushIntoStatement discards hoists when the statement is null; the merged form must keep that. The returned list must be one the caller may append to. GenerateBodyStatements (Statements.cs) has its own cycle with extra bookkeeping; leave it.
- **Trap:** none found
- **Pins:** SinkPushingTotalityTests counts sink-pushing calls (WithScopeSink included) but this method builds no exempted construct; OperandOrderEntryPointTotalityTests rows are unaffected
- **Probe:** A constructor with self.x = [comprehension] and one with a walrus on the right-hand side.
- **After:** none

### DECL-19 — Reuse EmitUnrecognizedStatementDiagnostic in GenerateBodyStatement's switch

`narrow` · worth low · reuse · about −5 lines

- **Form (narrowed):** Keep the switch and the later if; inside that if, call EmitUnrecognizedStatementDiagnostic(stmt) in place of the hand-written AddError.
- **Why narrowed:** As written it adds diagnostics. The switch's default arm is also the path for statements the later if deliberately excludes, and an explicit arm that returns null would stop reporting.
- **As proposed:** The statement switch's default arm calls the helper.
- **Sites:** RoslynEmitter.cs:1343-1351; RoslynEmitter.Statements.cs:232-236
- **Copies differ:** Same message, code, line and column in both as read. The switch arm must still return what it returns now.
- **Trap:** A type alias statement (type Num = int) that falls to the default arm would report SPY0510 if the default arm reported
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/EmitterDiagnosticLocationRosterTests.cs:49 ReportingSiteCount 24 to 23. src/Sharpy.Compiler.Tests/CodeGen/UnrecognizedStatementDiagnosticTests.cs calls GenerateBodyStatement by reflection with one argument and pins the message text.
- **Probe:** The two UnrecognizedStatementDiagnosticTests plus d2 and the same alias at module level and in a class body.
- **After:** none

## MEMBERS — Class members, type syntax mapper, context, name resolution, registries

### MEMBERS-1 — Delete the no-op 'track parameters' loops left by the removed slot tracking

`keep` · worth high · dead-code · about −95 lines

- **Form:** Delete the loops, the empty if/else blocks and the comments. Keep every ResetMethodScope call and the AccessorParamRewrite usings next to them.
- **Sites:** RoslynEmitter.ClassMembers.Constructors.cs:29-31,52-60; RoslynEmitter.ClassMembers.Iterators.cs:76-83,176-183,245-252; RoslynEmitter.ClassMembers.Methods.cs:43-45,221-237,627-634; RoslynEmitter.ClassMembers.Properties.cs:182-187,215-222,470-476,596-609,1015-1023,1073-1076; RoslynEmitter.ModuleClass.cs:826-843; RoslynEmitter.TypeDeclarations.cs:102-114
- **Copies differ:** Some loops skip self, some skip self and cls, some branch on IsLateBound with empty arms, ModuleClass also walks consumed fixtures. None writes a field or a used local. Several Properties loops have an entirely empty body.
- **Trap:** none found (only the MissingLocalCodeGenInfo internal throw would come later or from another site, on an already-broken compiler state)
- **Pins:** none name the loops. RoslynEmitter.ClassMembers.Iterators.cs is scanned by src/Sharpy.Compiler.Tests/CodeGen/EmitterAnnotationRederivationScanTests.cs, but not for these lines
- **Probe:** One file with a method, static method, constructor, generator and plain __iter__, __next__, __reversed__, property getter/setter (single, combined, mixed), interface default method, module function, each with a keyword-named and a backtick parameter
- **After:** none; land first (M10, M14 touch the same lines)

### MEMBERS-2 — One generator for the __len__ and __bool__ properties

`keep` · worth medium · duplication · about −45 lines

- **Form:** private PropertyDeclarationSyntax GenerateProtocolProperty(FunctionDef func, SyntaxKind returnKeyword, string propertyName); handlers pass (BoolKeyword, ProtocolConstants.IsTrue) and (IntKeyword, ProtocolConstants.Count). Put the doc comment on it.
- **Sites:** RoslynEmitter.ClassMembers.Methods.cs:376-420; RoslynEmitter.ClassMembers.Methods.cs:475-522; RoslynEmitter.ClassMembers.cs (dunder registry handlers for Len and Bool)
- **Copies differ:** Only the predefined return keyword and the property name. Modifier order, abstract handling, scope reset and trivia are the same; both become arguments or shared code.
- **Trap:** none found
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/emitter-inspection-allowlist.txt: Methods.cs name-lookup predicate falls 5 to 4 (the reviewer missed this; the ratchet fails on a stale count). No test names GenerateBoolProperty or GenerateLenProperty
- **Probe:** __len__ and __bool__ on a class and a struct: plain, docstring, @abstract, @virtual, @override, @final
- **After:** M1; M4 if the doc/attribute helper lands first

### MEMBERS-3 — Shared epilogue for class properties: explicit interface or modifiers, then attributes

`keep` · worth medium · duplication · about −45 lines

- **Form:** private PropertyDeclarationSyntax FinishProperty(PropertyDeclarationSyntax property, TypeAnnotation/qualifier explicitInterface, SyntaxTokenList modifiers, PropertyDef decoratorSource); each site becomes one call.
- **Sites:** RoslynEmitter.ClassMembers.Properties.cs:368-384; RoslynEmitter.ClassMembers.Properties.cs:645-663; RoslynEmitter.ClassMembers.Properties.cs:798-816; RoslynEmitter.ClassMembers.Properties.cs:1089-1107
- **Copies differ:** Decorator source: modifierSource in the split-auto and combined forms, propDef in the auto and function-style forms; it is a parameter. The mixed (519-528) and observer (934-940) forms always apply modifiers and never write an interface specifier: leave them out, or their output changes.
- **Trap:** none found if the two conditions hold; moving attribute generation after the initializer could renumber fresh names or reorder diagnostics
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/ModuleCalleeQualificationMatrixTests.cs 420-432 keys NameCasing.ResolveMethod by file::method, so the host methods must keep their ResolveMethod call; NameCasing.ResolveType is not in that roster
- **Probe:** auto, split-auto, combined and function-style property, each plain and with an explicit interface, with a bracket attribute, a decorator on the second half, and an initializer that hoists
- **After:** M4 (shared attribute step)

### MEMBERS-4 — Helpers for the attribute-list, doc-comment and type-parameter guards

`keep` · worth high · duplication · about −90 lines

- **Form:** WithDocComment<T>(T node, string? docString) where T : SyntaxNode; WithDecoratorAttributes<T>(T member, decorators) where T : MemberDeclarationSyntax; WithTypeParameters(MethodDeclarationSyntax, FunctionDef). Each call replaces its block in place.
- **Sites:** RoslynEmitter.ClassMembers.Constructors.cs:224,237; RoslynEmitter.ClassMembers.Events.cs:78,137; RoslynEmitter.ClassMembers.Iterators.cs:200,277; RoslynEmitter.ClassMembers.LruCache.cs:365-374; RoslynEmitter.ClassMembers.Methods.cs:258,328-339,414,516,642-653; RoslynEmitter.ClassMembers.Properties.cs:109,244,524,938; RoslynEmitter.CompilationUnit.cs:66; RoslynEmitter.ModuleClass.cs:864-881; RoslynEmitter.TestFixtures.cs:231,450; RoslynEmitter.TypeDeclarations.cs:126,143-154,578,971,1033,1306,1517,2067,2232; RoslynEmitter.Statements.cs:319-327
- **Copies differ:** The order of type parameters, attributes and doc trivia differs per host, so each helper does one step and stays at the old position. Events 137 builds the lists before the abstract branch and uses them twice: keep it. TypeDeclarations 451/933/993/2023 combine the lists with the generator stamp: keep them. Statements.cs 319-327 works on LocalFunctionStatementSyntax: keep it or add an overload.
- **Trap:** none found with one-step helpers; a combined helper would reorder attribute and body generation in Methods.cs (attributes, generator stamp, async, body, type params, doc)
- **Pins:** none name these blocks. src/Sharpy.Compiler.Tests/CodeGen/SharpyNameStampTests.cs observes the attribute lists behaviourally
- **Probe:** generic constrained function as method, interface method, lru_cache method, module function, nested def; docstring and bracket attribute on each host kind
- **After:** none; land before M2, M3, M22

### MEMBERS-5 — Remove the unused fieldTypeMapping dictionary and the doubled GenerateExpression arm

`keep` · worth high · dead-code · about −15 lines

- **Form:** assignValue = GenerateExpression(assign.Value); drop the parameter, the dictionary and its two fill sites, and the comment about Optional.None on that line.
- **Sites:** RoslynEmitter.ClassMembers.Constructors.cs:24,180-185; RoslynEmitter.ClassMembers.cs:29,108-112,122-125,334
- **Copies differ:** None: exactly one GenerateExpression call runs on either path, so fresh-name counters and hoists are unchanged.
- **Trap:** none found. Check that the fills' MapType calls do not mark anything the mapper later reports: by reading they are the same types already mapped for the field declaration
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/OperandOrderEntryPointTotalityTests.cs 75-82 row GenerateConstructor STAYS (a GenerateExpression call remains inside a FlushIntoStatement lambda); emitter-inspection-allowlist.txt Constructors.cs counts to be re-measured
- **Probe:** explicit __init__ storing typed and untyped fields, a nullable field, an Optional field, a store of an expression that hoists, on class, struct and generic class
- **After:** none; same method as M1

### MEMBERS-6 — Shared parameter and assignment builders for the synthesized dataclass and struct constructors

`narrow` · worth medium · duplication · about −45 lines

- **Form (narrowed):** One helper for the parameter-with-default list, still spelling WithDefault(GenerateParameterDefault(...)), and one for the four 'this.X = v' stores that use IdentifierName. Leave the explicit constructor's store (Constructors.cs ~167, EscapedIdentifierName) separate.
- **Why narrowed:** The struct and dataclass constructors build the same parameters and stores, but the constructor body's member side is spelled by a different factory from the other four, and the pins count more than the reviewer listed.
- **As proposed:** SynthesizedParameter(string name, TypeSyntax type, Expression? defaultValue, bool isOptional, bool perInstanceDefault) and static AssignThisMember(string csharpName, ExpressionSyntax value). Callers compute name, type and flags as today and pass the results.
- **Sites:** RoslynEmitter.ClassMembers.Dataclass.cs:181-212,225-245; RoslynEmitter.ClassMembers.Constructors.cs:297-305,457-464,485-510,515-538
- **Copies differ:** Name: dataclass uses DataclassConstructorParameterName (camelCase), struct uses the raw source name. Type: dataclass maps the recorded semantic type, struct maps the annotation or object. Optional test: recorded type is OptionalType vs annotation IsOptional. Default: the dataclass finds it in classBody only when HasDefaultValue. All become arguments. Constructors.cs:167-170 uses an escaped name and a line directive: keep it separate.
- **Trap:** A single store helper covering Constructors 167 could change the '@' escaping route for a keyword-named field; none found in the narrowed form
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/EmitterParameterDefaultSeamConformanceTests.cs: SeamSiteCount 5 to 4 (missed by the reviewer) and NullSentinelCount 4 to 3, plus its doc text; emitter-inspection-allowlist.txt NullableType rows of Dataclass.cs and Constructors.cs; OperandOrderEntryPointTotalityTests.cs row GenerateStructAutoConstructors stays
- **Probe:** struct auto-constructor and dataclass with: required field, literal default, null default, Optional default, late-bound default, inherited dataclass fields, keyword-named field
- **After:** M5

### MEMBERS-7 — Dataclass value members: one emission block, one operator generator, one field-name lookup

`narrow` · worth medium · duplication · about −60 lines

- **Form (narrowed):** One method emitting the Eq group then the Repr member, called from GenerateDataclassMembers and from the explicit-__init__ arm; drop the empty-fields branch that restates GenerateFieldEqualsChain; use the C#-name helper only at the VariableSymbol sites in Dataclass.cs (220, 334, 351, 386, 417).
- **Why narrowed:** Both value-member blocks read the same options, fields and self type in the same order. The wider name-helper sweep mixes symbol kinds, and the partial form keeps the row edits small.
- **As proposed:** AddDataclassValueMembers(members, typeSymbol, className); GenerateDataclassEqualityOperator(className, SyntaxKind token) wrapping the body in LogicalNot for !=; FieldCSharpName(VariableSymbol). Drop the empty-fields branch if the chain helper yields the same literal.
- **Sites:** RoslynEmitter.ClassMembers.Dataclass.cs:112-125,220,311-318,334,351,386,417,451-506,541; RoslynEmitter.ClassMembers.cs:353-372; RoslynEmitter.ClassMembers.Constructors.cs:384; RoslynEmitter.Expressions.Access.Calls.cs:1418
- **Copies differ:** Both member blocks add in the same order under the same eq/repr facts. != differs by token and negation. Sites that start from a VariableDeclaration take name and escape flag from the declaration when the symbol is null: they need that fallback kept, so convert only the VariableSymbol sites.
- **Trap:** none found
- **Pins:** emitter-inspection-allowlist.txt: Dataclass.cs (NullableType 6, TypeSymbol 3, VariableSymbol 12) and ClassMembers.cs VariableSymbol 1 (row deleted if it reaches 0) to be re-measured; src/Sharpy.Compiler.Tests/Conformance/SinkPushingTotalityTests.cs:162 row GenerateDataclassEquals/IfStatement: method name and if must stay
- **Probe:** dataclass with and without __init__, eq=False, repr=False, frozen, zero fields, inherited, generic, more than 8 fields
- **After:** none; overlaps M6 in Dataclass.cs

### MEMBERS-8 — Collapse the property access-modifier helpers

`narrow` · worth medium · derivable-state · about −30 lines

- **Form (narrowed):** WithAccessorAccess(accessor, SyntaxKind accessorAccess, SyntaxKind propertyAccess); delete GetAccessModifier and pass the keyword already fetched. Keep GetWidestAccessModifier only for the split-auto form.
- **Why narrowed:** GenerateMethodModifiers puts the access keyword first and no decorator adds another, so reading the access back out of the token list returns MemberAccessKeyword(def). The round trip is redundant, but the number and order of MemberAccessKeyword calls must not change because that call can report an InvariantViolation.
- **As proposed:** Delete one of the two getters and the orphaned doc comment at 685-687; have the combined-property and event sites call WithAccessorAccess (generic over the access keyword source).
- **Sites:** RoslynEmitter.ClassMembers.Properties.cs:672-683,685-687,694-714; RoslynEmitter.ClassMembers.Properties.cs:356,568,630-637; RoslynEmitter.ClassMembers.Events.cs:208-215; RoslynEmitter.ClassMembers.Methods.cs:529-559
- **Copies differ:** The two getters have none. The event copy takes its keyword from MemberAccessKeyword(eventDef, accessorLevel: true), so the helper must accept a keyword instead of a PropertyDef.
- **Trap:** none found; an extra or missing MemberAccessKeyword call would change duplicate SPY09xx reports on a missing symbol
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/StructHostMemberMatrixTests.cs:427 forbids only the string GetAccessModifierFromNameConvention, not GetAccessModifier; comments in src/Sharpy.Compiler/Semantic/Validation/PropertyValidator.cs 353, 449-450; EmitterDiagnosticLocationRosterTests.cs ReportingSiteCount 24 unchanged
- **Probe:** split-auto, combined and mixed properties over every pair of {public, protected, internal, private} on getter and setter, by decorator and by underscore name, plus an explicit-interface property
- **After:** M3

### MEMBERS-9 — One rule for 'self means instance, no self means static'

`keep` · worth low · duplication · about −18 lines

- **Form:** static SyntaxTokenList NormalizeStaticForSelf(SyntaxTokenList modifiers, bool hasSelfParameter).
- **Sites:** RoslynEmitter.ClassMembers.Properties.cs:556-566; RoslynEmitter.ClassMembers.Properties.cs:1032-1042; RoslynEmitter.ClassMembers.Events.cs:124-134
- **Copies differ:** Group sites compute hasSelf over all accessors, the single site over one: the flag is an argument. Methods.cs:202-208 only adds static and never strips it, so it stays separate.
- **Trap:** none found
- **Pins:** none found by grep
- **Probe:** combined, single function-style property and function-style event: with self, with @static, without self, and @static plus self
- **After:** M14 (same receiver test)

### MEMBERS-10 — Use one accessor-kind map and one accessor-body builder

`keep` · worth medium · reuse · about −40 lines

- **Form:** Rename InterfaceAccessorKind to AccessorKindOf and call it from both class generators; WritesValue(PropertyAccessor); GenerateAccessorWithBody(PropertyDef) for the rewrite + suite + WithBody step.
- **Sites:** RoslynEmitter.ClassMembers.Properties.cs:578-594,611-628; RoslynEmitter.ClassMembers.Properties.cs:1013,1050-1084; RoslynEmitter.ClassMembers.Properties.cs:1179-1212
- **Copies differ:** The class forms take the semicolon arm when the modifiers contain abstract, the interface form when the body is a stub. Only the body arm is shared; each caller keeps its own condition. ResetMethodScope position stays in the caller.
- **Trap:** none found; keep ResetMethodScope in its present position relative to the body
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/RewriteScopeShadowingConformanceTests.cs 35-45, 153, 174, 192, 212, 236, 338 (doc and mechanism labels by host name; update the text if a host stops calling it)
- **Probe:** get, set and init accessors in the combined, single, module-level, mixed and interface-default forms, with a setter parameter not named 'value' and a shadowing lambda in the body
- **After:** M1; before M11

### MEMBERS-11 — Fold the single interface property generator into the grouped one

`keep` · worth medium · duplication · about −25 lines

- **Form:** Delete GenerateInterfacePropertyFromDef and the Count == 1 early return.
- **Sites:** RoslynEmitter.ClassMembers.Properties.cs:1138-1177; RoslynEmitter.ClassMembers.Properties.cs:1219-1238
- **Copies differ:** Type source: the single form prefers propDef.Type, then the declared annotation; the grouped form uses the group's declared annotation. The parser never sets Type on a function-style PropertyDef (Parser.Definitions.cs 1505, 1541, 1566 set ReturnType and IsFunctionStyle; 1641 sets Type for the auto form), so they agree. For one auto half, customKinds is empty and every accessor kind is emitted, as before.
- **Trap:** none found
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/ModuleCalleeQualificationMatrixTests.cs row for GenerateInterfacePropertyFromDef must be deleted (stale fails); src/Sharpy.Compiler.Tests/Integration/TestFixtures/properties/accessor_param_interface_default.spy:1 names the method in a comment
- **Probe:** the c.spy interface (auto, get, set, init; function-style get, set, init as stub and as default; unannotated setter)
- **After:** M10

### MEMBERS-12 — One builder for a property's private backing field

`keep` · worth low · duplication · about −20 lines

- **Form:** BackingField(TypeSyntax type, string name, bool isStatic, ExpressionSyntax? initializer), with the caller generating the initializer at the point it does today.
- **Sites:** RoslynEmitter.ClassMembers.Properties.cs:427-440; RoslynEmitter.ClassMembers.Properties.cs:821-835; RoslynEmitter.ClassMembers.Properties.cs:880-890
- **Copies differ:** Only the auto form adds static. The auto form generates its default after the property and attributes are built, the others before. Passing the generated expression in keeps each order.
- **Trap:** none found when the initializer is generated by the caller at its present point
- **Pins:** GREPPED the test tree for the generator names: only ModuleCalleeQualificationMatrixTests.cs 428-430. Behavioural only: Conformance initializer-dependency and static-initializer tests
- **Probe:** auto and split-auto property with literal, None, Optional and hoisting initializers, instance and @static, on class and struct
- **After:** M3

### MEMBERS-13 — Drop 'annotation == null ? object' tests that MapType already performs

`keep` · worth high · reuse · about −45 lines

- **Form:** _typeMapper.MapType(x.Type) at each site.
- **Sites:** TypeSyntaxMapper.cs:305-311; RoslynEmitter.ClassMembers.Constructors.cs:479-481; RoslynEmitter.ClassMembers.Dataclass.cs:25-33; RoslynEmitter.ClassMembers.Events.cs:50-52,113-119,254-256; RoslynEmitter.ClassMembers.LruCache.cs:125-127,131-133; RoslynEmitter.ClassMembers.Properties.cs:166-168,349-351,417-425,548-550,733-741,876-878,996-999,1145-1147; RoslynEmitter.TestFixtures.cs:64-66; RoslynEmitter.TypeDeclarations.cs:173-175,189-191
- **Copies differ:** All listed sites fall back to object. Sites that fall back to void, to the class type (Operators.cs) or that have a const arm (ClassFieldType, Properties 43-50) are not listed and must stay.
- **Trap:** none found
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/EmitterAnnotationRederivationScanTests.cs bans MapType(x.ReturnType) in ClassMembers.cs and Iterators.cs and requires exactly 6 in Operators.cs: do not add or remove any there; TypeSyntaxMapperTests.cs covers MapType
- **Probe:** unannotated property setter (class, module, interface), unannotated parameter of a method, lambda and constructor, unannotated field
- **After:** none

### MEMBERS-14 — Name the self/cls receiver test

`narrow` · worth low · duplication · about −15 lines

- **Form (narrowed):** IsSelfName(string) and IsReceiverName(string), case-insensitive, replacing only the OrdinalIgnoreCase sites.
- **Why narrowed:** A helper taking a Parameter cannot serve all the named sites: one tests an Identifier and one a ParameterSymbol. The case-sensitive sites are a different test, so folding them in would change output for a parameter spelled 'Self'.
- **As proposed:** static bool IsSelfParameter(Parameter p) and static bool IsReceiverParameter(Parameter p) (self or cls). Do this after MEMBERS-1, which removes several uses.
- **Sites:** RoslynEmitter.ClassMembers.Constructors.cs (5 uses); RoslynEmitter.ClassMembers.Events.cs (4); RoslynEmitter.ClassMembers.Iterators.cs (5); RoslynEmitter.ClassMembers.LruCache.cs (2); RoslynEmitter.ClassMembers.Methods.cs (6); RoslynEmitter.ClassMembers.Properties.cs (10); RoslynEmitter.ClassMembers.cs (2); RoslynEmitter.Operators.cs:206,274,387,442,770,809,865; RoslynEmitter.TestFixtures.cs:266,294
- **Copies differ:** Two rules (self only; self or cls) map to the two helpers. Keep out: Methods.cs:605, which is case-sensitive; Expressions.Access.Calls.cs:662,701,890,1181 and TypeDeclarations.cs:881, which are case-sensitive and test ParameterSymbol; Expressions.cs:266, which tests an Identifier.
- **Trap:** Folding Methods.cs:605 in: an interface method with a parameter named 'Self' would lose that parameter. None found for the narrowed form
- **Pins:** emitter-inspection-allowlist.txt counts lambdas of the form 'x => x.Name ==', which these are not; re-measure. No test names the comparison
- **Probe:** method, constructor, property, event, iterator, operator, lru_cache and fixture, each with 'self', a classmethod-style 'cls', and an ordinary parameter named 'Self'
- **After:** M1 (removes several sites first)

### MEMBERS-15 — One wrapper for async and generator return types

`keep` · worth medium · duplication · about −50 lines

- **Form:** TypeSyntax WrapAsyncOrGeneratorReturn(TypeSyntax returnType, FunctionDef func, bool isAsync, bool wrapGenerator); a private WrapInCollectionsGeneric(string name, TypeSyntax element) behind the three helpers; Iterators.cs calls WrapInIEnumerator.
- **Sites:** RoslynEmitter.ClassMembers.Methods.cs:84-103; RoslynEmitter.TypeDeclarations.cs:64-88; RoslynEmitter.ModuleClass.cs:793-808; RoslynEmitter.Statements.cs:268-286; RoslynEmitter.cs:684-734; RoslynEmitter.ClassMembers.Iterators.cs:300-305
- **Copies differ:** The class-method copy wraps a generator only when the function is not a dunder, so an async generator dunder falls to the Task arm: pass wrapGenerator. Its returnType may already be replaced by a protocol type, so the type is an argument.
- **Trap:** none found
- **Pins:** emitter-inspection-allowlist.txt: TaskType counts as a type-name row, so the Methods.cs, ModuleClass.cs, Statements.cs and TypeDeclarations.cs rows (1 each) drop to 0 and must be deleted, and a helper in RoslynEmitter.cs needs a new row (missed by the reviewer); EmitterAnnotationRederivationScanTests.cs scans ClassMembers*.cs
- **Probe:** plain, async, generator and async generator, each void and valued, as method, dunder, interface method, module function and nested def
- **After:** none; the missed ReturnTypeOrVoid helper fits here

### MEMBERS-16 — One Func/Action builder in TypeSyntaxMapper

`keep` · worth medium · duplication · about −45 lines

- **Form:** static TypeSyntax DelegateTypeName(IReadOnlyList<TypeSyntax> parameters, TypeSyntax? returnType) with null meaning void; a NamedTupleType(names, types) helper for the two tuple sites.
- **Sites:** TypeSyntaxMapper.cs:206-234; TypeSyntaxMapper.cs:407-443; TypeSyntaxMapper.cs:880-908; TypeSyntaxMapper.cs:257-268,387-403
- **Copies differ:** The void test reads VoidType in one copy and the annotation in the others: it stays in each caller. Order of mapping parameters and return differs, but mapping is pure. The one-element tuple test at 249-252 must stay ahead of the named arm.
- **Trap:** none found
- **Pins:** emitter-inspection-allowlist.txt pins TypeSyntaxMapper.cs at exact counts (FunctionType 4, TupleType 2, VoidType 2): re-measure, and an increase needs an owner-ruled pin per the test message; src/Sharpy.Compiler.Tests/CodeGen/TypeSyntaxMapperTests.cs 295-363
- **Probe:** function types with 0, 1 and 3 parameters, void and valued return, nested function type, as a parameter, a field and an inferred local
- **After:** M17, M18 (same file and same pinned rows)

### MEMBERS-17 — Name the 'defined in another file' test in TypeSyntaxMapper

`keep` · worth medium · duplication · about −14 lines

- **Form:** private bool IsFromAnotherFile(TypeSymbol symbol); merge the two equal arms.
- **Sites:** TypeSyntaxMapper.cs:181-183; TypeSyntaxMapper.cs:600-602; TypeSyntaxMapper.cs:725-727; TypeSyntaxMapper.cs:852-863
- **Copies differ:** The four mapper copies agree. RoslynEmitter.Expressions.Access.cs:575-577 omits the SourceFilePath non-empty test: leave it alone.
- **Trap:** none found
- **Pins:** emitter-inspection-allowlist.txt TypeSyntaxMapper.cs TypeSymbol 12 is pinned: a helper with a TypeSymbol parameter adds one mention, so net the mentions out or edit the row deliberately; src/Sharpy.Compiler.Tests/CodeGen/GlobalQualifiedNameConformanceTests.cs bans raw global-name builders
- **Probe:** local, imported, alias-imported, nested, generic and .NET type, each as annotation and as recorded expression type, plus a type whose name equals its namespace
- **After:** none; same file as M16, M18

### MEMBERS-18 — Dead members and arms in the mapper, context and registries

`keep` · worth medium · dead-code · about −65 lines

- **Form:** Delete them, with the three unit tests that cover only the dead mapper methods. Before dropping SharpyName and CSharpTypeName from CollectionTypeInfo, confirm the four TryGet callers read only the method names.
- **Sites:** TypeSyntaxMapper.cs:373-379; TypeSyntaxMapper.cs:956-988; TypeSyntaxMapper.cs:990; CodeGenContext.cs:174; CollectionTypeRegistry.cs:10-14,46-49; DunderCodeGenRegistry.cs:36-40; src/Sharpy.Compiler.Tests/CodeGen/TypeSyntaxMapperTests.cs:453-486
- **Copies differ:** None. The generic-alias arm at 349-354 looks dead for the same reason but is not: it still returns for a recorded UnknownType. Keep it.
- **Trap:** none found
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/TypeSyntaxMapperTests.cs 453-486 (tests of the dead helpers must go too); emitter-inspection-allowlist.txt TypeSyntaxMapper.cs SelfType 3 to 2 and GetTypeAnnotation 3 to 2 (second one missed by the reviewer); EmitterCarrierOnlyConformanceTests.cs ~95-103 BuiltinRegistry must stay referenced (IsBuiltinFunction keeps it); EmitterDiagnosticLocationRosterTests.cs:65 lists CodeGenContext AddError, AddWarning, AddInfo; NameResolutionDifferentialTests.N6LookupCensus.cs:217. Confirm the deleted members are on internal types, or the public-surface rule bars them
- **Probe:** Self as return, parameter and nested generic argument, on class, generic class and interface
- **After:** none

### MEMBERS-19 — Trim NameResolutionService to what it decides

`narrow` · worth low · dead-code · about −40 lines

- **Form (narrowed):** Merge TryResolveFromCodeGenInfo with its Internal twin, drop the two dead '?? GetVersionedCSharpName()' fallbacks (RoslynEmitter.cs 949-951, 1125-1129) and the private EscapeCSharpKeyword wrapper (CompilationUnit.cs:572). Keep ResolveName's signature.
- **Why narrowed:** The pass-through and the fallbacks are redundant, but removing ResolveName's CodeGenInfo parameter and the null path would rewrite most of NameResolutionServiceTests for small gain.
- **As proposed:** Make the method return a non-null string, drop the dead parameter and the two fallbacks, drop ResolveName's codeGenInfo parameter, and call CSharpKeywords.EscapeIfNeeded directly. GetCSharpNameForSymbol then loses its own isNewDeclaration.
- **Sites:** NameResolutionService.cs:45-100; RoslynEmitter.cs:911-916; RoslynEmitter.cs:948-951; RoslynEmitter.cs:1118-1135; RoslynEmitter.CompilationUnit.cs:572-575
- **Copies differ:** isNewDeclaration still matters in GetMangledVariableName and ResolveViaNodeKeyedSymbol (parameter overrides): keep it there. The trace-log text would lose one field.
- **Trap:** none found in emitted text; trace-log wording may change
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/NameResolutionServiceTests.cs 209-226, 300-345 and the ResolveName tests; emitter-inspection-allowlist.txt NameResolutionService.cs Symbol 4 to 3; NameResolutionDifferentialTests.N6LookupCensus.cs:290 pins RoslynEmitter.cs:TryGetCSharpNameFromCodeGenInfo
- **Probe:** redeclared local, module-level variable read from a function, keyword-named and backtick local, imported module alias, loop and with variables
- **After:** none

### MEMBERS-20 — Stop re-reading a field's name from the generated declaration

`keep` · worth medium · derivable-state · about −18 lines

- **Form:** Drop the two reassignments; rename InterfaceFieldInfo to FieldInfo(VariableDeclaration) and call it from the other sites.
- **Sites:** RoslynEmitter.ClassMembers.cs:70-72,87,99-104; RoslynEmitter.ClassMembers.Properties.cs:85-86,530-534; RoslynEmitter.ClassMembers.Constructors.cs:260-264,382-383
- **Copies differ:** GenerateField uses the passed CSharpName or the same ResolveField fallback, so the text is equal. GenerateClassMembers reads its typeSymbol argument, the others _currentTypeSymbol: confirm they are the same object on every call path before sharing the lookup.
- **Trap:** none found
- **Pins:** emitter-inspection-allowlist.txt name-lookup predicate: ClassMembers.cs 3 to 2, Properties.cs 1 to 0 (delete row), Constructors.cs 2 to 1 (IsSynthesizedConstructorField still needs the symbol)
- **Probe:** keyword-named and backtick field read in a constructor and a method, on class, struct, nested type and dataclass
- **After:** M5 (same dictionaries)

### MEMBERS-21 — One generator call for a nested type declaration

`narrow` · worth low · duplication · about −35 lines

- **Form (narrowed):** At most a helper that applies ReplaceAccessModifier and NestedTypeAccessKeyword to one generated nested type. Do not merge the nested-type arms into a third statement switch.
- **Why narrowed:** The access keyword needs each declaration's own name and must be computed after generation, so a combined arm has to carry the name too. A third switch adds an inventoried dispatch site and leaves both loops needing their other arms.
- **As proposed:** MemberDeclarationSyntax? GenerateNestedType(Statement stmt); each loop gets one combined arm that adds the result, and the class loop then applies ReplaceAccessModifier.
- **Sites:** RoslynEmitter.ClassMembers.cs:257-299; RoslynEmitter.ClassMembers.cs:603-630; RoslynEmitter.ModuleClass.cs:1007-1012
- **Copies differ:** The class loop replaces the access modifier with NestedTypeAccessKeyword after generation; the interface loop does not. NestedTypeAccessKeyword may report a diagnostic, so it must stay after generation. Results that are not MemberDeclarationSyntax are dropped in both today.
- **Trap:** none found for the narrow form; reusing GenerateStatement would accept kinds that today reach SPY0510 in a type body
- **Pins:** src/Sharpy.Compiler.Tests/Infrastructure/DispatchSiteInventoryTests.cs 240-241; src/Sharpy.Compiler.Tests/Conformance/DeclarationStatementDispatchTests.cs 52-53; src/Sharpy.Compiler.Tests/CodeGen/UnrecognizedStatementDiagnosticTests.cs:49 (SPY0510 from GenerateClassMembers)
- **Probe:** class, struct, interface, enum, union and delegate nested in a class and in an interface, with public, underscore, double-underscore and backtick names
- **After:** none

### MEMBERS-22 — Small repeated blocks in the dunder, LRU and grouping code

`narrow` · worth low · duplication · about −65 lines

- **Form (narrowed):** Do the property group-by helper, one Equals/NotEquals handler, one LRU cache accessor builder, one __eq__ body assembly and the '_ => returnType' arm. Exclude the LRU async/generator refusal merge.
- **Why narrowed:** The refusal merge turns two reporting sites into one and hides two clear messages behind a helper. The other items are real duplicates. The __eq__ merge must keep GenerateLateBoundPreamble lazy and enumerated once, after GenerateSuite.
- **As proposed:** GroupByKey<TStmt, TKey>(body, key); one shared Eq/Ne handler; local helpers in LruCache for the refusal and the accessor; build the __eq__ statements once and insert the guard when needed; '_ => returnType'.
- **Sites:** RoslynEmitter.ClassMembers.cs:476-515; RoslynEmitter.ClassMembers.cs:725-741,750-763; RoslynEmitter.ModuleClass.cs:135-147; RoslynEmitter.ClassMembers.LruCache.cs:68-93,402-424; RoslynEmitter.ClassMembers.Methods.cs:73-80,289-323
- **Copies differ:** ModuleClass groups by Name only, the class forms by MemberKey: the key is an argument. Group order is first appearance in all three. The LRU refusals differ in message text, which becomes an argument.
- **Trap:** Forcing the preamble before GenerateSuite would renumber fresh names when the body also allocates them; none found if it stays lazy
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/EmitterDiagnosticLocationRosterTests.cs ReportingSiteCount 24 (would become 23 with the excluded item); src/Sharpy.Compiler.Tests/Conformance/SinkPushingTotalityTests.cs rows GenerateClassMethod/IfStatement and GenerateLruCacheWrapper/SimpleLambdaExpression (142); emitter-inspection-allowlist.txt Methods.cs and LruCache.cs rows; Shared/LiteralValueClassifierTests.cs 223-284 reads LruCache.cs; SuperDunderHostMatrixTests.cs:342; N6LookupCensus.cs:261
- **Probe:** __eq__ and __ne__ with object, own-type and generic parameter, a body with a comprehension and a parameter with a late-bound default; lru_cache with 0, 1 and 3 parameters, on method and module function; split module-level property
- **After:** M1, M4

## EXPR — Expressions: access, calls, literals, comprehensions

### EXPR-1 — One lambda-syntax builder for untyped, typed and partial lambdas

`narrow` · worth medium · duplication · about −50 lines

- **Form (narrowed):** (a) One GenerateLambdaBody (elided-None check, body generation in the scope sink, block-or-expression result) plus one assembly helper, used only by the untyped and typed user-lambda generators. (b) Collapse the identical 1-parameter and n-parameter branches of GenerateFunctoolsPartialCall in place. (c) Optionally, one eta-lambda assembly helper shared by GenerateConstructorReference and GenerateCallableReferenceLambda. Untyped, constructor-reference and callable-reference lambdas with one parameter stay SimpleLambda. Typed and partial lambdas stay parenthesized. SuspendAccessorParamRewriteIfShadowed and the elided-None check stay where they are, after parameter names are computed.
- **Why narrowed:** The duplication is real, but one central BuildLambda replaces five method-keyed SinkPushing exemptions with two rows on the helper. Any later unsunk lambda built through the helper would then be invisible to that guard. The generation order and the simple-versus-parenthesized rule can both be kept.
- **As proposed:** Add private static LambdaExpressionSyntax BuildLambda(IReadOnlyList<ParameterSyntax> parameters, CSharpSyntaxNode body, bool simpleWhenSingle), plus one CSharpSyntaxNode GenerateLambdaBody(LambdaExpression) used by GenerateLambdaExpression and GenerateTypedLambdaExpression. Each site becomes parameters -> body -> BuildLambda.
- **Sites:** RoslynEmitter.Expressions.Access.Calls.cs:56-104; RoslynEmitter.Expressions.Access.Calls.cs:121-157; RoslynEmitter.Expressions.Access.Calls.cs:1496-1508; RoslynEmitter.Expressions.cs:698-714; RoslynEmitter.Expressions.cs:731-749
- **Copies differ:** Untyped with exactly one parameter uses SimpleLambdaExpression (x => ..., confirmed by an emit probe); typed with one parameter is parenthesized; partial is always parenthesized and its three branches print the same. simpleWhenSingle carries this. Parameter names/types are computed before the body is generated and must stay so. GenerateLambdaAsLocalFunction does not capture hoists and stays separate.
- **Trap:** None found for the narrowed form. A uniform form would break bytes: `x => x + 1` against `(int x) => x + 1` / `(int c) => ...`.
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/SinkPushingTotalityTests.cs rows 137-141 (ConstructorReference and CallableReference Simple+Parenthesized, FunctoolsPartial Parenthesized). src/Sharpy.Compiler.Tests/Conformance/OperandOrderEntryPointTotalityTests.cs rows 94-95 go stale and one row for GenerateLambdaBody is needed. src/Sharpy.Compiler.Tests/CodeGen/ModuleCalleeQualificationMatrixTests.cs:407 pins GenerateConstructorReference's ResolveMethod count.
- **Probe:** Untyped, typed and arrow lambdas x 0/1/2 parameters x expression body, hoisting body (nested comprehension) and None body; the same inside a property setter whose value parameter is shadowed; functools.partial with 0/1/2 remaining; constructor and builtin references with 0/1/2 parameters.
- **After:** EXPR-17 (GenerateConstructorReference), EXPR-20 (WithScopeSink naming)

### EXPR-2 — One `var name = value;` builder and a hoist-to-temp helper

`keep` · worth high · duplication · about −70 lines

- **Form:** Generalize DeclareComprehensionVar to VarDeclaration(string name, ExpressionSyntax init); add IdentifierNameSyntax HoistToTemp(string tempName, ExpressionSyntax value) for sites that hoist it and then use the name. Both take ready values, never a generator callback.
- **Sites:** RoslynEmitter.Expressions.Access.Calls.cs:1148-1153; RoslynEmitter.Expressions.Access.Calls.cs:1203-1207; RoslynEmitter.Expressions.Access.Calls.cs:1525-1530; RoslynEmitter.Expressions.Comprehensions.cs:371-377; RoslynEmitter.Expressions.Comprehensions.cs:577-583; RoslynEmitter.Expressions.Comprehensions.cs:833-839; RoslynEmitter.Expressions.Literals.cs:186-190; RoslynEmitter.Expressions.Literals.cs:818-824; RoslynEmitter.Expressions.Literals.cs:835-839; RoslynEmitter.Expressions.Literals.cs:896-902; RoslynEmitter.Expressions.cs:1100-1105; RoslynEmitter.cs:344-350; RoslynEmitter.Expressions.Operators.cs:1079-1084; RoslynEmitter.Expressions.Operators.cs:1320-1324; RoslynEmitter.Patterns.cs:172; RoslynEmitter.Patterns.cs:1158; RoslynEmitter.Statements.Assignments.cs:797-804; RoslynEmitter.Statements.ControlFlow.cs:733,1412,1434,1444,1535,1960,2015,2065; RoslynEmitter.StaticValues.cs:816; RoslynEmitter.ClassMembers.Properties.cs:907; RoslynEmitter.ClassMembers.Dataclass.cs:407
- **Copies differ:** Identifier versus EscapedIdentifier: equal for __ names. The temp is numbered BEFORE the value is generated at Literals 834-839 but AFTER at Literals 180-185, Calls 1195-1202 and 1518-1524, so naming and generation stay at the site. Prefixes differ (__aug, __qm_, ...). Some sites hoist, others add to a list; the latter use only VarDeclaration. ControlFlow 1336 and 1350 are a VariableDeclaration for `using` and are excluded. The sites outside the group's five files were mostly seen by grep only and need a per-site look.
- **Trap:** None found, provided temp naming and operand generation keep their per-site order. A helper that both names and generates would renumber temps.
- **Pins:** The hoist sinks are named in SinkPushingTotalityTests' accepted-sink list (~69-77); a pure declaration helper needs no row. docs/design/lowering-ir.md:438 names WithScopeSink only.
- **Probe:** Collection spreads, comprehensions, nested tuple targets, starred unpacking, t-strings, walrus, dataclass hash and property observers: at least one program per rewritten site, with two temps in one statement to expose numbering.
- **After:** none (land first; touches the same lines as EXPR-10, 12, 19, 20, 22)

### EXPR-3 — One builder for `new T[] { ... }`

`keep` · worth medium · reuse · about −30 lines

- **Form:** NewArray(TypeSyntax elementType, IEnumerable<ExpressionSyntax> elements) built on VariadicArrayType.
- **Sites:** RoslynEmitter.Expressions.Access.Calls.cs:1047-1054; RoslynEmitter.Expressions.Access.Calls.cs:1163-1170; RoslynEmitter.Expressions.Literals.cs:45-51; RoslynEmitter.Expressions.Literals.cs:674-681; RoslynEmitter.Expressions.Literals.cs:684-696; RoslynEmitter.Expressions.cs:994-1002
- **Copies differ:** Element type only. Elements are generated by the caller first. ModuleClass ~599 and TypeDeclarations ~1498 look alike but were seen by grep only.
- **Trap:** None found if the list is materialized eagerly. A lazily enumerated argument would drop the elements at the variadic site.
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/TypeSyntaxMapperTests.cs:499 calls TypeSyntaxMapper.MakeArrayType (keep it). OperandOrder row 87 names BuildCombinedVariadicArray (method stays).
- **Probe:** f(1, *xs, 9), f(9, *xs), t-string with 0/1/n parts, bytes literal, parametrize rows, enum values array.
- **After:** EXPR-22 and EXPR-23 touch nearby Literals lines

### EXPR-4 — One builder for `System.ValueTuple.Create(...)` and the short-tuple rule

`keep` · worth medium · duplication · about −25 lines

- **Form:** ValueTupleCreate(args) and TupleOf(IReadOnlyList<ArgumentSyntax> args) => args.Count < 2 ? ValueTupleCreate(args) : TupleExpression(...).
- **Sites:** RoslynEmitter.Expressions.Literals.cs:216-235; RoslynEmitter.Expressions.Literals.cs:272-291; RoslynEmitter.Expressions.Access.cs:2472-2476
- **Copies differ:** The named-tuple branch (Literals 253-268) runs before the count check and stays first. The tuple slice always uses Create, even for n >= 2, so it calls only ValueTupleCreate. Probe confirmed the spread path: (*t,) gives Create(x.Item1), (*t, 5) gives a tuple literal.
- **Trap:** Routing the slice through the count-based helper would change `System.ValueTuple.Create(a, b)` to `(a, b)`. Using only the Create helper there has none.
- **Pins:** OperandOrderEntryPointTotalityTests 188-192 requires GenerateTupleLiteral to stay ordered.
- **Probe:** Tuple literals of arity 0/1/2/8, named tuples, a tuple with a spread, and tuple slices of length 0/1/2.
- **After:** none

### EXPR-5 — One builder for `global::Sharpy.<Helper>.<Method>(args)`

`narrow` · worth medium · duplication · about −50 lines

- **Form (narrowed):** One static helper (type-name parts, method name, params ExpressionSyntax[]) that builds MemberAccess over the global-qualified type, for plain sites only, plus at most one SimpleNameSyntax overload for the two GenericName sites (Comprehensions 48, Expressions.Operators ~575). Leave the ArgumentSyntax[] sites, the uninvoked accesses and the fully QualifiedName-shaped calls alone.
- **Why narrowed:** It is sound for the plain static runtime calls. Sites that already hold ArgumentSyntax[] carry NameColon and ref kinds that an expression-params helper would drop.
- **As proposed:** InvocationExpressionSyntax SharpyHelperCall(string helper, SimpleNameSyntax method, params ExpressionSyntax[] args), plus a string overload. Generic methods pass a GenericName.
- **Sites:** RoslynEmitter.Expressions.Access.cs:289-293; RoslynEmitter.Expressions.Access.cs:1619-1623; RoslynEmitter.Expressions.Access.cs:1807-1812; RoslynEmitter.Expressions.Access.cs:2366-2377; RoslynEmitter.Expressions.Access.cs:2449-2457; RoslynEmitter.Expressions.Access.cs:2582-2587; RoslynEmitter.Expressions.Comprehensions.cs:48; RoslynEmitter.Expressions.Comprehensions.cs:325-329; RoslynEmitter.Expressions.Operators.cs:591-598; RoslynEmitter.Expressions.Operators.cs:607-614; RoslynEmitter.Operators.cs:1062,1130,1246,1261,1307,1376,1416; RoslynEmitter.Statements.Assignments.cs:276-279; RoslynEmitter.Statements.Assignments.cs:291-298; RoslynEmitter.Statements.Assignments.cs:1450-1457; RoslynEmitter.Statements.ControlFlow.cs:630-634; RoslynEmitter.Statements.cs:655; RoslynEmitter.ClassMembers.Dataclass.cs:556; RoslynEmitter.TypeDeclarations.cs:1438,1457,1462
- **Copies differ:** These sites build a MemberAccess over a QualifiedName, while BuiltinConversionCall and PyFormatApplyCall (Literals 525, 533) build one QualifiedName: same text, different tree shape. Keep the MemberAccess shape for these sites and leave those two siblings alone. Sites in Operators.cs, Statements.cs, Dataclass.cs and TypeDeclarations.cs were seen by grep only; confirm each is a plain invocation. MakeGlobalQualifiedName("Sharpy","ISized") sites are casts, not calls, and are excluded.
- **Trap:** Named or ref arguments would lose `scale:` or `ref` if the allArgs sites were routed through expression params; the base emit `Total(a: 1, scale: 2, 2, 3)` shows such labels occur. None found for the plain sites.
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/GlobalQualifiedNameConformanceTests.cs requires MakeGlobalQualifiedName and bans raw global:: parsing. No method-name pin on the plain sites was found.
- **Probe:** One program per rewritten call: numeric casts, slices, set item with a negative index, sorted iteration, dataclass equality, enum helpers, `in` on an iterable class, reversed comprehension.
- **After:** Overlaps EXPR-6, EXPR-14 and EXPR-21 lines

### EXPR-6 — `for` and comprehensions share one iteration-source lowering

`keep` · worth high · duplication · about −28 lines

- **Form:** GenerateFor calls the one method (e.g. GenerateIterationSource) and keeps its own iteratorType lookup for GenerateForEachCore.
- **Sites:** RoslynEmitter.Expressions.Comprehensions.cs:314-343; RoslynEmitter.Statements.ControlFlow.cs:617-650
- **Copies differ:** GenerateFor reads the iterator's expression type first (a pure lookup). Generation, projection and lowering order and the exception text are the same.
- **Trap:** None found.
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/RoslynEmitterOperatorLoweringTests.cs:558 gets GenerateComprehensionIterator by REFLECTION and passes one Expression, so name and signature must stay. CodeGen/EmitterBannedTokenScanTests.cs InlineData 242 and 243 name GenerateComprehensionIterator and GenerateFor with a SAME-FILE transitive walk, so GenerateFor's scan would no longer reach code moved to another file.
- **Probe:** for loop and comprehension x string, enum, tuple, dict and list iterators, plus a narrowed Optional iterator.
- **After:** EXPR-5 if the string-chars call uses its helper

### EXPR-7 — Construction type arguments and type names go through the existing helpers

`narrow` · worth medium · reuse · about −25 lines

- **Form (narrowed):** Use ResolvedConstructionTypeArguments and BuildTypeNameFromFqn inside GenerateTypeInstantiation. For the union case, extract only the expression-type step and keep its IsGeneric gate. Leave Access.cs 374-377. Keep the #1067/#1209 comment.
- **Why narrowed:** Two of the listed duplicates are exact. The union case is only equal through a smaller helper, and the Access 374-377 site gains nothing.
- **As proposed:** GenerateTypeInstantiation: if ResolvedConstructionTypeArguments(call) is non-empty build the generic name once, else BuildTypeNameFromFqn(baseCSharpName). Union case: BuildNestedTypeName(sym, argsOrNull) fed by an inner ClosedExpressionTypeArguments(call).
- **Sites:** RoslynEmitter.Expressions.Access.cs:1259-1288; RoslynEmitter.Expressions.Access.cs:1290-1296; RoslynEmitter.Expressions.Access.cs:1305-1318; RoslynEmitter.Expressions.Access.cs:1340-1346; RoslynEmitter.Expressions.Access.cs:531-550; RoslynEmitter.Expressions.Access.cs:374-377
- **Copies differ:** The union case has no fallback to GetInferredTypeArguments and applies arguments only when IsGeneric, so it must use the inner expression-type-only helper, not the full one. genericBaseName ?? baseCSharpName is used by both generic blocks and stays.
- **Trap:** None found for the narrowed form. Dropping the IsGeneric gate in the union case could add type arguments to a non-generic union.
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/LayoutFactConsumerScanTests.cs:100 routes BuildQualifiedTypeAccess to QualifySameFileTypeName. No pin on ResolvedConstructionTypeArguments was found.
- **Probe:** Explicit and inferred type arguments x generic class, nested generic, generic union case and builtin collection x same-file and imported.
- **After:** EXPR-8 (adjacent code)

### EXPR-8 — Two identical arms in nested-type construction

`keep` · worth low · dead-code · about −8 lines

- **Form:** mappedType as NameSyntax ?? BuildNestedTypeName(...).
- **Sites:** RoslynEmitter.Expressions.Access.cs:579-592
- **Copies differ:** None in result. The first arm looks as if it was meant to apply type arguments (see noticed), so confirm intent before deleting the evidence.
- **Trap:** None found for the merge itself. Any wider unification with EXPR-7 would change the cross-module inferred case above.
- **Pins:** none found
- **Probe:** Nested generic construction, explicit and inferred, same-file and imported; the wrong inferred cross-module output must be preserved until its own fix.
- **After:** EXPR-7

### EXPR-9 — Explicit-type-argument member calls are one method

`keep` · worth medium · duplication · about −40 lines

- **Form:** GenerateGenericMemberCall(MemberAccess access, string csharpName, TypeSyntax[] typeArgs, FunctionSymbol? target, FunctionCall call); the dispatch arms pass the inputs.
- **Sites:** RoslynEmitter.Expressions.Access.cs:1142-1158; RoslynEmitter.Expressions.Access.cs:1167-1183; RoslynEmitter.Expressions.Access.cs:1194-1211; RoslynEmitter.Expressions.Access.cs:922-947
- **Copies differ:** The extension form uses the fact's CLR name and LoweredTypeArgs and passes a null function symbol to argument reordering. All three generate the receiver before the arguments, and all use raw MemberAccessExpression, which must not become the precedence-aware Member().
- **Trap:** None found if raw member access is kept and the extension's null funcSymbol is passed through (a non-null symbol would reorder or label its arguments).
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/ModuleCalleeQualificationMatrixTests.cs rows 413-414 pin ResolveMethod counts per method and need re-keying. EmitterBannedTokenScanTests walks from GenerateGenericReferenceCall in the same file and bans LookupSymbol and GetCallTarget, so the merged method must stay in RoslynEmitter.Expressions.Access.cs without them.
- **Probe:** mod.f[int](x), obj.m[int](x) and a .NET extension generic call, each with keyword arguments, defaults, a backtick-escaped name and a complex receiver.
- **After:** none

### EXPR-10 — Shared argument adaptation, keyword tail and self/cls filter; drop the uncalled pre-built-argument overload

`narrow` · worth medium · duplication · about −50 lines

- **Form (narrowed):** AdaptArgument for the identical triple at 4 sites (ApplyIterableProjection stays outside it), one parameter filter for the 4 self/cls sites, and the keyword loop as a LOCAL function inside GenerateReorderedCallArgumentsCore. Delete the uncalled ArgumentSyntax-prepend overload and its now always-null core parameter. Keep the null-callee arm and the csharpName lookup.
- **Why narrowed:** The adaptation steps and the self/cls filter are duplicated exactly. Extracting the remaining-keywords loop as a new top-level method would put GenerateExpression in a loop outside the ordered entry point.
- **As proposed:** AdaptArgument(Expression source, ExpressionSyntax generated, SemanticType? paramType, FunctionSymbol? callee); AppendRemainingKeywords(...); CallableParameters(symbol). NeedsParameterReordering ends in `return hasVariadic || hasKeywordOnly`. Delete the overload and make prependedArgument a local of Core.
- **Sites:** RoslynEmitter.Expressions.Access.Calls.cs:862-864; RoslynEmitter.Expressions.Access.Calls.cs:926-931; RoslynEmitter.Expressions.Access.Calls.cs:959-964; RoslynEmitter.Expressions.Access.Calls.cs:1334-1339; RoslynEmitter.Expressions.Access.Calls.cs:947-955; RoslynEmitter.Expressions.Access.Calls.cs:987-995; RoslynEmitter.Expressions.Access.Calls.cs:662,701,890,1181; RoslynEmitter.Expressions.Access.Calls.cs:709-713; RoslynEmitter.Expressions.Access.Calls.cs:723-730; RoslynEmitter.Expressions.Access.Calls.cs:818-820,829,885-886,904-908,943-944
- **Copies differ:** The order inside the triple is the same at every site. The first-path keyword lambda also looks parameters up by csharpName and has a null-callee `!` arm (867); both stay at that site. Positional arguments apply ApplyIterableProjection first (1328) while the reordering path (959) does not: keep the projection outside AdaptArgument. The self/cls comparison here is exact; other CodeGen files use OrdinalIgnoreCase and are a different rule.
- **Trap:** None found for the narrowed form. Folding ApplyIterableProjection into AdaptArgument would add projections at sites that do not apply it today.
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/OperandOrderEntryPointTotalityTests.cs: GenerateReorderedCallArgumentsCore is in mustBeOrdered (188-192), and rows 87-88 name BuildCombinedVariadicArray and GeneratePositionalArguments.
- **Probe:** Positional, keyword, out-of-order keyword, default, variadic, spread, keyword-only and `ref`/`out` arguments x function, method, constructor, delegate and pipe, with side-effecting operands.
- **After:** EXPR-2 (same lines), EXPR-11

### EXPR-11 — IsMethodGroupOrLambda is IsMethodGroup plus one arm

`keep` · worth low · duplication · about −14 lines

- **Form:** IsMethodGroupOrLambda(e) => UnwrapParenthesized(e) is LambdaExpression || IsMethodGroup(e).
- **Sites:** RoslynEmitter.Expressions.Access.Calls.cs:450-483
- **Copies differ:** Only the lambda arm; parentheses must be stripped before testing for a lambda.
- **Trap:** None found, if the unwrap covers exactly the parenthesized forms the current recursion accepts.
- **Pins:** src/Sharpy.Compiler.Tests/Infrastructure/DispatchSiteInventoryTests.cs lines for IsMethodGroup (~246) and IsMethodGroupOrLambda (~247): the second row must go, because phantom rows fail. src/Sharpy.Compiler.Tests/CodeGen/MethodGroupArgumentTests.cs:11 mentions it in a comment.
- **Probe:** Function, bound method, lambda and parenthesized forms of each, passed as an argument and assigned to a delegate slot.
- **After:** EXPR-10 (same region)

### EXPR-12 — Optional/Result factory construction in one place

`keep` · worth medium · duplication · about −45 lines

- **Form:** ResultFactory(ResultType type, string member, ExpressionSyntax value) and OptionalSome(TypeSyntax mapped, ExpressionSyntax value); the `?` None return calls GenerateOptionalNone(returnOptionalType).
- **Sites:** RoslynEmitter.Expressions.Access.Calls.cs:331-358; RoslynEmitter.Expressions.Access.Calls.cs:527-558; RoslynEmitter.Expressions.cs:1112-1133; RoslynEmitter.Expressions.cs:1149-1160; RoslynEmitter.Expressions.Operators.cs:1583-1622
- **Copies differ:** RoslynEmitter.Operators.cs 968-1010 and RoslynEmitter.Statements.ControlFlow.cs 1625-1630 emit a global::-qualified Result/Optional and are excluded. Operators-expr 1310-1312 wraps its operand by its own IsTrivialExpression rule, which stays at the site. The `?` path casts _currentReturnType with `!`. Type mapping is pure relative to argument generation.
- **Trap:** The global::-qualified sites (Operators.cs ~930/943 and 968-1010, ControlFlow 1625-1630) would lose or gain `global::Sharpy.` if folded in, so exclude them. None for the listed sites.
- **Pins:** None by method name except rows naming the enclosing methods (SinkPushingTotalityTests 133 GenerateQuestionMarkExpression, 155 GenerateTypeCoercion), which stay.
- **Probe:** Some(x), None(), Ok, Err, the `?` operator on Optional and Result, `to T?` casts on reference and value types, and tuple elements stored in Optional slots.
- **After:** EXPR-2, EXPR-13 (adjacent)

### EXPR-13 — Null-conditional access on Optional: one ternary builder

`narrow` · worth low · duplication · about −20 lines

- **Form (narrowed):** One static helper that builds `(safe).IsSome`, with an optional leading `capture &&`, for the three access/coalesce sites. Each site keeps its own Conditional and arms.
- **Why narrowed:** Only the condition is really shared. The full callback helper needs about five parameters and is harder to read than the copies.
- **As proposed:** GenerateOptionalConditionalAccess(Expression factNode, ExpressionSyntax obj, Expression objAst, OptionalType recvType, Func<ExpressionSyntax, ExpressionSyntax> onUnwrapped), with a shared condition builder also used by the coalesce site.
- **Sites:** RoslynEmitter.Expressions.Access.cs:1528-1548; RoslynEmitter.Expressions.Access.cs:1852-1870; RoslynEmitter.Expressions.Operators.cs:1388-1394
- **Copies differ:** The call form keys the wrap fact and type on the FunctionCall, the member form on the MemberAccess: passed as factNode. The call form uses IdentifierName(methodName), the member form the escaped name: inside the callback. Both consume the `opt` temp at the same point. The coalesce site uses raw BinaryExpression/ConditionalExpression and a different true branch, so it shares only the condition.
- **Trap:** Using the precedence-aware Member helper instead of the explicit parentheses would print `b.IsSome` rather than `(b).IsSome`. None found if the parenthesized form is kept.
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/SinkPushingTotalityTests.cs rows 102 and 104 (BuildCoalesceValue Conditional and LogicalAnd). Row 104 goes stale, or must be re-keyed to the helper, if the && moves out.
- **Probe:** o?.m(), o?.f, o?.f ?? d and o ?? d x simple name and side-effecting receiver x value and reference payload.
- **After:** EXPR-12

### EXPR-14 — Slice-bound spelling in one helper

`keep` · worth low · duplication · about −15 lines

- **Form:** OrNull(ExpressionSyntax?) and NullableIntOrNull(ExpressionSyntax?) used by GenerateGetSliceCall, GenerateNewSlice and GenerateSliceSpec.
- **Sites:** RoslynEmitter.Expressions.Access.cs:2445-2447; RoslynEmitter.Expressions.Access.cs:2484-2495; RoslynEmitter.Expressions.Access.cs:2626-2640
- **Copies differ:** GetSlice passes uncast bounds (OrNull); SliceSpec omits an absent step rather than passing null, which stays a branch at the site. RoslynEmitter.Statements.Unpacking.cs:167 also builds a Slice, but was seen by grep only.
- **Trap:** Applying the cast to GetSlice bounds would add `(int?)`. None found when only the two cast sites share the helper.
- **Pins:** OperandOrderEntryPointTotalityTests 188-192 requires GenerateGetSliceCall, GenerateNewSlice and GenerateSliceSpec to stay ordered. EmitterBannedTokenScanTests.cs:240 roots at GenerateMultiAxisAccess.
- **Probe:** xs[a:b], xs[a:b:c], xs[:], xs[::-1], tensor[a:b, :, i], slice assignment and starred unpacking.
- **After:** EXPR-5 (same calls)

### EXPR-15 — MaterializeChar: sequence and array arms are one builder

`keep` · worth low · duplication · about −18 lines

- **Form:** Extract CharProjectionCall(ExpressionSyntax convertMethod, ExpressionSyntax source), with each arm supplying the method access.
- **Sites:** RoslynEmitter.Expressions.cs:188-229
- **Copies differ:** Only the called method; the default arm (array) keeps its place in the kind fallthrough.
- **Trap:** None found.
- **Pins:** None found. A method group is not a lambda construction, so SinkPushingTotalityTests is not involved.
- **Probe:** f-strings with braces, quotes, newlines, backslashes, non-ASCII text, nested quotes, and a hoisting hole.
- **After:** EXPR-23 (same file)

### EXPR-16 — Real-literal text rule in one helper

`keep` · worth low · duplication · about −14 lines

- **Form:** static string WithRealSuffix(string value, string suffix); each arm keeps its own Literal(text, value) call.
- **Sites:** RoslynEmitter.Expressions.cs:950-980
- **Copies differ:** The token value type (float, decimal, double). The explicit-suffix arm at 931-943 uses the suffix as written and stays separate.
- **Trap:** None found.
- **Pins:** src/Sharpy.Core.Tests/FloatFormattingAuthorityTests.cs:37 mentions DoubleLiteralToken in a comment only.
- **Probe:** 1.0, 1e10, 1E10, 1_000.5, very large and very small values, and each explicit suffix.
- **After:** none

### EXPR-17 — Identifier emission: merge the two qualification arms and the builtin-name expression

`narrow` · worth low · duplication · about −15 lines

- **Form (narrowed):** Extract only BuiltinFunctionName, and use it at the listed sites plus Expressions.Operators.cs:726 (GeneratePipeCallTarget). Exclude the ResolveMethod calls in GenerateCall and GenerateGenericBuiltinCall, which take a CLR name or a fixed escape flag. Leave the qualification arms and their comments.
- **Why narrowed:** The name computation is shared, but every moved ResolveMethod call re-keys a census row, and merging the qualification arms saves about four lines.
- **As proposed:** One QualifyModuleMember call with a lazy fallback; BuiltinFunctionName(string name, bool escaped).
- **Sites:** RoslynEmitter.Expressions.cs:494-513; RoslynEmitter.Expressions.cs:441,452,683; RoslynEmitter.Expressions.Access.Calls.cs:778
- **Copies differ:** The fallback is ModuleQualified in one arm and the bare name in the other; it must stay lazy because CurrentModuleShape may be absent.
- **Trap:** None found for the narrowed form. Including the two excluded sites could change the spelling of backtick-escaped or CLR-named functions.
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/ModuleCalleeQualificationMatrixTests.cs MethodNameSpellings rows 406, 407, 409, 412 and the GeneratePipeCallTarget row, and ModuleMemberReferenceSites 487/493. Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs pins GenerateIdentifierExpression = 1.
- **Probe:** A builtin and a module function, each called, passed as a value, piped into and used in min/max with key, with and without backtick escapes, same-file and imported.
- **After:** EXPR-1 (GenerateConstructorReference)

### EXPR-18 — Same-file type qualification step

`drop` · worth low · duplication · about −8 lines

- **Dropped:** It saves about eight lines at two sites and adds another near-synonym beside GetFullyQualifiedTypeName, GetTypeNameForConstruction and BuildQualifiedTypeAccess. The third listed site passes a casing-resolved name, and I could not show it equal.
- **Sites:** RoslynEmitter.Expressions.Access.cs:341-349; RoslynEmitter.Expressions.Access.cs:1380-1386; RoslynEmitter.Expressions.Access.Calls.cs:1355-1362

### EXPR-19 — Comprehension loop assembly shared by imperative and dict-spread forms

`drop` · worth low · duplication · about −20 lines

- **Dropped:** It saves about ten lines through helpers with five or six parameters. The copies also differ: the dict-spread form builds clauses in reverse, the imperative form forward. The dict-spread copy generates its iterator raw and does not suspend the accessor rewrite, which should be fixed as its own behaviour change first.
- **Sites:** RoslynEmitter.Expressions.Comprehensions.cs:430-455; RoslynEmitter.Expressions.Comprehensions.cs:699-722; RoslynEmitter.Expressions.Comprehensions.cs:462-466; RoslynEmitter.Expressions.Comprehensions.cs:734-738

### EXPR-20 — CaptureHoisted is an alias of WithScopeSink

`keep` · worth low · reuse · about −14 lines

- **Form:** Delete it and call WithScopeSink directly; update the comment at Statements.cs:162 and the crefs at Comprehensions 147 and 311. Remaining call sites are in the same Comprehensions file.
- **Sites:** RoslynEmitter.Expressions.Comprehensions.cs:29-32; RoslynEmitter.Expressions.Comprehensions.cs:147,311,548,627; RoslynEmitter.Statements.cs:162
- **Copies differ:** None: a pure forwarder.
- **Trap:** None found.
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/SinkPushingTotalityTests.cs:76 lists it as an accepted sink. OperandOrderEntryPointTotalityTests 84-85 name it in rationale text. A comment at Statements.cs:162 and two doc crefs in Comprehensions.cs must change, or the cref breaks the build. Keep the #1000 rationale.
- **Probe:** Comprehensions whose condition, element or inner iterator hoists a temp.
- **After:** EXPR-1, EXPR-2 (same lines)

### EXPR-21 — Generator-expression chain: constant clauseIndex and repeated LINQ call tower

`keep` · worth low · derivable-state · about −18 lines

- **Form:** Drop the parameter; LinqCall(ExpressionSyntax chain, string method, LambdaExpressionSyntax lambda).
- **Sites:** RoslynEmitter.Expressions.Comprehensions.cs:43; RoslynEmitter.Expressions.Comprehensions.cs:55-61; RoslynEmitter.Expressions.Comprehensions.cs:110-139
- **Copies differ:** Method name and lambda only. The receiver is a raw MemberAccess and stays raw.
- **Trap:** None found if raw MemberAccessExpression is kept rather than the precedence helper.
- **Pins:** OperandOrderEntryPointTotalityTests:84 names GenerateNestedLinqChain (keep the name). Its lambdas must stay in that method for SinkPushingTotalityTests.
- **Probe:** Generator expressions with 1, 2 and 3 for clauses, filters, tuple targets and hoisting conditions.
- **After:** EXPR-5 (Comprehensions 48)

### EXPR-22 — Collection display and builder statements share small builders

`narrow` · worth medium · duplication · about −45 lines

- **Form (narrowed):** NewCollection(type, initializer), KeyValueInitializer(key, value), MethodCallStatement(target, method, arg) and IndexStoreStatement(target, key, value). Always emit the initializer, even when empty. Keep separate list and set methods. Include Statements.Unpacking.cs ~153.
- **Why narrowed:** The construction pieces are identical and worth naming. Merging the list and set literal methods is not, because only list has the StackAllocatedLiterals arm.
- **As proposed:** NewCollection(TypeSyntax, elements), KeyValueInitializer(k, v), MethodCallStatement(string tmp, string method, arg), IndexStoreStatement(string tmp, k, v). List and set literals become one method parameterized by kind.
- **Sites:** RoslynEmitter.Expressions.Literals.cs:65-69,102-110,128-140,161-165; RoslynEmitter.Expressions.Literals.cs:842,858,870,909,924; RoslynEmitter.Expressions.Comprehensions.cs:414,662,673,684
- **Copies differ:** The list-only StackAllocatedLiterals array form stays in the list arm. The keyword dict maps type arguments with MapSemanticType rather than MapBuiltinTypeArguments. Spread builders hoist the statement, comprehensions assign innerStmt: helpers return the statement and do neither. The argument is generated before the statement is hoisted.
- **Trap:** Omitting the initializer when empty would change `new Sharpy.List<int>() { }` for `e: list[int] = []`. None found for the narrowed form.
- **Pins:** OperandOrderEntryPointTotalityTests:86 (GenerateSpreadCollectionBuilder). TypeSyntaxMapperTests.cs 453-473 covers the mapper's own CreateCollectionType and CreateDictType.
- **Probe:** Empty, one-element and n-element list/set/dict; spreads first, middle and last; the stackalloc feature on and off; starred unpacking.
- **After:** EXPR-2, EXPR-3

### EXPR-23 — Interpolation reuses its own helpers

`keep` · worth medium · reuse · about −25 lines

- **Form:** MakeGlobalQualifiedName("Sharpy", "Interpolation"|"Template"); call InterpolationSpecArgument; ConversionCall(conversion, value) returning null when there is no conversion.
- **Sites:** RoslynEmitter.Expressions.Literals.cs:658-663,685-690,699-704; RoslynEmitter.Expressions.Literals.cs:435-437; RoslynEmitter.Expressions.Literals.cs:562-565; RoslynEmitter.Expressions.Literals.cs:417-433
- **Copies differ:** With no conversion, the no-spec path defaults to Str while the spec path passes the raw value: both defaults stay at the sites.
- **Trap:** Unifying the default conversion (Str in f-strings, raw in t-strings) would change t-string output. None found if defaults and the PlainHoleAppliesEmptySpec arm stay at the sites.
- **Pins:** none found by method name; f-string and t-string .expected.cs snapshots cover the text
- **Probe:** f- and t-string holes x no conversion, !r, !s, !a x no spec, literal spec, nested spec x string, float, int, object and Optional values.
- **After:** EXPR-3, EXPR-15 (same file)

### EXPR-24 — TryExtractModulePath re-implements ResolveModuleFromExpression

`keep` · worth medium · reuse · about −45 lines

- **Form:** Return false unless ResolveModuleFromExpression(memberAccess.Object) is { } m && m.Exports.ContainsKey(memberAccess.Member); then collect the names.
- **Sites:** RoslynEmitter.Expressions.Access.cs:1933-1999; RoslynEmitter.Expressions.Access.cs:1426-1442; RoslynEmitter.Expressions.Access.cs:1690-1701
- **Copies differ:** Same root lookup (LookupSymbol as ModuleSymbol), intermediates must be exported ModuleSymbols, last member only has to exist. Verified by reading both. The single caller (1698) ignores the out value on false.
- **Trap:** None found.
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs: the TryExtractModulePath row (273) must be deleted, and the ResolveModuleFromExpression row (270) stays 1.
- **Probe:** import a.b.c with a.b.c.f(), a.b.c.X and a.b.c.CONST; an aliased module; a local shadowing the module name; a package __init__ re-export.
- **After:** none

### EXPR-25 — Synthesized callee Identifier built twice

`keep` · worth low · duplication · about −12 lines

- **Form:** static Identifier IdentifierAt(string name, Expression node).
- **Sites:** RoslynEmitter.Expressions.Access.cs:92-100; RoslynEmitter.Expressions.Access.cs:116-124
- **Copies differ:** Source node type only. Neither copies IsNameBacktickEscaped, so do not write it as a `with` expression.
- **Trap:** Copying IsNameBacktickEscaped would change the spelling of an escaped name. None found otherwise.
- **Pins:** none found on these lines; GenerateCall itself is pinned (OperandOrder:89, ModuleCallee:409, N6 census rows) and stays
- **Probe:** Calls through a parenthesized name and a generic alias, each with a normal and a backtick-escaped name.
- **After:** none

### EXPR-26 — Orphan doc comments, an unused parameter and unread registry members

`narrow` · worth low · dead-code · about −40 lines

- **Form (narrowed):** Delete the orphan or duplicate <summary> blocks (Calls 560-564 and 1091-1095, Comprehensions 741-748), the unused NoneLiteral parameter, and the registry members nothing reads (IsCollection, ExpectedTypeArgCount, SharpyName, CSharpTypeName). Fold the GenerateForEachCore forwarder by keeping the name GenerateForEachCoreInner. Leave CreateCollectionType/CreateDictType, or delete them together with their two tests and say so.
- **Why narrowed:** The dead code and stray doc blocks are real, but some deletions touch tests, and the plan must say how each is handled.
- **As proposed:** Delete the comments, parameter and unread registry members; fold GenerateForEachCoreInner into GenerateForEachCore; delete the two mapper methods together with their two tests, or leave them.
- **Sites:** RoslynEmitter.Expressions.Access.Calls.cs:560-564; RoslynEmitter.Expressions.Access.Calls.cs:1091-1095; RoslynEmitter.Expressions.Comprehensions.cs:379-381,459-460,724,741-748; RoslynEmitter.Expressions.cs:343; RoslynEmitter.Statements.ControlFlow.cs (GenerateForEachCore forwarder); CollectionTypeRegistry.cs:14,29,36,43,49; TypeSyntaxMapper.cs:956-975
- **Copies differ:** Not applicable.
- **Trap:** none found
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/SinkPushingTotalityTests.cs:159 and Conformance/InitializerDependencyDifferentialTests.Locations.cs:185 both name GenerateForEachCoreInner (the reviewer missed the second). CodeGen/TypeSyntaxMapperTests.cs 453-473 tests CreateCollectionType and CreateDictType. Diagnostics/StaticStateConformanceTests.cs:82 pins the registry's _entries. .claude/agents/codegen-expert.md:49 mentions the registry.
- **Probe:** One for loop with a tuple target, a break and an else, to cover the folded forwarder; the rest needs only a build.
- **After:** EXPR-6 (GenerateFor region)

## OPS — Operators, patterns, emitted-tree precedence, line directives

### OPS-1 — Delete the non-inlined operator emitters; only __eq__/__ne__ reach that path

`keep` · worth high · dead-code · about −150 lines

- **Form:** The two registry handlers become one local handler: GenerateClassMethod(funcDef) followed by GenerateComparisonOperator(funcDef, className, Eq ? EqualsEqualsToken : ExclamationEqualsToken). Delete TryGenerateOperatorOverload, GenerateBinaryOperator, GenerateUnaryOperator, GenerateConversionOperator, ShouldGenerateDunderMethod and the unused parameter.
- **Sites:** RoslynEmitter.Operators.cs:36-49 (ShouldGenerateDunderMethod, no caller); RoslynEmitter.Operators.cs:51-98 (TryGenerateOperatorOverload, all arms but Eq/Ne); RoslynEmitter.Operators.cs:379-430 (GenerateBinaryOperator); RoslynEmitter.Operators.cs:668-701 (GenerateUnaryOperator); RoslynEmitter.Operators.cs:703-728 (GenerateConversionOperator); RoslynEmitter.Operators.cs:169-173 (SetupInlinedOperatorScope parameter funcDef, unused); RoslynEmitter.ClassMembers.cs:724-741 (the two callers)
- **Copies differ:** The Eq and Ne handlers are textually identical. The registry looks handlers up by funcDef.Name, so an Eq handler only sees __eq__. TryGenerateOperatorOverload never returns null for Eq/Ne, so the null check goes too. Keep the order: class method first, then operator (GenerateClassMethod may allocate temp numbers).
- **Trap:** none found
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/EmitterAnnotationRederivationScanTests.cs: ControlSiteCount = 6 (line 73) and test OperatorEmitters_HoldTheSixLegitimateSites_PositiveControl; count drops to 3, so constant, test name and doc change. This is a positive control: keep it non-vacuous. src/Sharpy.Compiler.Tests/CodeGen/emitter-inspection-allowlist.txt rows for RoslynEmitter.Operators.cs must be recounted (exact both ways). docs/design/spy0908-policy.md:46 names operator dispatch roots; check its wording.
- **Probe:** Class and struct with __eq__ only, __ne__ only, both, overloaded __eq__, object __eq__, and an __eq__ body that hoists temps.
- **After:** none

### OPS-2 — One builder for the three inlined operator emitters

`keep` · worth high · duplication · about −95 lines

- **Form:** Extract BlockSyntax BuildInlinedOperatorBody(FunctionDef funcDef, string self, Parameter? other, List<MemberDeclarationSyntax> members), holding the split and the scope handling. GenerateInlinedBinaryOperator gains a bool returnsBool parameter and replaces the comparison method; the unary method keeps its own signature code and calls the shared body builder.
- **Sites:** RoslynEmitter.Operators.cs:195-262 (GenerateInlinedBinaryOperator); RoslynEmitter.Operators.cs:264-323 (GenerateInlinedComparisonOperator); RoslynEmitter.Operators.cs:325-377 (GenerateInlinedUnaryOperator); RoslynEmitter.Operators.cs:107-142 (dispatch)
- **Copies differ:** (1) Return type: binary/unary map funcDef.ReturnType or use the class type; comparison is always bool and never maps the annotation. (2) Exception text says 'Binary operator' or 'Comparison operator'. (3) Unary has one parameter named value, an empty override dictionary (not null) and an empty argument list on the Impl call; binary uses left/right, one override and one argument. (4) Order today: null check, class type, return type, second parameter type, then the body. Compute the signature before calling the body builder so nothing is reordered. (5) The Impl member is added before the operator in all three.
- **Trap:** none found
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/ModuleCalleeQualificationMatrixTests.cs:437-439, three exact rows that become one. EmitterAnnotationRederivationScanTests ControlSiteCount: stays 3 after OPS-1 if the helper keeps each MapType(x.ReturnType) text; recount. CodeGen/SuperDunderHostMatrixTests.cs and Semantic/OperatorLoweringRecordingTests.cs exercise the Impl split by behaviour. Semantic/SymbolFactMirrorConformanceTests.cs:1042 roster text cites Operators.cs line numbers (:250/:313/:368).
- **Probe:** Binary, ordering and unary on generic and non-generic classes; the Impl split for each; an escaped operand name; a body with temps; a missing return annotation.
- **After:** OPS-1

### OPS-3 — The two special-case null-safe Equals builders are cases of GenerateNullLeftSafeEqualityExpression

`keep` · worth high · duplication · about −65 lines

- **Form:** In GenerateComparisonOperator drop the first branch; the Eq/Ne-on-a-class branch's existing call covers it. In GenerateComplementaryNotEqualsOperator call GenerateNullLeftSafeEqualityExpression("Equals", false, false, eqParamShape == ValueOrOptional). Delete the other two helpers.
- **Sites:** RoslynEmitter.Operators.cs:474-509 (branching in GenerateComparisonOperator); RoslynEmitter.Operators.cs:519-536 (GenerateValueSafeEqualsExpression); RoslynEmitter.Operators.cs:552-593 (GenerateNullLeftSafeEqualityExpression, survivor); RoslynEmitter.Operators.cs:595-618 (GenerateNullSafeEqualsExpression); RoslynEmitter.Operators.cs:825-833 (GenerateComplementaryNotEqualsOperator)
- **Copies differ:** The survivor takes the method name; for __eq__ it is DunderMapping.ResolveCSharpName = "Equals" (DunderNameMapping.cs:23), the literal the others use. For a non-object __eq__, IsEqualsObjectOverload is false so rightAdmitsNone is false. The survivor tests rightIsValue first, matching the old shape test. The null pattern and coalesce nodes are the same. Struct __eq__/__ne__ still takes the final else branch.
- **Trap:** none found
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/SinkPushingTotalityTests.cs lines 146-149: 4 stale rows to delete; the 3 rows of the survivor stay. src/Sharpy.Compiler.Tests/Semantic/DunderEqualitySynthesisMatrixTests.cs and CodeGen/RoslynEmitterOperatorTests.cs check the text. SymbolFactMirrorConformanceTests.cs:1037 names OperatorParameterShape as read in Operators.cs (still true).
- **Probe:** Equality dunders with reference, value-type, Optional and object parameter; __eq__ only and __ne__ only; class and struct.
- **After:** OPS-1

### OPS-4 — One shell for the public static (left, right) operator declaration, and one for operator true/false

`keep` · worth medium · duplication · about −65 lines

- **Form:** private OperatorDeclarationSyntax BoolBinaryOperator(FunctionDef dunder, string className, SyntaxKind token, StatementSyntax body) for the four; GenerateBoolOperator(string className, bool whenTrue) for the pair.
- **Sites:** RoslynEmitter.Operators.cs:440-463,511-516 (GenerateComparisonOperator); RoslynEmitter.Operators.cs:620-666 (GenerateBoolOperatorTrue/False); RoslynEmitter.Operators.cs:765-796 (GenerateComplementaryEqualsOperator); RoslynEmitter.Operators.cs:804-852 (GenerateComplementaryNotEqualsOperator); RoslynEmitter.Operators.cs:858-885 (GenerateThrowingMirrorOperator); RoslynEmitter.ClassMembers.cs:379 and the __bool__ registry handler (callers)
- **Copies differ:** GenerateComparisonOperator throws when there is no second parameter, the other three fall back to the class type: keep that throw in the caller. Bodies are a return or a throw statement. The bodies here only build syntax and read recorded facts; they call no expression generator, so evaluating the body before the parameter types changes no numbering. The dataclass operators (ClassMembers.Dataclass.cs:451-512) look similar but use nullable parameters and expression bodies, so they must stay out.
- **Trap:** none for the stated scope; folding in the dataclass operators would change nullable annotations and body form
- **Pins:** none by name. If the helper takes over a conditional or LogicalAnd construct, SinkPushingTotalityTests rows are keyed by method; from reading it does not.
- **Probe:** Synthesized complement for each of == != < > <= >=, on generic and non-generic hosts.
- **After:** OPS-1, OPS-3

### OPS-5 — One static-helper call builder for the arithmetic lowerings

`narrow` · worth medium · duplication · about −60 lines

- **Form (narrowed):** Add StaticCall(string[] typeParts, string method, params ExpressionSyntax[] args) and use it in the group. Remove trivial one-line wrappers only where no test names them; keep GeneratePowerValue, GenerateFloorDivideValue and GenerateModuloValue as methods. Do not change callers that use the QualifiedName callee (BuiltinConversionCall, PyFormatApplyCall). Move crefs and rationale docs with the code. Sites in other groups: Expressions.Access.cs 2366, 2373, 2449, 2582; Comprehensions 325; ControlFlow 630, 1259; Assignments 292, 1450; TypeDeclarations 1436.
- **Why narrowed:** The eight arithmetic helpers and two repeat helpers only wrap a static Builtins/StringHelpers call. Collapsing the bodies is sound. But three methods are named scan roots, two Assignments callers pass operands reversed on purpose, and the rationale comments at the routing arms must survive.
- **As proposed:** private static ExpressionSyntax StaticCall(string ns, string type, string method, params ExpressionSyntax[] args) building MemberAccessExpression(MakeGlobalQualifiedName(ns, type), IdentifierName(method)) plus the arguments. The routing switches (GeneratePowerValue, GenerateModuloValue, GenerateFloorDivideValue, GenerateTrueDivideValue) call it directly. GenerateStringRepeat(first, second) survives and passes operands in the order given. Keep the rationale comments at the routing arms.
- **Sites:** RoslynEmitter.Operators.cs:1058-1067 (FloorMod); RoslynEmitter.Operators.cs:1126-1135 (DecimalMod); RoslynEmitter.Operators.cs:1224-1233 (Math.Pow); RoslynEmitter.Operators.cs:1242-1251 (FloatPow); RoslynEmitter.Operators.cs:1253-1266 (CheckedIntPow); RoslynEmitter.Operators.cs:1303-1312 (TrueDiv); RoslynEmitter.Operators.cs:1372-1381 (DecimalFloorDiv); RoslynEmitter.Operators.cs:1412-1421 (FloorDiv); RoslynEmitter.Expressions.Operators.cs:590-615 (GenerateStringRepeat and GenerateCountFirstStringRepeat); RoslynEmitter.Statements.Assignments.cs:900-903 (string repeat callers); outside group, same shape: RoslynEmitter.Statements.cs:578-587,651-657; RoslynEmitter.Expressions.Access.cs:289-293,1618-1623,1807-1812; RoslynEmitter.TypeDeclarations.cs:1455-1463; RoslynEmitter.ClassMembers.Dataclass.cs:554-557; RoslynEmitter.Statements.ControlFlow.cs:1025-1041
- **Copies differ:** Only names, plus CheckedIntPow's per-operand cast with forced parentheses. The outside sites include one-argument calls and WithArgumentList instead of AddArgumentListArguments, which print the same after NormalizeWhitespace. BuiltinConversionCall (Expressions.Literals.cs:525) builds the callee as a QualifiedName instead of a member access: the text matches but the tree differs, and StaticValues.cs:751/972-974 distinguishes the two node types, so leave it alone.
- **Trap:** none for the narrow form; normalizing the reversed operand order at Assignments.cs:901/903 would change Repeat's arguments
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/EmitterBannedTokenScanTests.cs:232-239 (roots GeneratePowerValue, GenerateFloorDivideValue, GenerateModuloValue in Operators.cs and GenerateBinaryOp, GenerateComparisonChain, GenerateUnaryOp in Expressions.Operators.cs). GlobalQualifiedNameConformanceTests bans only raw spellings. Crefs at Expressions.Access.Calls.cs:1139 and in Operators.cs; a broken cref is an error only if XML docs are validated, not checked.
- **Probe:** % // / ** over int, long, float, float32 and decimal, in binary and augmented form; s*n, n*s, s*=n and the augmented right-string form.
- **After:** none; touches the operator arms also touched by OPS-14

### OPS-6 — One initialised-local-declaration builder, plus a loop helper for re-hoisting

`keep` · worth medium · reuse · about −95 lines

- **Form:** private static LocalDeclarationStatementSyntax DeclareLocal(TypeSyntax type, string name, ExpressionSyntax? initializer = null) and DeclareVar(string name, ExpressionSyntax initializer) replacing DeclareComprehensionVar; private void HoistEvaluations(IEnumerable<StatementSyntax> stmts).
- **Sites:** survivor to generalise: RoslynEmitter.Expressions.Comprehensions.cs:832-840 (DeclareComprehensionVar); RoslynEmitter.Expressions.Operators.cs:512-516,1079-1083,1222-1226,1320-1324,1357-1360,1433-1437,1495-1498; RoslynEmitter.Patterns.cs:171-182,1157-1180; RoslynEmitter.cs:346-350; RoslynEmitter.Expressions.cs:1100-1105; RoslynEmitter.Expressions.Access.Calls.cs:1148-1152,1203-1207,1525-1529; RoslynEmitter.Expressions.Comprehensions.cs:371-377,577-583; RoslynEmitter.Expressions.Literals.cs:186-190,818-824,835-839,896-902; RoslynEmitter.Statements.Assignments.cs:798-802,1166-1171; RoslynEmitter.Statements.ControlFlow.cs:552-557,590-595,658-662,732-736,1201-1206,1411-1415,1433-1437,1443-1447,1534-1538,1684-1688,1959-1963,2014-2018,2064-2068; RoslynEmitter.StaticValues.cs:816-818; re-hoist loops: RoslynEmitter.Expressions.Operators.cs:434-435,444-445,540-541,1066-1067,1087-1088,1117-1118,1180-1181; RoslynEmitter.cs:340-341; RoslynEmitter.Expressions.Comprehensions.cs:463-464 and near 730, 736
- **Copies differ:** Some sites use Identifier(name), others EscapedIdentifier(name). They give the same token unless the name starts with '@' (RoslynEmitter.cs:872-875); the plain-Identifier sites here pass generated '__' names. Two declarations have no initializer (coalesce and conditional temps). The conditional temp goes to HoistDeclaration, not HoistEvaluation, so the helper must return the statement and not hoist it. A site that calls GenerateExpression inside the initializer (Literals.cs:839) still evaluates it after the name was allocated, as today.
- **Trap:** none if excluded sites stay out: Statements.Assignments.cs 164 and 1174 pass a pre-built declaration (1174 adds modifiers). EscapedIdentifier equals Identifier for generated names, but a user name starting with '@' is where they could differ.
- **Pins:** none found by name. SinkPushingTotalityTests does not match declarations.
- **Probe:** Spread, chained comparison, and/or, conditional and coalesce with hoisting right operands, both match chains, a keyword-named local; plus module-level and class-level initializers.
- **After:** none; land before OPS-7 and OPS-8

### OPS-7 — One 'hoists, then assign temp' block for the manufactured sinks

`narrow` · worth medium · duplication · about −30 lines

- **Form (narrowed):** Add only AssignTemp(string name, ExpressionSyntax value). Leave body construction inline as Block(evals.Append(AssignTemp(..))), always a Block even with one statement.
- **Why narrowed:** The assignment-statement builder pays for itself. The proposed sink-body helper saves about two lines per site and hides which statements come from the sink.
- **As proposed:** private static ExpressionStatementSyntax AssignTemp(string name, ExpressionSyntax value) and private static List<StatementSyntax> SinkBody(IEnumerable<StatementSyntax> evals, StatementSyntax last), used by the six bodies.
- **Sites:** RoslynEmitter.Expressions.Operators.cs:1212-1219 (chain tail); RoslynEmitter.Expressions.Operators.cs:1362-1372 (coalesce, both branches); RoslynEmitter.Expressions.Operators.cs:1440-1453 (and/or); RoslynEmitter.Expressions.Operators.cs:1500-1512 (conditional, both branches); RoslynEmitter.Patterns.cs:186-189,1199-1201,1208-1210
- **Copies differ:** The chain tail may append a nested if after the assignment, so it adds to the returned list. The coalesce present-branch has no hoists. Conditions stay at the call sites because they print differently: 'or' uses !(tmp) with explicit parentheses, the match chain uses !taken without. GuardedCoalesceAssignBody (Statements.Assignments.cs:1030) looks alike but returns a bare statement when nothing hoisted, so keep it separate.
- **Trap:** none for the narrow form; an unbraced single statement would change the text
- **Pins:** SinkPushingTotalityTests rows are keyed by method and construct; the IfStatement calls stay in place, so no row should change.
- **Probe:** The shapes in OPS-6: chain of 3+, and, or, conditional, coalesce for int | None and int?.
- **After:** OPS-6; match sites are absorbed by OPS-8

### OPS-8 — One is-chain arm builder for match statements and match expressions

`keep` · worth medium · duplication · about −45 lines

- **Form:** private static List<StatementSyntax> BuildIsChainArms(string subjectName, string takenName, IReadOnlyList<GeneratedMatchArm> arms, bool throwIfNotTaken). The expression form first appends its store or throw to each arm's Body, then hoists each returned statement; the statement form adds them to its block.
- **Sites:** RoslynEmitter.Patterns.cs:163-226 (GenerateMatchAsIsChain); RoslynEmitter.Patterns.cs:1141-1228 (GenerateMatchExpressionAsIsChain)
- **Copies differ:** Temp allocation order is subject, taken for the statement and subject, value, taken for the expression: allocation stays in the callers. The expression form declares the value temp with '= default!' between the two others. The trailing throw is unconditional for expressions and conditional for statements. A raising arm uses a throw statement in the expression form. The mark-taken node is shared in one copy and rebuilt per arm in the other, which prints the same.
- **Trap:** none if temp allocation, outer block and final throw stay in the callers
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/SinkPushingTotalityTests.cs lines 96-99: four rows {IfStatement, LogicalAnd} for the two methods must move to the helper's name (both a stale and an unrostered row fail).
- **Probe:** Statement and expression match with a hoisting guard, a hoisting arm body, a binding arm with guard, and a wildcard arm, both present and absent.
- **After:** OPS-6, OPS-7

### OPS-9 — Share the match scrutinee and arm pattern/guard generation

`narrow` · worth low · duplication · about −18 lines

- **Form (narrowed):** Only GenerateMatchScrutinee(Expression) returning the parenthesized scrutinee syntax. Reconsider an arm-head helper after OPS-10/11 have lowered the SemanticType count.
- **Why narrowed:** The full arm-head helper takes SemanticType?, which adds an occurrence to an exactly counted allowlist row, whose purpose is to stop new type inspection in the emitter. The gain is a few lines.
- **As proposed:** ExpressionSyntax GenerateMatchScrutinee(Expression scrutinee) and (PatternSyntax Pattern, ExpressionSyntax? Guard, List<StatementSyntax> GuardEvaluations) GenerateArmHead(Pattern pattern, Expression? guard, SemanticType? scrutineeType).
- **Sites:** RoslynEmitter.Patterns.cs:32-42,51-61 (GenerateMatch); RoslynEmitter.Patterns.cs:1037-1047,1065-1075 (GenerateMatchExpression)
- **Copies differ:** None in the shared parts. After them, the statement form generates a suite and the expression form generates a result under a sink; both must still run after the pattern and guard. The expression form skips an OmitUnreachableDiscard arm before any generation, so that test stays ahead of the shared call.
- **Trap:** none found; the risk is the order of pattern guards before the user guard, and matchVarCounter being per arm
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/emitter-inspection-allowlist.txt, Patterns.cs type-name SemanticType 11, enforced by EmitterCarrierOnlyConformanceTests (exact both ways). OperandOrderEntryPointTotalityTests row GenerateMatchExpression: from reading it still calls GenerateExpression(arm.Result), so not stale. EmittedTreePrecedenceSeamTests.MatchExpressionSeam_CompositeScrutinee_IsParenthesized.
- **Probe:** Match statement and expression with a composite scrutinee, a member-value pattern plus a user guard, and tuple patterns.
- **After:** OPS-10, OPS-11 for anything beyond the narrow form

### OPS-10 — One Deconstruct-shape table for synthetic Optional/Result cases

`narrow` · worth medium · duplication · about −65 lines

- **Form (narrowed):** A static lookup (unionCase, scrutineeType) -> shape (tag, arity, payload index, field name) or null. The positional caller generates its payload only when the shape is non-null; element counts other than 1 stay a discard. The property caller keeps generating its field patterns before the shape test, as today.
- **Why narrowed:** The positional and property spellings of Some/Ok/Err do build the same tuple shapes, so one shape table is sound. The callback form does not compile as written, because a lambda cannot capture the ref matchVarCounter parameter. And sub-pattern generation order in the property arm affects emitted names.
- **As proposed:** Give TryBuildSyntheticUnionCaseDeconstruct a Func<string, PatternSyntax> payload callback, invoked only after the case has matched. The positional caller passes a callback that generates Elements[0] when there is exactly one element, else a discard; the property caller keeps its dictionary lookup. Promote the local Positional helper and use it for the None literal and Some type pattern too.
- **Sites:** RoslynEmitter.Patterns.cs:767-840 (TryGenerateOptionalResultPattern); RoslynEmitter.Patterns.cs:950-990 (TryBuildSyntheticUnionCaseDeconstruct); RoslynEmitter.Patterns.cs:342-353 (None literal); RoslynEmitter.Patterns.cs:1235-1248 (Some type pattern)
- **Copies differ:** The positional copy generates its sub-pattern only once the case is known to be synthetic; the callback must stay lazy, since eager generation would add guards and advance matchVarCounter for user unions. The callback has to capture matchVarCounter, a ref parameter, which a C# lambda cannot do: use a local copy written back afterwards, or return a small shape record instead. The positional copy uses the literals "Some"/"Ok"/"Err", equal to WellKnownCaseNames. Element counts other than one give a discard. Both discards are VarPattern(DiscardDesignation()).
- **Trap:** case Shape.Circle(radius=Color.RED | _, z=q): today emits 'Radius: var __spy_pm_1'; testing the shape before generating fields would emit __spy_pm_0. The narrow form keeps it.
- **Pins:** emitter-inspection-allowlist.txt Patterns.cs rows: union-case-compare 8, OptionalType 4, ResultType 4, SemanticType 11, TypeSymbol 6; all exact, so lower them to the new counts. NameResolutionDifferentialTests.N6LookupCensus.cs:274-278 (GenerateMatchPattern) unaffected from reading.
- **Probe:** Some/Ok/Err positional, zero-argument and property spellings with binding, literal, enum member and or sub-patterns; a user union with cases named Ok and Err; the prop.spy shape.
- **After:** none; shares lines with OPS-11

### OPS-11 — Shared builders for positional and property recursive patterns, union-case types and or-folding

`narrow` · worth medium · duplication · about −50 lines

- **Form (narrowed):** Add the two pure builders, with sub-patterns generated at call sites before the call. Let BuildUnionCaseTypeSyntax take (unionCase, pattern) and read the arguments itself. Drop the unused scrutineeType parameter of GenerateUnionCasePositionalPattern. Fold or-alternatives with one loop inside the OrPattern case, resolving the 'as' name first. Keep the fallback warning and type syntax before sub-pattern generation.
- **Why narrowed:** PositionalOf/PropertiesOf builders and reading the type arguments inside BuildUnionCaseTypeSyntax are sound. The or-pattern helper with four parameters is not simpler than one loop in place, and it adds a counted SemanticType mention.
- **As proposed:** static RecursivePatternSyntax PositionalOf(TypeSyntax? type, IEnumerable<PatternSyntax> subs); static RecursivePatternSyntax PropertiesOf(TypeSyntax? type, IEnumerable<(string Field, PatternSyntax Sub)> subs); BuildUnionCaseTypeSyntax(TypeSymbol unionCase, Pattern pattern) reading GetPatternUnionCaseTypeArguments itself; one or-fold over the alternatives (or their Inner patterns).
- **Sites:** RoslynEmitter.Patterns.cs:374-389 (tuple); RoslynEmitter.Patterns.cs:615-628 (property pattern); RoslynEmitter.Patterns.cs:690-707 (positional as property); RoslynEmitter.Patterns.cs:718-729 (positional fallback); RoslynEmitter.Patterns.cs:858-869 (union case positional); RoslynEmitter.Patterns.cs:507-515,522-529 (or-pattern folds); RoslynEmitter.Patterns.cs:328-330,568-570,609-611,854-856,1259-1261 (BuildUnionCaseTypeSyntax callers)
- **Copies differ:** The tuple arm passes each element's scrutinee type, the others pass none: sub-patterns stay generated at the call sites. The union-case tail always has a type, the others may not. Property names come from field.Name in one copy and typeSymbol.Fields[i].Name in the other, both through NameMangler Field and EscapedIdentifierName. The 'as' or-fold allocates its variable name before generating any alternative and wraps the result in parentheses with 'and var'. The fallback arm's SPY05xx warning is raised before its sub-patterns are generated and must stay there.
- **Trap:** none for the narrow form; moving sub-pattern generation ahead of the fallback warning could reorder diagnostics
- **Pins:** emitter-inspection-allowlist.txt Patterns.cs: GetPatternUnionCaseTypeArguments 5 -> 1 and SemanticType drops; lower the rows. EmitterTypeAnnotationConsumptionTests scans Patterns.cs. DispatchSiteInventoryTests.cs:279 and ModuleCalleeQualificationMatrixTests.cs:495 name GenerateMatchPattern (kept).
- **Probe:** Generic and nested union cases, class patterns positional and keyword, tuples, or-patterns with and without 'as' and with member values, and a pattern that triggers the fallback warning.
- **After:** same lines as OPS-10; land together or right after

### OPS-12 — Replace the fourteen Check* walkers in EmittedTreePrecedence with one switch

`keep` · worth medium · duplication · about −100 lines

- **Form:** In Violations, one 'switch (node)' with a case per node type calling CheckChild, followed by 'if (node.Parent is InterpolationSyntax) CheckChild(node, InterpolatedStringExpression, InterpolationHole, violations)'. IsRightAssociative(kind) becomes PrecedenceOfKind(kind) <= 3 excluding the two lambda kinds and ThrowExpression.
- **Sites:** EmittedTreePrecedence.cs:325-485 (Violations and Check* methods); EmittedTreePrecedence.cs:176-191 (IsRightAssociative); EmittedTreePrecedence.cs:201-219 (level 1 of the precedence table)
- **Copies differ:** The node types are mutually exclusive, so at most one case applies, and the interpolation check stays last, preserving violation order. CheckChild and the interpolation check both skip a parenthesized node and build the same Violation. Keep two guards: member access only for SimpleMemberAccessExpression, and invocation skipped when its callee is a member access. The lambda/throw exclusion keeps NeedsParentheses identical for odd public inputs.
- **Trap:** none found; the order of the Violations list is observable in messages and must be kept
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/EmittedTreePrecedenceTests.cs (PrecedenceOf, NeedsParentheses, Violations), PrecedenceCrossCheck.cs:92, EmitterTestPipeline.cs:144, EmittedTreePrecedenceSeamTests.cs; src/Sharpy.Compiler/Services/CompilerInvariants.cs:444. No test names a private Check method. DispatchSiteScan's roots are Sharpy AST and IR types, so a Roslyn-type switch should not register; I read only its self-tests, not the scan itself.
- **Probe:** Run old and new Violations over the same synthetic trees: every parent/child kind pair, plus the emitted fixture corpus. Emitted text alone will not show a weakened check.
- **After:** none

### OPS-13 — Null-pattern and None-check emission through one helper

`narrow` · worth low · duplication · about −18 lines

- **Form (narrowed):** Lift the local function NullPattern in GenerateNoneTest to a private static NullPattern(bool negated = false). In the NoneCheck arm return IsPattern(operand, NullPattern(kind == NotEquals)).
- **Why narrowed:** Reusing one null-pattern builder is safe. Passing a made-up ReferenceNoneTest kind from the NoneCheck arm is not clearer than a direct is-pattern.
- **As proposed:** Lift the local function to private static PatternSyntax NullPattern(bool negated = false). The NoneCheck arm becomes GenerateNoneTest(OperatorLoweringKind.ReferenceNoneTest, NoneTestSubject(leftAst, rightAst, left, right)!, negated: kind == NotEqualsExpression).
- **Sites:** RoslynEmitter.Expressions.Operators.cs:58-62 (local NullPattern); RoslynEmitter.Expressions.Operators.cs:869-878 (NoneCheck arm); RoslynEmitter.Expressions.Operators.cs:1349-1350; RoslynEmitter.Operators.cs:560-562,586-588,609-611; RoslynEmitter.Patterns.cs:367; outside group: RoslynEmitter.Statements.Assignments.cs:1013; RoslynEmitter.ClassMembers.Constructors.cs:310; RoslynEmitter.ClassMembers.Methods.cs:304; RoslynEmitter.Expressions.cs:1289
- **Copies differ:** Subjects are wrapped differently: some sites use the parenthesising IsPattern, others raw IsPatternExpression on an identifier. Only the pattern is shared, so each site keeps its wrapper. In the NoneCheck arm exactly one operand is a None literal (guarded by the != test), so NoneTestSubject returns the same operand as today.
- **Trap:** none found
- **Pins:** none by name. EmitterBannedTokenScanTests roots reach the helper; it has no type dispatch. Name clash: the existing local function NullPattern must be removed.
- **Probe:** x is None and x is not None over reference, nullable value and Optional operands; a None match pattern; a class __eq__ null guard.
- **After:** OPS-3 touches Operators.cs 562-611

### OPS-14 — Reuse MakeGlobalQualifiedName instead of hand-built global:: names

`keep` · worth low · reuse · about −28 lines

- **Form:** Use MakeGlobalQualifiedName("Sharpy", "Template") and so on for plain names, and QualifiedName(MakeGlobalQualifiedName("Sharpy"), genericName) where the last segment is generic.
- **Sites:** RoslynEmitter.Operators.cs:968-969,1036-1040; RoslynEmitter.Expressions.Literals.cs:658-663,685-690,699-704; RoslynEmitter.Expressions.Access.cs:1644-1646; RoslynEmitter.Statements.ControlFlow.cs:1502-1505,1556-1559,1625-1626; RoslynEmitter.TestFixtures.cs:460-461
- **Copies differ:** All but one give the identical tree, since EscapedIdentifierName equals IdentifierName for these names. GenerateMaybeExpression (Operators.cs:1036-1040) builds global::Sharpy.Optional as a member access, not a QualifiedName: to keep the tree, use MakeGlobalQualifiedName("Sharpy") as the receiver there. Sites whose segment is computed (Access.cs:1922,2063,2755; Calls.cs:1380; TypeSyntaxMapper.cs:1107,1113) are left out.
- **Trap:** none found; a QualifiedName in place of a MemberAccess prints the same, but ReparseEquivalence compares trees
- **Pins:** src/Sharpy.Compiler.Tests/CodeGen/GlobalQualifiedNameConformanceTests.cs bans only raw ParseName/ParseTypeName/IdentifierName("global::") spellings. src/Sharpy.Compiler.Tests/CodeGen/ReparseEquivalenceConformanceTests.cs:433 uses the method and is sensitive to node kind.
- **Probe:** try, try[E], try[E1 | E2], maybe, as? numeric; compare trees as well as text.
- **After:** none; overlaps OPS-5 and OPS-15 lines

### OPS-15 — Share Optional<T>.Some construction and the try-expression result types

`narrow` · worth low · duplication · about −28 lines

- **Form (narrowed):** In GenerateTryExpression generate the operand once before branching, map ok and error types through one local function used only by the typed and multi forms, and pass the two syntaxes to GenerateMultiExceptionTryExpression, dropping its ResultType parameter. Add OptionalOf(TypeSyntax) and OptionalSome for Expressions.Access.Calls.cs 337, 354, Expressions.Operators.cs 1583, 1610 and Expressions.cs 1152.
- **Why narrowed:** TryResultTypes(ResultType?) adds a ResultType mention to Operators.cs, which an exact allowlist row rejects. The Optional builders are fine.
- **As proposed:** static GenericNameSyntax OptionalOf(TypeSyntax payload); static ExpressionSyntax OptionalSome(TypeSyntax payload, ExpressionSyntax value), with WrapInOptionalSome calling it; (TypeSyntax Ok, TypeSyntax Err) TryResultTypes(ResultType? resultType) for both try forms.
- **Sites:** RoslynEmitter.Expressions.Operators.cs:1583-1602,1610-1617 (GenerateTypeCoercion); RoslynEmitter.Expressions.Access.Calls.cs:330-364 (GenerateOptionalNone, WrapInOptionalSome); RoslynEmitter.Expressions.cs:1152-1160; RoslynEmitter.Operators.cs:920-925,960-965 (ok/err type syntax)
- **Copies differ:** GenerateTypeCoercion already has the payload syntax, the others map a semantic type first. ControlFlow.cs:1625 prints global::Sharpy.Optional<T> and must not use the bare form. The coercion name '__coerce_temp_N' is drawn after the value is generated and must stay in that position. Both try forms generate the operand before mapping types.
- **Trap:** none for the narrow form. Statements.ControlFlow.cs 1627 prints a global-qualified Optional; folding it in would change the text. Drawing __coerce_temp_N before the value would renumber temps.
- **Pins:** emitter-inspection-allowlist.txt Operators.cs type-name ResultType 2 (becomes 1; lower the row). SinkPushingTotalityTests rows GenerateMultiExceptionTryExpression/{CatchClause, ParenthesizedLambda}, GenerateTryExpression/ParenthesizedLambda, GenerateTypeCoercion/ConditionalExpression must stay valid. EmittedOptionalConstructionConformanceTests.cs exists; I did not read it, so check it before adding OptionalSome.
- **Probe:** The three try forms with an operand that hoists a spread, inside an async function and with a lambda operand; as? on reference, numeric and same-type operands.
- **After:** OPS-14 shares lines

### OPS-16 — Name the 'first parameter that is not self' rule once

`narrow` · worth low · duplication · about −12 lines

- **Form (narrowed):** OperandParameter(parameters) for the exact 'not self, OrdinalIgnoreCase' predicate in Operators.cs, ClassMembers.Methods.cs near 296, Events.cs 114 and 252, and Properties.cs 965. DunderInfo(name) for the three Operators.cs sites (160, 471, 822) first; other sites (Methods 240, 292, 382, 483; Properties 130; TypeDeclarations 642) only after checking each chain.
- **Why narrowed:** Two small lookups repeat: the first non-self parameter, and the CodeGenInfo of the current type's method by name. Helpers are safe only for lookups with exactly the same predicate and first-match behaviour.
- **As proposed:** static Parameter? OperandParameter(FunctionDef func) and CodeGenInfo? DunderInfo(FunctionDef func).
- **Sites:** RoslynEmitter.Operators.cs:205-206,273-274,386-388,441-443,769-770,808-809,864-865; RoslynEmitter.ClassMembers.cs:651-652 (IsEqualsObjectOverload); RoslynEmitter.ClassMembers.Methods.cs:296; RoslynEmitter.ClassMembers.Events.cs:115,253; RoslynEmitter.Operators.cs:160-161,471-472,822-823 (dunder symbol fact lookup, same three-line form)
- **Copies differ:** Where(...).FirstOrDefault() and FirstOrDefault(...) are equivalent. All listed sites compare with OrdinalIgnoreCase. Do not fold in the sites that also exclude cls (ClassMembers.cs:437, Properties.cs:143,162,979) or that compare case-sensitively (Methods.cs:605, TypeDeclarations.cs:881, Access.Calls.cs:662,701,890,1181).
- **Trap:** none for the narrow form; a lookup returning the declared method instead of the first by name would change the null guard for overloaded __eq__
- **Pins:** emitter-inspection-allowlist.txt Operators.cs name-lookup predicate 3 -> 1, and the predicate rows of any other file touched. SymbolFactMirrorConformanceTests.cs:1037 and 1042 say these facts are read in Operators.cs; keep the reads there.
- **Probe:** A class with two __eq__ overloads (value and reference parameter) in both declaration orders; function-style events; property setters.
- **After:** OPS-1, OPS-2, OPS-4

## STMT — Statements: assignments, control flow, local declarations, unpacking

### STMT-1 — One factory for `T name = init;` local declarations

`narrow` · worth high · duplication · about −170 lines

- **Form (narrowed):** Add DeclareLocal(TypeSyntax type, string name, ExpressionSyntax init) plus DeclareVar(name, init), both building the token with plain Identifier(name), and fold DeclareComprehensionVar into them. Convert only LocalDeclarationStatement sites that have an initializer. Leave alone: the three sites with no initializer (Operators.cs 1357 and 1495, Calls.cs 1290), GenerateVariableDeclaration, and the using-statement declarations (they need a VariableDeclarationSyntax, not a statement). If TestFixtures.cs:321 is converted, it must keep Identifier(ParameterCSharpName(..)) semantics; do not switch the helper to EscapedIdentifier.
- **Why narrowed:** The shape is repeated about 57 times and the resulting tree is the same at every site I read. The one trap is the token constructor: at TestFixtures.cs:321 the name is a user name that can be @-escaped. EscapedIdentifier prints the same text but changes ValueText, and the tree is handed directly to the C# compilation.
- **As proposed:** Generalise DeclareComprehensionVar into `private static LocalDeclarationStatementSyntax DeclareLocal(TypeSyntax type, string name, ExpressionSyntax init)` plus a `var` overload `DeclareVar(string name, ExpressionSyntax init)`. Each site becomes one line. Put it in Statements.LocalDeclarations.cs. Three declarations without an initializer (Operators.cs:1357, 1495; Calls.cs:1290) stay as they are.
- **Sites:** RoslynEmitter.Statements.Assignments.cs:159-164,407-411,508-512,531-535,569-573,590-594,798-802,1166-1171,1428-1432,1480-1484; RoslynEmitter.Statements.ControlFlow.cs:552-557,590-595,658-662,732-736,1186-1193,1201-1206,1411-1415,1433-1437,1443-1447,1506-1510,1534-1538,1684-1688,1926-1932,1959-1963,2014-2018,2064-2068 (and the two bare VariableDeclarations of using statements at 1336-1339,1350-1353); RoslynEmitter.Statements.Unpacking.cs:113-117; RoslynEmitter.Expressions.Comprehensions.cs:371-377,558-562,577-583,833-840 (DeclareComprehensionVar); RoslynEmitter.Expressions.Literals.cs:186-190,784-791,818-824,835-839,896-902; RoslynEmitter.Expressions.Operators.cs:512-516,1079-1083,1222-1226,1320-1324,1433-1437; RoslynEmitter.Expressions.Access.Calls.cs:1148-1152,1203-1207,1525-1529; RoslynEmitter.Patterns.cs:171-182,1157-1180; RoslynEmitter.cs:346-350; RoslynEmitter.Expressions.cs:1101-1105; RoslynEmitter.StaticValues.cs:816-818; RoslynEmitter.TestFixtures.cs:318-326; RoslynEmitter.TypeDeclarations.cs:267-275; RoslynEmitter.ClassMembers.Dataclass.cs:406-412; RoslynEmitter.ClassMembers.Properties.cs:906-910
- **Copies differ:** (1) Declared type: `var`, `bool`, or a mapped type; it is a parameter. (2) Name token: most sites use EscapedIdentifier(name); some use Identifier(name) (Assignments 1169, ControlFlow 1204/1352/1446, Operators 515/1082, Calls 1151/1206/1528, RoslynEmitter.cs 349, Expressions 1104, StaticValues 817, TestFixtures 321). EscapedIdentifier returns Identifier(name) unless the name starts with '@' (RoslynEmitter.cs:872-875). All of those names are generated `__x_N` temps or `__N_assigned` except the TestFixtures localName, which should be checked; even then the printed Text is the same and only ValueText differs. Dataclass uses the string VariableDeclarator("hc") overload, which is the same token. (3) TypeDeclarations 267 uses the two-argument VariableDeclaration overload, same tree. (4) GenerateVariableDeclaration (Assignments 1131-1175) has optional init and modifiers and should not be folded. (5) Order of evaluation: sites whose init expression is generated inline (Literals 839) must still run GenerateExpression after the temp name is allocated; argument evaluation order keeps that if the name is allocated first as today.
- **Trap:** none found for the text, provided the helper uses plain Identifier and the temp name is allocated before an inline initializer is generated (Literals.cs 839, spread). Calling DeclareVar(GenerateTempVarName(..), Generate(..)) keeps that order because C# evaluates arguments left to right.
- **Pins:** No test names these sites or DeclareComprehensionVar. src/Sharpy.Compiler.Tests/CodeGen/emitter-inspection-allowlist.txt counts are unaffected if the semantic reads stay in their files.
- **Probe:** Tuple spread in a list literal, walrus, coalesce/and/or/conditional with hoisted operands, match is-chain, functools partial arguments, `?` propagation, late-bound default, dataclass with 9 or more fields, property observers, and a test-host fixture whose name is a C# keyword.
- **After:** none; land first, since STMT-2, 3, 11, 12 and 13 touch the same declarations

### STMT-2 — Starred-target branches duplicate the general unpacking branch (assignment and for)

`keep` · worth high · duplication · about −50 lines

- **Form:** Delete both star arms: CanDeconstructInPlace returns false for any target containing a StarExpression (it requires every element to be an Identifier), so those targets fall through to the general arm. Then share `StatementSyntax UnpackThroughTemp(TupleLiteral target, ExpressionSyntax value, SemanticType? sourceType)` between GenerateAssignment's last arm and GenerateStore's TupleLiteral arm.
- **Sites:** RoslynEmitter.Statements.Assignments.cs:401-418; RoslynEmitter.Statements.Assignments.cs:585-600; RoslynEmitter.Statements.Assignments.cs:1475-1491; RoslynEmitter.Statements.ControlFlow.cs:753-774; RoslynEmitter.Statements.ControlFlow.cs:818-840
- **Copies differ:** Assignment star vs complex: only local variable names. For star vs complex: the star arm stores GetExpressionSemanticType(target) in a variable first; order of temp name, unpack, body, combine, ForEachStatement, await is identical. GenerateStore's arm passes the type of the TARGET where GenerateAssignment passes the type of the VALUE; this must stay a parameter, because tuple vs list source selects .ItemN or [i].
- **Trap:** none found. The source type must remain a parameter and may be null: a parenthesised RHS `(a, b), c = (((1, 2), 3))` has no recorded type, emits `var __t0` with [0] indexing, and fails with SPY0908 today. That output must be preserved, not fixed here.
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/InitializerDependencyDifferentialTests.Locations.cs: a new helper that calls GenerateUnpackingStores must be added to StoreSeam, or the test goes red. src/Sharpy.Compiler.Tests/CodeGen/emitter-inspection-allowlist.txt: exact counts for GetExpressionSemanticType (Assignments 12, ControlFlow 3) fail in both directions, so they must be updated. The reviewer did not list the allowlist.
- **Probe:** `a, *r = tuple` and `= list`, `(a, b), *c`, `(*a,) = xs`, nested group with inner star, for with star and with nested tuple, with-as tuple, targets that are index or member expressions, a parenthesised RHS with no recorded type, a narrowed optional source.
- **After:** STMT-1 (same declaration lines)

### STMT-3 — Mixed new/existing tuple assignment: the two RHS arms share one per-element store

`keep` · worth medium · duplication · about −25 lines

- **Form:** Each arm emits its own prologue and fills `ExpressionSyntax[] reads`; one loop follows with the existing/new test. Finish with the shared hoist-all-but-last helper (STMT-8).
- **Sites:** RoslynEmitter.Statements.Assignments.cs:504-576
- **Copies differ:** Prologue: `T __tN = value;` vs `var (__dA, __dB) = value;`, which stay separate, as do their counter uses (one __t vs one __d per element, allocated before the loop in both). Per-element read: member access vs identifier. Everything inside the loop is textually the same. The loop must NOT be replaced by GenerateStore: GenerateStore also wraps the value in Builtins.Assigned for runtime-checked locals, and this path does not (see noticed).
- **Trap:** none found, as long as the shared body is not routed through GenerateStore, which handles module and guarded names differently (from reading).
- **Pins:** Locations.cs StoreSites names GenerateAssignment; a helper that calls into the store seam needs a StoreSeam row. emitter-inspection-allowlist.txt Assignments.cs rows if a read is removed.
- **Probe:** Mixed new and existing names with a tuple literal RHS and with a non-literal RHS, a module-level guarded value in the group, an element whose declared slot is a union or optional.
- **After:** STMT-2 (adjacent lines)

### STMT-4 — One builder for `Xunit.Assert.M(args)` and the repeated assert arms

`narrow` · worth high · duplication · about −110 lines

- **Form (narrowed):** (a) Add an XunitAssert(method, args, message?) builder that omits a null message. (b) Fold the four binary arms (==, !=, is, is not) into ONE arm that stays inside GenerateTestAssert, placed after the `is None` arms, selecting Equal/NotEqual/Same/NotSame by operator and swapping operands. Do not move that arm to a separate method. Keep the comparison arm and the wrapping fallback separate, and keep exactly which arms drop the user message.
- **Why narrowed:** The builder is sound and pays across roughly a dozen calls. A separate method for the binary arms would remove the GenerateExpressionsInOrder call from GenerateTestAssert's own body, and the per-method operand-order scan would then fail; exempting the method would hide its startswith/endswith arm.
- **As proposed:** `private static StatementSyntax XunitAssert(SimpleNameSyntax method, params ExpressionSyntax?[] args)` (plus a string overload) that skips a null trailing message. The four binary arms become one helper `SwappedBinaryAssert(string method, BinaryOp op)`; message sites pass msgExpr as the last argument.
- **Sites:** RoslynEmitter.Statements.cs:589-594,600-608,637-644,684-691,761-766,783-788,802-807; RoslynEmitter.Statements.ControlFlow.cs:196-201,222-224,236-243,250-258,261-269,289-296,301-303,313-322,325-334,356-360,371-373,390-394,402-409,420-427,432-439
- **Copies differ:** Method name; IsAssignableFrom takes a GenericName, hence the SimpleNameSyntax overload. Which arms take the message: only the operator-None, OptionalNoneTest, `not`, comparison and fallback arms do; the others drop it today and must keep dropping it. The message test is `assert.Message != null`, equivalent to msgExpr != null because GenerateAssert sets msgExpr exactly when Message is non-null. AddArgumentListArguments vs WithArgumentList(ArgumentList(SeparatedList(...))) build the same nodes. ParseQualifiedName is called once and reused in GenerateTestAssert, per call elsewhere. The arms' guards and ORDER must be kept (None tests before generic ==; Is/IsNot exclude enum identity lowerings). The comparison arm (413-428) calls GenerateExpression without WrapTruthinessIfNeeded while the fallback wraps: do not merge it into the fallback unless it is proven that no truthiness lowering is ever recorded for a comparison.
- **Trap:** none found for the narrowed form. A builder that always passed the message, or one uniform arm for all operators, would change text, since Equal, Same, IsAssignableFrom, StartsWith and EndsWith drop it today.
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/OperandOrderEntryPointTotalityTests.cs (scan per method body; KnownRedRoster must stay empty). src/Sharpy.Compiler.Tests/Infrastructure/DispatchSiteInventoryTests.cs names GenerateTestAssert. src/Sharpy.Compiler.Tests/CodeGen/TestHostGatingCodeGenTests.cs. 20 .expected.cs snapshots contain Xunit.Assert. src/Sharpy.Stdlib.Tests/Spy/compiler/operand_order_tests.spy names the method in comments.
- **Probe:** A TestHost=true project emitted with `project --emit-cs-to`: every arm with and without a message, and each binary operator with a hoisting operand on each side. src/Sharpy.Stdlib.Tests/Spy is a ready corpus.
- **After:** none; coordinate with STMT-5 (same builder)

### STMT-5 — Unittest-helper recognition: one callee-name function and one switch

`keep` · worth medium · duplication · about −65 lines

- **Form:** `private static string? UnittestCalleeName(FunctionCall call)` returns the Identifier name or MemberAccess member. TryGenerateUnittestAssertion gains arms for assert_almost_equal, assert_count_equal and assert_regex, and its default stays null. GenerateExpressionStatement keeps one `_isInTestFunction && expr is FunctionCall` block. Delete the three Is*Call predicates, TryGetUnittestAssertionName, IsUnittestAssertionName and IsAssertRaisesCall.
- **Sites:** RoslynEmitter.Statements.cs:423-459,528-539,611-622,659-670,694-753; RoslynEmitter.Statements.ControlFlow.cs:941-949,1052-1053
- **Copies differ:** assert_count_equal and assert_regex are taken only when Arguments.Length == 2; otherwise control falls through to the ordinary call, so their arms must return null when the count differs. assert_almost_equal is always taken, and with fewer than 2 arguments returns ExpressionStatement(GenerateExpression(call)) directly, bypassing StatementLowering and the _statementCall / void-commit handling: keep that inside its arm. The remaining eight already return null on too few arguments. Names are disjoint, so order does not matter. None of the predicates unwraps a parenthesised callee; keep that.
- **Trap:** A concrete trap: if the shared name lookup unwrapped parentheses, as AssertRaisesForm.IsCall does, `(assert_true)(x)` would change from Sharpy.Unittest.AssertTrue to Xunit.Assert.True. None found if the lookup does not unwrap and assert_raises stays separate.
- **Pins:** src/Sharpy.Compiler.Tests/Infrastructure/DispatchSiteInventoryTests.cs 302-305 names TryGetUnittestAssertionName, IsAssertAlmostEqualCall, IsAssertCountEqualCall and IsAssertRegexCall: rows must be replaced. src/Sharpy.Compiler.Tests/CodeGen/EmitterBannedTokenScanTests.cs root GenerateExpressionStatement walks into these helpers, so no type-dispatch token may enter them.
- **Probe:** Every helper bare and module-qualified, with keyword arguments, with a parenthesised callee, with a parenthesised call, and outside @test; assert_almost_equal with default, places and delta.
- **After:** STMT-4 if the XunitAssert builder is shared

### STMT-6 — Loop-else flag pattern written three times

`keep` · worth medium · duplication · about −60 lines

- **Form:** `private StatementSyntax WithLoopElse(Node loop, ImmutableArray<Statement> elseBody, Func<StatementSyntax> buildLoop)`: returns buildLoop() when elseBody is empty, otherwise does the flag dance. GenerateWhile passes one lambda that builds `while (cond) body` or `while (true) { evals; if (!cond) break; body }`; GenerateFor passes GenerateForEachCoreInner. GenerateWhileWithElse is deleted.
- **Sites:** RoslynEmitter.Statements.ControlFlow.cs:537-582; RoslynEmitter.Statements.ControlFlow.cs:585-615; RoslynEmitter.Statements.ControlFlow.cs:653-682
- **Copies differ:** Loop node built (three forms), supplied by the lambda. In all three the flag name is allocated before the body is generated and after the test/iterator, then body, then else body: the helper must keep that order. The hoisting while copies the body's statements after evals into one block; the plain while uses the body block directly. try/finally around registration is identical.
- **Trap:** none found if the helper receives an already generated test or iterator and allocates the flag itself. Allocating the flag before the test would renumber the hoisting form (19 would become 16).
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/SinkPushingTotalityTests.cs ExemptSites: GenerateWhileWithElse/WhileStatement, GenerateWhileWithElse/IfStatement and GenerateFor/IfStatement become stale and stale rows fail; the new helper needs a row. EmitterBannedTokenScanTests root GenerateFor: keep the helper in ControlFlow.cs, since the walk is per file. The comment at ControlFlow.cs 21-25 names GenerateWhileWithElse.
- **Probe:** for and while with else, plain and hoisting test or iterator, break inside nested if/try/with/match, nested loops that both have else, async for with else.
- **After:** none

### STMT-7 — foreach assembly: pass-through wrapper, unused parameter and four copies of the same loop

`keep` · worth medium · duplication · about −45 lines

- **Form:** Call GenerateForEachCoreInner directly, drop iteratorType, and end each temp-variable arm with `ForEachVar(string temp, ExpressionSyntax iterator, IEnumerable<StatementSyntax> prologue, BlockSyntax body, bool isAsync)`. GenerateYield can use it with an empty prologue.
- **Sites:** RoslynEmitter.Statements.ControlFlow.cs:685-699; RoslynEmitter.Statements.ControlFlow.cs:701-859; RoslynEmitter.Statements.cs:855-872
- **Copies differ:** Order of generation differs and must stay in the arms: the identifier and member/index arms generate the BODY first and the store after; the tuple arm generates the unpacking stores first and the body after. This decides temp numbering. The identifier arm's prologue is PlainStore or a `var` declaration; it uses the TargetBinding directly, not StoreAssignsExistingSlot, and IdentifierName(loopVar) rather than StoreTargetName, so it must not be replaced by GenerateStore. The in-place deconstruction arm uses ForEachVariableStatement and stays separate. GenerateYield's await test is a different condition, passed as isAsync.
- **Trap:** none found. Reordering body generation against store generation would renumber temps for nested targets.
- **Pins:** SinkPushingTotalityTests ExemptSites GenerateForEachCoreInner/ForEachStatement and GenerateYield/ForEachStatement move to the helper. Locations.cs StoreSites names GenerateForEachCoreInner, so keep that name. emitter-inspection-allowlist.txt ControlFlow.cs type-name SemanticType count drops when the unread parameter goes.
- **Probe:** for over a new, existing and guarded identifier, member and index targets, nested and star tuples, enum iteration, yield from in sync and async functions, async for.
- **After:** STMT-2 (same arms)

### STMT-8 — Hoist all but the last statement, return the last

`keep` · worth low · duplication · about −12 lines

- **Form:** `private StatementSyntax HoistAllButLast(IReadOnlyList<StatementSyntax> statements)`.
- **Sites:** RoslynEmitter.Statements.cs:491-493; RoslynEmitter.Statements.Assignments.cs:415-417,578-581,597-600,1488-1490
- **Copies differ:** None besides variable names and the list type of `placed` returned by PlaceVoidCallCommits.
- **Trap:** none found
- **Pins:** none found that name the sites
- **Probe:** Covered by the STMT-2 and STMT-3 probes, plus a comprehension with a tuple target.
- **After:** STMT-2, STMT-3

### STMT-9 — GenerateAssignment: index and member arms repeat GenerateStore and the mutation call

`narrow` · worth medium · duplication · about −60 lines

- **Form (narrowed):** (a) One in-place mutation lookup and one CollectionMutationStatement builder, with the receiver still built by each arm. (b) Index `=` returns GenerateStore, generating the operands once and through GenerateExpressionsInOrder in GenerateAssignment's own body. (c) An ArrayHelpersCall(method, args) builder. Do not add a StoreElement helper. Build receivers with raw MemberAccessExpression/ElementAccessExpression, not the EmittedTreePrecedence wrappers. Keep the array branch ahead of `??=`.
- **Why narrowed:** The lookup and the call builder are real duplication. A StoreElement abstraction does not fit the augmented path, where the element-access node is shared by the read and the write. The precedence wrappers can add parentheses.
- **As proposed:** (a) Look up IrCollectionMutation once and emit through `CollectionMutationStatement(ExpressionSyntax receiver, string method, Assignment assign, ExpressionSyntax value)`. (b) In the index arm return GenerateStore(assign.Target, value) when Operator is Assign, so the rest is augmented-only, and generate the operands once. (c) `ArrayHelpersCall(string method, params ExpressionSyntax[] args)` and `StoreElement(IndexAccess target, obj, index, value)` shared by the augmented path and GenerateStore.
- **Sites:** RoslynEmitter.Statements.Assignments.cs:174-189,227-326,329-343; RoslynEmitter.Statements.Assignments.cs:1435-1467; RoslynEmitter.Expressions.Access.cs:2373-2377
- **Copies differ:** Mutation receiver: identifier target uses ApplyNarrowedReadLowering(StoreTargetName(...)); index uses the raw element access with NO ArrayHelpers route and NO operand hoisting; member uses GenerateMemberAccess with its default narrowing. Receivers are therefore built by each arm. IrCollectionMutation is never recorded for plain `=` (AugmentedCollectionAssignment.Classify returns null for it, line 62), so testing Operator first is safe. For augmented array targets the array branch comes BEFORE the `??=` branch, so `arr[i] ??= v` goes through GenerateAugmentedValue rather than GenerateNullCoalesceAssignStatement; a behaviour-preserving merge must keep that order (it is a defect, see noticed). The member arm's `=` path adds ApplyOptionalDelegateConversion, which GenerateStore lacks, so it does not route to GenerateStore. The Access.cs read site is one arm of a switch and can use the call helper only.
- **Trap:** Concrete traps for the un-narrowed form: `arr[-1] += [3]` on array[list[int]] emits raw `arr[-1].Extend(..)` today (and throws IndexOutOfRangeException when run); routing it through a shared element reader would emit ArrayHelpers.GetItem. That is a real bug but a separate, output-changing fix. None found for the narrowed form.
- **Pins:** emitter-inspection-allowlist.txt Assignments.cs rows GenericType 4, name-subpattern 2 and GetExpressionSemanticType 12 will drop and must be edited. OperandOrderEntryPointTotalityTests scans GenerateAssignment. Locations.cs StoreSites names GenerateAssignment and pins GenerateStore's switch arms. DispatchSiteInventoryTests names GenerateStore. N6 census: LookupSymbol count 1 in GenerateAssignment.
- **Probe:** `=`, `+=` and `??=` on identifier, member, list index and array index; list `+=` mutation on each target kind including arr[-1]; tuple RHS; hoisting index and hoisting value; effectful receiver; event `+=`.
- **After:** none; the same method as STMT-2 and STMT-3, so sequence it after them

### STMT-10 — GenerateAugmentedValue: unused and derivable parameters, unreachable throws and tests

`keep` · worth medium · derivable-state · about −40 lines

- **Form:** GenerateAugmentedValue(Assignment assign, ExpressionSyntax left, ExpressionSyntax right); GenerateAugmentedBinaryExpression and GenerateNullCoalesceValue take a non-null Assignment. Read the lowering once. Drop the explicit None arms.
- **Sites:** RoslynEmitter.Statements.Assignments.cs:213-219,300,319,392; RoslynEmitter.Statements.Assignments.cs:606-626; RoslynEmitter.Statements.Assignments.cs:812-954
- **Copies differ:** Not a merge of copies. The NullCoalesceAssign arm and GenerateNullCoalesceValue must stay: they are reached from the array index path at line 300. OperatorLoweringOf is a pure read of the IR index.
- **Trap:** none found
- **Pins:** EmitterBannedTokenScanTests roots GenerateAugmentedValue and GenerateNullCoalesceValue, and docs/design/spy0908-policy.md:46: keep both names. Comments in src/Sharpy.Compiler/Semantic/TypeChecker.Utilities.cs:1005, TypeChecker.Statements.cs:610 and NarrowWidthArithmeticMatrixTests.cs:39. src/Sharpy.Compiler.Tests/Conformance/EmitterDiagnosticLocationRosterTests.cs: the reporting site must still pass a non-null line and column.
- **Probe:** Every augmented operator on identifier, member, list index and array index, including string repeat, shifts, int8/int16 narrowing, user-defined __iadd__ and `??=` on an array element.
- **After:** STMT-9 (same methods)

### STMT-11 — `evals; statement` wrapped in a block

`keep` · worth medium · duplication · about −35 lines

- **Form:** `static BlockSyntax BlockAfter(List<StatementSyntax> evals, StatementSyntax last)` for the always-block variant and `static StatementSyntax AfterEvals(evals, last) => evals.Count == 0 ? last : BlockAfter(evals, last)`. GuardedCoalesceAssignBody becomes AfterEvals(evals, ExpressionStatement(store)). GenerateAssert's two arms collapse into one that passes an empty or one-item argument list and always uses BlockAfter.
- **Sites:** RoslynEmitter.Statements.Assignments.cs:1025-1042 (GuardedCoalesceAssignBody); RoslynEmitter.Statements.ControlFlow.cs:481-494,924-930; RoslynEmitter.Statements.ControlFlow.cs:106-132; RoslynEmitter.Expressions.Operators.cs:1362-1366,1440-1447,1500-1510
- **Copies differ:** Bare statement vs block when there are no evals: GuardedCoalesceAssignBody, elif and with return the bare statement; GenerateAssert, coalesce, short-circuit and conditional always emit braces. Hence two helpers, and each site must keep its own. In GenerateAssert the no-message arm has empty msgEvals and also uses a block, so the merged arm is the same tree.
- **Trap:** none found, provided sites that emit a bare statement when nothing is hoisted do not start emitting a block. GenerateWithTargetStore (about 1313) and Operators.cs:1213 return lists and should be left out.
- **Pins:** SinkPushingTotalityTests ExemptSites: GenerateNullCoalesceAssignStatement/IfStatement and any row whose construct moves to a new method. OperandOrderEntryPointTotalityTests exempts GenerateAssert and GenerateIf by name, so keep those names.
- **Probe:** elif, with and `??=` with and without hoists; assert with no message, a plain message and a hoisting message; and/or, conditional and coalesce operands with hoists.
- **After:** STMT-1

### STMT-12 — GenerateWithDisposable: three arms are one using statement

`keep` · worth medium · duplication · about −25 lines

- **Form:** `static BlockSyntax AsBlock(StatementSyntax s) => s as BlockSyntax ?? Block(s)`. Compute declaration (or null), expression (or null) and body per target kind, then one UsingStatement and one await suffix at the end.
- **Sites:** RoslynEmitter.Statements.ControlFlow.cs:1323-1371; RoslynEmitter.Statements.ControlFlow.cs:1456
- **Copies differ:** Identifier target: named declaration. Other target: __withTarget_N declaration and a body prefixed by GenerateWithTargetStore; the temp name is allocated before the store is generated. No target: expression instead of a declaration. EscapedIdentifier vs Identifier for the temp name gives the same token.
- **Trap:** none found if the temp is allocated before GenerateWithTargetStore runs, as now.
- **Pins:** src/Sharpy.Compiler.Tests/Conformance/WithItemReaderConformanceTests.cs: any method that takes a WithItem must read .Target or resolve its symbol, or carry the justification comment. Locations.cs StoreSites names GenerateWithTargetStore. OperandOrderEntryPointTotalityTests exempts GenerateWith.
- **Probe:** with and async with, each with no target, an identifier, a member and a tuple target; several items; a disposable item nested with a dunder item.
- **After:** STMT-1, STMT-2

### STMT-13 — Bound-symbol name lookup for with, except and for targets

`keep` · worth low · duplication · about −20 lines

- **Form:** WithTargetName(WithItem item, Identifier id), ExceptHandlerVariableName(ExceptHandler handler), LoopTargetName(Identifier id).
- **Sites:** RoslynEmitter.Statements.ControlFlow.cs:1075-1078,1331-1334,1429-1432; RoslynEmitter.Statements.ControlFlow.cs:1804-1807,1861-1864,1989-1992; RoslynEmitter.Statements.ControlFlow.cs:705-708,794-797
- **Copies differ:** Within each trio or pair the copies are identical. Across the three families they differ and must stay separate: with uses isNewDeclaration: true; except uses false; loop targets fall back to LocalBaseName, not GetMangledVariableName. GetMangledVariableName(Identifier) is not a substitute: it applies _parameterNameOverrides on the symbol path, which GetCSharpNameForSymbol does not.
- **Trap:** none found
- **Pins:** WithItemReaderConformanceTests: a WithItem helper passes because it calls GetWithItemSymbol. src/Sharpy.Compiler.Tests/Conformance/NameResolutionDifferentialTests.N6LookupCensus.cs counts LookupSymbol per method; unaffected if no lookup moves. emitter-inspection-allowlist.txt rows if a symbol read is merged.
- **Probe:** with-as on a disposable, on a dunder type and on assert_raises; except-as with one type, with an alternation and with except*; for x and for x, y; backtick names; names that get a version suffix.
- **After:** STMT-7, STMT-12

### STMT-14 — Generator/async return type wrapping copied four times

`keep` · worth medium · duplication · about −35 lines

- **Form:** `private static TypeSyntax WrapReturnType(FunctionDef func, TypeSyntax returnType, bool isGenerator)`; each site becomes one call.
- **Sites:** RoslynEmitter.Statements.cs:275-291; RoslynEmitter.ClassMembers.Methods.cs:84-103; RoslynEmitter.ModuleClass.cs:795-808; RoslynEmitter.TypeDeclarations.cs:69-90
- **Copies differ:** Methods.cs tests `_isCurrentMethodGenerator && !DunderMapping.IsDunderMethod(func.Name)`, so a dunder generator that is async falls through to the Task arm; pass that condition as isGenerator. The other three pass _isCurrentMethodGenerator. ModuleClass uses a conditional expression with the same meaning. The void test (func.ReturnType != null && !IsVoidType) is the same in all four.
- **Trap:** One trap: ClassMembers.Methods.cs also requires that the name is not a dunder. If the helper read _isCurrentMethodGenerator itself, a generator `__iter__` would get a wrapped return type. None found if the caller passes the flag.
- **Pins:** emitter-inspection-allowlist.txt has a TaskType row for Statements.cs (count 1) and rows for the other files; moving the reads to one file changes several. No test names the copies.
- **Probe:** Local function, method, module function and @test function, each as sync generator, async generator, async returning T, async returning None and async with no annotation; plus a generator __iter__.
- **After:** none; three of the four sites are in other groups' files, so coordinate with the declaration and member groups

### STMT-15 — Dead members, empty branches and single-use forwarders

`keep` · worth low · dead-code · about −35 lines

- **Form:** Delete TryBuildDottedPath, the empty block, the stale comments and the ToList calls; inline GenerateSuiteFrom into GenerateSuite; move the shared AddRange after the `if (handler.Name != null)`; call MakeGlobalQualifiedName.
- **Sites:** RoslynEmitter.Statements.cs:885-892 (TryBuildDottedPath and a dangling `/// <summary>`); RoslynEmitter.Statements.cs:43-61 (GenerateSuiteFrom, one caller); RoslynEmitter.Statements.Assignments.cs:1050-1053,1118; RoslynEmitter.Statements.ControlFlow.cs:887,1167 (ToList on a fresh List); RoslynEmitter.Statements.ControlFlow.cs:2020-2027 (both branches end in the same AddRange); RoslynEmitter.Statements.ControlFlow.cs:1502-1505,1557-1559 (hand-built global::System.Exception)
- **Copies differ:** MakeGlobalQualifiedName builds the same AliasQualifiedName + QualifiedName tree; EscapedIdentifierName on `System` and `Exception` is IdentifierName. except*: the handler body is generated after the `as` declaration in both arms.
- **Trap:** none found
- **Pins:** Doc references to GenerateSuiteFrom at ControlFlow.cs/Statements.cs lines 64 and 100 must be updated, and the dangling summary comment near Statements.cs 892 removed. Do not touch GenerateBodyStatement: four test files call it by reflection and src/Sharpy.Compiler.Tests/Infrastructure/DispatchSiteScanTests.cs:64 names it.
- **Probe:** except* with and without `as`; a with over a type whose __exit__ takes the exception arguments; a with assert_raises body.
- **After:** none

## Candidates the skeptics say were missed (unvetted)

None of these has had a skeptic. Plan-fc5ee1 D2 lets one land only after the same attack the others had.

- All from reading and grep, none probed. 1. A shared pin the review omitted: src/Sharpy.Compiler.Tests/CodeGen/emitter-inspection-allowlist.txt (rows 171-206 for these files) holds exact counts that fail in both directions. Nearly every candidate that removes a semantic read must edit it in the same commit. 2. An assignment-statement helper Assign(target, value): about 53 hand-built SimpleAssignment statements. 3. A builder for calls on global::Sharpy.Builtins and similar: the MakeGlobalQualifiedName plus InvocationExpression nest is written out many times across CodeGen (23 one-line matches for Builtins/ArrayHelpers/StringHelpers). 4. A throw builder for `throw new X(args)`: 9 ThrowStatement calls in ControlFlow.cs, three of them AssertionError with a message. 5. GenerateCatchClauses ends three arms with the same build-block, build-declaration, add tail. 6. MakeOptionalArg (ControlFlow.cs about 1625) builds Optional<T> by hand where TypeSyntaxMapper.QualifiedGenericName exists; compare the trees first. Defects seen, not simplifications, and any fix changes output: `arr[-1] += [3]` on array[list[int]] emits raw arr[-1] and throws IndexOutOfRangeException (emitted and run); `(a, b), c = (((1, 2), 3))` fails with SPY0908 CS0021 (emitted and run); a test fixture named with a C# keyword emits `_@lockFixture` and fails with SPY0599 (emitted). I did not check whether issues are already open for these.
- Scope of evidence: emitted C# was looked at for a handful of probe programs on one compiler only; nothing was built from a changed tree or compared old against new, so every 'none found' rests on reading. 1) Pins the reviewer overlooked for most candidates: src/Sharpy.Compiler.Tests/CodeGen/emitter-inspection-allowlist.txt (ratchets both ways: a drop needs its count lowered), the N6 lookup census in NameResolutionDifferentialTests.N6LookupCensus.cs, ReportingSiteCount in EmitterDiagnosticLocationRosterTests.cs, and the line-exact exemption RoslynEmitter.ModuleClass.cs:135 in ExplicitInterfaceKeyCensusTests.cs. A plan should budget one pin edit step per slice. 2) Empty 'if (varDecl.IsConst) { }' at RoslynEmitter.Statements.Assignments.cs:1051 with its comment: delete. 3) Two more private methods with no caller, outside this file group: ShouldGenerateDunderMethod (RoslynEmitter.Operators.cs:40) and TryBuildDottedPath (RoslynEmitter.Statements.cs:889). Do NOT delete IsRepeatableWithoutTypeInformation (Assignments.cs:695): GenerateExpressionReentryTests.cs:323 calls it. 4) The eighth 'new T[] { ... }' site near RoslynEmitter.Expressions.Literals.cs:690 (see DECL-17). 5) EscapeCSharpKeyword in RoslynEmitter.CompilationUnit.cs:572 has the same name as NameResolutionService.EscapeCSharpKeyword; possible forwarder or duplicate, body not compared.
- (1) Main omission: src/Sharpy.Compiler.Tests/CodeGen/emitter-inspection-allowlist.txt has exact per-file counts and fails in both directions. OPS-1, 9, 10, 11, 15 and 16 change its counts for Operators.cs or Patterns.cs, so each must update rows downward and none may raise one. (2) GenerateUnionCasePositionalPattern has an unused scrutineeType parameter (folded into OPS-11). (3) After OPS-1/2 the two dunder-to-operator-token switches could be one table; small. (4) More sites of the OPS-5, OPS-6 and OPS-16 shapes exist outside this group, listed in those verdicts; those helpers should be planned once for all of CodeGen. Not covered: I did not read LineDirectiveEditPlanner.cs, LineDirectivePostProcessor.cs or LineDirectiveTreeRewriter.cs, so I cannot say whether anything was missed there. All probes ran the base compiler only; no new form was built or compared, and no test was run.
- (1) 'func.ReturnType != null ? MapType(...) : void' is repeated about 6 times (Methods.cs twice, LruCache.cs ~112, ModuleClass.cs, TypeDeclarations.cs ~65, Statements.cs ~271): one ReturnTypeOrVoid helper. Do not touch Operators.cs (EmitterAnnotationRederivationScanTests needs exactly 6 sites there) or add one in ClassMembers.cs/Iterators.cs. (2) 'Add the abstract keyword if absent' repeats in Methods.cs 242-247, the __bool__ and __len__ generators, GenerateIndexer, GenerateFunctionStyleProperty and Events.cs ~156: one EnsureModifier(modifiers, kind). (3) 'AccessorDeclaration(kind).WithSemicolonToken(Token(SemicolonToken))' is spelled about 15 times across Properties, Methods, Dataclass and Events: one AutoAccessor(kind); GenerateAutoProperty's accessor switch also partly restates AutoHalfAccessorKinds. (4) GenerateGroupedProperty's 'customDefs.Count > 0' test is always true after the all-auto arm returns. (5) GenerateGeneratorIterMethod and GenerateNonGeneratorIterMethod are one-line forwards to GenerateIterEnumeratorMethod, whose tail repeats GenerateReverseEnumeratorMethod. (6) Stranded doc comments: Methods.cs 422-425, Properties.cs 685-687, ClassMembers.cs 426-433. All by reading, none probed old against new.
- From reading and grep unless noted. (1) The `ObjectCreationExpression(T).WithArgumentList(ArgumentList(SeparatedList(args)))` and `InvocationExpression(callee).WithArgumentList(...)` towers over ArgumentSyntax[] repeat about 10 or more times in RoslynEmitter.Expressions.Access.cs (558, 603, 659, 672, 876, 1134, 1157, 1182, 1210, 1240) and at Expressions.Operators.cs:666. Two one-line helpers (New, Invoke) would remove them, and they are safe for named and ref arguments, unlike EXPR-5. (2) Extra sites for listed candidates: Expressions.Operators.cs:1666 for EXPR-5, Expressions.Operators.cs:726 for EXPR-17, ModuleClass.cs 596-603 and TypeDeclarations.cs 1496-1501 for EXPR-3, Statements.Unpacking.cs ~153 for EXPR-22. (3) The ArgumentSyntax-prepend overload of GenerateReorderedCallArguments (Calls.cs 728-730) has no caller, by a grep of all call sites, so it and the core's prependedArgument parameter can go. (4) The QualifiedName-shaped runtime call `InvocationExpression(MakeGlobalQualifiedName("Sharpy", X, Y))` repeats at Calls 1123, Access 330 and 1779, Literals 526 and 534, Expressions 392, Expressions.Operators 392 and Assignments 1216; keep it a separate helper from EXPR-5, because the tree differs. (5) `X.ItemN` member access repeats (Calls 1158 and 1213, Literals 195 and 848). (6) Not a simplification, a defect to file first: inferred construction of an imported nested generic drops its type arguments. The base compiler emits `new global::SharpyApp.Lib.Outer.Inner(4)` across modules, but `new global::C.Outer.Inner<int>(4)` in one file. I emitted both and compiled neither. (7) Limits of this review: probes were emits from the base compiler only (four successful runs), so no old-against-new comparison was made for any candidate.

## Ledger seeds: what the reviewers noticed that is not a simplification

Possible defects at the base, emitter sites that make a type or lowering decision (Critical Rule 2), and stale comments. A row is verified only where its last cell says so. Plan-fc5ee1 T2 verifies each against the base and the lead files by class (contract §10); no candidate above fixes any of them, because a fix changes output.

| Where | What | Verified |
|---|---|---|
| RoslynEmitter.Statements.Assignments.cs:275-306 | `arr[i] ??= rhs` on an array[T?] never reaches GenerateNullCoalesceAssignStatement, because the array branch returns first. Statements the right-hand side hoisted into coalesceValueEvals are dropped, and SetItem always runs. The comment at 82-86, which says every `??=` reaches that seam, is false for arrays. | Yes, with the base sharpyc: `arr[0] ??= len([k for k in [1, 2, 3]])` on array[OI] fails with SPY0908 / CS0103 '__comp_0' does not exist. |
| RoslynEmitter.Statements.Assignments.cs:474-492 (and the mixed arm 514-575) | In-place tuple deconstruction does not set the runtime assigned-flag (#1839): only the plain identifier store and GenerateStore call MaybeWrapRuntimeAssignedStore. A local assigned by `k, n = pair()` inside a suppression-capable `with` is reported as unbound afterwards. | Yes for the all-existing arm: the program ran and raised Sharpy.UnboundLocalError on `print(n)` although no exception occurred. For the mixed arm the emitted C# shows `n = __t4.Item1;` with no flag store; I did not run that case separately. |
| RoslynEmitter.Statements.ControlFlow.cs:842-858 (GenerateStore called at 846) | For a for-loop target with an index, statements hoisted by the target's own subexpressions go to the sink of the enclosing statement and run once before the loop, not per iteration. The unpacking arms call GenerateStore the same way and may share this. | Yes for the index target: `for d[len([k for k in ks])] in [1, 2]: ks.append(1)` prints {1: 2}; the environment's python3 prints {1: 1, 2: 2} (I did not check which minor version it is). The unpacking arms were not probed. |
| RoslynEmitter.Statements.ControlFlow.cs:1264-1280 | The assert_raises match pattern is generated twice (GenerateExpression(matchExpr) in the IsMatch call and again in the failure message), so an effectful pattern may be evaluated twice on failure. Fixing it changes output, so it is not a candidate. | Read only. |
| RoslynEmitter.Statements.Assignments.cs:708-754 | MemberReadIsPlainField and CanRetargetAugmentedWrite decide from semantic types and builtin type names in the emitter (rule 2). Likewise ExplicitLocalDeclarationType (LocalDeclarations.cs:58-104), the `is GenericType { Name: Array }` tests at 275 and 1447, and the `receiverType == SemanticType.Str` gate in GenerateTestAssert (ControlFlow.cs:386-387). | Read only. |
| RoslynEmitter.Statements.ControlFlow.cs:1105-1126, 1292-1308; RoslynEmitter.Expressions.Comprehensions.cs:741-753 | Doc comments are attached to the wrong member: the assert_raises summary sits on QualifyExceptionTypeName, the using-statement summary on GenerateWithTargetStore, the BindComprehensionLoopTarget summary on ComprehensionTargetNames (two summary blocks in a row). | Read only. |
| RoslynEmitter.ClassMembers.Constructors.cs:169-177 | In the constructor self.field arm, both sides of `(hasFieldType ? GenerateExpression(v) : null) ?? GenerateExpression(v)` do the same thing, so fieldTypeMapping has no effect at this use. Outside this group; a candidate for the class-member group. | Read only; other uses of fieldTypeMapping were not checked. |
| RoslynEmitter.TypeDeclarations.cs:535,736,1183-1186 | Abstract stubs, Self bridges, synthesized interfaces and the string-enum check look the type up with the global LookupSymbol only. A nested type may not be found there, so it could get no stubs or interfaces; a nested enum falls back to an AST rule. | No, by reading only; no program was compiled. |
| RoslynEmitter.TypeDeclarations.cs:1110 | The constraint clause uses typeParam.Name unescaped, while the declaration uses TypeParameterIdentifier. A type parameter named like a C# keyword may give invalid C#. | No. |
| RoslynEmitter.TypeDeclarations.cs:982 vs RoslynEmitter.ModuleClass.cs:460 | The interface declaration name ignores the backtick-escape flag, while ComputeModuleShape uses NameCasing.ResolveInterface(name, escaped). An escaped interface name may be spelled two ways. | No. |
| RoslynEmitter.TypeDeclarations.cs:2030-2037 | Union declarations emit type parameters but no constraint clauses, unlike class, struct, interface and delegate. | Read in the source; whether constraints on unions are refused earlier was not checked. |
| RoslynEmitter.ModuleClass.cs:670-718 | GenerateReExportMethod handles no params, defaults or parameter reordering, passes arguments by unescaped IdentifierName, and ignores backtick escapes. | No. |
| RoslynEmitter.TypeDeclarations.cs:239-248,424 and ResolveSkipReason; RoslynEmitter.CompilationUnit.cs:506; RoslynEmitter.ModuleClass.cs:51-94,574-584 | Decisions made in the emitter (rule 2): value-type name list, test-case class by base-class name, skip conditions evaluated, .NET namespace prefix list, enum/union symbols defined during emission, MemberData arity derived from the semantic type. | Read in the source; not checked against the rule's guard tests. |
| RoslynEmitter.TypeDeclarations.cs:37-39,780-792,1137-1149,1553-1572; RoslynEmitter.ClassMembers.Methods.cs:43-45; RoslynEmitter.ModuleClass.cs:96,660,1020 | Stale comments: stacked <summary> blocks, pre-scan comments with no code, references to GenerateModuleClass, to types being nested, and to `using static`. | Read in the source. |
| RoslynEmitter.ClassMembers.Properties.cs:538-666 vs 1044 | A stub getter+setter pair in an @abstract class without @abstract on the accessors is emitted as a non-abstract 'public int Area { get; set; }', while a single stub accessor is emitted abstract. An @override in a subclass then fails with CS0506 behind SPY0908. Any merge of the single and combined generators must keep this difference, or the defect must be fixed on its own as an output change. | Yes, by running the base compiler on a scratch program. With @abstract written on both accessors the same program compiles and prints 4. |
| RoslynEmitter.ClassMembers.Methods.cs:57-82 | The emitter picks a method's return type from ProtocolRegistry, a type decision under Critical Rule 2. | Read only. |
| RoslynEmitter.ClassMembers.Methods.cs:605 | The interface method generator tests 'self' case-sensitively; the other AST-parameter sites ignore case. A parameter named 'Self' would be treated differently. | Read only; no program tried. |
| RoslynEmitter.ClassMembers.cs (IndexerKeySignature) | Indexers are keyed by the annotation's Name only, so overloads on list[int] and list[str] may be treated as one. | Not verified. |
| RoslynEmitter.Expressions.Access.cs:575-577 | The cross-file test lacks the SourceFilePath non-empty check that the four TypeSyntaxMapper copies have. | Read only. |
| RoslynEmitter.ClassMembers.LruCache.cs (IsLruCacheDecorated) and RoslynEmitter.ClassMembers.Methods.cs (IsEqualsObjectOverload) | These read AST decorators and annotation names to choose a lowering, instead of a recorded fact. | Read only. |
| RoslynEmitter.ClassMembers.Methods.cs:422-425; RoslynEmitter.ClassMembers.Properties.cs:685-687; RoslynEmitter.ClassMembers.cs:426-433 | Doc comments attached to the wrong member: __len__ text above GenerateFormatMethod, an orphan above WithAccessorAccess, and the event-grouping text above IndexerKeySignature. | Yes, by reading. |
| RoslynEmitter.Expressions.Comprehensions.cs:440 | The dict-spread comprehension generates its iterator with raw GenerateExpression, skipping the iterable projection and string/enum iteration lowering that GenerateComprehensionIterator applies, and also lacks the accessor-parameter suspension used at 595. `{**d for d in (a, b)}` over a tuple emits `foreach (var __loopVar_1 in (a, b))`, which C# cannot enumerate, whereas `[d for d in (a, b)]` emits the array projection. | Emitted text seen with sharpyc emit csharp on both forms; the C# was not compiled. The accessor-suspension part is from reading only. |
| RoslynEmitter.Expressions.Access.Calls.cs (GenerateLambdaAsLocalFunction) | A lambda emitted as a local function does not capture hoists from its body. `f = lambda x: int, k: int = 2: sum([v * x for v in [1, 2, 3]]) * k` puts the comprehension loop in the enclosing method, before `int f(int x, int k = 2) => ...`, so the loop uses x out of scope and would run once instead of per call. | Emitted text seen with sharpyc emit csharp; the C# was not compiled. |
| RoslynEmitter.Expressions.Access.cs:581-588 | Construction of a cross-module nested generic type appears to drop its type arguments (both arms use the mapped name). Possible CS0305. | Not verified; read only. |
| RoslynEmitter.Expressions.Access.Calls.cs:939-956 | A spread met after earlier positional arguments on the reordering path appears to regenerate all arguments through GeneratePositionalArguments, so earlier ones could be generated twice. | Not reproduced: a probe `two(len([x for x in xs]), 5, *xs)` with fixed parameters before *args emitted the comprehension once. Other shapes were not tried. |
| RoslynEmitter.Expressions.Access.Calls.cs:958 versus 1328 | Named positional arguments on the reordering path skip ApplyIterableProjection, which the plain positional path applies. | Read only. |
| RoslynEmitter.Expressions.cs:1209; RoslynEmitter.Expressions.Access.cs:286-301, 1575-1652; RoslynEmitter.Expressions.Access.Calls.cs:490-522, 569, 656; RoslynEmitter.Expressions.Literals.cs:619; RoslynEmitter.Statements.Assignments.cs ~275, 1446 | Emitter sites that look like type or lowering decisions (CLAUDE.md rule 2): TryInferElementTypeFromArg; builtin element inference with a typeArg.ToString()=="object" test and a __reversed__ protocol cast; len/iter on str; ApplyArrayBridge; GetPrimitiveStaticCallTarget; ResolveConstructorForCall by argument count; t-string boxing by IsValueType; array checks by type name. | Read only. |
| RoslynEmitter.Expressions.Literals.cs:74 | Stale comment: says System.Collections.Generic.Dictionary where Sharpy.Dict is emitted. | Comment read; emitted Sharpy.Dict seen in a probe. |
| RoslynEmitter.Patterns.cs:594-622 | Defect at the base. For a property pattern on a user-defined union case, the field patterns are generated once for the synthetic Optional/Result attempt, discarded, and generated again. The guards from the first pass stay in memberGuards. 'case Shape.Circle(radius=Color.RED):' emits 'case Shape.Circle { Radius: var __spy_pm_1 } when __spy_pm_0 == ... && __spy_pm_1 == ...', and the program fails with SPY0908 (CS0103, __spy_pm_0 does not exist). A simplification pass must either preserve this or fix it separately; OPS-10 and OPS-11 touch this code. | Yes: emitted and run with the base sharpyc from a scratch file. The same shape with a plain binding (radius=r) compiles and prints the right value. |
| RoslynEmitter.Operators.cs:160,471,822 | Defect at the base. The dunder's recorded facts are read from the first method with the same name, so with overloaded __eq__ every overload uses the first one's OperatorParameterShape. A class with __eq__(self, other: P) then __eq__(self, other: int) emits 'right is null' for the int overload and fails with SPY0908 (CS0037). | Yes, by running a scratch file with the base sharpyc; I saw the CS0037 errors but did not inspect that emitted file. The RequiresInstanceImpl read at line 160 has the same form and was not tested. |
| RoslynEmitter.Operators.cs:913-915 | Rule 2 site: GenerateTryExpression decides whether to emit the typed Result.Try<T, E> by inspecting the operand's AST kind and comparing the error type's name with "Exception". | Read only. |
| RoslynEmitter.Patterns.cs:679-730 | Rule 2 site: a positional class pattern looks the type up by name in the symbol table and picks the property form or the Deconstruct fallback by comparing field and element counts. | Read only. |
| RoslynEmitter.Patterns.cs:342,774-817,965-987,1235 | Rule 2 site: the synthetic Optional/Result lowering is chosen by testing the scrutinee's semantic type and the case name, not by a recorded fact. | Read only. |
| RoslynEmitter.Expressions.Operators.cs:1273 and RoslynEmitter.Expressions.Access.Calls.cs:274 | IsTrivialExpression and IsSideEffectFree are the same list except that the second also accepts SuperExpression. Too small to list as a candidate, but they could be defined one from the other. | Read only. |
| RoslynEmitter.Patterns.cs:1086-1089 | Stale comment: it refers to 'ResultExpressions below', which does not exist; the list is armResults. The remark that the assignment is part of the arm body is also not true of the code. | Read only. |
| RoslynEmitter.Expressions.Operators.cs:966 | Stale comment: it shows the capture as 'a < (f() is var __cmp_0 ? ...) && ...' correctly, but the GeneratePipeForward partial-application arm at 681-694 generates its operands independently, outside the ordering helper, so a hoisting later argument may run before an effectful earlier one. | Not verified; from reading only. The comment itself is fine, the point is the pipe arm. |
| RoslynEmitter.Statements.Assignments.cs (GenerateVariableDeclaration, start) | Empty block 'if (varDecl.IsConst) { }' under a comment about tracking const variables. Dead code in another group's file. | Read only. |
| LineDirectiveTreeRewriter.cs | No production callers, by its own doc comment; kept on purpose as the differential-test subject and benchmark arm, so not proposed for deletion. | Doc comment read; callers not grepped. |
